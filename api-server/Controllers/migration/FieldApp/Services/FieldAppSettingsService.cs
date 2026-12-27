using System.Text.Json;
using api_server.Inventory;
using api_server.Training;
using db_model.FieldApp;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FieldApp
{
	public enum FieldAppSaveOutcome { Done, Invalid, Changed }

	/// <summary>For Changed, <c>Page</c> says who saved and when; for Invalid, <c>Errors</c> says which fields.</summary>
	public sealed record FieldAppSaveResult(FieldAppSaveOutcome Outcome, FieldAppSettingsPageDto? Page = null, Dictionary<string, string[]>? Errors = null);

	public interface IFieldAppSettingsService
	{
		Task<FieldAppSettingsPageDto> GetAsync(int companyId, CancellationToken cancellationToken);
		Task<FieldAppSaveResult> SaveAsync(int companyId, int userId, FieldAppSaveSettingsDto request, CancellationToken cancellationToken);
		Task<FieldAppSaveResult> RestoreAsync(int companyId, int userId, int baseNumber, CancellationToken cancellationToken);
		/// <summary>Null: the person is not a member of the company.</summary>
		Task<FieldAppPreviewDto?> PreviewAsync(int companyId, FieldAppPreviewRequestDto request, CancellationToken cancellationToken);
		Task<FieldAppEffectiveDto> MineAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	public sealed class FieldAppSettingsService(IRepository repository, TimeProvider time) : IFieldAppSettingsService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the field app settings. The second key is the company id.</summary>
		private const int LockClass = 0x46415053; // "FAPS"

		private Task<FieldAppSettingsVersion?> NewestAsync(int companyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<FieldAppSettingsVersion>(v => v.CompanyId == companyId).AsNoTracking().OrderByDescending(v => v.Number).FirstOrDefaultAsync(cancellationToken);

		private static FieldAppRules.Values ValuesOf(FieldAppSettingsVersion? version)
		{
			if (version == null) return FieldAppRules.Defaults();
			var stored = JsonSerializer.Deserialize<FieldAppSettingsDto>(version.Settings)!;
			// Read through the same rules, so that a version written before a tile or limit was added still has a value for it.
			return FieldAppRules.Normalize(stored.Modules, stored.Required, stored.More, stored.Limits);
		}

		private async Task<List<FieldAppOverrideDto>> OverridesAsync(int versionId, CancellationToken cancellationToken)
		{
			var rows = await repository.GetQueryable<FieldAppSettingsOverride>(o => o.VersionId == versionId).AsNoTracking().ToListAsync(cancellationToken);
			return rows.GroupBy(o => o.UserId).OrderBy(g => g.Key)
				.Select(g => new FieldAppOverrideDto { UserId = g.Key, Modules = g.OrderBy(o => o.ModuleId).ToDictionary(o => o.ModuleId, o => o.IsShown) }).ToList();
		}

		private static FieldAppSettingsDto DtoOf(FieldAppRules.Values values) => new()
		{
			Modules = values.Modules, Required = values.Required, More = values.More, Limits = values.Limits.ToDictionary(l => l.Key, l => (decimal?)l.Value),
		};

		public async Task<FieldAppSettingsPageDto> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			var version = await NewestAsync(companyId, cancellationToken);
			var members = (await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).DistinctBy(m => m.UserId)
				.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.UserId).ToList();
			var memberIds = members.Select(m => m.UserId).ToHashSet();
			var page = new FieldAppSettingsPageDto
			{
				Catalogue = new FieldAppCatalogueDto
				{
					Tiles = FieldAppRules.Tiles.Select(t => new FieldAppTileDto { Id = t.Id, Label = t.Label, Group = t.Group }).ToList(),
					More = FieldAppRules.More.Select(m => new FieldAppMoreItemDto { Id = m.Id, Label = m.Label }).ToList(),
					Limits = FieldAppRules.Limits.Select(l => new FieldAppLimitDto { Id = l.Id, Label = l.Label, Default = l.Default, Min = l.Min, Max = l.Max, Unit = l.Unit, About = l.About }).ToList(),
				},
				Number = version?.Number ?? 0,
				SavedAt = version?.Date,
				Settings = DtoOf(ValuesOf(version)),
				Members = members.Select(m => new FieldAppMemberDto { UserId = m.UserId, Name = m.Name }).ToList(),
			};
			if (version != null)
			{
				var author = await repository.GetQueryable<User>(u => u.Id == version.UserId).AsNoTracking()
					.Select(u => new { u.DisplayName, u.FirstName, u.LastName }).SingleOrDefaultAsync(cancellationToken);
				page.SavedByName = author == null ? null : TrainingMembers.NameOf(author.DisplayName, author.FirstName, author.LastName);
				page.Overrides = (await OverridesAsync(version.Id, cancellationToken)).Where(o => memberIds.Contains(o.UserId)).ToList();
			}
			return page;
		}

		private static Dictionary<string, string[]> Check(FieldAppSettingsDto settings, List<FieldAppOverrideDto> overrides, HashSet<int> members)
		{
			var errors = new Dictionary<string, string[]>();
			void Add(string field, string message) => errors[field] = [message];
			var tiles = FieldAppRules.Tiles.Select(t => t.Id).ToHashSet();
			var more = FieldAppRules.More.Select(m => m.Id).ToHashSet();

			foreach (var id in settings.Modules.Keys.Where(id => !tiles.Contains(id))) Add($"Modules.{id}", "Unknown tile.");
			if (settings.Required.Any(id => !tiles.Contains(id))) Add("Required", "Unknown tile.");
			foreach (var id in settings.More.Keys.Where(id => !more.Contains(id))) Add($"More.{id}", "Unknown menu item.");
			foreach (var id in settings.Limits.Keys.Where(id => FieldAppRules.Limits.All(l => l.Id != id))) Add($"Limits.{id}", "Unknown limit.");
			foreach (var limit in FieldAppRules.Limits)
			{
				if (!settings.Limits.TryGetValue(limit.Id, out var value) || value is not { } given) Add($"Limits.{limit.Id}", "Enter a number.");
				else if (given != Math.Truncate(given) || given < limit.Min || given > limit.Max) Add($"Limits.{limit.Id}", $"A whole number from {limit.Min} to {limit.Max}.");
			}
			if (settings.Modules.TryGetValue(FieldAppRules.Home, out var home) && !home) Add($"Modules.{FieldAppRules.Home}", "Home is always on.");
			if (settings.More.TryGetValue(FieldAppRules.Settings, out var shown) && !shown) Add($"More.{FieldAppRules.Settings}", "Settings is always on.");

			// Nothing about a person who is not a member is in the answer.
			if (overrides.Any(o => !members.Contains(o.UserId))) Add("Overrides", "An override is for a person who is not a member of the company.");
			else if (overrides.DistinctBy(o => o.UserId).Count() != overrides.Count) Add("Overrides", "A person is listed twice.");
			else if (overrides.Any(o => o.Modules.ContainsKey(FieldAppRules.Home))) Add("Overrides", "Home is always on.");
			else if (overrides.Any(o => o.Modules.Keys.Any(id => !tiles.Contains(id)))) Add("Overrides", "Unknown tile.");
			return errors;
		}

		private async Task<HashSet<int>> MemberIdsAsync(int companyId, CancellationToken cancellationToken) =>
			(await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).Select(m => m.UserId).ToHashSet();

		private static HashSet<(int, string, bool)> Flat(IEnumerable<FieldAppOverrideDto> overrides) =>
			overrides.SelectMany(o => o.Modules.Select(m => (o.UserId, m.Key, m.Value))).ToHashSet();

		public async Task<FieldAppSaveResult> SaveAsync(int companyId, int userId, FieldAppSaveSettingsDto request, CancellationToken cancellationToken)
		{
			var members = await MemberIdsAsync(companyId, cancellationToken);
			var errors = Check(request.Settings, request.Overrides, members);
			if (errors.Count > 0) return new FieldAppSaveResult(FieldAppSaveOutcome.Invalid, Errors: errors);
			var values = FieldAppRules.Normalize(request.Settings.Modules, request.Settings.Required, request.Settings.More, request.Settings.Limits);
			return await WriteAsync(companyId, userId, request.BaseNumber, values, request.Overrides, members, cancellationToken);
		}

		public async Task<FieldAppSaveResult> RestoreAsync(int companyId, int userId, int baseNumber, CancellationToken cancellationToken) =>
			await WriteAsync(companyId, userId, baseNumber, FieldAppRules.Defaults(), [], null, cancellationToken);

		/// <summary>Writes the next version. With <paramref name="members"/>, settings equal to the stored ones write nothing.</summary>
		private async Task<FieldAppSaveResult> WriteAsync(int companyId, int userId, int baseNumber, FieldAppRules.Values values, List<FieldAppOverrideDto> overrides,
			HashSet<int>? members, CancellationToken cancellationToken)
		{
			var outcome = await StockTransactions.RunAsync<FieldAppSaveOutcome>(repository, async () =>
			{
				await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				var newest = await NewestAsync(companyId, cancellationToken);
				if ((newest?.Number ?? 0) != baseNumber) return (FieldAppSaveOutcome.Changed, false);
				if (members != null && newest != null)
				{
					var stored = (await OverridesAsync(newest.Id, cancellationToken)).Where(o => members.Contains(o.UserId));
					if (JsonSerializer.Serialize(ValuesOf(newest)) == JsonSerializer.Serialize(values) && Flat(stored).SetEquals(Flat(overrides)))
						return (FieldAppSaveOutcome.Done, false);
				}
				var version = new FieldAppSettingsVersion
				{
					CompanyId = companyId, Number = baseNumber + 1, UserId = userId, Date = time.GetUtcNow().UtcDateTime, Settings = JsonSerializer.Serialize(DtoOf(values)),
				};
				repository.Create(version);
				await repository.SaveAsync(cancellationToken);
				foreach (var person in overrides)
					foreach (var (module, shown) in person.Modules)
						repository.Create(new FieldAppSettingsOverride { VersionId = version.Id, UserId = person.UserId, ModuleId = module, IsShown = shown });
				await repository.SaveAsync(cancellationToken);
				return (FieldAppSaveOutcome.Done, true);
			}, cancellationToken);
			return new FieldAppSaveResult(outcome, await GetAsync(companyId, cancellationToken));
		}

		private static FieldAppEffectiveDto Effective(int number, FieldAppRules.Values values, Dictionary<string, bool>? overrides) => new()
		{
			Number = number, Modules = FieldAppRules.TilesFor(values, overrides), Required = values.Required, More = values.More, Limits = values.Limits,
		};

		public async Task<FieldAppPreviewDto?> PreviewAsync(int companyId, FieldAppPreviewRequestDto request, CancellationToken cancellationToken)
		{
			if (request.UserId is int person && !(await MemberIdsAsync(companyId, cancellationToken)).Contains(person)) return null;
			var settings = request.Settings;
			var values = FieldAppRules.Normalize(settings.Modules, settings.Required, settings.More, settings.Limits);
			var own = request.UserId is int id ? request.Overrides.FirstOrDefault(o => o.UserId == id)?.Modules : null;
			var number = (await NewestAsync(companyId, cancellationToken))?.Number ?? 0;
			return new FieldAppPreviewDto { Effective = Effective(number, values, own), TilesForEveryone = FieldAppRules.TilesFor(values, null).Count(t => t.Value) };
		}

		public async Task<FieldAppEffectiveDto> MineAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var version = await NewestAsync(companyId, cancellationToken);
			var own = version == null ? null : (await OverridesAsync(version.Id, cancellationToken)).FirstOrDefault(o => o.UserId == userId)?.Modules;
			return Effective(version?.Number ?? 0, ValuesOf(version), own);
		}
	}
}
