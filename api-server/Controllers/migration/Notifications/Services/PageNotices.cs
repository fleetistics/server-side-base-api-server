using api_server.Controllers.Menu.Services;
using api_server.RoleGuards;
using db_model.Companies;
using db_model.CustomerNotices;
using db_model.Notifications;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Notifications
{
	/// <summary>A page whose readers are told about a change, and the notice event of that page.</summary>
	internal sealed record NoticePage(short EventId, string Path, string LinkText, string Address)
	{
		public static readonly NoticePage BuyerQuotes = new(NotificationEvent.PurchasedQuotes, "admin/billing/quotes", "Open quotes", "/admin/billing/quotes?view=purchased");
		public static readonly NoticePage BuyerInvoices = new(NotificationEvent.PurchasedInvoices, "admin/billing/invoices", "Open invoices", "/admin/billing/invoices?view=purchased");
		public static readonly NoticePage BuyerOrders = new(NotificationEvent.PurchasedOrders, "admin/billing/orders", "Open orders", "/admin/billing/orders?view=purchased");
		// The seller's quotes, requests, signatures, shipments and returns are handled on Quotes & Orders, which opens a record by its quote.
		public static readonly NoticePage SellerQuotes = new(NotificationEvent.CustomerQuotes, "portal-admin/pricing/orders", "Open Quotes & Orders", "/portal-admin/pricing/orders");
		public static readonly NoticePage SellerOrders = new(NotificationEvent.SalesOrders, "portal-admin/pricing/orders", "Open Quotes & Orders", "/portal-admin/pricing/orders");
		/// <summary>A Quick Order request is a draft of Admin &gt; Billing &gt; Quotes.</summary>
		public static readonly NoticePage SellerQuickOrders = new(NotificationEvent.CustomerQuotes, "admin/billing/quotes", "Open quote", "/admin/billing/quotes");

		/// <summary>The page with one record open.</summary>
		public string Record(string key, int id) => $"{Address}{(Address.Contains('?') ? '&' : '?')}{key}={id}";
	}

	/// <summary>Bell notices for the people who may open a page (never by role name, never the person who did it). No email, no setting.</summary>
	internal static class PageNotices
	{
		/// <summary>The active members of the company whose role has View on the page. The rights are read once, not once per person.</summary>
		public static async Task<List<int>> ViewersAsync(IRepository repository, int companyId, string path, int actorUserId, CancellationToken cancellationToken)
		{
			var members = await repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && m.UserId != actorUserId
					&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking()
				.Select(m => new { m.UserId, RoleId = (int?)m.PermissionRoleId }).ToListAsync(cancellationToken);
			if (members.Count == 0) return [];
			var scope = await MenuScope.LoadAsync(repository, companyId, cancellationToken);
			if (scope == null) return [];
			var pages = scope.Pages.Values.Where(p => string.Equals(p.Path.Trim('/'), path, StringComparison.OrdinalIgnoreCase)).Select(p => new RightsLimit.Target(true, p.Id)).ToList();
			if (pages.Count == 0) return [];
			var all = await scope.LoadRightsAsync(repository, companyId, null, cancellationToken);
			var roles = members.Where(m => m.RoleId != null).Select(m => m.RoleId!.Value).Distinct().Where(roleId =>
			{
				var rights = RightsLimit.ByTarget(scope.VisibleItems, scope.Effective(all.ForRole(roleId), companyId));
				return pages.Any(p => rights.GetValueOrDefault(p).HasFlag(RightsLimit.Rights.View));
			}).ToHashSet();
			var viewers = members.Where(m => m.RoleId != null && roles.Contains(m.RoleId.Value)).Select(m => m.UserId).ToList();
			return await NoticeWriter.PeopleAsync(repository, companyId, viewers, cancellationToken);
		}

		/// <summary>Saves, inside the caller's transaction. Every line is a plain value; without a viewer nothing is made.</summary>
		public static async Task TellAsync(IRepository repository, NoticePage page, int companyId, int actorUserId, string title, IReadOnlyList<string> lines, string target,
			DateTime now, CancellationToken cancellationToken)
		{
			var people = await ViewersAsync(repository, companyId, page.Path, actorUserId, cancellationToken);
			if (people.Count == 0) return;
			var body = NoticeWriter.Body(lines.Select(NoticeWriter.Value).ToList(), lines.Count, page.LinkText, target);
			await NoticeWriter.AddAsync(repository, companyId, page.EventId, bellOn: true, emailOn: false, title, body, NoticeSeverity.Info, people, now, cancellationToken);
		}

		/// <summary>The name of the other side of a document.</summary>
		public static async Task<string> CompanyAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).FirstOrDefaultAsync(cancellationToken) ?? "";

		public static string Total(decimal amount) => $"Total ${amount.ToString("N2", System.Globalization.CultureInfo.InvariantCulture)}";
	}
}
