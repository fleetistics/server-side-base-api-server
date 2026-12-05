using api_server.Controllers.Fleet.Services;
using db_model.Companies;
using db_model.Gps;
using db_model.Map;
using db_model.Missions;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using System.Threading.Channels;

namespace api_server.Missions
{
	/// <summary>Config section: MockMissionMembers.</summary>
	public sealed class MockMissionMemberMoveOptions
	{
		/// <summary>Master switch; when false missions are never treated as mock missions.</summary>
		public bool Enabled { get; set; } = true;

		/// <summary>A mission whose details notes start with this text (case-insensitive) gets mock members.</summary>
		public string NotesPrefix { get; set; } = "mock members";

		/// <summary>How often to look for the creator's map state until it exists.</summary>
		public int CreatorPollSeconds { get; set; } = 10;

		/// <summary>Pause between switching one mock user to the mission and the next.</summary>
		public int SwitchDelaySeconds { get; set; } = 30;

		/// <summary>How often the positions of the switched users are advanced and saved.</summary>
		public int MoveIntervalSeconds { get; set; } = 5;

		/// <summary>A user's initial location is random within this radius of the creator.</summary>
		public double StartRadiusKm { get; set; } = 1;

		/// <summary>The centre of a user's circle is random within this radius of the creator.</summary>
		public double CircleCenterRadiusKm { get; set; } = 1;

		public double CircleRadiusKm { get; set; } = 2;

		public double MinSpeedKmh { get; set; } = 5;
		public double MaxSpeedKmh { get; set; } = 20;
	}

	public interface IMockMissionMemberMove
	{
		/// <summary>True when mock members are enabled and <paramref name="notes"/> starts with the configured prefix.</summary>
		bool IsMockMissionNotes(string? notes);

		/// <summary>Queues the background job for an already started mission; returns immediately.</summary>
		void Start(int missionId, int creatorUserId);
	}

	/// <summary>
	/// Demo/test helper: once the creator of a "mock members" mission reports a location, moves the
	/// mock users (User.KindId = UserKind.GPS_Test_User) into the mission one by one and keeps their
	/// gps_device_map_state rows moving on circles around the creator. Singleton background worker
	/// (work queue = channel, scope per DB access), same shape as MobileGpsDeviceMapTrackService.
	/// Jobs live in memory only: they do not survive an app restart, and each one ends when its
	/// mission is no longer Active.
	/// </summary>
	public sealed class MockMissionMemberMove : BackgroundService, IMockMissionMemberMove
	{
		private const double KmPerDegreeLat = 111.32;

		private sealed record Job(int MissionId, int CreatorUserId);

		/// <summary>One fake position report: speed in km/h (as the map state keeps it), heading in degrees, UTC device time.</summary>
		private sealed record Fix(Point Location, float SpeedKmh, short? Dir, short Activity, byte ActivityStatusId, DateTime At);

		// Position is kept in meters east (X) / north (Y) of the member's own circle centre.
		private sealed class Member
		{
			public int UserId { get; init; }
			public int DeviceId { get; init; }
			public int CompanyId { get; init; }
			public double CenterEastKm { get; init; }
			public double CenterNorthKm { get; init; }
			public double X { get; set; }
			public double Y { get; set; }
			public double SpeedMs { get; init; }
			public bool Clockwise { get; init; }
			public bool Approaching { get; set; } = true;
			public double Angle { get; set; }
			public short? Heading { get; set; }
		}

		public MockMissionMemberMove(IServiceScopeFactory scopeFactory, IOptions<MockMissionMemberMoveOptions> options, IMissionContextStore missionContext, ILogger<MockMissionMemberMove> logger)
		{
			mScopeFactory = scopeFactory;
			mMissionContext = missionContext;
			mOptions = options.Value;
			mLogger = logger;
		}

		public bool IsMockMissionNotes(string? notes) =>
			mOptions.Enabled && notes != null && notes.StartsWith(mOptions.NotesPrefix, StringComparison.OrdinalIgnoreCase);

		public void Start(int missionId, int creatorUserId)
		{
			if (!mOptions.Enabled) return;
			mLogger.LogInformation("Mock members for mission {MissionId}: queued, creator user {CreatorUserId}", missionId, creatorUserId);
			mChannel.Writer.TryWrite(new Job(missionId, creatorUserId));
		}

		public override async Task StopAsync(CancellationToken cancellationToken)
		{
			mChannel.Writer.TryComplete();
			await base.StopAsync(cancellationToken);
		}

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			try
			{
				await foreach (var job in mChannel.Reader.ReadAllAsync(stoppingToken))
				{
					// One long-running task per mission so jobs never block each other.
					_ = Task.Run(() => runJobAsync(job, stoppingToken), stoppingToken);
				}
			}
			catch (OperationCanceledException)
			{
			}
		}

		private async Task runJobAsync(Job job, CancellationToken cancellationToken)
		{
			try
			{
				mLogger.LogInformation("Mock members for mission {MissionId}: job started, waiting for the creator location", job.MissionId);
				var creatorLocation = await waitForCreatorLocationAsync(job, cancellationToken);
				if (creatorLocation == null) return;
				mLogger.LogInformation("Mock members for mission {MissionId}: creator location found (lat {Lat}, lon {Lon}), starting", job.MissionId, creatorLocation.Y, creatorLocation.X);

				List<int> userIds;
				using (var scope = mScopeFactory.CreateScope())
				{
					var repository = scope.ServiceProvider.GetRequiredService<IRepository>();
					userIds = await repository.GetQueryable<User>(u => u.KindId == UserKind.GPS_Test_User)
						.OrderBy(u => u.Id).Select(u => u.Id).ToListAsync(cancellationToken);
				}
				mLogger.LogInformation("Mock members for mission {MissionId}: {Count} GPS test users to switch", job.MissionId, userIds.Count);
				var pending = new Queue<int>(userIds);
				var members = new List<Member>();
				var nextSwitch = DateTime.UtcNow;
				var lastMove = DateTime.UtcNow;

				while (!cancellationToken.IsCancellationRequested)
				{
					var now = DateTime.UtcNow;
					if (pending.Count > 0 && now >= nextSwitch)
					{
						var member = await switchUserAsync(job, pending.Dequeue(), creatorLocation, cancellationToken);
						if (member != null) members.Add(member);
						nextSwitch = DateTime.UtcNow.AddSeconds(mOptions.SwitchDelaySeconds);
					}

					var elapsed = (now - lastMove).TotalSeconds;
					lastMove = now;
					if (!await moveMembersAsync(job, members, creatorLocation, elapsed, cancellationToken))
					{
						mLogger.LogInformation("Mock members for mission {MissionId}: mission is no longer active, stopping", job.MissionId);
						return;
					}

					await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, mOptions.MoveIntervalSeconds)), cancellationToken);
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex)
			{
				mLogger.LogError(ex, "Mock members job for mission {MissionId} failed", job.MissionId);
			}
		}

		/// <summary>Polls until the creator has a map state; null when the mission stops being Active meanwhile.</summary>
		private async Task<Point?> waitForCreatorLocationAsync(Job job, CancellationToken cancellationToken)
		{
			while (true)
			{
				using (var scope = mScopeFactory.CreateScope())
				{
					var repository = scope.ServiceProvider.GetRequiredService<IRepository>();
					if (!await isMissionActiveAsync(repository, job.MissionId, cancellationToken)) return null;

					var location = await (
							from s in repository.GetQueryable<GpsDeviceMapState>()
							join d in repository.GetQueryable<GpsDevice>(x => x.ProviderId == GpsDeviceProvider.Mobile && x.UserId == job.CreatorUserId) on s.GpsDeviceId equals d.Id
							orderby s.LatestUpdate descending
							select s.Location)
						.AsNoTracking()
						.FirstOrDefaultAsync(cancellationToken);
					if (location != null) return location;
				}
				await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, mOptions.CreatorPollSeconds)), cancellationToken);
			}
		}

		private static Task<bool> isMissionActiveAsync(IRepository repository, int missionId, CancellationToken cancellationToken) =>
			repository.GetQueryable<Mission>(m => m.Id == missionId && m.StatusId == MissionStatus.Active).AnyAsync(cancellationToken);

		/// <summary>
		/// Moves the user into the mission's company (how a user belongs to a started mission) and creates the user's
		/// first fake map state at a random spot near the creator.
		/// </summary>
		private async Task<Member?> switchUserAsync(Job job, int userId, Point creatorLocation, CancellationToken cancellationToken)
		{
			try
			{
				using var scope = mScopeFactory.CreateScope();
				var repository = scope.ServiceProvider.GetRequiredService<IRepository>();

				// A started mission always has a company of its own; the public one means it was never started.
				var companyId = await repository.GetQueryable<Mission>(m => m.Id == job.MissionId).Select(m => m.CompanyId).SingleAsync(cancellationToken);
				if (companyId == CompanyConsts.PublicCompanyId) throw new InvalidOperationException("Mission is not started");

				// The map state is keyed by device, so every mock user needs one.
				var device = await repository.GetQueryable<GpsDevice>(d => d.ProviderId == GpsDeviceProvider.Mobile && d.UserId == userId).OrderBy(d => d.Id).FirstOrDefaultAsync(cancellationToken);
				if (device == null)
				{
					device = new GpsDevice
					{
						UserId = userId,
						CompanyId = companyId,
						SerialNumber = "mock-" + userId,
						ProviderId = GpsDeviceProvider.Mobile,
						StatusId = GpsDeviceStatus.Active
					};
					repository.Create(device);
					await repository.SaveAsync(cancellationToken);
				}

				var user = await repository.GetQueryable<User>(u => u.Id == userId).SingleAsync(cancellationToken);
				var oldCompanyId = user.CompanyId;
				user.CompanyId = companyId;
				device.CompanyId = companyId;

				var (startEastKm, startNorthKm) = randomPointInCircle(mOptions.StartRadiusKm);
				var (centerEastKm, centerNorthKm) = randomPointInCircle(mOptions.CircleCenterRadiusKm);
				var minSpeed = Math.Min(mOptions.MinSpeedKmh, mOptions.MaxSpeedKmh);
				var maxSpeed = Math.Max(mOptions.MinSpeedKmh, mOptions.MaxSpeedKmh);
				var member = new Member
				{
					UserId = userId,
					DeviceId = device.Id,
					CompanyId = companyId,
					CenterEastKm = centerEastKm,
					CenterNorthKm = centerNorthKm,
					X = (startEastKm - centerEastKm) * 1000,
					Y = (startNorthKm - centerNorthKm) * 1000,
					SpeedMs = (minSpeed + Random.Shared.NextDouble() * (maxSpeed - minSpeed)) / 3.6,
					Clockwise = Random.Shared.Next(2) == 0,
					Angle = Random.Shared.NextDouble() * 2 * Math.PI
				};

				var startFix = buildFix(member, creatorLocation);
				mLogger.LogInformation(
					"Mock members for mission {MissionId}: user {UserId} anchor (lat {AnchorLat}, lon {AnchorLon}); circle centre {CenterEastKm:F3} km E / {CenterNorthKm:F3} km N of anchor = (lat {CenterLat}, lon {CenterLon}); start point {StartEastKm:F3} km E / {StartNorthKm:F3} km N of anchor = (lat {StartLat}, lon {StartLon}); speed {SpeedKmh:F1} km/h",
					job.MissionId, userId, creatorLocation.Y, creatorLocation.X,
					centerEastKm, centerNorthKm, offsetPoint(creatorLocation, centerEastKm, centerNorthKm).Y, offsetPoint(creatorLocation, centerEastKm, centerNorthKm).X,
					startEastKm, startNorthKm, startFix.Location.Y, startFix.Location.X, startFix.SpeedKmh);
				await applyFixAsync(repository, device.Id, companyId, startFix, cancellationToken);

				await repository.SaveAsync(cancellationToken);
				if (oldCompanyId != companyId) mMissionContext.ReportMemberChanged(oldCompanyId, userId, device.Id, isMember: false, user.LatestUpdate);
				mMissionContext.ReportMemberChanged(companyId, userId, device.Id, isMember: true, user.LatestUpdate);
				mLogger.LogInformation("Mock members for mission {MissionId}: user {UserId} (device {DeviceId}) switched to company {CompanyId}", job.MissionId, userId, device.Id, companyId);
				return member;
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				mLogger.LogError(ex, "Mock members for mission {MissionId}: failed to switch user {UserId}", job.MissionId, userId);
				return null;
			}
		}

		/// <summary>Advances every switched member and saves their map states; false when the mission is no longer Active.</summary>
		private async Task<bool> moveMembersAsync(Job job, List<Member> members, Point creatorLocation, double elapsedSeconds, CancellationToken cancellationToken)
		{
			using var scope = mScopeFactory.CreateScope();
			var repository = scope.ServiceProvider.GetRequiredService<IRepository>();
			if (!await isMissionActiveAsync(repository, job.MissionId, cancellationToken)) return false;
			if (members.Count == 0) return true;

			foreach (var member in members)
			{
				advance(member, member.SpeedMs * elapsedSeconds);
				await applyFixAsync(repository, member.DeviceId, member.CompanyId, buildFix(member, creatorLocation), cancellationToken);
			}
			await repository.SaveAsync(cancellationToken);
			return true;
		}

		/// <summary>
		/// Writes the fix the way MobileGpsDeviceMapTrackService does for a real phone: the map state gets the position, speed,
		/// heading and activity status; the state data gets the dated parameters and the device-time columns.
		/// <paramref name="companyId"/> is the mission's company the member was switched to.
		/// </summary>
		private static async Task applyFixAsync(IRepository repository, int deviceId, int companyId, Fix fix, CancellationToken cancellationToken)
		{
			var mapState = await repository.GetByIdAsync<GpsDeviceMapState>(deviceId, cancellationToken);
			var stateData = await repository.GetByIdAsync<GpsDeviceStateData>(deviceId, cancellationToken);
			if (stateData == null)
			{
				stateData = new GpsDeviceStateData { GpsDeviceId = deviceId };
				repository.Create(stateData);
			}
			var parameters = DeviceStateData.Parse(stateData.Data);

			stateData.LastCommunicationDeviceDate = fix.At;
			stateData.LastLocationDeviceDate = fix.At;
			// A mock member never stands still, so every fix is a new location.
			stateData.FirstLocationDeviceDate = fix.At;
			parameters.Speed = StateValue<float>.Merge(parameters.Speed, fix.SpeedKmh, fix.At);
			if (fix.Dir != null) parameters.Direction = StateValue<short>.Merge(parameters.Direction, fix.Dir.Value, fix.At);
			parameters.DeviceActivity = StateValue<short>.Merge(parameters.DeviceActivity, fix.Activity, fix.At);
			parameters.ActivityStatus = StateValue<short>.Merge(parameters.ActivityStatus, fix.ActivityStatusId, fix.At);
			stateData.Data = parameters.ToJson();

			if (mapState == null)
			{
				repository.Create(new GpsDeviceMapState
				{
					GpsDeviceId = deviceId,
					CompanyId = companyId,
					Location = fix.Location,
					LocationAccuracyId = GPSLocationAccuracy.Fine,
					Speed = fix.SpeedKmh,
					Dir = fix.Dir,
					ActivityStatusId = fix.ActivityStatusId,
					StatusId = GpsDeviceMapStatus.Visible
				});
				return;
			}
			mapState.CompanyId = companyId;
			mapState.Location = fix.Location;
			mapState.LocationAccuracyId = GPSLocationAccuracy.Fine;
			mapState.Speed = fix.SpeedKmh;
			mapState.Dir = fix.Dir;
			mapState.ActivityStatusId = fix.ActivityStatusId;
			mapState.WarningFlags &= ~GpsDeviceWarning.StalePosition;
		}

		// First head straight to the circle (the initial spot is random, not on it), then go round it.
		private void advance(Member m, double stepMeters)
		{
			var radius = mOptions.CircleRadiusKm * 1000;
			var oldX = m.X;
			var oldY = m.Y;
			if (m.Approaching)
			{
				var r = Math.Sqrt(m.X * m.X + m.Y * m.Y);
				if (r < 1e-6)
				{
					m.X = 1e-6 * Math.Cos(m.Angle);
					m.Y = 1e-6 * Math.Sin(m.Angle);
					r = 1e-6;
				}
				var gap = radius - r;
				if (Math.Abs(gap) <= stepMeters)
				{
					m.Angle = Math.Atan2(m.Y, m.X);
					m.X = radius * Math.Cos(m.Angle);
					m.Y = radius * Math.Sin(m.Angle);
					m.Approaching = false;
				}
				else
				{
					var move = Math.Sign(gap) * stepMeters;
					m.X += m.X / r * move;
					m.Y += m.Y / r * move;
				}
			}
			else
			{
				m.Angle += (m.Clockwise ? -1 : 1) * stepMeters / radius;
				m.X = radius * Math.Cos(m.Angle);
				m.Y = radius * Math.Sin(m.Angle);
			}

			var dx = m.X - oldX;
			var dy = m.Y - oldY;
			if (Math.Abs(dx) > 1e-9 || Math.Abs(dy) > 1e-9)
			{
				var bearing = Math.Atan2(dx, dy) * 180 / Math.PI; // 0 = north, clockwise
				m.Heading = (short)(Math.Round((bearing + 360) % 360) % 360);
			}
		}

		// Standard order: X = longitude, Y = latitude.
		private Point offsetPoint(Point anchor, double eastKm, double northKm) =>
			mGeometryFactory.CreatePoint(new Coordinate(
				anchor.X + eastKm / (KmPerDegreeLat * Math.Cos(anchor.Y * Math.PI / 180)),
				anchor.Y + northKm / KmPerDegreeLat));

		private Fix buildFix(Member m, Point creatorLocation)
		{
			var northKm = m.CenterNorthKm + m.Y / 1000;
			var eastKm = m.CenterEastKm + m.X / 1000;
			var latitude = creatorLocation.Y + northKm / KmPerDegreeLat;
			var longitude = creatorLocation.X + eastKm / (KmPerDegreeLat * Math.Cos(creatorLocation.Y * Math.PI / 180));

			var speedKmh = (float)(m.SpeedMs * 3.6);
			var running = speedKmh < 12;
			return new Fix(
				mGeometryFactory.CreatePoint(new Coordinate(longitude, latitude)),
				speedKmh,
				m.Heading,
				running ? MobileDeviceMotionActivity.Running : MobileDeviceMotionActivity.OnBicycle,
				running ? GpsDeviceActivityStatus.Running : GpsDeviceActivityStatus.OnBicycle,
				DateTime.UtcNow);
		}

		// Uniform over the disc (sqrt keeps points from bunching at the centre); result is (east, north) in km.
		private static (double EastKm, double NorthKm) randomPointInCircle(double radiusKm)
		{
			var distance = radiusKm * Math.Sqrt(Random.Shared.NextDouble());
			var angle = Random.Shared.NextDouble() * 2 * Math.PI;
			return (distance * Math.Cos(angle), distance * Math.Sin(angle));
		}

		private readonly Channel<Job> mChannel = Channel.CreateUnbounded<Job>();
		private readonly GeometryFactory mGeometryFactory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
		private readonly IServiceScopeFactory mScopeFactory;
		private readonly IMissionContextStore mMissionContext;
		private readonly MockMissionMemberMoveOptions mOptions;
		private readonly ILogger mLogger;
	}
}
