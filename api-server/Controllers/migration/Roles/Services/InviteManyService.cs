using api_server.Controllers.Join.Dto;
using api_server.Controllers.Join.Services;
using exs.Database.Commons.Interfaces;

namespace api_server.RoleGuards
{
	public interface IInviteManyService
	{
		/// <summary>One invitation per address, each through <see cref="ICompanyJoinService.InviteAsync"/>. A role or group the company cannot use refuses the whole request.</summary>
		Task<(JoinOutcome Outcome, InviteManyResultDto? Result)> InviteAsync(int companyId, int userId, InviteManyDto request, string? portalBaseUrl, CancellationToken cancellationToken);
	}

	public sealed class InviteManyService(ICompanyJoinService join, IRepository repository, ILogger<InviteManyService> logger) : IInviteManyService
	{
		public async Task<(JoinOutcome Outcome, InviteManyResultDto? Result)> InviteAsync(int companyId, int userId, InviteManyDto request, string? portalBaseUrl, CancellationToken cancellationToken)
		{
			var items = new List<InviteManyItemDto>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var raw in request.Emails)
			{
				var email = (raw ?? "").Trim();
				if (!seen.Add(email))
				{
					items.Add(new InviteManyItemDto { Email = email, Result = "Twice" });
					continue;
				}

				// Each address on its own: what one leaves behind is not saved with the next.
				repository.DbContext.ChangeTracker.Clear();
				try
				{
					var one = new InviteUserDto
					{
						Email = email,
						PermissionRoleId = request.PermissionRoleId,
						GroupId = request.GroupId,
						Message = request.Message,
						RequireAdminApproval = request.RequireAdminApproval,
						ValidDays = request.ValidDays,
					};
					var (outcome, sent) = await join.InviteAsync(companyId, userId, one, portalBaseUrl, cancellationToken);
					if (outcome is JoinOutcome.RoleNotAllowed or JoinOutcome.GroupNotAllowed) return (outcome, null);
					items.Add(outcome switch
					{
						JoinOutcome.Done => new InviteManyItemDto { Email = email, Result = "Invited", EmailState = sent!.EmailState, JoinCode = sent.JoinCode },
						JoinOutcome.InvalidEmail => new InviteManyItemDto { Email = email, Result = "InvalidEmail" },
						JoinOutcome.AlreadyMember => new InviteManyItemDto { Email = email, Result = "AlreadyMember" },
						_ => new InviteManyItemDto { Email = email, Result = "Failed" },
					});
				}
				catch (Exception ex) when (ex is not OperationCanceledException)
				{
					// The address does not go to the log.
					logger.LogError(ex, "Invitation {Position} of a list could not be made for company {CompanyId}", items.Count + 1, companyId);
					items.Add(new InviteManyItemDto { Email = email, Result = "Failed" });
				}
			}
			return (JoinOutcome.Done, new InviteManyResultDto { Items = items });
		}
	}
}
