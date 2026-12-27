using System.Text.RegularExpressions;
using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using api_server.Services.Notifications;
using Npgsql;

namespace api_server.BillingManagement
{
	public enum RemitToOutcome
	{
		Done,
		/// <summary>400 <c>ValidationFailed</c>.</summary>
		Invalid,
		/// <summary>409 <c>RemitToChanged</c>.</summary>
		Changed,
	}

	public sealed record RemitToResult(RemitToOutcome Outcome, RemitToDto? Value = null, Dictionary<string, string[]>? Errors = null);

	/// <summary>Reads the remit-to details that an invoice of a seller shows.</summary>
	public static class RemitToReader
	{
		public static Task<InvoiceRemitToDto?> ReadAsync(IRepository repository, int sellerId, CancellationToken cancellationToken) =>
			repository.GetQueryable<BillingRemitTo>(r => r.SellerCompanyId == sellerId).AsNoTracking()
				.Select(r => new InvoiceRemitToDto { Payee = r.Payee, Address = r.Address, Phone = r.Phone, Email = r.Email, Note = r.Note }).FirstOrDefaultAsync(cancellationToken);
	}

	public interface IRemitToService
	{
		Task<RemitToDto> GetAsync(int companyId, CancellationToken cancellationToken);
		Task<RemitToResult> SaveAsync(int companyId, int userId, RemitToPutDto request, CancellationToken cancellationToken);
	}

	/// <summary>One row per seller company. Bank account and routing numbers are refused, and a refused text is never logged.</summary>
	public sealed partial class RemitToService : IRemitToService
	{
		private const string AccountNumberMessage = "Leave bank account and routing numbers out. Put a phone number in Phone.";

		public RemitToService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<RemitToDto> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			var row = await mRepository.GetQueryable<BillingRemitTo>(r => r.SellerCompanyId == companyId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			return row == null ? new RemitToDto { Payee = "", Address = "", Version = 0 } : ToDto(row);
		}

		public async Task<RemitToResult> SaveAsync(int companyId, int userId, RemitToPutDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var payee = Check(errors, "Payee", request.Payee, RemitToLimits.Payee, "Enter who to make a check out to.", true);
			var address = Check(errors, "Address", request.Address, RemitToLimits.Address, "Enter the mailing address.", true);
			var phone = Check(errors, "Phone", request.Phone, RemitToLimits.Phone, null, false);
			var email = Check(errors, "Email", request.Email, RemitToLimits.Email, null, false);
			var note = Check(errors, "Note", request.Note, RemitToLimits.Note, null, true);
			if (email != null && !errors.ContainsKey("Email") && !UserEmailDestinationResolver.IsBareAddress(email)) errors["Email"] = ["Enter a valid email address."];
			if (errors.Count > 0) return new RemitToResult(RemitToOutcome.Invalid, Errors: errors);

			try
			{
				var row = await mRepository.GetQueryable<BillingRemitTo>(r => r.SellerCompanyId == companyId).FirstOrDefaultAsync(cancellationToken);
				if (request.Version != (row == null ? 0 : DocumentRules.VersionOf(row.LatestUpdate))) return new RemitToResult(RemitToOutcome.Changed);
				if (row == null)
				{
					row = new BillingRemitTo { SellerCompanyId = companyId };
					mRepository.Create(row);
				}
				row.Payee = payee!;
				row.Address = address!;
				row.Phone = phone;
				row.Email = email;
				row.Note = note;
				row.UpdatedByUserId = userId;
				await mRepository.SaveAsync(cancellationToken);
			}
			// Another save came first: an update of the same row, or the first row made twice.
			catch (DbUpdateConcurrencyException) { return new RemitToResult(RemitToOutcome.Changed); }
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { return new RemitToResult(RemitToOutcome.Changed); }
			finally { mRepository.DbContext.ChangeTracker.Clear(); }
			return new RemitToResult(RemitToOutcome.Done, await GetAsync(companyId, cancellationToken));
		}

		private static string? Check(Dictionary<string, string[]> errors, string key, string? value, int max, string? required, bool noNumbers)
		{
			var text = QuoteRules.Normalize(value);
			if (text == null)
			{
				if (required != null) errors[key] = [required];
			}
			else if (text.Length > max) errors[key] = [$"At most {max} characters."];
			else if (noNumbers && HasAccountNumber(text)) errors[key] = [AccountNumberMessage];
			return text;
		}

		/// <summary>Nine or more digits in a row, spaces and hyphens between them ignored, once ZIP+4 codes are taken out.</summary>
		private static bool HasAccountNumber(string text) => LongNumber().IsMatch(ZipPlusFour().Replace(text, "|"));

		[GeneratedRegex(@"\b\d{5}-\d{4}\b")]
		private static partial Regex ZipPlusFour();

		[GeneratedRegex(@"\d(?:[ \t-]*\d){8}")]
		private static partial Regex LongNumber();

		private static RemitToDto ToDto(BillingRemitTo r) => new()
		{
			Payee = r.Payee, Address = r.Address, Phone = r.Phone, Email = r.Email, Note = r.Note, Version = DocumentRules.VersionOf(r.LatestUpdate),
		};

		private readonly IRepository mRepository;
	}
}
