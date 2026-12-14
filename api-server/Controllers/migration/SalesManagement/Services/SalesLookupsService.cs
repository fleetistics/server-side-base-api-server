using api_server.Controllers.Contacts.Dto;
using db_model.Companies;
using db_model.Contacts;
using db_model.SalesManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SalesManagement
{
	public interface ISalesLookupsService
	{
		/// <summary>The three reference lists of the Sales pages.</summary>
		Task<SalesLookupsDto> GetLookupsAsync(CancellationToken cancellationToken);

		/// <summary>The caller's visible Contacts companies (never the caller's own), in-pipeline first, then by name. Empty for the public company.</summary>
		Task<SalesCompanyPickerDto> SearchCompaniesAsync(int companyId, int userId, SalesCompanyQuery query, CancellationToken cancellationToken);
	}

	/// <summary>Reference lists and the company picker. Reads only; nothing runs outside a request.</summary>
	public sealed class SalesLookupsService : ISalesLookupsService
	{
		public SalesLookupsService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<SalesLookupsDto> GetLookupsAsync(CancellationToken cancellationToken)
		{
			var stages = await mRepository.GetQueryable<PipelineStage>().AsNoTracking().OrderBy(s => s.Id).Select(s => new PipelineStageDto { Id = s.Id, Name = s.Name, IsOpen = s.IsOpen }).ToListAsync(cancellationToken);
			var temperatures = await mRepository.GetQueryable<PipelineTemperature>().AsNoTracking().OrderBy(s => s.Id).Select(s => new LookupItemDto { Id = s.Id, Name = s.Name }).ToListAsync(cancellationToken);
			var oppStages = await mRepository.GetQueryable<OpportunityStage>().AsNoTracking().OrderBy(s => s.Id)
				.Select(s => new OpportunityStageDto { Id = s.Id, Name = s.Name, Probability = s.Probability, IsClosed = s.IsClosed, IsWon = s.IsWon }).ToListAsync(cancellationToken);
			return new SalesLookupsDto { Stages = stages, Temperatures = temperatures, OpportunityStages = oppStages };
		}

		public async Task<SalesCompanyPickerDto> SearchCompaniesAsync(int companyId, int userId, SalesCompanyQuery query, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return new SalesCompanyPickerDto { Items = [], HasMore = false };
			var term = SalesRules.SearchTerm(query.Search);
			var locations = mRepository.GetQueryable<CompanyLocation>().AsNoTracking();
			var rows = from l in SalesVisibility.Links(mRepository, companyId, userId)
					   join c in mRepository.GetQueryable<Company>().AsNoTracking() on l.ContactCompanyId equals c.Id
					   join e in mRepository.GetQueryable<PipelineEntry>(e => e.OwnerCompanyId == companyId).AsNoTracking() on c.Id equals e.CompanyId into entries
					   from e in entries.DefaultIfEmpty()
					   select new
					   {
						   c.Id,
						   c.Name,
						   City = locations.Where(x => x.CompanyId == c.Id && x.IsJobSite).OrderBy(x => x.Id).Select(x => x.City).FirstOrDefault(),
						   InPipeline = e != null,
						   StageId = e == null ? (short?)null : e.StageId,
					   };
			if (query.NotInPipeline) rows = rows.Where(r => !r.InPipeline);
			if (term != null) rows = rows.Where(r => EF.Functions.Collate(r.Name, "default").ToLower().Contains(term));
			var page = await rows.OrderByDescending(r => r.InPipeline).ThenBy(r => r.Name).ThenBy(r => r.Id).Take(query.Limit + 1).ToListAsync(cancellationToken);
			return new SalesCompanyPickerDto
			{
				Items = page.Take(query.Limit).Select(r => new SalesCompanyDto { Id = r.Id, Name = r.Name, City = r.City, InPipeline = r.InPipeline, StageId = r.StageId }).ToList(),
				HasMore = page.Count > query.Limit,
			};
		}

		private readonly IRepository mRepository;
	}
}
