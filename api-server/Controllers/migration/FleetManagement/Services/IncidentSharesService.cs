using System.Text;
using api_server.Controllers.Join;
using db_model.FleetManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_contracts;
using exs.notifications_model.Outbox;
using exs.notifications_service.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.FleetManagement
{
	public enum IncidentShareOutcome
	{
		Done,
		IncidentNotFound,
		/// <summary>A chosen department has no email address.</summary>
		DepartmentWithoutEmail,
		/// <summary>The email transport is off, or there is no address of the portal for the link.</summary>
		EmailNotAvailable,
	}

	public interface IIncidentSharesService
	{
		/// <summary>Copies what the outbox knows to the company's unfinished shares (of one incident, or of all).</summary>
		Task RefreshAsync(int companyId, int? incidentId, CancellationToken cancellationToken);
		/// <summary>Always every department.</summary>
		Task<List<IncidentDepartmentDto>> DepartmentsAsync(int companyId, CancellationToken cancellationToken);
		Task<List<IncidentDepartmentDto>> SaveDepartmentsAsync(int companyId, IncidentDepartmentsPatchDto request, CancellationToken cancellationToken);
		/// <summary>One email to each chosen department: all are stored with their emails, or nothing.</summary>
		Task<IncidentShareOutcome> ShareAsync(int companyId, int userId, int incidentId, IncidentShareCreateDto request, string? portalOrigin, CancellationToken cancellationToken);
	}

	public sealed class IncidentSharesService : IIncidentSharesService
	{
		public IncidentSharesService(IRepository repository, INotificationSender sender, IOptions<JoinOptions> portal, TimeProvider time, ILogger<IncidentSharesService> logger, api_server.OrgAccess.IOrgAccessService access)
		{
			mAccess = access;
			mRepository = repository;
			mSender = sender;
			mPortal = portal.Value;
			mTime = time;
			mLogger = logger;
		}

		public async Task RefreshAsync(int companyId, int? incidentId, CancellationToken cancellationToken)
		{
			var incidents = mRepository.GetQueryable<FleetIncident>(i => i.CompanyId == companyId).AsNoTracking();
			if (incidentId is { } one) incidents = incidents.Where(i => i.Id == one);
			var unfinished = await (from s in mRepository.GetQueryable<FleetIncidentShare>(s => s.StatusId == IncidentShareStatus.Sending || s.StatusId == IncidentShareStatus.Accepted).AsNoTracking()
				join i in incidents on s.IncidentId equals i.Id
				select new { s.Id, s.StatusId, s.EmailRef }).ToListAsync(cancellationToken);
			if (unfinished.Count == 0) return;

			var refs = unfinished.Select(s => (string?)s.EmailRef.ToString()).ToList();
			var mails = await mRepository.GetQueryable<OutboxMessage>(o => o.Channel == Channels.Email && refs.Contains(o.Ref)).AsNoTracking()
				.Select(o => new { o.Ref, o.State, o.ResultStatus, o.ErrorKind }).ToListAsync(cancellationToken);
			var byRef = mails.ToDictionary(m => m.Ref!);

			foreach (var share in unfinished)
			{
				short status;
				string? problem = null;
				if (!byRef.TryGetValue(share.EmailRef.ToString(), out var mail))
				{
					// Finished rows are pruned after a while. What was accepted stays so.
					if (share.StatusId == IncidentShareStatus.Accepted) continue;
					(status, problem) = (IncidentShareStatus.Failed, "The result is not known.");
				}
				else
				{
					// Only plain reasons: the mail server's text may hold an address.
					(status, problem) = mail.State switch
					{
						OutboxState.Pending => (IncidentShareStatus.Sending, (string?)null),
						OutboxState.Submitted => (IncidentShareStatus.Accepted, null),
						OutboxState.Completed when mail.ResultStatus == ResultStatuses.Sent => (IncidentShareStatus.Sent, null),
						OutboxState.Completed when mail.ErrorKind == ErrorKinds.DestinationInvalid => (IncidentShareStatus.Failed, "The address does not accept email."),
						OutboxState.Rejected => (IncidentShareStatus.Failed, "The email service refused the message."),
						OutboxState.Expired => (IncidentShareStatus.Failed, "The message could not be sent in time."),
						_ => (IncidentShareStatus.Failed, "The email could not be delivered."),
					};
				}
				if (status == share.StatusId) continue;
				// Only from the state that was read, so two requests cannot set it back.
				await mRepository.GetQueryable<FleetIncidentShare>(s => s.Id == share.Id && s.StatusId == share.StatusId)
					.ExecuteUpdateAsync(set => set.SetProperty(s => s.StatusId, status).SetProperty(s => s.Problem, problem), cancellationToken);
			}
		}

		public async Task<List<IncidentDepartmentDto>> DepartmentsAsync(int companyId, CancellationToken cancellationToken)
		{
			var rows = await mRepository.GetQueryable<FleetIncidentDepartment>(d => d.CompanyId == companyId).AsNoTracking().ToDictionaryAsync(d => d.DepartmentId, cancellationToken);
			return Enumerable.Range(1, IncidentDepartment.Max).Select(i => (short)i)
				.Select(id => new IncidentDepartmentDto { DepartmentId = id, ContactName = rows.GetValueOrDefault(id)?.ContactName, Email = rows.GetValueOrDefault(id)?.Email })
				.ToList();
		}

		public async Task<List<IncidentDepartmentDto>> SaveDepartmentsAsync(int companyId, IncidentDepartmentsPatchDto request, CancellationToken cancellationToken)
		{
			foreach (var d in request.Departments!.OrderBy(d => d.DepartmentId))
			{
				var name = IncidentRules.Line(d.ContactName);
				var email = WorkOrderRules.Text(d.Email);
				// An upsert, so two people saving the first contact of a department do not collide.
				await mRepository.DbContext.Database.ExecuteSqlAsync($"""
					INSERT INTO fleet_incident_department ("CompanyId", "DepartmentId", "ContactName", "Email")
					VALUES ({companyId}, {d.DepartmentId}, {name}, {email})
					ON CONFLICT ("CompanyId", "DepartmentId") DO UPDATE SET "ContactName" = EXCLUDED."ContactName", "Email" = EXCLUDED."Email"
					""", cancellationToken);
			}
			return await DepartmentsAsync(companyId, cancellationToken);
		}

		public async Task<IncidentShareOutcome> ShareAsync(int companyId, int userId, int incidentId, IncidentShareCreateDto request, string? portalOrigin, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var incident = await IncidentReach.Seen(mAccess, reach, mRepository.GetQueryable<FleetIncident>(i => i.Id == incidentId && i.CompanyId == companyId)).AsNoTracking()
				.Select(i => new { i.Code, i.TypeId, i.SeverityId }).SingleOrDefaultAsync(cancellationToken);
			if (incident == null) return IncidentShareOutcome.IncidentNotFound;

			var ids = request.DepartmentIds!.Distinct().Order().ToList();
			var departments = (await DepartmentsAsync(companyId, cancellationToken)).Where(d => ids.Contains(d.DepartmentId)).ToList();
			if (departments.Any(d => d.Email == null)) return IncidentShareOutcome.DepartmentWithoutEmail;

			var baseUrl = (string.IsNullOrWhiteSpace(mPortal.PortalBaseUrl) ? portalOrigin : mPortal.PortalBaseUrl)?.TrimEnd('/');
			if (string.IsNullOrWhiteSpace(baseUrl)) return IncidentShareOutcome.EmailNotAvailable;

			var displayName = await mRepository.GetQueryable<User>(u => u.Id == userId).AsNoTracking().Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken);
			var sender = IncidentRules.Line(displayName) ?? "A colleague";
			var note = WorkOrderRules.Text(request.Note)?.ReplaceLineEndings("\n");
			var now = mTime.GetUtcNow().UtcDateTime;

			try
			{
				foreach (var department in departments)
				{
					var emailRef = Guid.NewGuid();
					mSender.CreateEmail(mRepository, new EmailMessage
					{
						To = department.Email!,
						ToName = department.ContactName,
						Subject = $"Incident {incident.Code}: follow-up requested",
						Text = Text(sender, department.DepartmentId, incident.Code, incident.TypeId, incident.SeverityId, note, $"{baseUrl}/fleet-management/incidents?open={incidentId}"),
						Ref = emailRef.ToString(),
					});
					mRepository.Create(new FleetIncidentShare
					{
						IncidentId = incidentId, DepartmentId = department.DepartmentId, ContactName = department.ContactName, Email = department.Email!, Note = note,
						SharedByUserId = userId, SharedDate = now, StatusId = IncidentShareStatus.Sending, EmailRef = emailRef,
					});
				}
			}
			// Only around the emails: a failed save is not "email is not available".
			catch (InvalidOperationException e)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				mLogger.LogWarning(e, "Incident {IncidentId} could not be shared: email is not available", incidentId);
				return IncidentShareOutcome.EmailNotAvailable;
			}
			// One save: the shares and their emails.
			await mRepository.SaveAsync(cancellationToken);
			mLogger.LogInformation("Incident {IncidentId} was shared with {Count} departments", incidentId, departments.Count);
			return IncidentShareOutcome.Done;
		}

		// Nothing else goes in: no summary, place, asset, people or description.
		private static string Text(string sender, short departmentId, string code, short typeId, short severityId, string? note, string link)
		{
			var text = new StringBuilder();
			text.Append(sender).Append(" shared an incident with ").Append(IncidentDepartment.Names[departmentId - 1]).Append(" for follow-up.\n\n");
			text.Append("Incident: ").Append(code).Append('\n');
			text.Append("Type: ").Append(IncidentType.Names[typeId - 1]).Append('\n');
			text.Append("Severity: ").Append(IncidentSeverity.Names[severityId - 1]).Append("\n\n");
			if (note != null) text.Append("Note:\n").Append(note).Append("\n\n");
			text.Append("Open the incident: ").Append(link).Append('\n');
			return text.ToString();
		}

		private readonly IRepository mRepository;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
		private readonly INotificationSender mSender;
		private readonly JoinOptions mPortal;
		private readonly TimeProvider mTime;
		private readonly ILogger<IncidentSharesService> mLogger;
	}
}
