using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using db_model.BillingManagement;
using db_model.Companies;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.BillingManagement
{
	public sealed partial class ProductsService
	{
		public async Task<BillingManagementResult<ProductImportResultDto>> ImportAsync(int companyId, int userId, ProductImportDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return BillingManagementResult<ProductImportResultDto>.Fail(BillingManagementOutcome.NoCompany);
			var rows = request.Rows!.Select(r => r!).ToList();
			static string? T(string? value) => ProductRules.Normalize(value);

			var categories = (await mRepository.GetQueryable<ProductCategory>().AsNoTracking().Select(c => new { c.Id, c.Name }).ToListAsync(cancellationToken))
				.ToDictionary(c => c.Name, c => c.Id, StringComparer.OrdinalIgnoreCase);
			var vendors = (await (from v in VisibleVendors(companyId, userId)
								  join c in mRepository.GetQueryable<Company>().AsNoTracking() on v.ContactCompanyId equals c.Id
								  select new { c.Id, c.Name }).Distinct().ToListAsync(cancellationToken))
				.ToLookup(v => v.Name.Trim(), v => v.Id, StringComparer.OrdinalIgnoreCase);
			// SKUs are stored in upper case.
			var skus = rows.Select(r => T(r.Sku)?.ToUpperInvariant()).OfType<string>().Distinct().ToList();
			var used = (await mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId && skus.Contains(p.Sku)).AsNoTracking().Select(p => p.Sku).ToListAsync(cancellationToken))
				.ToHashSet(StringComparer.OrdinalIgnoreCase);

			var skipped = new List<ProductImportSkipDto>();
			var good = new List<ProductCreateDto>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var row in rows)
			{
				void Skip(string reason) => skipped.Add(new ProductImportSkipDto { Line = row.Line, Reason = reason });
				var sku = T(row.Sku);
				if (sku == null) { Skip("SKU is empty."); continue; }
				if (!seen.Add(sku)) { Skip($"SKU \"{sku}\" is in the file twice."); continue; }
				if (used.Contains(sku)) { Skip($"SKU \"{sku}\" is already used."); continue; }
				if (T(row.Category) is not { } categoryName) { Skip("Category is empty."); continue; }
				if (!categories.TryGetValue(categoryName, out var category)) { Skip($"Unknown category \"{categoryName}\"."); continue; }
				if (T(row.Price) is not { } priceText) { Skip("Price is empty."); continue; }
				var amount = priceText.TrimStart('$');
				// A comma is a thousands separator only: "12,50" must not become 1250.
				if ((amount.Contains(',') && !Regex.IsMatch(amount, @"^[1-9][0-9]{0,2}(,[0-9]{3})+(\.[0-9]*)?$"))
					|| !decimal.TryParse(amount, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var price)) { Skip($"Price \"{priceText}\" is not a number."); continue; }
				var active = T(row.Active)?.ToLowerInvariant();
				if (active is not (null or "yes" or "no" or "true" or "false" or "1" or "0")) { Skip("Active is Yes or No."); continue; }
				var product = new ProductCreateDto
				{
					Sku = sku, Name = T(row.Name), CategoryId = category, Price = price, Unit = T(row.Unit),
					IsActive = active is null or "yes" or "true" or "1", ServiceLevelId = ProductServiceLevel.Account,
				};
				if (T(row.Vendor) is { } vendorName)
				{
					var found = vendors[vendorName].ToList();
					if (found.Count != 1) { Skip(found.Count == 0 ? $"There is no vendor \"{vendorName}\"." : $"More than one vendor is \"{vendorName}\"."); continue; }
					product.VendorCompanyId = found[0];
				}
				// The checks of adding one product.
				var problem = product.Validate(new ValidationContext(product)).FirstOrDefault();
				if (problem != null) { Skip(problem.ErrorMessage ?? "The row is not valid."); continue; }
				good.Add(product);
			}

			var db = mRepository.DbContext;
			try
			{
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					foreach (var product in good) mRepository.Create(NewProduct(companyId, product));
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
				});
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && ProductRules.MapConstraint(pg) is { } outcome)
			{
				db.ChangeTracker.Clear();
				return BillingManagementResult<ProductImportResultDto>.Fail(outcome);
			}
			return BillingManagementResult<ProductImportResultDto>.Ok(new ProductImportResultDto { Added = good.Count, Skipped = skipped });
		}
	}
}
