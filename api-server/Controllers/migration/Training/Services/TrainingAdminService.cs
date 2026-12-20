using System.Globalization;
using api_server.Controllers.Menu.Services;
using db_model.AppStructure;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Training;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Training
{
	public interface ITrainingAdminService
	{
		/// <summary>Every feedback report of every company, open ones first. <c>SiteOwnerOnly</c> for anyone else.</summary>
		Task<TrainingResult<List<TrainingFeedbackDto>>> ListFeedbackAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>Changes the status and/or note of a report. Checks, in order: <c>SiteOwnerOnly</c>, <c>FeedbackNotFound</c>, <c>ValidationFailed</c>, <c>ConcurrencyConflict</c>.</summary>
		Task<TrainingResult<TrainingFeedbackDto>> UpdateFeedbackAsync(int companyId, int userId, int feedbackId, UpdateTrainingFeedbackDto request, CancellationToken cancellationToken);

		/// <summary>Runs the course checks and the self-tests. <c>SiteOwnerOnly</c> for anyone else.</summary>
		Task<TrainingResult<TrainingChecksResultDto>> RunChecksAsync(int companyId, RunTrainingChecksDto request, CancellationToken cancellationToken);
	}

	public sealed class TrainingAdminService : ITrainingAdminService
	{
		/// <summary>The standard portal menu: the template the courses are checked against.</summary>
		private const int TemplateMenuId = 1;

		public TrainingAdminService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		public async Task<TrainingResult<List<TrainingFeedbackDto>>> ListFeedbackAsync(int companyId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(companyId, cancellationToken)) return TrainingResult<List<TrainingFeedbackDto>>.Fail(TrainingOutcome.SiteOwnerOnly);
			var rows = await mRepository.GetQueryable<TrainingFeedback>().AsNoTracking().ToListAsync(cancellationToken);
			var companies = await Names(rows.Select(r => r.CompanyId).Distinct().ToList(), cancellationToken);
			var users = await UserNames(rows.Select(r => r.UserId).Distinct().ToList(), cancellationToken);
			var ordered = rows.OrderBy(r => TrainingFeedbackStatus.IsOpen(r.Status) ? 0 : 1).ThenBy(r => Array.IndexOf(TrainingFeedbackStatus.All, r.Status)).ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id);
			return TrainingResult<List<TrainingFeedbackDto>>.Ok(ordered.Select(r => ToDto(r, companies, users)).ToList());
		}

		public async Task<TrainingResult<TrainingFeedbackDto>> UpdateFeedbackAsync(int companyId, int userId, int feedbackId, UpdateTrainingFeedbackDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(companyId, cancellationToken)) return TrainingResult<TrainingFeedbackDto>.Fail(TrainingOutcome.SiteOwnerOnly);
			var db = mRepository.DbContext;
			db.ChangeTracker.Clear();
			var row = await mRepository.GetQueryable<TrainingFeedback>(f => f.Id == feedbackId).FirstOrDefaultAsync(cancellationToken);
			if (row == null) return TrainingResult<TrainingFeedbackDto>.Fail(TrainingOutcome.FeedbackNotFound);

			var errors = new Dictionary<string, string[]>();
			var status = request.Status?.Trim();
			if (status != null && !TrainingFeedbackStatus.All.Contains(status)) errors["Status"] = ["Status must be new, in_progress, fixed or wont_fix."];
			var note = request.AdminNote?.Trim();
			if (note is { Length: > TrainingLimits.AdminNoteMax }) errors["AdminNote"] = [$"The note can be at most {TrainingLimits.AdminNoteMax} characters."];
			if (status == null && note == null) errors["Status"] = ["Send a status or a note."];
			if (!long.TryParse(request.Version, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)) errors["Version"] = ["Send the Version you last read."];
			if (errors.Count > 0) return TrainingResult<TrainingFeedbackDto>.Fail(TrainingOutcome.ValidationFailed, errors);

			if (ticks != DateTime.SpecifyKind(row.LatestUpdate, DateTimeKind.Utc).Ticks) return TrainingResult<TrainingFeedbackDto>.Fail(TrainingOutcome.ConcurrencyConflict);
			// The version read is the token the UPDATE is checked against: a save over a newer row throws.
			db.Entry(row).Property(f => f.LatestUpdate).OriginalValue = new DateTime(ticks, DateTimeKind.Utc);
			if (status != null) row.Status = status;
			if (note != null) row.AdminNote = note.Length == 0 ? null : note;
			row.UpdatedAt = mTime.GetUtcNow().UtcDateTime;
			row.UpdatedByUserId = userId;
			try { await mRepository.SaveAsync(cancellationToken); }
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return TrainingResult<TrainingFeedbackDto>.Fail(TrainingOutcome.ConcurrencyConflict);
			}
			db.ChangeTracker.Clear();
			var saved = await mRepository.GetQueryable<TrainingFeedback>(f => f.Id == feedbackId).AsNoTracking().FirstAsync(cancellationToken);
			return TrainingResult<TrainingFeedbackDto>.Ok(ToDto(saved, await Names([saved.CompanyId], cancellationToken), await UserNames([saved.UserId], cancellationToken)));
		}

		public async Task<TrainingResult<TrainingChecksResultDto>> RunChecksAsync(int companyId, RunTrainingChecksDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(companyId, cancellationToken)) return TrainingResult<TrainingChecksResultDto>.Fail(TrainingOutcome.SiteOwnerOnly);
			var menuRoutes = await TemplateMenuRoutesAsync(cancellationToken);
			var checks = TrainingCourseChecks.RunCatalogChecks(TrainingCourseCatalog.Courses, menuRoutes, TrainingCourseCatalog.CoverageExclusions, TrainingCourseCatalog.AdminOnlyRoots, request.Hooks, request.Routes);
			checks.AddRange(TrainingCourseChecks.RunSelfTests());
			return TrainingResult<TrainingChecksResultDto>.Ok(new TrainingChecksResultDto
			{
				RanAt = mTime.GetUtcNow().UtcDateTime, Passed = checks.Count(c => c.Passed), Failed = checks.Count(c => !c.Passed), FileCount = request.FileCount,
				Checks = checks.Select(c => new TrainingCheckDto { Name = c.Name, Passed = c.Passed, Problems = c.Problems }).ToList(),
			});
		}

		/// <summary>The routes of the standard menu: a linked page's route, else the item's own path. Groups with neither are not screens.</summary>
		private async Task<HashSet<string>> TemplateMenuRoutesAsync(CancellationToken cancellationToken)
		{
			var rows = await (
				from i in mRepository.GetQueryable<ApplicationMenuItem>(i => i.MenuId == TemplateMenuId).AsNoTracking()
				join p0 in mRepository.GetQueryable<ApplicationPage>().AsNoTracking() on i.ApplicationPageId equals p0.Id into pages
				from p in pages.DefaultIfEmpty()
				select new { i.Path, PagePath = p != null ? p.Path : null }).ToListAsync(cancellationToken);
			return rows.Select(r => r.PagePath != null ? MenuTreeBuilder.PageUrl(r.PagePath) : r.Path).Where(p => !string.IsNullOrEmpty(p) && p.StartsWith('/')).Select(p => p!).ToHashSet();
		}

		private async Task<bool> IsSiteOwnerAsync(int companyId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken) == CompanyPermissionLevel.SiteOwner;

		private async Task<Dictionary<int, string>> Names(List<int> companyIds, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<Company>(c => companyIds.Contains(c.Id)).AsNoTracking().Select(c => new { c.Id, c.Name }).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

		private async Task<Dictionary<int, string>> UserNames(List<int> userIds, CancellationToken cancellationToken)
		{
			var rows = await mRepository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking().Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName }).ToListAsync(cancellationToken);
			return rows.ToDictionary(u => u.Id, u => TrainingMembers.NameOf(u.DisplayName, u.FirstName, u.LastName));
		}

		private static TrainingFeedbackDto ToDto(TrainingFeedback r, IReadOnlyDictionary<int, string> companies, IReadOnlyDictionary<int, string> users)
		{
			var course = TrainingCourseCatalog.Find(r.CourseId);
			return new TrainingFeedbackDto
			{
				Id = r.Id, CompanyId = r.CompanyId, CompanyName = companies.GetValueOrDefault(r.CompanyId) ?? "", UserId = r.UserId, PersonName = users.GetValueOrDefault(r.UserId) ?? "",
				CourseId = r.CourseId, CourseTitle = course?.Title ?? r.CourseId, CourseVersion = r.CourseVersion, SlideId = r.SlideId, SlideTitle = course?.Slides.FirstOrDefault(s => s.Id == r.SlideId)?.Title ?? r.SlideId,
				Kind = r.Kind, Message = r.Message, Status = r.Status, AdminNote = r.AdminNote, CreatedAt = r.CreatedAt, UpdatedAt = r.UpdatedAt,
				Version = DateTime.SpecifyKind(r.LatestUpdate, DateTimeKind.Utc).Ticks.ToString(CultureInfo.InvariantCulture),
			};
		}

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
