using api_server.CompanySettings;
using db_model.Jobs;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	public static class JobDefaults
	{
		/// <summary>The company's default visit length in minutes; <see cref="JobLimits.DefaultMinutes"/> when it set none.</summary>
		public static async Task<int> VisitMinutesAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			var stored = await repository.GetQueryable<UserSettings>(s => s.UserId == null && s.CompanyId == companyId && s.Name == CompanySettingNames.DefaultVisitMinutes
					&& s.ClientApplicationId == null && s.ClientDevicePlatformId == null && s.Value != null)
				.AsNoTracking().OrderBy(s => s.Id).Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
			return int.TryParse(stored, out var minutes) && minutes is 30 or 60 or 120 ? minutes : JobLimits.DefaultMinutes;
		}
	}

	public static class JobChecklists
	{
		public static JobChecklist Copy(ChecklistTemplate template, int jobId, int userId, DateTime now) => new()
		{
			CompanyId = template.CompanyId, JobId = jobId, TemplateId = template.Id, Name = template.Name, CreationDate = now, CreatedByUserId = userId,
			Items = template.Items.Select((text, i) => new JobChecklistItem { Position = i, Text = text }).ToList(),
		};

		/// <summary>Adds the "on every visit" checklists to a new customer job; saved with the caller's next save.</summary>
		public static async Task AddEveryVisitAsync(IRepository repository, int companyId, int jobId, int userId, DateTime now, CancellationToken cancellationToken)
		{
			var templates = await repository.GetQueryable<ChecklistTemplate>(t => t.CompanyId == companyId && !t.IsArchived && t.AppliesId == ChecklistApplies.EveryVisit)
				.AsNoTracking().OrderBy(t => t.Id).ToListAsync(cancellationToken);
			foreach (var template in templates) repository.Create(Copy(template, jobId, userId, now));
		}
	}
}
