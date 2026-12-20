using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <summary>
    /// Portal Admin &gt; Documentation (Step 28). Up: creates <c>application_page_doc</c> (the 1:1 guidance of a page), then in plain SQL
    /// (a) makes sure the page row <c>portal-admin/documentation</c> exists, (b) links its menu item when the item exists and is not linked yet,
    /// (c) loads the starting guidance from the seed JSON below (matched by page path; paths without a page row are skipped).
    /// All three SQL steps are safe to run again: they insert only what is missing and never overwrite.
    /// Down: drops only <c>application_page_doc</c>. The page row and the menu link stay (harmless; Up handles them again).
    /// </summary>
    public partial class PortalAdminDocumentationCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "application_page_doc",
                columns: table => new
                {
                    ApplicationPageId = table.Column<int>(type: "integer", nullable: false),
                    Overview = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CapabilitiesJson = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    StepsJson = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    ReviewedAt = table.Column<DateOnly>(type: "date", nullable: true),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_application_page_doc", x => x.ApplicationPageId);
                    table.ForeignKey(
                        name: "FK_application_page_doc_application_page_ApplicationPageId",
                        column: x => x.ApplicationPageId,
                        principalTable: "application_page",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_application_page_doc_user_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_application_page_doc_UpdatedByUserId",
                table: "application_page_doc",
                column: "UpdatedByUserId");

            // (a) The page row of this screen. No other NOT NULL column exists besides the four given (LatestUpdate defaults to now()).
            migrationBuilder.Sql("""
                INSERT INTO application_page ("Path","ClientApplicationId","CodeClassName","CodeSyncState","Title","CompanyPermissionLevelId")
                VALUES ('portal-admin/documentation',1,'PortalAdminDocumentation',1,'Documentation',1)
                ON CONFLICT ("ClientApplicationId","Path") DO NOTHING;
                """);

            // (b) Link the menu item, if the menu has it and it is not linked yet.
            migrationBuilder.Sql("""
                UPDATE application_menu_item
                SET "ApplicationPageId" = (SELECT "Id" FROM application_page WHERE "ClientApplicationId"=1 AND "Path"='portal-admin/documentation')
                WHERE "Path"='/portal-admin/documentation' AND "ApplicationPageId" IS NULL;
                """);

            // (c) Starting guidance. The seed is embedded as written in seed-portal-admin-docs.json; every ' is doubled for the SQL literal.
            migrationBuilder.Sql($"""
                INSERT INTO application_page_doc ("ApplicationPageId","Overview","CapabilitiesJson","StepsJson","ReviewedAt")
                SELECT p."Id", s.overview, COALESCE(s.capabilities,'[]'::jsonb), COALESCE(s.steps,'[]'::jsonb), s."reviewedAt"::date
                FROM jsonb_to_recordset('{SeedJson.Replace("'", "''")}'::jsonb)
                     AS s(path text, overview text, capabilities jsonb, steps jsonb, "reviewedAt" text)
                JOIN application_page p ON p."Path" = s.path AND p."ClientApplicationId" = 1
                ON CONFLICT ("ApplicationPageId") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Written by hand: EF's NoDropMigrationsModelDiffer leaves drops out. Only the new table; the page row and the menu link stay.
            migrationBuilder.DropTable(name: "application_page_doc");
        }

        private const string SeedJson = """
[
  {
    "path": "portal-admin/index",
    "reviewedAt": "2026-11-30",
    "overview": "Portal Admin is the CrewChief (CC) staff area. It is hidden from customers: the Customer view never shows it, Ask Bart never references it for customers, and the customer documentation excludes it.",
    "capabilities": [
      "Provision and manage customer accounts",
      "Define clearances that gate modules per account",
      "Work customer support cases as staff",
      "Review and correct Ask Bart AI answers",
      "Send customer notifications and run invoice automations",
      "Monitor billing, payment issues and account status",
      "Developer tooling: change log, connections, data, roadmaps and menu administration"
    ],
    "steps": []
  },
  {
    "path": "portal-admin/account-access",
    "reviewedAt": "2026-11-30",
    "overview": "Create and manage customer accounts and how they sign in: account status, active sessions, API tokens and staff sign-in-as for support.",
    "capabilities": [
      "Customer account list and detail",
      "Create / provision an account",
      "View and revoke active sessions",
      "Issue, scope, rotate and revoke API tokens",
      "Sign in as a user for support (audited)"
    ],
    "steps": [
      "Open Portal Admin › Account Access.",
      "Search for the account and open it.",
      "Use the tabs to review sessions or tokens; revoke anything suspicious.",
      "Every sign-in-as and revoke is written to the Audit Log."
    ]
  },
  {
    "path": "portal-admin/roles",
    "reviewedAt": "2026-12-15",
    "overview": "CC side of clearances (called roles in the code). Customers manage their own clearances in Admin › User Management › Clearances (six fixed default clearances, plus custom clearances they duplicate from them). Here CC staff manage CC staff clearances, edit the default clearance templates every account gets, and see customers’ custom clearances read-only for support.",
    "capabilities": [
      "CC Staff Clearances — clearances for CC employees (e.g. Developer); may include Portal Admin menus",
      "Default Clearance Templates — Administrator, Fleet Manager, Dispatcher, Billing, Technician, Read-Only; changes apply to every account; never include Portal Admin",
      "Customer Custom Clearances — read-only list with access rights and report rights",
      "Each clearance has menu rights (View / Create / Edit / Delete) and report rights (View / Export / Schedule per report)",
      "Every change is written to Admin › Security › Audit Log"
    ],
    "steps": [
      "Open Portal Admin › Clearances.",
      "Pick CC Staff Clearances, Default Clearance Templates or Customer Custom Clearances.",
      "Select a clearance; edit Access Rights or Reports (not available for customer clearances) and click Save Rights.",
      "Assign CC staff from the clearance’s Assigned Users tab."
    ]
  },
  {
    "path": "portal-admin/cases",
    "reviewedAt": "2026-11-30",
    "overview": "The staff view of support cases across all customer accounts: queue, assignment, status and SLA. Customers see their own cases under Support & Training › Support Cases.",
    "capabilities": [
      "Cross-account case queue with filters",
      "Assign and reassign cases",
      "Status changes, internal notes and customer replies",
      "Cases created by Ask Bart call-back requests arrive assigned to the Support Department"
    ],
    "steps": [
      "Open Portal Admin › Cases.",
      "Filter by status, priority or owner.",
      "Open a case to reply, add internal notes or reassign."
    ]
  },
  {
    "path": "portal-admin/accounting/index",
    "reviewedAt": "2026-11-30",
    "overview": "Billing health across the book of customer accounts: recurring revenue, invoices, connection services, payment problems and account status.",
    "capabilities": [
      "Billing Dashboard",
      "Billing Detail per account",
      "Payment Issues queue",
      "Account Status (active, at-risk, suspended)"
    ],
    "steps": []
  },
  {
    "path": "portal-admin/accounting/summary",
    "reviewedAt": "2026-11-30",
    "overview": "Recurring revenue and billing health across all accounts.",
    "capabilities": [
      "MRR, annual run rate, completed order revenue and past-due KPIs",
      "MRR trend (3 / 6 / 12 months)",
      "Revenue by product",
      "Top accounts by MRR",
      "Export"
    ],
    "steps": []
  },
  {
    "path": "portal-admin/accounting/detail",
    "reviewedAt": "2026-11-30",
    "overview": "Per-account billing: plan, terms, balance, past due, order revenue and Connection Services (cost per user × seats).",
    "capabilities": [
      "Account billing table",
      "Connection Services table with monthly charge and total connection MRR",
      "Export"
    ],
    "steps": []
  },
  {
    "path": "portal-admin/accounting/payment-issues",
    "reviewedAt": "2026-11-30",
    "overview": "Accounts with failed payments or past-due balances, to work collections. Overdue invoices also trigger Customer Notifications automations.",
    "capabilities": [
      "Past-due and failed-payment queue",
      "Balance and days past due per account",
      "Follow-up actions"
    ],
    "steps": []
  },
  {
    "path": "portal-admin/accounting/account-status",
    "reviewedAt": "2026-11-30",
    "overview": "Lifecycle status of every customer account — active, at-risk, suspended — with the reasons behind it.",
    "capabilities": [
      "Status per account",
      "Filter by status",
      "Links to billing detail"
    ],
    "steps": []
  },
  {
    "path": "portal-admin/developer/index",
    "reviewedAt": "2026-11-30",
    "overview": "Tools for the development team: the change log, third-party connections, data management, pages registry, message templates, and menu administration.",
    "capabilities": [
      "Change Log",
      "Connections",
      "Data Management",
      "Menu Admin",
      "Message Templates",
      "Pages"
    ],
    "steps": []
  },
  {
    "path": "portal-admin/developer/change-log",
    "reviewedAt": "2026-11-30",
    "overview": "Append-only ledger of every change: date, the request, changes made and files touched.",
    "capabilities": [
      "Keyword search",
      "Filter by type: Feature, Enhancement, Fix, Content, Refactor",
      "Newest first; IDs never reused"
    ],
    "steps": []
  },
  {
    "path": "portal-admin/developer/connections",
    "reviewedAt": "2026-12-14",
    "overview": "Registry of third-party API connections: credentials, endpoint, datasets, sync cadence and the vendor’s API reference. Saving a connection to Production publishes it to customers in Admin › Connections › Apps & Integrations (3rd party); how it is priced and trialed is set in Connections & Pricing.",
    "capabilities": [
      "Add / edit connection with auth-specific credential fields (masked)",
      "Test connection",
      "Enable / pause; status and last sync",
      "API docs link",
      "Cost per user for customer billing"
    ],
    "steps": [
      "Click Add Connection.",
      "Choose the auth method and fill the credentials shown.",
      "Add datasets and the https API reference URL.",
      "Test, then save. Set Environment to Production to offer it to customers."
    ]
  },
  {
    "path": "portal-admin/developer/data-management",
    "reviewedAt": "2026-11-30",
    "overview": "Import, export and maintenance of portal data, including purge and sample-data reset for demos and testing.",
    "capabilities": [
      "Import / export",
      "Purge",
      "Reset sample data"
    ],
    "steps": []
  },
  {
    "path": "portal-admin/developer/menu-admin",
    "reviewedAt": "2026-11-30",
    "overview": "Administer the navigation tree: rename, reorder, hide and choose icons for menus; per-account overrides.",
    "capabilities": [
      "Rename / reorder / hide menus",
      "Icon picker",
      "Per-account menu overrides"
    ],
    "steps": []
  },
  {
    "path": "portal-admin/documentation",
    "reviewedAt": "2026-12-16",
    "overview": "This page. Internal documentation for every Portal Admin capability, backed by ApplicationPage and application_page_doc and mirrored from the live Portal Admin menu.",
    "capabilities": [
      "Organised under the same Portal Admin menus as the sidebar",
      "Backed by ApplicationPage and application_page_doc in the database",
      "Inline editing of page guidance for CC staff",
      "Search, deep links from Ask Bart, and Copy as Markdown"
    ],
    "steps": []
  }
]
""";
    }
}
