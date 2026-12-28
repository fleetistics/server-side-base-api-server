using api_server.Auth;
using api_server.core;
using db_model.Companies;
using db_model.Companies.refs;
using exs.Database.Commons.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace api_server.SupportCases
{
	/// <summary>
	/// The rule of the operator's accounts page: only a caller whose company has level SiteOwner, read from the database; everyone else gets 403
	/// <c>NotSiteOwner</c>. Put on the controller, so it holds for every endpoint. A resource filter: it answers before the request is even bound.
	/// </summary>
	public sealed class SiteOwnerOnlyFilter : IAsyncResourceFilter
	{
		public SiteOwnerOnlyFilter(IRepository repository, string message)
		{
			mMessage = message;
			mRepository = repository;
		}

		public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
		{
			var claim = context.HttpContext.User.FindFirst(TokenService.CompanyIdClaim)?.Value;
			var allowed = int.TryParse(claim, out var companyId) && await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking()
				.Select(c => c.PermissionLevelId).FirstOrDefaultAsync(context.HttpContext.RequestAborted) == CompanyPermissionLevel.SiteOwner;
			if (allowed)
			{
				await next();
				return;
			}
			var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
			var problem = factory.CreateProblemDetails(context.HttpContext, StatusCodes.Status403Forbidden, detail: mMessage);
			problem.Extensions[ProblemCodes.Key] = "NotSiteOwner";
			context.Result = new ObjectResult(problem) { StatusCode = StatusCodes.Status403Forbidden };
		}

		private readonly IRepository mRepository;
		private readonly string mMessage;
	}
}
