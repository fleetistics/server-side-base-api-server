using api_server.core;
using api_server.Medias;
using api_server.Service;
using api_server.Users;
using db_model.Companies;
using db_model.Missions;
using db_model.UserManagement;
using exs.Commons;
using exs.commons.Utils;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.Missions
{
	public interface IMissionService
	{
		/// <summary>The mission, or null when it does not exist.</summary>
		Task<MissionDto?> GetMissionAsync(int missionId, CancellationToken cancellationToken);

		///// <summary>Id of the user's Active mission (as its creator), or null when they have none.</summary>
		//Task<int?> GetUserActiveMissionIdAsync(int userId, CancellationToken cancellationToken);

		/// <summary>The mission the user is still setting up (Creating status) with its details, or null when there is none.</summary>
		Task<FullMissionDto?> GetCreatingMissionByUserAsync(int userId, CancellationToken cancellationToken);

		/// <summary>The Active mission of the given company with its details, or null when the company is not active or has no active mission.</summary>
		Task<FullMissionDto?> GetActiveMissionByCompanyAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>Sets the company's Active mission to Completed. Returns false when the company has no active mission.</summary>
		Task<bool> CompleteMissionAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>Clears the CompanyId of the user and their session. Returns false when the user or active session was not found.</summary>
		Task<bool> LeaveMissionAsync(int userId, int sessionId, CancellationToken cancellationToken);

		/// <summary>Details of the mission, or null when there are none.</summary>
		Task<MissionDetailsDto?> GetMissionDetailsAsync(int missionId, CancellationToken cancellationToken);

		/// <summary>Primary target user of the mission, or null when there is none.</summary>
		Task<MissionPrimaryTargetUserDto?> GetPrimaryTargetUserAsync(int missionId, CancellationToken cancellationToken);

		/// <summary>
		/// Creates a mission in Creating status with its join key and QR code, applies the patch parts
		/// (mission, details, creator user). Returns the new mission id.
		/// </summary>
		Task<int> CreateMissionAsync(int userId,  MissionCreatePatchDto createMission, CancellationToken cancellationToken);

		/// <summary>Applies only the fields present in <paramref name="createMission"/> to a mission still in Creating status; only its creator can patch it.</summary>
		Task PatchCreateMissionAsync(int userId, int missionId, MissionCreatePatchDto createMission, CancellationToken cancellationToken);

		/// <summary>Sets the mission's single primary target user record (creates or replaces it); only the mission creator can do this.</summary>
		Task<MissionPrimaryTargetUserDto> AssignPrimaryTargetUserAsync(int userId, int missionId, int? targetUserId, CancellationToken cancellationToken);

		/// <summary>Activates a Creating mission; only its creator can start it.</summary>
		Task StartMissionAsync(int userId, int sessionId, int missionId, CancellationToken cancellationToken);

		/// <summary>Moves the user and their session into the company of the Active mission with the given join key.</summary>
		Task<JoinMissionResult> JoinMissionAsync(int userId, int sessionId, string joinKey, CancellationToken cancellationToken);
	}

	public enum JoinMissionOutcome { Joined, NotFound, NotAllowed }

	/// <summary>Outcome of a join attempt; <see cref="Message"/> is the user-readable reason when it did not succeed.</summary>
	public sealed record JoinMissionResult(JoinMissionOutcome Outcome, string? Message);

	public sealed class MissionService : IMissionService
	{
		public MissionService(QrCodeBuilder qrCodeBuilder, MediaUrlResolver mediaUrls, IMediaInboundProcessor mediaInboundProcessor, IRepository repository, IUserService users, IMockMissionMemberMove mockMembers, IMissionContextStore missionContext, ILogger<MissionService> logger)
		{
			mQrCodeBuilder = qrCodeBuilder;
			mMissionContext = missionContext;
			mMediaUrls = mediaUrls;
			mMediaInboundProcessor = mediaInboundProcessor;
			mRepository = repository;
			mUsers = users;
			mMockMembers = mockMembers;
			mLogger = logger;
		}

		public async Task<MissionDto?> GetMissionAsync(int missionId, CancellationToken cancellationToken)
		{
			var mission = await mRepository.GetQueryable<Mission>(e => e.Id == missionId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			return ToDto(mission);
		}

		//public async Task<int?> GetUserActiveMissionIdAsync(int userId, CancellationToken cancellationToken)
		//{
		//	return await mRepository.GetQueryable<Mission>(e => e.CreatorUserId == userId && e.StatusId == MissionStatus.Active).Select(e => (int?)e.Id).FirstOrDefaultAsync(cancellationToken);
		//}

		public async Task<FullMissionDto?> GetCreatingMissionByUserAsync(int userId, CancellationToken cancellationToken)
		{
			var total = System.Diagnostics.Stopwatch.StartNew();
			var step = System.Diagnostics.Stopwatch.StartNew();
			var mission = await mRepository.GetQueryable<Mission>(e => e.CreatorUserId == userId && (e.StatusId == MissionStatus.Creating || e.StatusId == MissionStatus.GenerateKey)).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			mLogger.LogInformation("GetCreatingMissionByUser user {UserId}: mission query took {Ms} ms (found: {Found})", userId, step.ElapsedMilliseconds, mission != null);
			if (mission == null) return null;
			if (mission.StatusId == MissionStatus.GenerateKey)
			{
				// Half-created mission (no join key yet): discard it, as for teams.
				step.Restart();
				mRepository.Delete(mission);
				await mRepository.SaveAsync(cancellationToken);
				mLogger.LogInformation("GetCreatingMissionByUser user {UserId}: deleting half-created mission {MissionId} took {Ms} ms, total {Total} ms", userId, mission.Id, step.ElapsedMilliseconds, total.ElapsedMilliseconds);
				return null;
			}
			step.Restart();
			var dto = ToDto(mission)!;
			mLogger.LogInformation("GetCreatingMissionByUser user {UserId}: ToDto took {Ms} ms", userId, step.ElapsedMilliseconds);
			step.Restart();
			var details = await GetMissionDetailsAsync(mission.Id, cancellationToken);
			mLogger.LogInformation("GetCreatingMissionByUser user {UserId}: GetMissionDetailsAsync took {Ms} ms", userId, step.ElapsedMilliseconds);
			mLogger.LogInformation("GetCreatingMissionByUser user {UserId}: total {Total} ms", userId, total.ElapsedMilliseconds);
			return new FullMissionDto
			{
				Mission = dto,
				MissionDetails = details//,
				//PrimaryTargetUser = await GetPrimaryTargetUserAsync(mission.Id, cancellationToken)
			};
		}

		public async Task<FullMissionDto?> GetActiveMissionByCompanyAsync(int companyId, CancellationToken cancellationToken)
		{
			var companyActive = await mRepository.GetQueryable<Company>(e => e.Id == companyId && e.StatusId == CompanyStatus.Active).AnyAsync(cancellationToken);
			if (!companyActive) return null;
			var mission = await mRepository.GetQueryable<Mission>(e => e.CompanyId == companyId && e.StatusId == MissionStatus.Active).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (mission == null) return null;
			return new FullMissionDto
			{
				Mission = ToDto(mission)!,
				MissionDetails = await GetMissionDetailsAsync(mission.Id, cancellationToken)
			};
		}

		public async Task<bool> CompleteMissionAsync(int companyId, CancellationToken cancellationToken)
		{
			var mission = await mRepository.GetQueryable<Mission>(e => e.CompanyId == companyId && e.StatusId == MissionStatus.Active).FirstOrDefaultAsync(cancellationToken);
			if (mission == null) return false;
			mission.StatusId = MissionStatus.Completed;
			await mRepository.SaveAsync(cancellationToken);
			// The mission is already completed: close the context even if the request is cancelled now.
			await mMissionContext.CloseCompanyAsync(companyId, CancellationToken.None);
			return true;
		}

		public async Task<bool> LeaveMissionAsync(int userId, int sessionId, CancellationToken cancellationToken)
		{
			var user = await mRepository.GetQueryable<User>(e => e.Id == userId).FirstOrDefaultAsync(cancellationToken);
			if (user == null) return false;
			var session = await mRepository.GetQueryable<UserSession>(e => e.Id == sessionId && e.StatusId == UserSessionStatus.Active).FirstOrDefaultAsync(cancellationToken);
			if (session == null) return false;
			var oldCompanyId = user.CompanyId;
			// Leaving puts the user back into the public company.
			user.CompanyId = CompanyConsts.PublicCompanyId;
			session.CompanyId = CompanyConsts.PublicCompanyId;
			await mRepository.SaveAsync(cancellationToken);
			if (oldCompanyId != CompanyConsts.PublicCompanyId)
			{
				mMissionContext.ReportMemberChanged(oldCompanyId, userId, session.MobileGpsDeviceId, isMember: false, user.LatestUpdate);
				mMissionContext.ReportMemberChanged(CompanyConsts.PublicCompanyId, userId, session.MobileGpsDeviceId, isMember: true, user.LatestUpdate);
			}
			return true;
		}

		public async Task<MissionDetailsDto?> GetMissionDetailsAsync(int missionId, CancellationToken cancellationToken)
		{
			var sw = System.Diagnostics.Stopwatch.StartNew();
			var details = await mRepository.GetQueryable<MissionDetails>(e => e.MissionId == missionId).Include(e => e.Medias).ThenInclude(e => e.Media).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			mLogger.LogInformation("GetMissionDetails mission {MissionId}: query took {Ms} ms (found: {Found}, medias: {Medias})", missionId, sw.ElapsedMilliseconds, details != null, details?.Medias?.Count);
			if (details == null) return null;
			sw.Restart();
			var dto = new MissionDetailsDto(details);
			foreach (var media in dto.Medias ?? Enumerable.Empty<MissionMediaDto>()) mMediaUrls.ApplyAbsoluteUrl(media.Media);
			mLogger.LogInformation("GetMissionDetails mission {MissionId}: dto + media urls took {Ms} ms", missionId, sw.ElapsedMilliseconds);
			return dto;
		}

		public async Task<MissionPrimaryTargetUserDto?> GetPrimaryTargetUserAsync(int missionId, CancellationToken cancellationToken)
		{
			return await mRepository.GetQueryable<MissionPrimaryTargetUser>(e => e.MissionId == missionId).AsNoTracking().Select(t => new MissionPrimaryTargetUserDto(t)).FirstOrDefaultAsync(cancellationToken);
		}

		public async Task<int> CreateMissionAsync(int userId, MissionCreatePatchDto createMission, CancellationToken cancellationToken)
		{
			if (createMission.Mission == null || !createMission.Mission.Name.IsSet) throw new ArgumentNullException(nameof(createMission.Mission));
			var entity = new Mission
			{
				CreatorUserId = userId,
				Name = createMission.Mission.Name.Value!,
				JoinKey = string.Empty, // Will be generated below.
				CreatedDate = DateTime.UtcNow,
				StatusId = MissionStatus.GenerateKey,
				// Until it is started; StartMissionAsync gives it a company of its own.
				CompanyId = CompanyConsts.PublicCompanyId
			};
			mRepository.Create(entity);
			var attempts = 50;
			// Retry on JoinKey duplicates.
			while (true)
			{
				try
				{
					entity.JoinKey = SymbolKeyGenerator.GenerateSymbolKey(6);
					await mRepository.SaveAsync(cancellationToken);
					break;
				}
				// Only a duplicate key is worth another try; anything else (e.g. a NOT NULL violation) would fail every time.
				catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } && --attempts > 0)
				{
					mLogger.LogWarning(ex, $"Duplicate joinKey: {entity.JoinKey} attempts left {attempts}");
				}
			}
			entity.StatusId = MissionStatus.Creating;
			entity.JoinQrCode = await mQrCodeBuilder.CreateQrCodeFileAsync(entity.JoinKey, cancellationToken);

			var missionDetails = new MissionDetails { MissionId = entity.Id };
			if (createMission.MissionDetails != null)
			{
				missionDetails.ApplyPatch(createMission.MissionDetails);

				var insertedMedias = await mMediaInboundProcessor.ProcessAsync(createMission.MissionDetails, [], cancellationToken);
				foreach (var newMedia in insertedMedias)
				{
					mRepository.Create(new MissionUploadedMedia
					{
						MissionId = entity.Id,
						UploadedMediaId = newMedia.Id,
						GroupKey = createMission.MissionDetails.InsertMedias?.Find(e => e.Guid == newMedia.Guid)?.GroupKey
					});
				}
			}
			mRepository.Create(missionDetails);
			if (createMission.CreatorUser != null)
			{
				await mUsers.PatchUserAsync(userId, createMission.CreatorUser, cancellationToken);
			}
			await mRepository.SaveAsync(cancellationToken);
			return entity.Id;
		}

		public async Task PatchCreateMissionAsync(int userId, int missionId, MissionCreatePatchDto createMission, CancellationToken cancellationToken)
		{
			var mission = await mRepository.GetQueryable<Mission>(e => e.Id == missionId).SingleAsync(cancellationToken);
			if (mission.CreatorUserId != userId) throw new TNotAuthorizedException("Only the creator can change the mission");
			// The team brief stays editable by the creator after the mission has started.
			if (mission.StatusId != MissionStatus.Creating && mission.StatusId != MissionStatus.Active) throw new TUserMessageException("Mission is not in creating or active status");
			if (createMission.Mission != null) mission.ApplyPatch(createMission.Mission);
			if (createMission.MissionDetails != null)
			{
				var missionDetails = await mRepository.GetQueryable<MissionDetails>(e => e.MissionId == missionId).Include(e => e.Medias).SingleAsync(cancellationToken);
				missionDetails.ApplyPatch(createMission.MissionDetails);
				var insertedMedias = await mMediaInboundProcessor.ProcessAsync(createMission.MissionDetails, missionDetails.Medias?.Select(m => m.UploadedMediaId).ToList() ?? [], cancellationToken);
				if (createMission.MissionDetails.RemoveMediaIds != null && missionDetails.Medias?.Count > 0)
				{
					foreach (var missionMedia in missionDetails.Medias)
					{
						if (createMission.MissionDetails.RemoveMediaIds.Contains(missionMedia.UploadedMediaId)) mRepository.Delete(missionMedia);
					}
				}
				foreach (var newMedia in insertedMedias)
				{
					mRepository.Create(new MissionUploadedMedia
					{
						MissionId = missionId,
						UploadedMediaId = newMedia.Id,
						GroupKey = createMission.MissionDetails.InsertMedias?.Find(e => e.Guid == newMedia.Guid)?.GroupKey
					});
				}
			}
			if (createMission.CreatorUser != null)
			{
				await mUsers.PatchUserAsync(userId, createMission.CreatorUser, cancellationToken);
			}
			await mRepository.SaveAsync(cancellationToken);
		}

		public async Task<MissionPrimaryTargetUserDto> AssignPrimaryTargetUserAsync(int userId, int missionId, int? targetUserId, CancellationToken cancellationToken)
		{
			//var mission = await mRepository.GetQueryable<Mission>(e => e.Id == missionId).AsNoTracking().SingleAsync(cancellationToken);
			//if (mission.CreatorUserId != userId) throw new TNotAuthorizedException("Only the creator can assign the primary target user");

			var target = await mRepository.GetQueryable<MissionPrimaryTargetUser>(e => e.MissionId == missionId).FirstOrDefaultAsync(cancellationToken);
			if (target == null)
			{
				target = new MissionPrimaryTargetUser { MissionId = missionId };
				mRepository.Create(target);
			}
			target.TargetUserId = targetUserId;
			target.UpdatedByUserId = userId;
			target.StatusId = (targetUserId == null)?MissionPrimaryTargetUserStatus.Cancelled:MissionPrimaryTargetUserStatus.Active;
			target.LatestUpdate = DateTime.UtcNow;
			await mRepository.SaveAsync(cancellationToken);
			return new MissionPrimaryTargetUserDto(target);
		}

		public async Task<JoinMissionResult> JoinMissionAsync(int userId, int sessionId, string joinKey, CancellationToken cancellationToken)
		{
			var key = (joinKey ?? string.Empty).Trim();
			var mission = await mRepository.GetQueryable<Mission>(e => e.JoinKey == key && e.StatusId == MissionStatus.Active).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (mission == null) return new(JoinMissionOutcome.NotFound, "No active team was found for this join code.");
			// A started mission always has a company of its own; the public one means it was never started properly.
			if (mission.CompanyId == CompanyConsts.PublicCompanyId) return new(JoinMissionOutcome.NotAllowed, "This team cannot be joined right now.");
			var user = await mRepository.GetQueryable<User>(e => e.Id == userId).FirstOrDefaultAsync(cancellationToken);
			if (user == null) return new(JoinMissionOutcome.NotAllowed, "User was not found.");
			if (user.CompanyId == mission.CompanyId) return new(JoinMissionOutcome.NotAllowed, "You have already joined this team.");
			var session = await mRepository.GetQueryable<UserSession>(e => e.Id == sessionId && e.StatusId == UserSessionStatus.Active).FirstOrDefaultAsync(cancellationToken);
			if (session == null) return new(JoinMissionOutcome.NotAllowed, "Your session is no longer active. Please sign in again.");

			var oldCompanyId = user.CompanyId;
			user.CompanyId = mission.CompanyId;
			session.CompanyId = mission.CompanyId;
			await mRepository.SaveAsync(cancellationToken);
			// Joining moves the user out of their previous company.
			mMissionContext.ReportMemberChanged(oldCompanyId, userId, session.MobileGpsDeviceId, isMember: false, user.LatestUpdate);
			mMissionContext.ReportMemberChanged(mission.CompanyId, userId, session.MobileGpsDeviceId, isMember: true, user.LatestUpdate);
			return new(JoinMissionOutcome.Joined, null);
		}

		public async Task StartMissionAsync(int userId, int sessionId, int missionId, CancellationToken cancellationToken)
		{
			var mission = await mRepository.GetQueryable<Mission>(e => e.Id == missionId).SingleAsync(cancellationToken);
			if (mission.StatusId != MissionStatus.Creating) throw new TUserMessageException("Mission is not in creating status");
			if (mission.CreatorUserId != userId) throw new TNotAuthorizedException("Only the creator can start the mission");
            var user = await mRepository.GetQueryable<User>(e => e.Id == userId && e.StatusId == UserStatus.Active).FirstOrDefaultAsync(cancellationToken);
            if (user == null) throw new TUserMessageException("User is not active.");
            var session = await mRepository.GetQueryable<UserSession>(e => e.Id == sessionId && e.StatusId == UserSessionStatus.Active).FirstOrDefaultAsync(cancellationToken);
            if (session == null) throw new TUserMessageException("Your session is no longer active. Please sign in again.");

            mission.StatusId = MissionStatus.Active;
			mission.Company = new Company()
			{
				Name = mission.Name,
				StatusId = CompanyStatus.Active,
				KindId = CompanyKind.SingleMissionHolder
			};
            await mRepository.SaveAsync(cancellationToken);
            var oldCompanyId = user.CompanyId;
            user.CompanyId = mission.Company.Id;
            session.CompanyId = mission.Company.Id;
            await mRepository.SaveAsync(cancellationToken);
            // Starting moves the creator out of their previous company and into the mission's new one.
            if (oldCompanyId != mission.Company.Id) mMissionContext.ReportMemberChanged(oldCompanyId, userId, session.MobileGpsDeviceId, isMember: false, user.LatestUpdate);
            mMissionContext.ReportMemberChanged(mission.Company.Id, userId, session.MobileGpsDeviceId, isMember: true, user.LatestUpdate);

			// Demo helper: a "mock members" mission gets GPS test users moving around its creator.
			var notes = await mRepository.GetQueryable<MissionDetails>(e => e.MissionId == missionId).Select(e => e.Notes).FirstOrDefaultAsync(cancellationToken);
			if (mMockMembers.IsMockMissionNotes(notes)) mMockMembers.Start(missionId, userId);
        }

		private MissionDto? ToDto(Mission? mission)
		{
			if (mission == null) return null;
			var dto = new MissionDto(mission);
			dto.JoinQrCode = mMediaUrls.ApplyAbsoluteUrl(dto.JoinQrCode);
			return dto;
		}

		private readonly QrCodeBuilder mQrCodeBuilder;
		private readonly IMissionContextStore mMissionContext;
		private readonly IRepository mRepository;
		private readonly IUserService mUsers;
		private readonly IMockMissionMemberMove mMockMembers;
		private readonly ILogger mLogger;
		private readonly MediaUrlResolver mMediaUrls;
		private readonly IMediaInboundProcessor mMediaInboundProcessor;
	}
}
