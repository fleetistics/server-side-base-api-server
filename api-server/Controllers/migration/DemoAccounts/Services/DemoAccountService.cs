using api_server.Controllers.Contacts.Services;
using api_server.Controllers.Join.Dto;
using api_server.Controllers.Join.Services;
using api_server.Inventory;
using api_server.Services.Notifications;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Contacts;
using db_model.DemoAccounts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.DemoAccounts
{
	public enum DemoOutcome { Done, Invalid, DemoNotFound, DemoChanged, DemoNotReady, DemoNotRunning, DemoNotCreated }

	public sealed record DemoResult<T>(DemoOutcome Outcome, T? Value = default, Dictionary<string, string[]>? Errors = null)
	{
		public static DemoResult<T> Ok(T value) => new(DemoOutcome.Done, value);
		public static DemoResult<T> Fail(DemoOutcome outcome) => new(outcome);
		public static DemoResult<T> Field(string field, string message) => new(DemoOutcome.Invalid, Errors: new() { [field] = [message] });
	}

	public interface IDemoAccountService
	{
		Task<DemoAccountListDto> ListAsync(int ownerCompanyId, DemoAccountQuery query, CancellationToken cancellationToken);
		Task<DemoResult<DemoAccountDetailDto>> GetAsync(int ownerCompanyId, int id, CancellationToken cancellationToken);
		List<DemoProfileDto> Profiles();
		Task<DemoResult<DemoAccountDetailDto>> CreateAsync(int ownerCompanyId, int userId, DemoAccountCreateDto request, CancellationToken cancellationToken);
		Task<DemoResult<DemoAccountDetailDto>> EndAsync(int ownerCompanyId, int userId, int id, int version, CancellationToken cancellationToken);
		Task<DemoResult<DemoAccountDetailDto>> ExtendAsync(int ownerCompanyId, int userId, int id, int version, CancellationToken cancellationToken);
		Task<DemoResult<DemoInviteResultDto>> InviteAsync(int ownerCompanyId, int userId, int id, DemoInviteDto request, string? portalBaseUrl, CancellationToken cancellationToken);
		Task<DemoSettingsDto> GetSettingsAsync(int ownerCompanyId, CancellationToken cancellationToken);
		Task<DemoResult<DemoSettingsDto>> SaveSettingsAsync(int ownerCompanyId, DemoSettingsDto request, CancellationToken cancellationToken);
		Task<MyDemoDto> MineAsync(int companyId, CancellationToken cancellationToken);
	}

	/// <summary>The staff's demo accounts. Every read and change is limited to the demos the caller's company made.</summary>
	public sealed class DemoAccountService(IRepository repository, DemoLifecycle lifecycle, DemoCalendar calendar, DemoSampleData sample, ICompanyJoinService join,
		DemoInvitationPass pass, IContactsService contacts, TimeProvider time, ILogger<DemoAccountService> logger) : IDemoAccountService
	{
		private const int PageSize = 20;
		private const int EndingSoonDays = 3;
		private static readonly string[] StateNames = ["", "Creating", "Ready", "Ended", "Failed"];
		private static readonly string[] EventNames = ["", "Created", "Ready", "Failed", "Invited", "Ended", "Extended"];

		private DateTime Now() => time.GetUtcNow().UtcDateTime;

		/// <summary>The accounts the Ending within 3 days figure counts; the "ending" status lists the same.</summary>
		private static IQueryable<DemoAccount> EndingSoon(IQueryable<DemoAccount> accounts, DateOnly today)
		{
			var soon = today.AddDays(EndingSoonDays);
			return accounts.Where(d => d.StateId == DemoState.Ready && d.LastDay <= soon);
		}

		private IQueryable<DemoAccount> Own(int ownerCompanyId) => repository.GetQueryable<DemoAccount>(d => d.OwnerCompanyId == ownerCompanyId).AsNoTracking();

		private static T Fill<T>(T row, DemoAccount demo, string organization, DateOnly today) where T : DemoAccountRowDto
		{
			row.Id = demo.Id;
			row.Organization = organization;
			row.ContactName = demo.ContactName;
			row.ContactEmail = demo.ContactEmail;
			row.Industry = demo.Industry;
			row.IndustryName = DemoSectors.Shown(demo.Sector, demo.SectorOther, demo.Industry);
			row.State = StateNames[demo.StateId];
			row.LastDay = demo.LastDay;
			row.DaysLeft = demo.LastDay.DayNumber - today.DayNumber;
			row.CreationDate = demo.CreationDate;
			row.Version = demo.Version;
			return row;
		}

		public async Task<DemoAccountListDto> ListAsync(int ownerCompanyId, DemoAccountQuery query, CancellationToken cancellationToken)
		{
			var today = await calendar.TodayAsync(ownerCompanyId, cancellationToken);
			var own = Own(ownerCompanyId);
			var result = new DemoAccountListDto
			{
				PageSize = PageSize,
				Active = await own.CountAsync(d => d.StateId == DemoState.Creating || d.StateId == DemoState.Ready, cancellationToken),
				EndingSoon = await EndingSoon(own, today).CountAsync(cancellationToken),
				Expired = await own.CountAsync(d => d.StateId == DemoState.Ended, cancellationToken),
			};

			var rows = own;
			var status = query.Status?.Trim().ToLowerInvariant();
			if (status == "expired") rows = rows.Where(d => d.StateId == DemoState.Ended);
			else if (status == "ending") rows = EndingSoon(rows, today);
			else if (status != "all") rows = rows.Where(d => d.StateId == DemoState.Creating || d.StateId == DemoState.Ready);

			var term = query.Search?.Trim();
			var joined = from d in rows
						 join c in repository.GetQueryable<Company>().AsNoTracking() on d.CompanyId equals c.Id
						 select new { Demo = d, c.Name };
			if (!string.IsNullOrEmpty(term))
			{
				var like = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				var industries = DemoProfiles.All.Where(p => p.Label.Contains(term, StringComparison.OrdinalIgnoreCase)).Select(p => p.Code).ToList();
				var sectors = DemoSectors.All.Where(s => s.Label.Contains(term, StringComparison.OrdinalIgnoreCase)).Select(s => s.Code).ToList();
				// The company name has a case-insensitive collation; a pattern needs the default one.
				joined = joined.Where(r => EF.Functions.ILike(EF.Functions.Collate(r.Name, "default"), like, "\\") || EF.Functions.ILike(r.Demo.ContactName, like, "\\")
					|| EF.Functions.ILike(r.Demo.ContactEmail ?? "", like, "\\") || EF.Functions.ILike(r.Demo.Description ?? "", like, "\\")
					|| EF.Functions.ILike(r.Demo.SectorOther ?? "", like, "\\") || sectors.Contains(r.Demo.Sector!)
					|| (r.Demo.Sector == null && industries.Contains(r.Demo.Industry)));
			}

			result.TotalMatching = await joined.CountAsync(cancellationToken);
			var page = Math.Clamp(query.Page, 1, Math.Max(1, (result.TotalMatching + PageSize - 1) / PageSize));
			var found = await joined.OrderByDescending(r => r.Demo.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			result.Items = found.Select(r => Fill(new DemoAccountRowDto(), r.Demo, r.Name, today)).ToList();
			return result;
		}

		public async Task<DemoResult<DemoAccountDetailDto>> GetAsync(int ownerCompanyId, int id, CancellationToken cancellationToken)
		{
			var demo = await Own(ownerCompanyId).SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
			return demo == null
				? DemoResult<DemoAccountDetailDto>.Fail(DemoOutcome.DemoNotFound)
				: DemoResult<DemoAccountDetailDto>.Ok(await DetailAsync(demo, cancellationToken));
		}

		private async Task<DemoAccountDetailDto> DetailAsync(DemoAccount demo, CancellationToken cancellationToken)
		{
			var companyId = demo.CompanyId;
			var now = Now();
			var name = await repository.GetQueryable<Company>(c => c.Id == companyId).Select(c => c.Name).SingleAsync(cancellationToken);
			var dto = Fill(new DemoAccountDetailDto(), demo, name, await calendar.TodayAsync(demo.OwnerCompanyId, cancellationToken));
			dto.Description = demo.Description;
			dto.SampleDataName = DemoProfiles.Find(demo.Industry)?.Label ?? demo.Industry;
			dto.Place = demo.Place;
			dto.FleetSize = demo.FleetSize;
			dto.Customers = demo.Customers;
			dto.Services = demo.Services;
			dto.EndedDate = demo.EndedDate;
			dto.ExtendDays = (await GetSettingsAsync(demo.OwnerCompanyId, cancellationToken)).Days;

			var events = await repository.GetQueryable<DemoAccountEvent>(e => e.DemoAccountId == demo.Id).AsNoTracking().OrderByDescending(e => e.Id).ToListAsync(cancellationToken);
			var memberships = await repository.GetQueryable<User2Company>(m => m.CompanyId == companyId
				&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany || m.StatusId == User2CompanyStatus.Suspended))
				.AsNoTracking().ToListAsync(cancellationToken);
			var recorded = await repository.GetQueryable<DemoAccountMember>(m => m.DemoAccountId == demo.Id && m.RestoredDate == null)
				.Select(m => m.UserId).ToListAsync(cancellationToken);
			var userIds = memberships.Select(m => m.UserId).Concat(events.Where(e => e.UserId != null).Select(e => e.UserId!.Value)).Append(demo.CreatedByUserId).Distinct().ToList();
			var users = await repository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
				.Select(u => new { u.Id, u.DisplayName, u.Email }).ToDictionaryAsync(u => u.Id, cancellationToken);

			dto.CreatedBy = users.GetValueOrDefault(demo.CreatedByUserId)?.DisplayName;
			dto.Members = memberships.Select(m => new DemoMemberDto
			{
				UserId = m.UserId,
				Name = users.GetValueOrDefault(m.UserId)?.DisplayName ?? "",
				Email = users.GetValueOrDefault(m.UserId)?.Email,
				Status = m.StatusId == User2CompanyStatus.Suspended ? "Suspended" : "Active",
				NeedsNewAddress = demo.StateId == DemoState.Ready && m.StatusId == User2CompanyStatus.Suspended && recorded.Contains(m.UserId),
			}).OrderBy(m => m.Name).ThenBy(m => m.UserId).ToList();
			dto.History = events.Select(e => new DemoHistoryDto
			{
				Type = EventNames[e.TypeId], Date = e.Date, Note = e.Note, By = e.UserId is { } by ? users.GetValueOrDefault(by)?.DisplayName : null,
			}).ToList();

			var invitation = await repository.GetQueryable<UserJoinInvitation>(i => i.CompanyId == companyId && i.TypeId == UserJoinInvitationType.User
					&& i.StatusId == UserJoinInvitationStatus.Active && i.ExpirationDate > now)
				.AsNoTracking().OrderByDescending(i => i.Id).FirstOrDefaultAsync(cancellationToken);
			if (invitation != null)
			{
				var code = await repository.GetQueryable<UserJoinInvitation>(i => i.CompanyId == companyId && i.TypeId == UserJoinInvitationType.Company)
					.Select(i => i.JoinCode).FirstOrDefaultAsync(cancellationToken);
				dto.Invitation = new DemoInvitationDto { Email = invitation.Email!, Name = invitation.Name, ExpirationDate = invitation.ExpirationDate, JoinCode = code };
			}

			dto.Roles = await repository.GetQueryable<PermissionRole>(r => r.CompanyId == null).AsNoTracking().OrderBy(r => r.Name).ThenBy(r => r.Id)
				.Select(r => new DemoRoleDto { Id = r.Id, Name = r.Name, IsDefault = r.IsDefault == true }).ToListAsync(cancellationToken);
			return dto;
		}

		public List<DemoProfileDto> Profiles() => DemoProfiles.All.Select(p => new DemoProfileDto
		{
			Code = p.Code, Label = p.Label, Government = p.Government, Keywords = [.. p.Keywords], NamePattern = p.NamePattern, CustomersLabel = p.CustomersLabel,
			Customers = [.. p.Customers], Services = [.. p.Services], Truck = p.Truck, Van = p.Van, Pickup = p.Pickup, Yards = [.. p.Yards],
		}).ToList();

		private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		private static List<string> CleanList(List<string>? values) =>
			(values ?? []).Select(Clean).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();

		private static Dictionary<string, string[]> Check(DemoAccountCreateDto request, List<string> customers, List<string> services)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string field, string message) => errors.TryAdd(field, [message]);
			void Text(string field, string? value, int length, bool required)
			{
				var clean = Clean(value);
				if (clean == null && required) Bad(field, "This is needed.");
				else if (clean?.Length > length) Bad(field, $"At most {length} characters.");
			}
			void List(string field, List<string> values)
			{
				if (values.Count == 0) Bad(field, "Enter at least one.");
				else if (values.Count > DemoLimits.ListEntries) Bad(field, $"At most {DemoLimits.ListEntries} entries.");
				else if (values.Any(v => v.Length > DemoLimits.ListEntry)) Bad(field, $"Each at most {DemoLimits.ListEntry} characters.");
			}

			if (request.RequestKey is not { } key || key == Guid.Empty) Bad("RequestKey", "The request has no key.");
			if (DemoProfiles.Find(request.Industry) == null) Bad("Industry", "Choose an industry.");
			Text("Organization", request.Organization, DemoLimits.Organization, required: true);
			Text("Place", request.Place, DemoLimits.Place, required: false);
			Text("Description", request.Description, DemoLimits.Description, required: false);
			if (Clean(request.Sector) is { } sector && DemoSectors.Find(sector) == null) Bad("Sector", "Choose an industry from the list.");
			Text("SectorOther", request.SectorOther, DemoLimits.SectorOther, required: false);
			if (request.Days is < DemoLimits.DaysMin or > DemoLimits.DaysMax) Bad("Days", $"Enter a number from {DemoLimits.DaysMin} to {DemoLimits.DaysMax}.");
			Text("ContactName", request.ContactName, DemoLimits.ContactName, required: true);
			Text("ContactEmail", request.ContactEmail, DemoLimits.ContactEmail, required: false);
			if (Clean(request.ContactEmail) is { } email && !UserEmailDestinationResolver.IsBareAddress(email)) Bad("ContactEmail", "Enter a valid email address.");
			List("Customers", customers);
			List("Services", services);
			if (request.FleetSize is not (>= DemoLimits.FleetMin and <= DemoLimits.FleetMax)) Bad("FleetSize", $"Enter a number from {DemoLimits.FleetMin} to {DemoLimits.FleetMax}.");
			return errors;
		}

		public async Task<DemoResult<DemoAccountDetailDto>> CreateAsync(int ownerCompanyId, int userId, DemoAccountCreateDto request, CancellationToken cancellationToken)
		{
			if (request.RequestKey is { } given && await Own(ownerCompanyId).SingleOrDefaultAsync(d => d.RequestKey == given, cancellationToken) is { } earlier)
				return DemoResult<DemoAccountDetailDto>.Ok(await DetailAsync(earlier, cancellationToken));

			var customers = CleanList(request.Customers);
			var services = CleanList(request.Services);
			var errors = Check(request, customers, services);
			if (errors.Count > 0) return new(DemoOutcome.Invalid, Errors: errors);

			// A picked prospect is one of the contacts this person may see; its company is read here, never taken from the request.
			int? prospectCompanyId = null;
			if (request.ProspectContactId is { } prospectId)
			{
				var prospect = (await contacts.ListPeopleAsync(ownerCompanyId, userId, cancellationToken)).FirstOrDefault(p => p.Id == prospectId && !p.IsEmployee);
				if (prospect == null) return DemoResult<DemoAccountDetailDto>.Field("ProspectContactId", "That contact is not in your Contacts.");
				prospectCompanyId = prospect.CompanyId;
			}

			var today = await calendar.TodayAsync(ownerCompanyId, cancellationToken);
			var days = request.Days ?? (await GetSettingsAsync(ownerCompanyId, cancellationToken)).Days;
			var demo = await StockTransactions.RunAsync<DemoAccount>(repository, async () =>
			{
				var now = Now();
				var company = new Company
				{
					Name = Clean(request.Organization)!, KindId = CompanyKind.Account, PermissionLevelId = CompanyPermissionLevel.Account, StatusId = CompanyStatus.Active,
					LatestUpdate = now,
				};
				repository.Create(company);
				await repository.SaveAsync(cancellationToken);
				repository.Create(new CompanyInfo { CompanyId = company.Id, AccountNumber = $"ORG-{company.Id:D5}", LatestUpdate = now });
				var row = new DemoAccount
				{
					CompanyId = company.Id, OwnerCompanyId = ownerCompanyId, RequestKey = request.RequestKey!.Value, StateId = DemoState.Creating, Industry = request.Industry!,
					Description = Clean(request.Description), Place = Clean(request.Place), FleetSize = request.FleetSize!.Value, Customers = customers, Services = services,
					Sector = Clean(request.Sector), SectorOther = Clean(request.Sector) == DemoSectors.Other ? Clean(request.SectorOther) : null,
					ProspectContactId = request.ProspectContactId, ProspectCompanyId = prospectCompanyId,
					ContactName = Clean(request.ContactName)!, ContactEmail = Clean(request.ContactEmail), LastDay = today.AddDays(days), CreatedByUserId = userId,
					CreationDate = now, Version = 1, LatestUpdate = now,
				};
				repository.Create(row);
				await repository.SaveAsync(cancellationToken);
				lifecycle.AddEvent(row.Id, DemoEventType.Created, userId);
				await repository.SaveAsync(cancellationToken);
				return (row, true);
			}, cancellationToken);
			var demoId = demo.Id;

			// The company exists now: a browser that goes away does not stop the rest.
			var ready = false;
			try
			{
				await sample.CreateAsync(demo, DemoProfiles.Find(demo.Industry)!, userId, today, CancellationToken.None);
				repository.DbContext.ChangeTracker.Clear();
				ready = await StockTransactions.RunAsync<bool>(repository, async () =>
				{
					await lifecycle.LockAsync(demoId, CancellationToken.None);
					var row = await repository.GetQueryable<DemoAccount>(d => d.Id == demoId && d.StateId == DemoState.Creating).SingleOrDefaultAsync(CancellationToken.None);
					if (row == null) return (false, false);
					row.StateId = DemoState.Ready;
					lifecycle.Touch(row);
					lifecycle.AddEvent(row.Id, DemoEventType.Ready, userId);
					await repository.SaveAsync(CancellationToken.None);
					return (true, true);
				}, CancellationToken.None);
			}
			catch (Exception ex)
			{
				// The step and the kind of the error; no names.
				logger.LogError("Demo {DemoId} was not created: {Error}", demoId, ex is DemoStepException ? ex.Message : ex.GetType().Name);
				await lifecycle.FailAsync(demoId, userId, CancellationToken.None);
			}
			if (!ready) return DemoResult<DemoAccountDetailDto>.Fail(DemoOutcome.DemoNotCreated);
			repository.DbContext.ChangeTracker.Clear();
			return await GetAsync(ownerCompanyId, demoId, CancellationToken.None);
		}

		private static DemoOutcome Outcome(DemoChange change) => change switch
		{
			DemoChange.Done => DemoOutcome.Done,
			DemoChange.NotFound => DemoOutcome.DemoNotFound,
			DemoChange.Changed => DemoOutcome.DemoChanged,
			_ => DemoOutcome.DemoNotRunning,
		};

		private async Task<DemoResult<DemoAccountDetailDto>> AfterAsync(int ownerCompanyId, int id, DemoChange change, CancellationToken cancellationToken)
		{
			if (change != DemoChange.Done) return DemoResult<DemoAccountDetailDto>.Fail(Outcome(change));
			repository.DbContext.ChangeTracker.Clear();
			return await GetAsync(ownerCompanyId, id, cancellationToken);
		}

		public async Task<DemoResult<DemoAccountDetailDto>> EndAsync(int ownerCompanyId, int userId, int id, int version, CancellationToken cancellationToken)
		{
			if (!await Own(ownerCompanyId).AnyAsync(d => d.Id == id, cancellationToken)) return DemoResult<DemoAccountDetailDto>.Fail(DemoOutcome.DemoNotFound);
			return await AfterAsync(ownerCompanyId, id, await lifecycle.EndAsync(id, userId, version, cancellationToken), cancellationToken);
		}

		public async Task<DemoResult<DemoAccountDetailDto>> ExtendAsync(int ownerCompanyId, int userId, int id, int version, CancellationToken cancellationToken)
		{
			if (!await Own(ownerCompanyId).AnyAsync(d => d.Id == id, cancellationToken)) return DemoResult<DemoAccountDetailDto>.Fail(DemoOutcome.DemoNotFound);
			var days = (await GetSettingsAsync(ownerCompanyId, cancellationToken)).Days;
			return await AfterAsync(ownerCompanyId, id, await lifecycle.ExtendAsync(id, userId, version, days, cancellationToken), cancellationToken);
		}

		public async Task<DemoResult<DemoInviteResultDto>> InviteAsync(int ownerCompanyId, int userId, int id, DemoInviteDto request, string? portalBaseUrl,
			CancellationToken cancellationToken)
		{
			if (!await Own(ownerCompanyId).AnyAsync(d => d.Id == id, cancellationToken)) return DemoResult<DemoInviteResultDto>.Fail(DemoOutcome.DemoNotFound);
			var name = Clean(request.Name);
			var email = Clean(request.Email);
			var errors = new Dictionary<string, string[]>();
			if (name == null) errors["Name"] = ["This is needed."];
			else if (name.Length > DemoLimits.ContactName) errors["Name"] = [$"At most {DemoLimits.ContactName} characters."];
			if (email == null || email.Length > DemoLimits.ContactEmail || !UserEmailDestinationResolver.IsBareAddress(email)) errors["Email"] = ["Enter a valid email address."];
			if (request.RoleId is not { } roleId || !await repository.GetQueryable<PermissionRole>(r => r.Id == roleId && r.CompanyId == null).AnyAsync(cancellationToken))
				errors["RoleId"] = ["Choose a role."];
			if (errors.Count > 0) return new(DemoOutcome.Invalid, Errors: errors);

			var sent = await StockTransactions.RunAsync<DemoResult<InvitationResultDto>>(repository, async () =>
			{
				await lifecycle.LockAsync(id, cancellationToken);
				var demo = await repository.GetQueryable<DemoAccount>(d => d.Id == id && d.OwnerCompanyId == ownerCompanyId).SingleAsync(cancellationToken);
				if (demo.Version != request.Version) return (DemoResult<InvitationResultDto>.Fail(DemoOutcome.DemoChanged), false);
				if (demo.StateId != DemoState.Ready) return (DemoResult<InvitationResultDto>.Fail(DemoOutcome.DemoNotReady), false);

				// The address of somebody who works in another company would move that person into the demo.
				var lower = email!.ToLower();
				var userIds = repository.GetQueryable<User>(u => u.KindId != UserKind.Contact && u.Email != null && u.Email.ToLower() == lower).Select(u => u.Id);
				var elsewhere = await repository.GetQueryable<User2Company>(m => m.CompanyId != demo.CompanyId && m.CompanyId != CompanyConsts.PublicCompanyId
					&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany) && userIds.Contains(m.UserId)).AnyAsync(cancellationToken);
				if (elsewhere) return (DemoResult<InvitationResultDto>.Field("Email", "This person already uses another company here. Use another address."), false);

				// The code then works only together with an invitation; the open company link stays off.
				await join.SetCompanyCodeEnabledAsync(demo.CompanyId, userId, false, cancellationToken);
				JoinOutcome outcome;
				InvitationResultDto? result;
				pass.Open = true;
				try
				{
					(outcome, result) = await join.InviteAsync(demo.CompanyId, userId,
						new InviteUserDto { Email = email, Name = name, PermissionRoleId = request.RoleId, RequireAdminApproval = false }, portalBaseUrl, cancellationToken);
				}
				finally
				{
					pass.Open = false;
				}
				if (outcome != JoinOutcome.Done)
				{
					return (DemoResult<InvitationResultDto>.Field("Email", outcome == JoinOutcome.AlreadyMember
						? "This person is already a member of the demo."
						: "The invitation was not accepted."), false);
				}

				demo.ContactName = name!;
				demo.ContactEmail = email;
				lifecycle.Touch(demo);
				lifecycle.AddEvent(demo.Id, DemoEventType.Invited, userId, $"Email: {result!.EmailState}");
				await repository.SaveAsync(cancellationToken);
				return (DemoResult<InvitationResultDto>.Ok(result), true);
			}, cancellationToken);
			if (sent.Outcome != DemoOutcome.Done) return new(sent.Outcome, Errors: sent.Errors);

			repository.DbContext.ChangeTracker.Clear();
			var detail = await GetAsync(ownerCompanyId, id, cancellationToken);
			return DemoResult<DemoInviteResultDto>.Ok(new DemoInviteResultDto { Demo = detail.Value!, EmailState = sent.Value!.EmailState, JoinCode = sent.Value.JoinCode });
		}

		public async Task<DemoSettingsDto> GetSettingsAsync(int ownerCompanyId, CancellationToken cancellationToken)
		{
			var row = await repository.GetQueryable<DemoAccountSettings>(s => s.OwnerCompanyId == ownerCompanyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			return new DemoSettingsDto { Days = row?.Days ?? DemoLimits.DaysDefault, Version = row?.Version ?? 0 };
		}

		public async Task<DemoResult<DemoSettingsDto>> SaveSettingsAsync(int ownerCompanyId, DemoSettingsDto request, CancellationToken cancellationToken)
		{
			if (request.Days is < DemoLimits.DaysMin or > DemoLimits.DaysMax)
				return DemoResult<DemoSettingsDto>.Field("Days", $"Enter a number of days from {DemoLimits.DaysMin} to {DemoLimits.DaysMax}.");
			return await StockTransactions.RunAsync<DemoResult<DemoSettingsDto>>(repository, async () =>
			{
				// Demo ids start at 1, so a negative key is the settings of one company.
				await lifecycle.LockAsync(-ownerCompanyId, cancellationToken);
				var row = await repository.GetQueryable<DemoAccountSettings>(s => s.OwnerCompanyId == ownerCompanyId).SingleOrDefaultAsync(cancellationToken);
				if ((row?.Version ?? 0) != request.Version) return (DemoResult<DemoSettingsDto>.Fail(DemoOutcome.DemoChanged), false);
				if (row == null)
				{
					row = new DemoAccountSettings { OwnerCompanyId = ownerCompanyId };
					repository.Create(row);
				}
				row.Days = request.Days;
				row.Version++;
				row.LatestUpdate = Now();
				await repository.SaveAsync(cancellationToken);
				return (DemoResult<DemoSettingsDto>.Ok(new DemoSettingsDto { Days = row.Days, Version = row.Version }), true);
			}, cancellationToken);
		}

		public async Task<MyDemoDto> MineAsync(int companyId, CancellationToken cancellationToken)
		{
			var demo = await repository.GetQueryable<DemoAccount>(d => d.CompanyId == companyId).Select(d => new { d.OwnerCompanyId, d.LastDay }).SingleOrDefaultAsync(cancellationToken);
			if (demo == null) return new MyDemoDto();
			var today = await calendar.TodayAsync(demo.OwnerCompanyId, cancellationToken);
			return new MyDemoDto { IsDemo = true, DaysLeft = Math.Max(0, demo.LastDay.DayNumber - today.DayNumber) };
		}
	}
}
