using db_model.Companies;
using db_model.CompanyManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.CompanyManagement
{
	public interface IKpiStandardsService
	{
		/// <summary>The company's rows in Id order, rows whose key left the catalog included. Empty for the public company.</summary>
		Task<List<KpiStandardDto>> ListAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>NoCompany, Invalid (field KpiKey, Unit, NumberValue or TimeValue: the catalog checks) or KpiAlreadyAdded (field KpiKey) on failure.</summary>
		Task<CompanyManagementResult<KpiStandardDto>> CreateAsync(int companyId, KpiStandardCreateDto request, CancellationToken cancellationToken);

		/// <summary>NoCompany, KpiStandardNotFound (also a row whose key left the catalog), Invalid (Unit, NumberValue, TimeValue judged on the row's KPI) or KpiStandardChanged on failure. An empty body writes nothing.</summary>
		Task<CompanyManagementResult<KpiStandardDto>> PatchAsync(int companyId, int id, KpiStandardPatchDto request, CancellationToken cancellationToken);

		/// <summary>NoCompany or KpiStandardNotFound. A row whose key left the catalog is deleted too (the catalog is not read).</summary>
		Task<CompanyManagementOutcome> DeleteAsync(int companyId, int id, CancellationToken cancellationToken);

		/// <summary>Clear all: every row of the company, orphan rows included. An empty list is fine. NoCompany for the public company.</summary>
		Task<CompanyManagementOutcome> ClearAsync(int companyId, CancellationToken cancellationToken);
	}

	/// <summary>The company's KPI targets. The catalog (keys, units, kinds, default goals) is code; the database keeps one row per KPI per company.</summary>
	public sealed class KpiStandardsService : IKpiStandardsService
	{
		public KpiStandardsService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		public async Task<List<KpiStandardDto>> ListAsync(int companyId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return [];
			var rows = await mRepository.GetQueryable<KpiStandard>(s => s.CompanyId == companyId).AsNoTracking().OrderBy(s => s.Id).ToListAsync(cancellationToken);
			return rows.Select(KpiRules.ToDto).ToList();
		}

		public async Task<CompanyManagementResult<KpiStandardDto>> CreateAsync(int companyId, KpiStandardCreateDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementResult<KpiStandardDto>.Fail(CompanyManagementOutcome.NoCompany);
			var kpi = KpiCatalog.Find(request.KpiKey);
			if (kpi == null) return CompanyManagementResult<KpiStandardDto>.Invalid("KpiKey", "There is no such KPI.");
			var unit = request.Unit ?? kpi.Units[0];
			if (KpiRules.CheckUnitOf(kpi, unit) is { } unitProblem) return CompanyManagementResult<KpiStandardDto>.Invalid(unitProblem.Field, unitProblem.Message);
			if (KpiRules.CheckKind(kpi, request.NumberValue, request.TimeValue) is { } kindProblem) return CompanyManagementResult<KpiStandardDto>.Invalid(kindProblem.Field, kindProblem.Message);

			var row = new KpiStandard
			{
				CompanyId = companyId,
				KpiKey = kpi.Key,
				Unit = unit,
				GoalId = request.GoalId ?? kpi.DefaultGoalId,
				NumberValue = request.NumberValue,
				TimeValue = request.TimeValue != null && KpiRules.TryParseTime(request.TimeValue, out var time) ? time : null,
				CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			mRepository.Create(row);
			try
			{
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && KpiRules.MapConstraint(pg) is { } mapped)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return CompanyManagementResult<KpiStandardDto>.Fail(mapped);
			}
			return CompanyManagementResult<KpiStandardDto>.Ok(KpiRules.ToDto(row));
		}

		public async Task<CompanyManagementResult<KpiStandardDto>> PatchAsync(int companyId, int id, KpiStandardPatchDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementResult<KpiStandardDto>.Fail(CompanyManagementOutcome.NoCompany);
			var row = await mRepository.GetQueryable<KpiStandard>(s => s.Id == id && s.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
			var kpi = row == null ? null : KpiCatalog.Find(row.KpiKey);
			// A row whose key left the catalog cannot be judged, so it is "not found" here (it can still be deleted).
			if (row == null || kpi == null) return CompanyManagementResult<KpiStandardDto>.Fail(CompanyManagementOutcome.KpiStandardNotFound);

			if (request.Unit.IsSet && KpiRules.CheckUnitOf(kpi, request.Unit.Value!) is { } unitProblem) return CompanyManagementResult<KpiStandardDto>.Invalid(unitProblem.Field, unitProblem.Message);
			var number = request.NumberValue.IsSet ? request.NumberValue.Value : null;
			var time = request.TimeValue.IsSet ? request.TimeValue.Value : null;
			if (KpiRules.CheckKind(kpi, number, time) is { } kindProblem) return CompanyManagementResult<KpiStandardDto>.Invalid(kindProblem.Field, kindProblem.Message);

			// A value equal to the stored one is not a change, so EF issues no UPDATE (nothing is written for an empty or no-op body).
			if (request.Unit.IsSet) row.Unit = request.Unit.Value!;
			if (request.GoalId.IsSet) row.GoalId = request.GoalId.Value!.Value;
			if (request.NumberValue.IsSet) row.NumberValue = request.NumberValue.Value;
			if (request.TimeValue.IsSet) row.TimeValue = time != null && KpiRules.TryParseTime(time, out var parsed) ? parsed : null;
			try
			{
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return CompanyManagementResult<KpiStandardDto>.Fail(CompanyManagementOutcome.KpiStandardChanged);
			}
			return CompanyManagementResult<KpiStandardDto>.Ok(KpiRules.ToDto(row));
		}

		public async Task<CompanyManagementOutcome> DeleteAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementOutcome.NoCompany;
			var deleted = await mRepository.GetQueryable<KpiStandard>(s => s.Id == id && s.CompanyId == companyId).ExecuteDeleteAsync(cancellationToken);
			return deleted == 0 ? CompanyManagementOutcome.KpiStandardNotFound : CompanyManagementOutcome.Done;
		}

		public async Task<CompanyManagementOutcome> ClearAsync(int companyId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementOutcome.NoCompany;
			await mRepository.GetQueryable<KpiStandard>(s => s.CompanyId == companyId).ExecuteDeleteAsync(cancellationToken);
			return CompanyManagementOutcome.Done;
		}

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
