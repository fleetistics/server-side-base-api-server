using System.Text.Json;
using db_model.MapIcons;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.MapIcons
{
	/// <summary>
	/// The platform's default icons (companyMapIcons_spec.md section 8): which library icon, in which colour, a map draws for a slot of
	/// category, kind and state until a company chooses its own. Icons are named by their pack code, because their ids exist only after the
	/// pack is imported; <see cref="IMapIconDefaultsSeeder"/> looks them up.
	/// </summary>
	public static class MapIconDefaults
	{
		/// <summary>A slot (null kind or state = all of them) and the icon and colour it gets.</summary>
		public sealed record Slot(short CategoryId, short? KindId, short? StateId, string IconCode, short ColorId);

		/// <summary>State rows: any asset that has no row of its own kind looks like its state.</summary>
		private static readonly (short State, string Code)[] StateIcons =
		[
			(MapIconState.Moving, "up-asset-loc-mov"),
			(MapIconState.Idle, "up-idle"),
			(MapIconState.Parked, "up-stopped-asset"),
			(MapIconState.Offline, "up-not-reporting"),
		];

		/// <summary>One colour per state, shared by every kind: blue moving, orange idle, red parked, black not reporting.</summary>
		public static short ColorOf(short state) => state switch
		{
			MapIconState.Moving => MapIconColor.Blue,
			MapIconState.Idle => MapIconColor.Orange,
			MapIconState.Parked => MapIconColor.Red,
			MapIconState.Offline => MapIconColor.Black,
			_ => throw new ArgumentOutOfRangeException(nameof(state)),
		};

		/// <summary>Kind rows win over state rows: a car looks like a car, coloured by its state. Motorcycle and Other have no icon yet.</summary>
		private static readonly (short Kind, string Code)[] KindIcons =
		[
			(MapIconKind.Phone, "up-app-general-driver"),
			(MapIconKind.Car, "cc-car"),
			(MapIconKind.Pickup, "cc-pickup"),
			(MapIconKind.Truck, "cc-box-truck"),
			(MapIconKind.Van, "cc-van"),
			(MapIconKind.Bus, "cc-bus"),
			(MapIconKind.Trailer, "cc-trailer"),
			(MapIconKind.Equipment, "cc-forklift"),
		];

		/// <summary>The alert badges drawn above the name pill, for every state.</summary>
		private static readonly (short Kind, string Code, short Color)[] AlertIcons =
		[
			(MapIconKind.LowBattery, "cc-low-battery", MapIconColor.Orange),
			(MapIconKind.EngineFault, "cc-check-engine", MapIconColor.Red),
		];

		public static IReadOnlyList<Slot> All { get; } = Build();

		private static List<Slot> Build()
		{
			var slots = new List<Slot>();
			foreach (var (state, code) in StateIcons)
			{
				slots.Add(new Slot(MapIconCategory.Assets, null, state, code, ColorOf(state)));
			}
			foreach (var (kind, code) in KindIcons)
			{
				foreach (var (state, _) in StateIcons)
				{
					slots.Add(new Slot(MapIconCategory.Assets, kind, state, code, ColorOf(state)));
				}
			}
			foreach (var (kind, code, color) in AlertIcons)
			{
				slots.Add(new Slot(MapIconCategory.AssetAlert, kind, null, code, color));
			}
			return slots;
		}
	}

	public interface IMapIconDefaultsSeeder
	{
		/// <summary>
		/// Portal owners only (<c>NotAllowed</c> otherwise). Adds the platform default rows that are missing, looking the icons up by code.
		/// A slot that already has a platform row is left alone, and a slot whose icon (or colour file) is not in the library is reported
		/// and skipped, so it can be run again after an import. Bumps the platform configuration version once when it adds anything.
		/// With <paramref name="dryRun"/> it only says what it would do.
		/// </summary>
		Task<MapIconResult<SeedMapIconDefaultsResponseData>> SeedAsync(int userId, bool dryRun, CancellationToken cancellationToken);
	}

	public sealed class MapIconDefaultsSeeder : IMapIconDefaultsSeeder
	{
		private readonly IRepository mRepository;
		private readonly IMapIconPortalOwner mOwner;
		private readonly TimeProvider mTime;

		public MapIconDefaultsSeeder(IRepository repository, IMapIconPortalOwner owner, TimeProvider time)
		{
			mRepository = repository;
			mOwner = owner;
			mTime = time;
		}

		/// <summary>What is to be added: each slot with the id of the icon it resolves to, and what was left out and why.</summary>
		private sealed record Plan(List<(MapIconDefaults.Slot Slot, int IconId)> ToCreate, int Existing, List<string> Problems);

		public async Task<MapIconResult<SeedMapIconDefaultsResponseData>> SeedAsync(int userId, bool dryRun, CancellationToken cancellationToken)
		{
			if (!mOwner.IsPortalOwner(userId))
			{
				return MapIconResult<SeedMapIconDefaultsResponseData>.Fail(MapIconOutcome.NotAllowed);
			}

			if (dryRun)
			{
				return MapIconResult<SeedMapIconDefaultsResponseData>.Ok(ToResponse(await PlanAsync(cancellationToken), dryRun: true));
			}

			var now = mTime.GetUtcNow().UtcDateTime;
			try
			{
				var plan = await MapIconTransaction.RunAsync(mRepository.DbContext, async token =>
				{
					// Planned inside the transaction, from the database as it is now: another seed may have run since a look outside.
					var plan = await PlanAsync(token);
					if (plan.ToCreate.Count == 0)
					{
						return plan;
					}
					var rows = new List<MapIconAssignment>();
					foreach (var (slot, iconId) in plan.ToCreate)
					{
						var row = new MapIconAssignment
						{
							CompanyId = null,
							CategoryId = slot.CategoryId,
							KindId = slot.KindId,
							StateId = slot.StateId,
							IconId = iconId,
							ColorId = slot.ColorId,
							UpdatedByUserId = userId,
						};
						mRepository.Create(row);
						rows.Add(row);
					}
					await mRepository.SaveAsync(token);   // gives the rows their ids

					for (var i = 0; i < rows.Count; i++)
					{
						var (slot, iconId) = plan.ToCreate[i];
						mRepository.Create(new MapIconChangeLog
						{
							CreationDate = now,
							UserId = userId,
							ActionId = MapIconChangeAction.AssignmentSet,
							IconId = iconId,
							ColorId = slot.ColorId,
							AssignmentId = rows[i].Id,
							Details = JsonSerializer.Serialize(new { slot.CategoryId, slot.KindId, slot.StateId, iconCode = slot.IconCode, seeded = true }),
						});
					}
					await mRepository.SaveAsync(token);
					await MapIconConfigVersions.BumpAsync(mRepository.DbContext, null, token);   // once for the whole seed
					return plan;
				}, cancellationToken);
				return MapIconResult<SeedMapIconDefaultsResponseData>.Ok(ToResponse(plan, dryRun: false));
			}
			catch (DbUpdateException)
			{
				// The slot index refused a row: someone added the same default at the same moment. Nothing was kept.
				return MapIconResult<SeedMapIconDefaultsResponseData>.Fail(MapIconOutcome.Conflict);
			}
		}

		private async Task<Plan> PlanAsync(CancellationToken cancellationToken)
		{
			var codes = MapIconDefaults.All.Select(s => s.IconCode).Distinct().ToList();
			var icons = await mRepository.GetQueryable<MapIcon>(i => codes.Contains(i.Code)).AsNoTracking()
				.Select(i => new { i.Id, i.Code }).ToListAsync(cancellationToken);
			var iconIds = icons.Select(i => i.Id).ToList();
			var fileKeys = (await mRepository.GetQueryable<MapIconFile>(f => iconIds.Contains(f.IconId)).AsNoTracking()
				.Select(f => new { f.IconId, f.ColorId }).ToListAsync(cancellationToken))
				.Select(f => (f.IconId, f.ColorId)).ToHashSet();
			var existing = (await mRepository.GetQueryable<MapIconAssignment>(a => a.CompanyId == null).AsNoTracking()
				.Select(a => new { a.CategoryId, a.KindId, a.StateId }).ToListAsync(cancellationToken))
				.Select(a => (a.CategoryId, a.KindId, a.StateId)).ToHashSet();
			var idOf = icons.ToDictionary(i => i.Code, i => i.Id);

			var toCreate = new List<(MapIconDefaults.Slot, int)>();
			var problems = new List<string>();
			var existingCount = 0;
			foreach (var slot in MapIconDefaults.All)
			{
				if (existing.Contains((slot.CategoryId, slot.KindId, slot.StateId)))
				{
					existingCount++;
				}
				else if (!idOf.TryGetValue(slot.IconCode, out var iconId))
				{
					var message = $"The icon {slot.IconCode} is not in the library.";
					if (!problems.Contains(message))
					{
						problems.Add(message);
					}
				}
				else if (!fileKeys.Contains((iconId, slot.ColorId)))
				{
					problems.Add($"The icon {slot.IconCode} has no file in colour {slot.ColorId}.");
				}
				else
				{
					toCreate.Add((slot, iconId));
				}
			}
			return new Plan(toCreate, existingCount, problems);
		}

		private static SeedMapIconDefaultsResponseData ToResponse(Plan plan, bool dryRun) => new()
		{
			DryRun = dryRun,
			Created = plan.ToCreate.Select(c => new MapIconDefaultSlotDto(c.Slot)).ToList(),
			Existing = plan.Existing,
			Problems = plan.Problems,
		};
	}
}
