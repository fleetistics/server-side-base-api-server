using api_server.Auth;
using api_server.core;
using db_model.Companies;
using db_model.Companies.refs;
using exs.Database.Commons.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace api_server.SignupReview
{
	/// <summary>Only a caller whose company has level SiteOwner, read from the database; everyone else gets 403 <c>NotSiteOwner</c> on every endpoint.</summary>
	public sealed class SignupReviewSiteOwnerFilter(IRepository repository) : IAsyncResourceFilter
	{
		public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
		{
			var claim = context.HttpContext.User.FindFirst(TokenService.CompanyIdClaim)?.Value;
			var allowed = int.TryParse(claim, out var companyId) && await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking()
				.Select(c => c.PermissionLevelId).FirstOrDefaultAsync(context.HttpContext.RequestAborted) == CompanyPermissionLevel.SiteOwner;
			if (allowed)
			{
				await next();
				return;
			}
			var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
			var problem = factory.CreateProblemDetails(context.HttpContext, StatusCodes.Status403Forbidden, detail: "Only the operator can review signups.");
			problem.Extensions[ProblemCodes.Key] = "NotSiteOwner";
			context.Result = new ObjectResult(problem) { StatusCode = StatusCodes.Status403Forbidden };
		}
	}
}
