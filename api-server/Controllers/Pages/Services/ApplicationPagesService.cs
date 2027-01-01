using System.Text;
using System.Text.RegularExpressions;
using api_server.Controllers.Menu.Services;
using api_server.Controllers.Pages.Dto;
using db_model.AppStructure;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.Pages.Services
{
	public enum PagesOutcome
	{
		Done,
		NotFound,
		/// <summary>A path is empty, too long, repeated or has characters a file path of a page does not.</summary>
		InvalidPath,
		TooManyPaths,
		/// <summary>The list is empty: that would mark every page missing, so it is taken for a mistake (an older client does not send it).</summary>
		NoPages,
		/// <summary>A title or description that is too long, or a level that does not exist.</summary>
		InvalidFields,
	}

	public interface IApplicationPagesService
	{
		Task<IReadOnlyList<ApplicationPageDto>> ListAsync(short? clientApplicationId, CancellationToken cancellationToken);

		/// <summary>Makes the pages of the application the given list: unknown paths are added, known ones that were missing are restored, known ones not in the list are marked missing. A page whose file moved is the same page: one that is not in the list by its path but has the route of an unknown one ("a/b" became "a/b/index") gets that path.</summary>
		Task<(PagesOutcome Outcome, SyncPagesResultDto? Result)> SyncAsync(SyncPagesDto request, CancellationToken cancellationToken);

		Task<PagesOutcome> UpdateAsync(int pageId, UpdatePageDto request, CancellationToken cancellationToken);
	}

	public static class ApplicationPageRules
	{
		public const int MaxPaths = 5000;
		public const int MaxPathLength = 300;
		public const int MaxTitleLength = 100;
		public const int MaxDescriptionLength = 500;

		private static readonly Regex mAllowed = new(@"^[A-Za-z0-9_\-\.\[\]]+(/[A-Za-z0-9_\-\.\[\]]+)*$", RegexOptions.Compiled);

		public static bool IsValidPath(string? path) => !string.IsNullOrEmpty(path) && path.Length <= MaxPathLength && mAllowed.IsMatch(path);

		/// <summary>"sales/pipeline" gives SalesPipeline; "work-orders" gives WorkOrders. A trailing "index" is the folder's own page, so "sales/index" gives Sales.</summary>
		public static string ClassName(string path)
		{
			var words = SplitWords(path, dropIndex: true);
			if (words.Count == 0) words = SplitWords(path, dropIndex: false);
			return string.Concat(words.Select(Capitalize));
		}

		/// <summary>The words of the last path segment ("work-orders" gives "Work Orders"; for an index page the folder's name).</summary>
		public static string DefaultTitle(string path)
		{
			var segments = path.Split('/');
			var last = segments[^1];
			if (last == "index" && segments.Length > 1) last = segments[^2];
			return string.Join(' ', last.Split(['-', '_', '.'], StringSplitOptions.RemoveEmptyEntries).Select(Capitalize));
		}

		private static List<string> SplitWords(string path, bool dropIndex)
		{
			var segments = path.Split('/').ToList();
			if (dropIndex && segments.Count > 1 && segments[^1] == "index") segments.RemoveAt(segments.Count - 1);
			return segments.SelectMany(s => s.Split(['-', '_', '.', '[', ']'], StringSplitOptions.RemoveEmptyEntries)).ToList();
		}

		private static string Capitalize(string word) => word.Length == 0 ? word : new StringBuilder().Append(char.ToUpperInvariant(word[0])).Append(word, 1, word.Length - 1).ToString();
	}

	public sealed class ApplicationPagesService : IApplicationPagesService
	{
		public ApplicationPagesService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<IReadOnlyList<ApplicationPageDto>> ListAsync(short? clientApplicationId, CancellationToken cancellationToken)
		{
			var pages = await mRepository.GetQueryable<ApplicationPage>(p => clientApplicationId == null || p.ClientApplicationId == clientApplicationId)
				.AsNoTracking().OrderBy(p => p.Path).ToListAsync(cancellationToken);
			var used = await mRepository.GetQueryable<ApplicationMenuItem>(i => i.ApplicationPageId != null)
				.AsNoTracking().GroupBy(i => i.ApplicationPageId!.Value).Select(g => new { PageId = g.Key, Count = g.Count() })
				.ToDictionaryAsync(x => x.PageId, x => x.Count, cancellationToken);
			return pages.Select(p => new ApplicationPageDto
			{
				Id = p.Id,
				Path = p.Path,
				ClientApplicationId = p.ClientApplicationId,
				CodeClassName = p.CodeClassName,
				CodeComponentPath = p.CodeComponentPath,
				AliasPageId = p.AliasPageId,
				SyncState = p.CodeSyncState,
				Title = p.Title,
				Description = p.Description,
				IsNotForMenu = p.IsNotForMenu == true,
				UsedByMenuItems = used.GetValueOrDefault(p.Id),
				CompanyPermissionLevelId = p.CompanyPermissionLevelId,
			}).ToList();
		}

		public async Task<(PagesOutcome Outcome, SyncPagesResultDto? Result)> SyncAsync(SyncPagesDto request, CancellationToken cancellationToken)
		{
			var pages = request.Pages ?? [];
			if (pages.Count == 0) return (PagesOutcome.NoPages, null);
			if (pages.Count > ApplicationPageRules.MaxPaths) return (PagesOutcome.TooManyPaths, null);
			if (pages.Any(p => !ApplicationPageRules.IsValidPath(p.Path) || !ApplicationPageRules.IsValidPath(p.CodeComponentPath)) || pages.DistinctBy(p => p.Path, StringComparer.Ordinal).Count() != pages.Count) return (PagesOutcome.InvalidPath, null);

			var wanted = pages.ToDictionary(p => p.Path, p => p.CodeComponentPath, StringComparer.Ordinal);
			var known = await mRepository.GetQueryable<ApplicationPage>(p => p.ClientApplicationId == request.ClientApplicationId).ToListAsync(cancellationToken);
			var result = new SyncPagesResultDto { Added = 0, Moved = 0, NewlyMissing = 0, Restored = 0, Total = 0 };

			var unmatched = new List<ApplicationPage>();
			// An alias has no file: it is never missing, and a file at the same path does not replace it.
			foreach (var alias in known.Where(p => p.AliasPageId != null)) wanted.Remove(alias.Path);
			foreach (var page in known.Where(p => p.AliasPageId == null))
			{
				if (wanted.Remove(page.Path, out var file)) Found(page, page.Path, file);
				else unmatched.Add(page);
			}
			foreach (var page in unmatched.OrderBy(p => p.CodeSyncState == PageSyncState.Missing).ThenBy(p => p.Id))
			{
				var route = MenuTreeBuilder.PageUrl(page.Path);
				var movedTo = wanted.Keys.FirstOrDefault(p => MenuTreeBuilder.PageUrl(p) == route);
				if (movedTo != null && wanted.Remove(movedTo, out var file))
				{
					Found(page, movedTo, file);
				}
				else if (page.CodeSyncState != PageSyncState.Missing)
				{
					page.CodeSyncState = PageSyncState.Missing;
					result.NewlyMissing++;
				}
			}

			void Found(ApplicationPage page, string path, string file)
			{
				if (page.CodeSyncState != PageSyncState.Present) { page.CodeSyncState = PageSyncState.Present; result.Restored++; }
				if (page.Path == path && page.CodeComponentPath == file) return;
				page.Path = path;
				page.CodeComponentPath = file;
				result.Moved++;
			}

			foreach (var (path, file) in wanted.OrderBy(p => p.Key, StringComparer.Ordinal))
			{
				mRepository.Create(new ApplicationPage
				{
					ClientApplicationId = request.ClientApplicationId,
					Path = path,
					CodeClassName = ApplicationPageRules.ClassName(path),
					CodeComponentPath = file,
					CodeSyncState = PageSyncState.Present,
					Title = ApplicationPageRules.DefaultTitle(path),
				});
				result.Added++;
			}

			await mRepository.SaveAsync(cancellationToken);
			result.Total = known.Count + result.Added;
			return (PagesOutcome.Done, result);
		}

		public async Task<PagesOutcome> UpdateAsync(int pageId, UpdatePageDto request, CancellationToken cancellationToken)
		{
			var page = await mRepository.GetQueryable<ApplicationPage>(p => p.Id == pageId).SingleOrDefaultAsync(cancellationToken);
			if (page == null) return PagesOutcome.NotFound;

			var title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
			var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
			if (title?.Length > ApplicationPageRules.MaxTitleLength || description?.Length > ApplicationPageRules.MaxDescriptionLength) return PagesOutcome.InvalidFields;
			if (request.CompanyPermissionLevelId is short level && !CompanyLevelRules.IsValidLevel(level)) return PagesOutcome.InvalidFields;

			page.Title = title;
			page.Description = description;
			page.IsNotForMenu = request.IsNotForMenu;
			// 3 (account) is the lowest level there is, so it restricts nothing: stored as no level.
			page.CompanyPermissionLevelId = request.CompanyPermissionLevelId == db_model.Companies.refs.CompanyPermissionLevel.Account ? null : request.CompanyPermissionLevelId;
			await mRepository.SaveAsync(cancellationToken);
			return PagesOutcome.Done;
		}

		private readonly IRepository mRepository;
	}
}
