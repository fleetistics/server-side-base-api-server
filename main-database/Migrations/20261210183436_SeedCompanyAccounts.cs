using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Data only. Makes every company of kind Account (1) a customer account of the operator, company 10 (AccountManagementConsts.SiteOwnerCompanyId), except
    // company 10 itself and the public company (1, excluded by id: its kind differs between the data and the code). Nothing is seeded when company 10 does not exist.
    // Each account also gets a link from company 10 in crm_company_contact, but only when the company has no contact owner yet (one owner per contact company);
    // account_company_account.ContactLinkCreated marks exactly those, so Down removes only links this migration made. Safe to run twice.
    // Down cannot tell these rows from rows that "Add account" made later for company 10: it removes all of them and the links they created.
    /// <inheritdoc />
    public partial class SeedCompanyAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
INSERT INTO account_company_account (""OwnerCompanyId"", ""CompanyId"", ""ContactLinkCreated"")
SELECT 10, c.""Id"", NOT EXISTS (SELECT 1 FROM crm_company_contact x WHERE x.""ContactCompanyId"" = c.""Id"")
FROM company c
JOIN company o ON o.""Id"" = 10
WHERE c.""KindId"" = 1 AND c.""Id"" NOT IN (1, 10)
ON CONFLICT DO NOTHING;

INSERT INTO crm_company_contact (""OwnerCompanyId"", ""ContactCompanyId"", ""CreationDate"")
SELECT 10, a.""CompanyId"", now()
FROM account_company_account a
WHERE a.""OwnerCompanyId"" = 10 AND a.""ContactLinkCreated""
  AND NOT EXISTS (SELECT 1 FROM crm_company_contact x WHERE x.""ContactCompanyId"" = a.""CompanyId"")
ON CONFLICT DO NOTHING;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DELETE FROM crm_company_contact x
USING account_company_account a
WHERE a.""OwnerCompanyId"" = 10 AND a.""ContactLinkCreated""
  AND x.""OwnerCompanyId"" = a.""OwnerCompanyId"" AND x.""ContactCompanyId"" = a.""CompanyId"";

DELETE FROM account_company_account WHERE ""OwnerCompanyId"" = 10;");
        }
    }
}
