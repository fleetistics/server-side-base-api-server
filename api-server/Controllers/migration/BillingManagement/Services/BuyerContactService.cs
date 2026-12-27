using api_server.Services.Notifications;
using db_model.BillingManagement;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.BillingManagement
{
	public enum BuyerContactOutcome
	{
		Done,
		/// <summary>400 <c>ValidationFailed</c>.</summary>
		Invalid,
		/// <summary>409 <c>BillingContactChanged</c>.</summary>
		Changed,
	}

	public sealed record BuyerContactResult(BuyerContactOutcome Outcome, BuyerContactDto? Value = null, Dictionary<string, string[]>? Errors = null);

	/// <summary>Reads the billing contact of a buyer company: what invoices, the account page and the seller's account window show.</summary>
	public static class BuyerContactReader
	{
		public static Task<BillingBuyerContact?> ReadAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<BillingBuyerContact>(c => c.CompanyId == companyId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);

		/// <summary>Those of the companies whose billing contact has a name or an email: the person their invoices show when none is chosen.</summary>
		public static async Task<HashSet<int>> WithPersonAsync(IRepository repository, List<int> companyIds, CancellationToken cancellationToken) =>
			companyIds.Count == 0 ? [] : (await repository.GetQueryable<BillingBuyerContact>(c => companyIds.Contains(c.CompanyId) && (c.Name != null || c.Email != null)).AsNoTracking()
				.Select(c => c.CompanyId).ToListAsync(cancellationToken)).ToHashSet();

		/// <summary>The read-only view for a seller; null when nothing is filled in.</summary>
		public static async Task<BuyerContactFieldsDto?> ViewAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			var row = await ReadAsync(repository, companyId, cancellationToken);
			return row == null || (row.Name ?? row.Email ?? row.Phone ?? row.Address ?? row.PurchaseOrderNumber) == null ? null
				: new BuyerContactFieldsDto { Name = row.Name, Email = row.Email, Phone = row.Phone, Address = row.Address, PurchaseOrderNumber = row.PurchaseOrderNumber };
		}
	}

	public interface IBuyerContactService
	{
		Task<BuyerContactDto> GetAsync(int companyId, CancellationToken cancellationToken);
		Task<BuyerContactResult> SaveAsync(int companyId, int userId, BuyerContactPutDto request, CancellationToken cancellationToken);
	}

	/// <summary>One row per company and one history row per change. Card and account numbers are refused, and a refused text is never logged.</summary>
	public sealed class BuyerContactService : IBuyerContactService
	{
		public BuyerContactService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		public async Task<BuyerContactDto> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			var row = await BuyerContactReader.ReadAsync(mRepository, companyId, cancellationToken);
			if (row == null) return new BuyerContactDto { Version = 0 };
			var userId = row.UpdatedByUserId;
			var by = await (from u in mRepository.GetQueryable<User>(u => u.Id == userId).AsNoTracking()
							join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
							from i in infos.DefaultIfEmpty()
							select new { u.DisplayName, u.FirstName, u.LastName, u.UserName, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName }).FirstOrDefaultAsync(cancellationToken);
			return new BuyerContactDto
			{
				Name = row.Name, Email = row.Email, Phone = row.Phone, Address = row.Address, PurchaseOrderNumber = row.PurchaseOrderNumber, Version = DocumentRules.VersionOf(row.LatestUpdate),
				UpdatedByName = by == null ? null : QuoteRules.PersonName(by.InfoFirst, by.InfoLast, by.DisplayName, by.FirstName, by.LastName, by.UserName), UpdatedAt = DateTime.SpecifyKind(row.LatestUpdate, DateTimeKind.Utc),
			};
		}

		public async Task<BuyerContactResult> SaveAsync(int companyId, int userId, BuyerContactPutDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var name = Check(errors, "Name", request.Name, BuyerContactLimits.Name, CardNumberRule.Holds);
			var email = Check(errors, "Email", request.Email, BuyerContactLimits.Email, CardNumberRule.Holds);
			var phone = Check(errors, "Phone", request.Phone, BuyerContactLimits.Phone, CardNumberRule.RefusesPhone);
			var address = Check(errors, "Address", request.Address, BuyerContactLimits.Address, CardNumberRule.Holds);
			var order = Check(errors, "PurchaseOrderNumber", request.PurchaseOrderNumber, BuyerContactLimits.PurchaseOrderNumber, CardNumberRule.Holds);
			if (email != null && !errors.ContainsKey("Email") && !UserEmailDestinationResolver.IsBareAddress(email)) errors["Email"] = ["Enter a valid email address."];
			if (errors.Count > 0) return new BuyerContactResult(BuyerContactOutcome.Invalid, Errors: errors);

			try
			{
				var row = await mRepository.GetQueryable<BillingBuyerContact>(c => c.CompanyId == companyId).FirstOrDefaultAsync(cancellationToken);
				if (request.Version != (row == null ? 0 : DocumentRules.VersionOf(row.LatestUpdate))) return new BuyerContactResult(BuyerContactOutcome.Changed);
				// A save without a change writes nothing.
				if ((row?.Name, row?.Email, row?.Phone, row?.Address, row?.PurchaseOrderNumber) != (name, email, phone, address, order))
				{
					if (row == null)
					{
						row = new BillingBuyerContact { CompanyId = companyId };
						mRepository.Create(row);
					}
					(row.Name, row.Email, row.Phone, row.Address, row.PurchaseOrderNumber, row.UpdatedByUserId) = (name, email, phone, address, order, userId);
					mRepository.Create(new BillingBuyerContactChange
					{
						CompanyId = companyId, Name = name, Email = email, Phone = phone, Address = address, PurchaseOrderNumber = order, UserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime,
					});
					await mRepository.SaveAsync(cancellationToken);
				}
			}
			// Another save came first: an update of the same row, or the first row made twice.
			catch (DbUpdateConcurrencyException) { return new BuyerContactResult(BuyerContactOutcome.Changed); }
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { return new BuyerContactResult(BuyerContactOutcome.Changed); }
			finally { mRepository.DbContext.ChangeTracker.Clear(); }
			return new BuyerContactResult(BuyerContactOutcome.Done, await GetAsync(companyId, cancellationToken));
		}

		private static string? Check(Dictionary<string, string[]> errors, string key, string? value, int max, Func<string, bool> holdsNumber)
		{
			var text = QuoteRules.Normalize(value);
			if (text == null) return null;
			if (text.Length > max) errors[key] = [$"At most {max} characters."];
			else if (holdsNumber(text)) errors[key] = [CardNumberRule.Message];
			return text;
		}

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
