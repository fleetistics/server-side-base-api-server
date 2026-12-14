using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IDocumentNumberService
	{
		/// <summary>
		/// The next number of a seller, document type and year, as "Q-2026-0001". Must run inside an open transaction (the caller's): the counter row stays locked until
		/// that transaction ends, so parallel creates take the numbers one at a time and the number is rolled back with a failed document.
		/// </summary>
		Task<string> NextAsync(int sellerCompanyId, short documentTypeId, int year, CancellationToken cancellationToken);
	}

	/// <summary>One INSERT ... ON CONFLICT DO UPDATE ... RETURNING per number. No background work.</summary>
	public sealed class DocumentNumberService : IDocumentNumberService
	{
		public DocumentNumberService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<string> NextAsync(int sellerCompanyId, short documentTypeId, int year, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			if (db.Database.CurrentTransaction == null) throw new InvalidOperationException("NextAsync must be called inside the transaction of the document it numbers.");
			var prefix = await mRepository.GetQueryable<BillingDocumentType>(t => t.Id == documentTypeId).AsNoTracking().Select(t => t.Prefix).SingleAsync(cancellationToken);
			// ToListAsync, not Single/First: those would wrap the statement in a subquery, which INSERT ... RETURNING cannot be.
			var numbers = await db.Database.SqlQuery<int>($"""
				INSERT INTO bill_document_counter ("SellerCompanyId", "DocumentTypeId", "Year", "LastNumber")
				VALUES ({sellerCompanyId}, {documentTypeId}, {year}, 1)
				ON CONFLICT ("SellerCompanyId", "DocumentTypeId", "Year") DO UPDATE SET "LastNumber" = bill_document_counter."LastNumber" + 1
				RETURNING "LastNumber" AS "Value"
				""").ToListAsync(cancellationToken);
			return DocumentRules.FormatNumber(prefix, year, numbers.Single());
		}

		private readonly IRepository mRepository;
	}
}
