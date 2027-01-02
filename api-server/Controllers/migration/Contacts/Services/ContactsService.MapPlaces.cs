using api_server.CompanyMap;
using db_model.Companies;
using db_model.Contacts;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.Contacts.Services
{
	/// <summary>The companies of Contacts as places on the company map, with the visibility of the Companies page.</summary>
	public interface ICompanyMapPlacesService
	{
		/// <summary>One row per Active company the caller sees that has an address, own company left out, by name.</summary>
		Task<List<MapCustomerLocationDto>> CustomerPlacesAsync(int ownerCompanyId, int userId, int take, CancellationToken cancellationToken);
		/// <summary>Those of the locations that belong to an Active company the caller sees.</summary>
		Task<List<CompanyLocation>> VisibleLocationsAsync(int ownerCompanyId, int userId, IReadOnlyCollection<int> locationIds, CancellationToken cancellationToken);
	}

	public sealed partial class ContactsService : ICompanyMapPlacesService
	{
		public async Task<List<MapCustomerLocationDto>> CustomerPlacesAsync(int ownerCompanyId, int userId, int take, CancellationToken cancellationToken)
		{
			var locations = mRepository.GetQueryable<CompanyLocation>();
			var companies = await VisibleCompanyRows(ownerCompanyId, userId)
				.Where(r => r.StatusId == CompanyStatus.Active && locations.Any(l => l.CompanyId == r.Id))
				.OrderBy(r => r.Name).ThenBy(r => r.Id).Take(take)
				.Select(r => new { r.Id, r.Name, r.TypeId })
				.ToListAsync(cancellationToken);
			var ids = companies.Select(c => c.Id).ToList();
			var infos = await mRepository.GetQueryable<CompanyInfo>(i => ids.Contains(i.CompanyId)).AsNoTracking()
				.Select(i => new { i.CompanyId, i.MainPhone, i.Website }).ToDictionaryAsync(i => i.CompanyId, cancellationToken);
			var chosen = (await mRepository.GetQueryable<CompanyLocation>(l => ids.Contains(l.CompanyId)).AsNoTracking().ToListAsync(cancellationToken))
				.GroupBy(l => l.CompanyId)
				.ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.IsBilling).ThenBy(l => l.Id).First());

			return companies.Where(c => chosen.ContainsKey(c.Id)).Select(c =>
			{
				var l = chosen[c.Id];
				var info = infos.GetValueOrDefault(c.Id);
				var located = l.Latitude != null && l.Longitude != null;
				return new MapCustomerLocationDto
				{
					CompanyId = c.Id, Name = c.Name, TypeId = c.TypeId, MainPhone = info?.MainPhone, Website = info?.Website,
					LocationId = l.Id, Street = l.Street, City = l.City, State = l.State, Zip = l.Zip,
					Latitude = located ? l.Latitude : null, Longitude = located ? l.Longitude : null,
				};
			}).ToList();
		}

		public async Task<List<CompanyLocation>> VisibleLocationsAsync(int ownerCompanyId, int userId, IReadOnlyCollection<int> locationIds, CancellationToken cancellationToken)
		{
			var visible = VisibleCompanyRows(ownerCompanyId, userId).Where(r => r.StatusId == CompanyStatus.Active).Select(r => r.Id);
			return await mRepository.GetQueryable<CompanyLocation>(l => locationIds.Contains(l.Id) && visible.Contains(l.CompanyId)).AsNoTracking()
				.OrderBy(l => l.Id).ToListAsync(cancellationToken);
		}
	}
}
