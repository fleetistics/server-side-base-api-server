using System.ComponentModel.DataAnnotations;
using api_server.Controllers.Contacts.Dto;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.Contacts.Services
{
	/// <summary>CSV import of contact people, and the duplicate check it shares with quick add.</summary>
	public interface IContactImportService
	{
		Task<ContactImportResultDto> ImportPeopleAsync(int ownerCompanyId, int userId, ContactImportDto request, CancellationToken cancellationToken);
		Task<ContactDuplicateDto> FindDuplicateAsync(int ownerCompanyId, int userId, FindContactDuplicateDto request, CancellationToken cancellationToken);
	}

	public sealed partial class ContactsService : IContactImportService
	{
		private sealed record KnownPerson(int Id, string Name, int? CompanyId, bool IsEmployee);

		/// <summary>The emails and phone numbers of the people the caller can see.</summary>
		private sealed record KnownContacts(Dictionary<string, KnownPerson> Emails, Dictionary<string, KnownPerson> Phones);

		/// <summary>Numbers are the same when their last 10 digits are; anything under 7 digits is not a number to compare.</summary>
		private static string? PhoneKey(string? phone)
		{
			var digits = new string((phone ?? "").Where(char.IsAsciiDigit).ToArray());
			return digits.Length < 7 ? null : digits.Length > 10 ? digits[^10..] : digits;
		}

		private async Task<KnownContacts> KnownContactsAsync(int ownerCompanyId, int userId, CancellationToken cancellationToken)
		{
			// The visible links only: a contact private to another user is never looked at.
			var links = (await VisiblePersonLinksAsync(ownerCompanyId, userId, cancellationToken)).ToDictionary(l => l.ContactUserId, l => l.ContactCompanyId);
			var members = await MemberStatusesAsync(ownerCompanyId, cancellationToken);
			var ids = links.Keys.Concat(members.Keys).Distinct().ToList();
			var users = await mRepository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking().ToListAsync(cancellationToken);
			var infos = (await mRepository.GetQueryable<UserInfo>(i => ids.Contains(i.UserId)).AsNoTracking().ToListAsync(cancellationToken)).ToDictionary(i => i.UserId);

			var known = new KnownContacts(new(StringComparer.OrdinalIgnoreCase), new());
			foreach (var user in users.OrderBy(u => u.Id))
			{
				var info = infos.GetValueOrDefault(user.Id);
				var isEmployee = !links.ContainsKey(user.Id);
				var person = new KnownPerson(user.Id, PersonName(user, info), isEmployee ? ownerCompanyId : links[user.Id], isEmployee);
				if (Blank(user.Email) is { } email) known.Emails.TryAdd(email, person);
				foreach (var key in new[] { PhoneKey(user.Phone), PhoneKey(info?.Mobile) }.OfType<string>()) known.Phones.TryAdd(key, person);
			}
			return known;
		}

		private static (KnownPerson? Person, string? Match) Duplicate(KnownContacts known, string? email, string? phone)
		{
			if (Blank(email) is { } e && known.Emails.TryGetValue(e, out var byEmail)) return (byEmail, "email");
			if (PhoneKey(phone) is { } p && known.Phones.TryGetValue(p, out var byPhone)) return (byPhone, "phone");
			return (null, null);
		}

		public async Task<ContactDuplicateDto> FindDuplicateAsync(int ownerCompanyId, int userId, FindContactDuplicateDto request, CancellationToken cancellationToken)
		{
			var (person, match) = Duplicate(await KnownContactsAsync(ownerCompanyId, userId, cancellationToken), request.Email, request.Phone);
			return person == null ? new ContactDuplicateDto()
				: new ContactDuplicateDto { PersonId = person.Id, Name = person.Name, CompanyId = person.CompanyId, IsEmployee = person.IsEmployee, Match = match };
		}

		public async Task<ContactImportResultDto> ImportPeopleAsync(int ownerCompanyId, int userId, ContactImportDto request, CancellationToken cancellationToken)
		{
			var rows = request.Rows!.Select(r => r!).ToList();

			// Read once for the file, not per row.
			var types = (await mRepository.GetQueryable<ContactType>().AsNoTracking().Select(t => new { t.Id, t.Name }).ToListAsync(cancellationToken)).ToDictionary(t => t.Name, t => t.Id, StringComparer.OrdinalIgnoreCase);
			var companyIds = (await VisibleCompanyLinksAsync(ownerCompanyId, userId, cancellationToken)).Select(l => l.ContactCompanyId).Append(ownerCompanyId).ToList();
			var companies = (await mRepository.GetQueryable<Company>(c => companyIds.Contains(c.Id)).AsNoTracking().Select(c => new { c.Id, c.Name }).ToListAsync(cancellationToken))
				.ToLookup(c => c.Name.Trim(), c => c.Id, StringComparer.OrdinalIgnoreCase);
			var known = await KnownContactsAsync(ownerCompanyId, userId, cancellationToken);

			var skipped = new List<ContactImportSkipDto>();
			var good = new List<(SaveContactPersonDto Person, string? NewCompany)>();
			var emails = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			var phones = new Dictionary<string, int>();
			foreach (var row in rows)
			{
				void Skip(string reason) => skipped.Add(new ContactImportSkipDto { Line = row.Line, Reason = reason });
				if (Blank(row.Name) is not { } name) { Skip("Name is empty."); continue; }
				var words = name.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
				var person = new SaveContactPersonDto { FirstName = words[0], LastName = words.Length > 1 ? words[1] : null, Title = Blank(row.Title), Email = Blank(row.Email), Phone = Blank(row.Phone) };
				if (Blank(row.Type) is { } typeName)
				{
					if (!types.TryGetValue(typeName, out var type)) { Skip($"Unknown type \"{typeName}\"."); continue; }
					person.ContactTypeId = type;
				}
				if (Blank(row.Status) is { } status)
				{
					if (status.Equals("Active", StringComparison.OrdinalIgnoreCase)) person.StatusId = UserStatus.Active;
					else if (status.Equals("Suspended", StringComparison.OrdinalIgnoreCase)) person.StatusId = UserStatus.Suspended;
					else { Skip("Status is Active or Suspended."); continue; }
				}
				// The checks of adding one person.
				var problems = new List<ValidationResult>();
				if (!Validator.TryValidateObject(person, new ValidationContext(person), problems, validateAllProperties: true)) { Skip(problems[0].ErrorMessage ?? "The row is not valid."); continue; }
				if (person.Email != null && !ValidEmail(person.Email)) { Skip("Enter a valid email address."); continue; }

				var (duplicate, match) = Duplicate(known, person.Email, person.Phone);
				if (duplicate != null) { Skip($"Same {match} as {duplicate.Name}."); continue; }
				var phone = PhoneKey(person.Phone);
				if (person.Email != null && emails.TryGetValue(person.Email, out var emailLine)) { Skip($"Same email as line {emailLine}."); continue; }
				if (phone != null && phones.TryGetValue(phone, out var phoneLine)) { Skip($"Same phone as line {phoneLine}."); continue; }

				string? newCompany = null;
				if (Blank(row.Company) is { } companyName)
				{
					var found = companies[companyName].ToList();
					if (found.Count > 1) { Skip($"More than one company is \"{companyName}\"."); continue; }
					if (found.Count == 1) person.CompanyId = found[0];
					else
					{
						var company = new SaveContactCompanyDto { Name = companyName };
						if (!Validator.TryValidateObject(company, new ValidationContext(company), problems, validateAllProperties: true)) { Skip(problems[0].ErrorMessage ?? "The company name is not valid."); continue; }
						newCompany = companyName;
					}
				}
				if (person.Email != null) emails[person.Email] = row.Line;
				if (phone != null) phones[phone] = row.Line;
				good.Add((person, newCompany));
			}

			var db = mRepository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				// The block may run again, so everything it makes starts over.
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var now = Now();

				// A company that no visible one is named like is made once, as a customer, as the form does.
				var made = good.Where(g => g.NewCompany != null).Select(g => g.NewCompany!).Distinct(StringComparer.OrdinalIgnoreCase)
					.ToDictionary(n => n, n => new Company { Name = n, KindId = CompanyKind.ContactsEntry, StatusId = CompanyStatus.Active, LatestUpdate = now }, StringComparer.OrdinalIgnoreCase);
				foreach (var company in made.Values) mRepository.Create(company);
				var users = good.Select(g => NewContactUser(g.Person, now)).ToList();
				foreach (var user in users) mRepository.Create(user);
				await mRepository.SaveAsync(cancellationToken);

				foreach (var (name, company) in made)
				{
					// Its first active person is the primary contact, as for a company made with the form.
					var primary = good.Select((g, i) => (g, i)).Where(x => name.Equals(x.g.NewCompany, StringComparison.OrdinalIgnoreCase) && x.g.Person.StatusId != UserStatus.Suspended).Select(x => (int?)users[x.i].Id).FirstOrDefault();
					var info = new CompanyInfo { CompanyId = company.Id, AccountNumber = AccountNumberOf(company.Id), LatestUpdate = now };
					ApplyInfo(info, new SaveContactCompanyDto { Name = name }, isOwn: false);
					info.PrimaryContactUserId = primary;
					mRepository.Create(info);
					mRepository.Create(new CompanyContact { OwnerCompanyId = ownerCompanyId, ContactCompanyId = company.Id, CreationDate = now, LatestUpdate = now });
				}
				for (var i = 0; i < good.Count; i++)
					AddContactRows(ownerCompanyId, userId, users[i].Id, good[i].Person, good[i].NewCompany is { } n ? made[n].Id : good[i].Person.CompanyId, now);
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			return new ContactImportResultDto { Added = good.Count, Skipped = skipped };
		}
	}
}
