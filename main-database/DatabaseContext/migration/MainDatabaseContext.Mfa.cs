using Microsoft.EntityFrameworkCore;
using db_model.Mfa;
using db_model.UserManagement;
using exs.modelCommons.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createMfaModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<MfaChallenge>(entity =>
			{
				entity.ToTable("mfa_challenge", t =>
				{
					t.HasCheckConstraint("CK_mfa_challenge_hash_sizes", "octet_length(\"ChallengeIdHash\") = 32 AND octet_length(\"CodeHash\") = 32 AND (\"PkceHash\" IS NULL OR octet_length(\"PkceHash\") = 32)");
				});
				// A hash of 256 random bits is the key (see the property): no auto-generated int Id.
				entity.HasKey(e => e.ChallengeIdHash);
				entity.Property(e => e.PendingLogin).HasColumnType("jsonb");
				entity.Property(e => e.ClientIp).HasMaxLength(64);
				entity.Property(e => e.Attempts).HasDefaultValue((short)0).HasSentinel((short)0);
				entity.Property(e => e.ResendCount).HasDefaultValue((short)0).HasSentinel((short)0);
				entity.HasIndex(e => e.UserId);   // FK index
				// Only open challenges: the lookup "this user's open challenges of a kind" and the bulk invalidation read just these rows.
				entity.HasIndex(e => new { e.UserId, e.KindId }).HasFilter("\"ConsumedDate\" IS NULL AND \"InvalidatedDate\" IS NULL").HasDatabaseName("IX_mfa_challenge_open");
				// Cleanup deletes by age.
				entity.HasIndex(e => e.CreationDate);
				// Cascade: a challenge means nothing without its user.
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<MfaChallengeKind>().WithMany().HasForeignKey(e => e.KindId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<MfaMethodType>().WithMany().HasForeignKey(e => e.MethodId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<MfaTrustedDevice>(entity =>
			{
				entity.ToTable("mfa_trusted_device", t =>
				{
					t.HasCheckConstraint("CK_mfa_trusted_device_token_hash_size", "octet_length(\"TokenHash\") = 32");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(200);
				// The rule: a token matches one device. Also the lookup at login.
				entity.HasIndex(e => e.TokenHash).IsUnique().HasDatabaseName("UX_mfa_trusted_device_token");
				entity.HasIndex(e => e.UserId);   // FK index, and the device list
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<MfaSessionTrustedDevice>(entity =>
			{
				entity.ToTable("mfa_session_trusted_device");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// A session has at most one device.
				entity.HasIndex(e => e.UserSessionId).IsUnique().HasDatabaseName("UX_mfa_session_trusted_device_session");
				entity.HasIndex(e => e.MfaTrustedDeviceId);   // FK index
				// Cascade on both sides: a link row means nothing without its session or its device.
				entity.HasOne<UserSession>().WithMany().HasForeignKey(e => e.UserSessionId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<MfaTrustedDevice>().WithMany().HasForeignKey(e => e.MfaTrustedDeviceId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<MfaEvent>(entity =>
			{
				entity.ToTable("mfa_event");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Ip).HasMaxLength(64);
				// Limits count a user's events of a type inside a window; the cleanup deletes by age.
				entity.HasIndex(e => new { e.UserId, e.TypeId, e.CreationDate });
				entity.HasIndex(e => e.CreationDate);
				// SetNull: the audit record outlives the user link.
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.SetNull);
				entity.HasOne<MfaEventType>().WithMany().HasForeignKey(e => e.TypeId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<MfaChallengeKind>(entity =>
			{
				entity.ToTable("mfa_challenge_kind");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.HasData(
					new MfaChallengeKind { Id = MfaChallengeKind.Login, Name = "Login" },
					new MfaChallengeKind { Id = MfaChallengeKind.EnableMfa, Name = "EnableMfa" },
					new MfaChallengeKind { Id = MfaChallengeKind.DisableMfa, Name = "DisableMfa" },
					new MfaChallengeKind { Id = MfaChallengeKind.ConfirmEmail, Name = "ConfirmEmail" });
			});

			modelBuilder.Entity<MfaMethodType>(entity =>
			{
				entity.ToTable("mfa_method_type");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.HasData(
					new MfaMethodType { Id = MfaMethodType.Email, Name = "Email" });
			});

			modelBuilder.Entity<MfaEventType>(entity =>
			{
				entity.ToTable("mfa_event_type");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.HasData(
					new MfaEventType { Id = MfaEventType.ChallengeIssued, Name = "ChallengeIssued" },
					new MfaEventType { Id = MfaEventType.CodeSent, Name = "CodeSent" },
					new MfaEventType { Id = MfaEventType.SendFailed, Name = "SendFailed" },
					new MfaEventType { Id = MfaEventType.CodeFailed, Name = "CodeFailed" },
					new MfaEventType { Id = MfaEventType.Locked, Name = "Locked" },
					new MfaEventType { Id = MfaEventType.Resent, Name = "Resent" },
					new MfaEventType { Id = MfaEventType.Succeeded, Name = "Succeeded" },
					new MfaEventType { Id = MfaEventType.DeviceTrusted, Name = "DeviceTrusted" },
					new MfaEventType { Id = MfaEventType.DeviceRevoked, Name = "DeviceRevoked" },
					new MfaEventType { Id = MfaEventType.MfaEnabled, Name = "MfaEnabled" },
					new MfaEventType { Id = MfaEventType.MfaDisabled, Name = "MfaDisabled" });
			});
		}
	}
}
