using db_model.Companies;
using api_server.OrgAccess;
using api_server.OrgAssets;
using db_model.OrgStructure;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.OrgStructure
{
	public enum OrgAssignmentOutcome
	{
		Done,
		/// <summary>No such unit in the caller's company. 404 <c>OrgUnitNotFound</c>.</summary>
		UnitNotFound,
		/// <summary>New assignments only go on active units. 400 <c>OrgUnitInactive</c>, field OrgUnitId.</summary>
		UnitInactive,
		/// <summary>The user is not an active member of the company. 400, field UserId.</summary>
		UserNotMember,
		/// <summary>An admin role must sit at its own level. 400, field OrgUnitId.</summary>
		RoleLevelMismatch,
		/// <summary>The user already has this role at this unit. 409.</summary>
		AssignmentExists,
		/// <summary>No such assignment in the caller's company. 404.</summary>
		AssignmentNotFound,
		/// <summary>The company's only System Admin row. 409.</summary>
		LastSystemAdmin,
		/// <summary>The data changed while it was being saved. 409 <c>OrgAssignmentChanged</c>.</summary>
		Changed,
		/// <summary>The caller may not change the organization. 403 <c>OrgChangeNotAllowed</c>.</summary>
		NotAllowed,
	}

	public sealed record OrgAssignmentResult<T>(OrgAssignmentOutcome Outcome, T? Value = default, string? Message = null)
	{
		public static OrgAssignmentResult<T> Ok(T value) => new(OrgAssignmentOutcome.Done, value);
		public static OrgAssignmentResult<T> Fail(OrgAssignmentOutcome outcome, string? message = null) => new(outcome, default, message);
	}

	public interface IOrgAssignmentsService
	{
		/// <summary>The company's assignments with each user's name, e-mail and whether they are still an active member. One query.</summary>
		Task<List<OrgAssignmentDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>
		/// Gives a user a role at a unit. Fails with UnitNotFound, UnitInactive, UserNotMember, RoleLevelMismatch or AssignmentExists (in that order). The user's first row
		/// in the company becomes their main row.
		/// </summary>
		Task<OrgAssignmentResult<OrgAssignmentDto>> CreateAsync(int companyId, int userId, OrgAssignmentCreateDto request, CancellationToken cancellationToken);

		/// <summary>AssignmentNotFound, or LastSystemAdmin for the company's only System Admin row; Done removes the row and, when it was the main row, makes the user's oldest remaining row main.</summary>
		Task<OrgAssignmentOutcome> DeleteAsync(int companyId, int userId, int assignmentId, CancellationToken cancellationToken);

		/// <summary>The units from the root down to the caller's main unit (root first); empty when the caller has no main row in the company.</summary>
		Task<List<OrgPathItemDto>> GetMyPathAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>The active members of the company who can be given a role, by display name.</summary>
		Task<List<OrgMemberDto>> ListMembersAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>True when the user is an active member of the company by the rule a role assignment is checked with (User2Company Active or WithOtherCompany, and the user Active). Step 7's user transfer uses it.</summary>
		Task<bool> IsActiveMemberAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Owns the role assignments (user, unit, role) of a company and the main-row rule. Every write runs under the company's org lock (<see cref="OrgWriteLock"/>), shared
	/// with the unit writes, so the main-row, last-System-Admin and unit-delete decisions are made on committed data. The unique indexes and Restrict FKs of
	/// org_user2org_unit are the backstop for anything that writes around the service.
	/// </summary>
	public sealed class OrgAssignmentsService : IOrgAssignmentsService
	{
		public OrgAssignmentsService(IRepository repository, IOrgAccessService access, IOrgStructureRights rights)
		{
			mAccess = access;
			mRights = rights;
			mRepository = repository;
		}

		public async Task<List<OrgAssignmentDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			return await mAccess.OnUnits(reach, Rows(companyId, null), r => (int?)r.OrgUnitId).OrderBy(r => r.Id).ToListAsync(cancellationToken);
		}

		public async Task<OrgAssignmentResult<OrgAssignmentDto>> CreateAsync(int companyId, int userId, OrgAssignmentCreateDto request, CancellationToken cancellationToken)
		{
			var outcome = OrgAssignmentOutcome.Done;
			int newId = 0;
			try
			{
				await OrgWriteLock.RunAsync(mRepository, companyId, async () =>
				{
					if (!await mRights.CanChangeAsync(companyId, userId, cancellationToken)) { outcome = OrgAssignmentOutcome.NotAllowed; return false; }
					var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
					if (!reach.SeesUnit(request.OrgUnitId)) { outcome = OrgAssignmentOutcome.UnitNotFound; return false; }
					var unit = await mRepository.GetQueryable<OrgUnit>(u => u.Id == request.OrgUnitId && u.CompanyId == companyId).AsNoTracking()
						.Select(u => new { u.OrgUnitLevelId, u.IsActive }).FirstOrDefaultAsync(cancellationToken);
					if (unit == null) { outcome = OrgAssignmentOutcome.UnitNotFound; return false; }
					if (!unit.IsActive) { outcome = OrgAssignmentOutcome.UnitInactive; return false; }
					if (!await ActiveMembers(companyId).AnyAsync(m => m.UserId == request.UserId, cancellationToken)) { outcome = OrgAssignmentOutcome.UserNotMember; return false; }
					if (!OrgAssignmentRules.RoleFitsUnit(request.OrgRoleId, unit.OrgUnitLevelId)) { outcome = OrgAssignmentOutcome.RoleLevelMismatch; return false; }

					// A person without an assignment has no level yet, so a limited caller does not see them.
					if (!await mAccess.SeesPersonAsync(reach, request.UserId, cancellationToken)) { outcome = OrgAssignmentOutcome.UserNotMember; return false; }

					var existing = await mRepository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.UserId == request.UserId).AsNoTracking()
						.Select(a => new { a.OrgUnitId, a.OrgRoleId, a.IsMain }).ToListAsync(cancellationToken);
					if (existing.Any(a => a.OrgUnitId == request.OrgUnitId && a.OrgRoleId == request.OrgRoleId)) { outcome = OrgAssignmentOutcome.AssignmentExists; return false; }

					var row = new User2OrgUnit
					{
						CompanyId = companyId,
						UserId = request.UserId,
						OrgUnitId = request.OrgUnitId,
						OrgRoleId = request.OrgRoleId,
						IsAppliedBelow = unit.OrgUnitLevelId != OrgUnitLevel.Department && request.IsAppliedBelow,
						IsMain = !existing.Any(a => a.IsMain),   // the user's first row becomes the main row
						CreationDate = DateTime.UtcNow,
					};
					mRepository.Create(row);
					await mRepository.SaveAsync(cancellationToken);
					newId = row.Id;
					return true;
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return OrgAssignmentResult<OrgAssignmentDto>.Fail(OrgAssignmentOutcome.Changed);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && MapConstraint(pg) is { } mapped)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return OrgAssignmentResult<OrgAssignmentDto>.Fail(mapped);
			}
			if (outcome != OrgAssignmentOutcome.Done) return OrgAssignmentResult<OrgAssignmentDto>.Fail(outcome);
			var dto = await Rows(companyId, newId).FirstOrDefaultAsync(cancellationToken);
			return dto == null ? OrgAssignmentResult<OrgAssignmentDto>.Fail(OrgAssignmentOutcome.Changed) : OrgAssignmentResult<OrgAssignmentDto>.Ok(dto);
		}

		public async Task<OrgAssignmentOutcome> DeleteAsync(int companyId, int userId, int assignmentId, CancellationToken cancellationToken)
		{
			var outcome = OrgAssignmentOutcome.Done;
			try
			{
				await OrgWriteLock.RunAsync(mRepository, companyId, async () =>
				{
					if (!await mRights.CanChangeAsync(companyId, userId, cancellationToken)) { outcome = OrgAssignmentOutcome.NotAllowed; return false; }
					var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
					var row = await mRepository.GetQueryable<User2OrgUnit>(a => a.Id == assignmentId && a.CompanyId == companyId).FirstOrDefaultAsync(cancellationToken);
					if (row == null || !reach.SeesUnit(row.OrgUnitId)) { outcome = OrgAssignmentOutcome.AssignmentNotFound; return false; }
					// Counted after the lock, so two parallel removals of the last two System Admin rows cannot both pass.
					// Only active members count: a row of somebody who has left keeps nobody in charge.
					if (row.OrgRoleId == OrgRole.SystemAdmin
						&& await ActiveMembers(companyId).AnyAsync(m => m.UserId == row.UserId, cancellationToken)
						&& await mRepository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.OrgRoleId == OrgRole.SystemAdmin && a.Id != row.Id)
							.Join(ActiveMembers(companyId), a => a.UserId, m => m.UserId, (a, m) => a.Id).CountAsync(cancellationToken) == 0)
					{
						outcome = OrgAssignmentOutcome.LastSystemAdmin;
						return false;
					}

					mRepository.Delete(row);
					await mRepository.SaveAsync(cancellationToken);
					if (row.IsMain)
					{
						// A second save, in the same transaction: UX_org_user2org_unit_main is not deferrable and EF does not promise to run the delete before
						// the update inside one batch, so the old main row is gone before the next one is marked.
						var remaining = await mRepository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.UserId == row.UserId).ToListAsync(cancellationToken);
						var next = OrgAssignmentRules.NextMain(remaining, a => a.CreationDate, a => a.Id);
						if (next != null)
						{
							next.IsMain = true;
							await mRepository.SaveAsync(cancellationToken);
						}
					}
					return true;
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return OrgAssignmentOutcome.Changed;
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && MapConstraint(pg) is { } mapped)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return mapped;
			}
			return outcome;
		}

		public async Task<List<OrgPathItemDto>> GetMyPathAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var mainUnitId = await mRepository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.UserId == userId && a.IsMain).AsNoTracking()
				.Select(a => (int?)a.OrgUnitId).FirstOrDefaultAsync(cancellationToken);
			if (mainUnitId == null) return [];
			var units = await mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking()
				.Select(u => new OrgPathNode(u.Id, u.ParentId, u.Name, u.OrgUnitLevelId)).ToListAsync(cancellationToken);
			return OrgAssignmentRules.ToPath(units, mainUnitId.Value);
		}

		public async Task<List<OrgMemberDto>> ListMembersAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			return await mAccess.People(reach, Members(companyId), m => (int?)m.UserId)
				.Join(mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking(), m => m.UserId, u => u.Id, (m, u) => u)
				.OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
				.Select(u => new OrgMemberDto { UserId = u.Id, DisplayName = u.DisplayName, Email = u.Email }).ToListAsync(cancellationToken);
		}

		public Task<bool> IsActiveMemberAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			ActiveMembers(companyId).AnyAsync(m => m.UserId == userId, cancellationToken);

		/// <summary>The outcome a violated constraint stands for on a write of an assignment; null for any other database error (it stays a 500).</summary>
		public static OrgAssignmentOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_org_user2org_unit_assignment") => OrgAssignmentOutcome.AssignmentExists,
			(PostgresErrorCodes.UniqueViolation, "UX_org_user2org_unit_main") => OrgAssignmentOutcome.Changed,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_org_user2org_unit_org_unit_OrgUnitId") => OrgAssignmentOutcome.UnitNotFound,
			(PostgresErrorCodes.ForeignKeyViolation, "FK_org_user2org_unit_user_UserId") => OrgAssignmentOutcome.UserNotMember,
			_ => null,
		};

		/// <summary>
		/// The members of the company: User2Company status Active or WithOtherCompany (the codebase's member rule, JoinMembership.IsMember; written out here because it must
		/// run in SQL). The caller joins the user and requires an Active user (done in <see cref="Rows"/> and <see cref="ListMembersAsync"/>).
		/// </summary>
		private IQueryable<User2Company> Members(int companyId) =>
			mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking();

		/// <summary>The member check of a create: an active member whose user is Active too.</summary>
		private IQueryable<User2Company> ActiveMembers(int companyId) =>
			from m in Members(companyId)
			join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on m.UserId equals u.Id
			select m;

		// One query: the rows joined to the user and left-joined to the user's membership in this company; IsUserActive is computed in SQL.
		private IQueryable<OrgAssignmentDto> Rows(int companyId, int? assignmentId) =>
			from a in mRepository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && (assignmentId == null || a.Id == assignmentId)).AsNoTracking()
			join u in mRepository.GetQueryable<User>().AsNoTracking() on a.UserId equals u.Id
			join m in mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId).AsNoTracking() on a.UserId equals m.UserId into memberships
			from m in memberships.DefaultIfEmpty()
			select new OrgAssignmentDto
			{
				Id = a.Id,
				UserId = a.UserId,
				UserDisplayName = u.DisplayName,
				UserEmail = u.Email,
				OrgUnitId = a.OrgUnitId,
				OrgRoleId = a.OrgRoleId,
				IsAppliedBelow = a.IsAppliedBelow,
				IsMain = a.IsMain,
				IsUserActive = m != null && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany) && u.StatusId == UserStatus.Active,
			};

		private readonly IRepository mRepository;
		private readonly IOrgAccessService mAccess;
		private readonly IOrgStructureRights mRights;
	}
}
