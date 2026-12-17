using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <summary>
    /// Support &amp; Training &gt; Documentation (Step 29). Up: adds the nullable <c>Tips</c> column to <c>application_page_doc</c>, then loads the 12 customer guidance rows
    /// from the seed JSON below (matched by page path on the portal application; a path with no present, non-SiteOwner, non-Portal-Admin page is skipped, and a page that
    /// already has a doc row keeps its text; only a missing tip is filled in, so a re-run after Down restores the tips). The seed never overwrites text, so running it again changes nothing else.
    /// Down: drops only <c>Tips</c>. The seeded rows stay (their other columns are valid on their own).
    /// </summary>
    public partial class CustomerDocumentationCreate : Migration
    {
        /// <summary>The seed as written in seed-customer-docs.json. It goes into a dollar-quoted SQL literal, so apostrophes need no escaping.</summary>
        private const string SeedJson = """
[
  {
    "Path": "jobs/index",
    "Overview": "Jobs is the work your team does: services for customers and tasks for your own company. Every job is tied to a contact, and its menu follows the order of the work rather than A–Z.",
    "Steps": [
      "Quotes — draft and send quotes for customer jobs (optional; a tow or an emergency can go straight to scheduling).",
      "Jobs — the Board shows every open job in a column for its step, with Field Activity and Reminders.",
      "Calendar — schedule one-time and recurring jobs.",
      "Tasks and Progress — track the work and who is on or behind schedule today.",
      "Invoices and Payments — bill customer jobs and record what was paid (company tasks skip these)."
    ],
    "Tips": "Maintenance on your own vehicles is a Fleet › Maintenance Order, not a job.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "jobs/field-reminders",
    "Overview": "Jobs shows every open job on a Board, one column per step: New, Scheduled, In the field, Completed, Billing and On hold · return.",
    "Steps": [
      "Filter the Board to All jobs, Customer jobs or Company tasks.",
      "Click a card to open the job; its status bar shows the steps and one button for the next step.",
      "Use Dispatch to send the job to the CrewChief app — En route, On site and Completed come back from the field.",
      "Use the Field Activity and Reminders tabs for each visit and the reminders sent to customers."
    ],
    "Tips": "On hold, Return visit needed and Cancelled can be set from any open step.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "jobs/schedule",
    "Overview": "Calendar lists every scheduled job with who it is for, where, the services, recurrence, next visit, status and step, alongside the calendar view.",
    "Steps": [
      "Click Schedule a Job. Search Contacts by name, phone, email, company or address, or click New contact to add the caller.",
      "Add the services (New service adds one you have not used before), then the site and the technician, then the schedule. Save as request keeps a call-in job without a date.",
      "Use the status filters (late, active, paused, completed) to narrow the list.",
      "Click Details on a job or one of its visits to open the job record."
    ],
    "Tips": "Picking someone at your own company makes it a company task — no quote, invoice or payment.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "admin/quick-order",
    "Overview": "Quick Order (under Admin) sends a short order to your account manager without a full quote.",
    "Steps": [
      "Pick the product or service, the quantity and the location.",
      "Check the estimated total and fill in your contact information.",
      "Submit — the order is sent to your Account Manager for processing.",
      "Review the confirmation details to follow up on your request."
    ],
    "Tips": "You can review submitted orders under Admin › Billing › Orders.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "admin/connections",
    "Overview": "Connections is where you turn CrewChief services and outside apps on or off and see what each one costs.",
    "Steps": [
      "Use the buttons at the top to jump to Connections (CrewChief services) or Apps & Integrations (your own systems such as QuickBooks Online, Geotab or WEX).",
      "Turn a service on to start its free trial when one is offered; set the number of licenses where it asks.",
      "Connect or manage an app from its card.",
      "Turned-on services appear on the main menu, listed A–Z."
    ],
    "Tips": "Charges for services you turn on are added to your monthly invoice.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "ai-agent",
    "Overview": "AI Agent answers questions about your data — savings, fleet, inventory, staff, jobs, support and training — using credits.",
    "Steps": [
      "Type a question in the prompt box, or pick a savings prompt or a default query.",
      "Read the summary, key numbers, findings and recommended actions; copy or download the answer.",
      "Watch the credit counter; buy more credits from the page or from Admin › Connections."
    ],
    "Tips": "AI Agent shows on the main menu only after it is turned on in Admin › Connections.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "admin/user-management",
    "Overview": "User Management holds your users, clearances, groups and invites.",
    "Steps": [
      "Click Invite Users, enter the email, pick a clearance and at least one group, then send.",
      "Follow pending invites and access requests on the Invites & Join tab.",
      "Use the Clearances and Groups tabs to see what each one grants and who is in it.",
      "Open User Security › Check Clearance to preview the portal as a clearance; Return to my clearance ends the preview."
    ],
    "Tips": "Users with no group only see the Home page.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "weather",
    "Overview": "Weather shows conditions for your organization's location: radar, alerts and the hourly forecast.",
    "Steps": [
      "Play the radar loop, zoom, or open it full screen.",
      "Read active alerts in the right panel and open one for details.",
      "Switch the hourly forecast below between 12, 24 and 48 hours; collapse panels you do not need."
    ],
    "Tips": "Weather appears on the main menu once it is turned on in Admin › Connections.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "rideshare",
    "Overview": "Rideshare shares your vehicles with staff through the CrewChief app: reservations, check-out and check-in inspections with photos, fuel and issues.",
    "Steps": [
      "Set each asset's Rideshare mode (Include, Exclude or Out of Service).",
      "Follow reservations on the Board and Reservations tabs; conflicts are blocked and late returns are flagged.",
      "Open a reservation to see the driver's confirmed name, email, cell phone and license, insurance and vehicle-use agreement.",
      "Set reminder timing and channels on Reminder Schedule."
    ],
    "Tips": "In the app, drivers confirm their details and agree to the vehicle-use statement before a reservation is made.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "fleet/expenses",
    "Overview": "Expenses lists asset expenses logged from the portal and the CrewChief app, with an approval queue and receipts.",
    "Steps": [
      "Click Expense in the top bar from any page to log one; Submit & Add opens another blank form.",
      "Filter by status, category, asset and date range.",
      "Approve or reject items awaiting approval (a reason is required to reject).",
      "Click Export to download the list."
    ],
    "Tips": "Expenses also feed each asset's cost of ownership.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "admin/field-app",
    "Overview": "Field App (under Admin) sets what the CrewChief mobile app shows and allows for your company.",
    "Steps": [
      "Turn home tiles and More-menu items on or off; mark tiles drivers cannot hide as required.",
      "Set the limits the app enforces, such as home favorites, GPS ping interval and active rideshare reservations.",
      "Add overrides for individual drivers if needed and check the phone preview.",
      "Click Save & push to app, then watch Push status to see which devices have applied the new version."
    ],
    "Tips": "Restore defaults puts every tile and limit back to the standard setup.",
    "ReviewedAt": "2026-12-15"
  },
  {
    "Path": "fleet/field-app-activity",
    "Overview": "Field App Activity is the live feed from the CrewChief mobile app: devices online, open alerts and today's records and job updates.",
    "Steps": [
      "Check devices and open alerts (SOS, accident, roadside) first.",
      "Review field jobs — updates sync both ways between the app and the portal.",
      "Send a message to a device, export to CSV, or jump to the map."
    ],
    "Tips": "Data appears here only while devices are signed in to the app.",
    "ReviewedAt": "2026-12-15"
  }
]
""";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Tips",
                table: "application_page_doc",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.Sql($$"""
                INSERT INTO application_page_doc ("ApplicationPageId","Overview","CapabilitiesJson","StepsJson","Tips","ReviewedAt")
                SELECT p."Id", s."Overview", '[]'::jsonb, COALESCE(s."Steps", '[]'::jsonb), s."Tips", s."ReviewedAt"
                FROM jsonb_to_recordset($seed${{SeedJson}}$seed$::jsonb)
                     AS s("Path" text, "Overview" text, "Steps" jsonb, "Tips" text, "ReviewedAt" date)
                JOIN application_page p ON p."Path" = s."Path"
                WHERE p."ClientApplicationId" = 1
                  AND p."CodeSyncState" = 1
                  AND p."CompanyPermissionLevelId" IS DISTINCT FROM 1
                  AND p."Path" NOT LIKE 'portal-admin/%'
                  AND p."Path" <> 'support-training/documentation'
                ON CONFLICT ("ApplicationPageId") DO UPDATE
                    SET "Tips" = EXCLUDED."Tips"
                    WHERE application_page_doc."Tips" IS NULL AND EXCLUDED."Tips" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Tips",
                table: "application_page_doc");
        }
    }
}
