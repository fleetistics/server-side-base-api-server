using api_server.Medias;
using db_model.Companies;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Users
{
	public interface IUserService
	{
		/// <summary>Null when the user does not exist.</summary>
		Task<UserDto?> GetEditUserAsync(int userId, CancellationToken cancellationToken);

		//Task<IReadOnlyList<UserDto>> GetActiveUsersAsync(CancellationToken cancellationToken);

		/// <summary>Active users whose CompanyId is <paramref name="companyId"/>.</summary>
		Task<IReadOnlyList<UserDto>> GetActiveCompanyUsersAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>The users with the given ids, whatever their status; ids that do not exist are skipped.</summary>
		Task<IReadOnlyList<UserDto>> GetUsersByIdsAsync(IReadOnlyCollection<int> userIds, CancellationToken cancellationToken);

		/// <summary>Null when the user does not exist.</summary>
		//Task<UserDto?> UpdateUserAsync(int userId, UserDto data, CancellationToken cancellationToken);

		/// <summary>
		/// Whether the caller may patch <paramref name="targetUserId"/>: always their own user, otherwise only a
		/// non-deleted member of the caller's current company whose own current company is that one too (a member
		/// who works for another company right now keeps control of their profile).
		/// </summary>
		Task<bool> CanPatchUserAsync(int callerUserId, int callerCompanyId, int targetUserId, CancellationToken cancellationToken);

		/// <summary>
		/// The two-step-verification rules of a PATCH (spec 4.8), checked before anything is changed: <c>IsMfaEnabled</c> cannot be changed here
		/// (a value equal to the stored one is ignored), and <c>Email</c> is changed only by the user themself and not while MFA is on.
		/// </summary>
		Task<UserPatchMfaProblem> CheckMfaRulesAsync(int callerUserId, int targetUserId, UserPatchDto patch, CancellationToken cancellationToken);

		/// <summary>Applies only the fields present in <paramref name="patch"/>. Returns false when the user does not exist.</summary>
		Task<bool> PatchUserAsync(int userId, UserPatchDto patch, CancellationToken cancellationToken);

		//Task<UserDto> CreateUserAsync(UserDto data, CancellationToken cancellationToken);
	}

	/// <summary>Why a PATCH is refused by the two-step-verification rules.</summary>
	public enum UserPatchMfaProblem
	{
		None,
		/// <summary>It would change <c>IsMfaEnabled</c>; that is done only through the user's own MFA endpoints, with a code.</summary>
		UseProfileFlow,
		/// <summary>It would change the email of a user who has MFA on: the email is the factor.</summary>
		EmailLocked,
		/// <summary>It would change someone else's email.</summary>
		EmailSelfOnly,
	}

	/// <summary>
	/// User CRUD behind an interface: queries, field mapping and DTO assembly live
	/// here; UserController only translates HTTP. Avatar URLs are made absolute by
	/// the shared MediaUrlResolver so every endpoint returns the same URL shape.
	/// </summary>
	public sealed class UserService : IUserService
	{
		private readonly IRepository mRepository;
		private readonly MediaUrlResolver mMediaUrls;
        private readonly IMediaInboundProcessor mMediaInboundProcessor;

        public UserService(IRepository repository, MediaUrlResolver mediaUrls, IMediaInboundProcessor mediaInboundProcessor)
		{
			mRepository = repository;
			mMediaUrls = mediaUrls;
			mMediaInboundProcessor = mediaInboundProcessor;
		}

		public async Task<UserDto?> GetEditUserAsync(int userId, CancellationToken cancellationToken)
		{
			var user = await mRepository.GetQueryable<User>(u => u.Id == userId)
				.Include(u => u.AvatarImage)
				.Include(u => u.GovIDImage)
				.AsNoTracking()
				.FirstOrDefaultAsync(cancellationToken);
			if (user == null) return null;
			else
			{
                var dto = new UserDto(user);
                //mMediaUrls.ApplyAbsoluteUrls(dto.Medias);
                mMediaUrls.ApplyAbsoluteUrl(dto.AvatarImage);
                mMediaUrls.ApplyAbsoluteUrl(dto.GovIDImage);
				return dto;
            }
		}

		public async Task<IReadOnlyList<UserDto>> GetActiveCompanyUsersAsync(int companyId, CancellationToken cancellationToken)
		{
			var users = await mRepository.GetQueryable<User>(u => u.CompanyId == companyId && u.StatusId == UserStatus.Active)
				.Include(u => u.AvatarImage)
				.AsNoTracking()
				.ToListAsync(cancellationToken);

			return users.Select(u =>
			{
				var dto = new UserDto(u);
				mMediaUrls.ApplyAbsoluteUrl(dto.AvatarImage);
				return dto;
			}).ToList();
		}

		public async Task<IReadOnlyList<UserDto>> GetUsersByIdsAsync(IReadOnlyCollection<int> userIds, CancellationToken cancellationToken)
		{
			if (userIds.Count == 0) return [];

			var users = await mRepository.GetQueryable<User>(u => userIds.Contains(u.Id))
				.Include(u => u.AvatarImage)
				.AsNoTracking()
				.ToListAsync(cancellationToken);

			return users.Select(u =>
			{
				var dto = new UserDto(u);
				mMediaUrls.ApplyAbsoluteUrl(dto.AvatarImage);
				return dto;
			}).ToList();
		}

		//public async Task<IReadOnlyList<UserDto>> GetActiveUsersAsync(CancellationToken cancellationToken)
		//{
		//	var users = await mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active)
		//		.Include(u => u.AvatarImage)
		//		.AsNoTracking()
		//		.ToListAsync(cancellationToken);
		//	return users.Select(ToDto).ToList();
		//}

		//public async Task<UserDto?> UpdateUserAsync(int userId, UserDto data, CancellationToken cancellationToken)
		//{
		//	var user = await mRepository.GetQueryable<User>(u => u.Id == userId)
		//		.Include(u => u.AvatarImage)
		//		.FirstOrDefaultAsync(cancellationToken);
		//	if (user == null)
		//	{
		//		return null;
		//	}

		//	user.DisplayName = data.DisplayName;
		//	user.FirstName = data.FirstName;
		//	user.Phone = data.Phone;
		//	user.Email = data.Email;
		//	user.AvatarImageId = data.AvatarImageId;

		//	await mRepository.SaveAsync(cancellationToken);
		//	return ToDto(user);
		//}

		public async Task<bool> CanPatchUserAsync(int callerUserId, int callerCompanyId, int targetUserId, CancellationToken cancellationToken)
		{
			if (callerUserId == targetUserId) return true;
			var companyId = callerCompanyId;

			return await mRepository.GetQueryable<User>(u => u.Id == targetUserId && u.CompanyId == companyId).AnyAsync(cancellationToken)
				&& await mRepository
					.GetQueryable<User2Company>(x => x.CompanyId == companyId && x.UserId == targetUserId && x.StatusId != User2CompanyStatus.Deleted && x.StatusId != User2CompanyStatus.DeletedBySiteAdmin)
					.AnyAsync(cancellationToken);
		}

		public async Task<UserPatchMfaProblem> CheckMfaRulesAsync(int callerUserId, int targetUserId, UserPatchDto patch, CancellationToken cancellationToken)
		{
			if (!patch.IsMfaEnabled.IsSet && !patch.Email.IsSet) return UserPatchMfaProblem.None;

			var current = await mRepository.GetQueryable<User>(u => u.Id == targetUserId)
				.AsNoTracking()
				.Select(u => new { u.Email, u.IsMfaEnabled })
				.FirstOrDefaultAsync(cancellationToken);
			// No such user: PatchUserAsync answers 404.
			if (current is null) return UserPatchMfaProblem.None;

			// null counts as off. The client may send the stored value back (the edit dialog sends the whole form): that is not a change.
			if (patch.IsMfaEnabled.IsSet && patch.IsMfaEnabled.Value != (current.IsMfaEnabled == true))
			{
				return UserPatchMfaProblem.UseProfileFlow;
			}
			if (patch.Email.IsSet && EmailChanged(current.Email, patch.Email.Value))
			{
				if (callerUserId != targetUserId) return UserPatchMfaProblem.EmailSelfOnly;
				if (current.IsMfaEnabled == true) return UserPatchMfaProblem.EmailLocked;
			}
			return UserPatchMfaProblem.None;
		}

		/// <summary>Same address (ignoring case and surrounding spaces; empty is the same as none).</summary>
		private static bool EmailChanged(string? stored, string? submitted) =>
			!string.Equals(stored?.Trim() ?? "", submitted?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);

		public async Task<bool> PatchUserAsync(int userId, UserPatchDto patch, CancellationToken cancellationToken)
		{
			var user = await mRepository.GetQueryable<User>(u => u.Id == userId).FirstOrDefaultAsync(cancellationToken);
			if (user == null)
			{
                return false;
            }

            // Only the user's own current avatar may be removed by this call — RemoveMediaIds
            // is client-supplied, so anything else in it is silently ignored by ProcessAsync
            // rather than deleted.
            var allowedRemoveIds = new List<int>();
            if (patch.RemoveMediaIds is { Count: > 0 })
			{
				
				if (user.AvatarImageId.HasValue) allowedRemoveIds.Add(user.AvatarImageId.Value);
				if (user.GovIDImageId.HasValue) allowedRemoveIds.Add(user.GovIDImageId.Value);
			}
            var newMedias = await mMediaInboundProcessor.ProcessAsync(patch, allowedRemoveIds, cancellationToken);
			if (patch.RemoveMediaIds is { Count: > 0 } && allowedRemoveIds.Count > 0) 
			{
                if (user.AvatarImageId.HasValue && patch.RemoveMediaIds.Contains(user.AvatarImageId.Value))
                {
                    user.AvatarImageId = null;
                }
				if (user.GovIDImageId.HasValue && patch.RemoveMediaIds.Contains(user.GovIDImageId.Value))
                {
                    user.GovIDImageId = null;
                }
            }
            if (patch.InsertMedias != null && newMedias.Count > 0)
            {
				var newMediaIdx = patch.InsertMedias.FindIndex(m => m.GroupKey == (short)EditUserGroupKey.Avatar);
				if (newMediaIdx >= 0) user.AvatarImageId = newMedias[newMediaIdx].Id;
				else
				{
                    newMediaIdx = patch.InsertMedias.FindIndex(m => m.GroupKey == null);
                    if (newMediaIdx >= 0) user.AvatarImageId = newMedias[newMediaIdx].Id;
                }
                newMediaIdx = patch.InsertMedias.FindIndex(m => m.GroupKey == (short)EditUserGroupKey.GovID);
                if (newMediaIdx >= 0) user.GovIDImageId = newMedias[newMediaIdx].Id;
            }

            // Unset fields are left untouched — that's the entire point of Optional<T>.
            // DisplayName can never end up null here: UserPatchDto's validation already
            // rejects an explicitly-empty DisplayName, and omission simply skips the line.
            if (patch.DisplayName.IsSet) user.DisplayName = patch.DisplayName.Value!;
			if (patch.FirstName.IsSet) user.FirstName = patch.FirstName.Value!.Trim();
			if (patch.LastName.IsSet) user.LastName = string.IsNullOrWhiteSpace(patch.LastName.Value) ? null : patch.LastName.Value.Trim();
			if (patch.Phone.IsSet) user.Phone = patch.Phone.Value;
			// The two-step-verification rules are enforced here too, for every caller of this method (the controller refuses with a message
			// first, see CheckMfaRulesAsync): IsMfaEnabled is never written from a PATCH, and the address of a user with MFA on is left alone.
			// A new address is unverified until something verifies it.
			if (patch.Email.IsSet && EmailChanged(user.Email, patch.Email.Value) && user.IsMfaEnabled != true)
			{
				user.Email = patch.Email.Value;
				user.IsEmailVerified = false;
			}

			await mRepository.SaveAsync(cancellationToken);
			return true;
		}

		//public async Task<UserDto> CreateUserAsync(UserDto data, CancellationToken cancellationToken)
		//{
		//	var user = new User
		//	{
		//		DisplayName = data.DisplayName,
		//		UserName = data.UserName,
		//		// TODO: replace together with AuthService.VerifyPassword when hashing lands.
		//		Password = "some password",
		//		FirstName = data.FirstName,
		//		Phone = data.Phone,
		//		Email = data.Email,
		//		StatusId = UserStatus.Active,
		//		AvatarImageId = data.AvatarImageId,
		//	};
		//	mRepository.Create(user);
		//	await mRepository.SaveAsync(cancellationToken);

		//	// Reload with the avatar included so the response DTO is complete.
		//	var created = await mRepository.GetQueryable<User>(u => u.Id == user.Id)
		//		.Include(u => u.AvatarImage)
		//		.AsNoTracking()
		//		.FirstAsync(cancellationToken);
		//	return ToDto(created);
		//}
	}
}
