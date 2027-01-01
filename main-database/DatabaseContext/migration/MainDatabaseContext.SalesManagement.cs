using Microsoft.EntityFrameworkCore;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.SalesManagement;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		/// <summary>Item 17 (pipeline and opportunities): three references, the pipeline entry, the opportunity and its product link. Tables start with <c>sales_</c>.</summary>
		private void createSalesManagementModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<PipelineStage>(entity =>
			{
				entity.ToTable("sales_pipeline_stage");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(SalesLimits.RefName);
				entity.HasData(
					new PipelineStage { Id = PipelineStage.Prospect, Name = "Prospect", IsOpen = true },
					new PipelineStage { Id = PipelineStage.Lead, Name = "Lead", IsOpen = true },
					new PipelineStage { Id = PipelineStage.Customer, Name = "Customer", IsOpen = false },
					new PipelineStage { Id = PipelineStage.Inactive, Name = "Inactive", IsOpen = false });
			});

			modelBuilder.Entity<PipelineTemperature>(entity =>
			{
				entity.ToTable("sales_temperature");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(SalesLimits.RefName);
				entity.HasData(
					new PipelineTemperature { Id = PipelineTemperature.Hot, Name = "Hot" },
					new PipelineTemperature { Id = PipelineTemperature.Warm, Name = "Warm" },
					new PipelineTemperature { Id = PipelineTemperature.Cold, Name = "Cold" });
			});

			modelBuilder.Entity<OpportunityStage>(entity =>
			{
				entity.ToTable("sales_opportunity_stage");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(SalesLimits.RefName);
				entity.HasData(
					new OpportunityStage { Id = OpportunityStage.Qualification, Name = "Qualification", Probability = 20, IsClosed = false, IsWon = false },
					new OpportunityStage { Id = OpportunityStage.Proposal, Name = "Proposal", Probability = 45, IsClosed = false, IsWon = false },
					new OpportunityStage { Id = OpportunityStage.Negotiation, Name = "Negotiation", Probability = 70, IsClosed = false, IsWon = false },
					new OpportunityStage { Id = OpportunityStage.ClosedWon, Name = "Closed Won", Probability = 100, IsClosed = true, IsWon = true },
					new OpportunityStage { Id = OpportunityStage.ClosedLost, Name = "Closed Lost", Probability = 0, IsClosed = true, IsWon = false });
			});

			modelBuilder.Entity<PipelineEntry>(entity =>
			{
				entity.ToTable("sales_pipeline_entry", t =>
				{
					// Formatted with the invariant culture: on a machine with a comma decimal separator "{x:0.00}" wrote 1000000,00, invalid SQL (fix of 14 Dec 2026, approved).
					t.HasCheckConstraint("CK_sales_pipeline_entry_value", FormattableString.Invariant($"\"EstimatedValue\" >= 0 AND \"EstimatedValue\" <= {SalesLimits.MaxMoney:0.00}"));
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.EstimatedValue).HasPrecision(14, 2).HasDefaultValue(0m);
				entity.Property(e => e.Notes).HasMaxLength(SalesLimits.Notes);
				// The rule: no pre-check query, the service maps the violation. It starts with OwnerCompanyId, so it also serves that FK.
				entity.HasIndex(e => new { e.OwnerCompanyId, e.CompanyId }).IsUnique().HasDatabaseName("UX_sales_pipeline_entry_company");
				entity.HasIndex(e => new { e.OwnerCompanyId, e.StageId }).HasDatabaseName("IX_sales_pipeline_entry_stage");   // the board
				entity.HasIndex(e => e.CompanyId).HasDatabaseName("IX_sales_pipeline_entry_CompanyId");   // FK index
				entity.HasIndex(e => e.TemperatureId).HasDatabaseName("IX_sales_pipeline_entry_TemperatureId");   // FK index
				// Restrict: neither company is ever deleted, and the row has history.
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.OwnerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<PipelineStage>().WithMany().HasForeignKey(e => e.StageId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<PipelineTemperature>().WithMany().HasForeignKey(e => e.TemperatureId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<Opportunity>(entity =>
			{
				entity.ToTable("sales_opportunity", t =>
				{
					t.HasCheckConstraint("CK_sales_opportunity_name_not_blank", "char_length(btrim(\"Name\")) > 0");
					// Formatted with the invariant culture: on a machine with a comma decimal separator "{x:0.00}" wrote 1000000,00, invalid SQL (fix of 14 Dec 2026, approved).
					t.HasCheckConstraint("CK_sales_opportunity_amount", FormattableString.Invariant($"\"Amount\" >= 0 AND \"Amount\" <= {SalesLimits.MaxMoney:0.00}"));
					t.HasCheckConstraint("CK_sales_opportunity_closed", $"(\"StageId\" IN ({OpportunityStage.ClosedWon}, {OpportunityStage.ClosedLost})) = (\"ClosedAt\" IS NOT NULL)");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(SalesLimits.Name);
				entity.Property(e => e.Amount).HasPrecision(14, 2).HasDefaultValue(0m);
				entity.HasIndex(e => new { e.OwnerCompanyId, e.StageId }).HasDatabaseName("IX_sales_opportunity_stage");
				entity.HasIndex(e => e.CompanyId).HasDatabaseName("IX_sales_opportunity_CompanyId");
				entity.HasIndex(e => e.OwnerUserId).HasDatabaseName("IX_sales_opportunity_OwnerUserId");
				entity.HasIndex(e => e.StageId).HasDatabaseName("IX_sales_opportunity_StageId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.OwnerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<OpportunityStage>().WithMany().HasForeignKey(e => e.StageId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<Opportunity2Product>(entity =>
			{
				entity.ToTable("sales_opportunity2product");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.OpportunityId, e.ProductId }).IsUnique().HasDatabaseName("UX_sales_opportunity2product_pair");
				entity.HasIndex(e => e.ProductId).HasDatabaseName("IX_sales_opportunity2product_ProductId");
				// Cascade on both sides (db-structure.md 13.1): the link means nothing without either; products are never deleted.
				entity.HasOne<Opportunity>().WithMany().HasForeignKey(e => e.OpportunityId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<SalesDocumentInfo>(entity =>
			{
				entity.ToTable("sales_document_info");
				entity.HasKey(e => e.DocumentId);
				entity.Property(e => e.DocumentId).ValueGeneratedNever();
				entity.HasIndex(e => e.OwnerUserId).HasDatabaseName("IX_sales_document_info_OwnerUserId");
				entity.HasIndex(e => e.OpportunityId).HasDatabaseName("IX_sales_document_info_OpportunityId");
				entity.HasOne<BillingDocument>().WithOne().HasForeignKey<SalesDocumentInfo>(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				// One invoice per accepted quote.
				entity.HasOne<BillingDocument>().WithOne().HasForeignKey<SalesDocumentInfo>(e => e.QuoteId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
				// An opportunity that may still be deleted (Qualification) only loses the link.
				entity.HasOne<Opportunity>().WithMany().HasForeignKey(e => e.OpportunityId).OnDelete(DeleteBehavior.SetNull);
			});

			modelBuilder.Entity<SalesQuoteEvent>(entity =>
			{
				entity.ToTable("sales_quote_event", t => t.HasCheckConstraint("CK_sales_quote_event_TypeId", "\"TypeId\" BETWEEN 1 AND 6"));
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Note).HasMaxLength(SalesLimits.Notes);
				entity.HasIndex(e => e.DocumentId).HasDatabaseName("IX_sales_quote_event_DocumentId");
				entity.HasIndex(e => e.UserId).HasDatabaseName("IX_sales_quote_event_UserId");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
