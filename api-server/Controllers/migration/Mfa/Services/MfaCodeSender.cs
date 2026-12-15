using api_server.Services.Notifications;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_service.Interfaces;
using exs.notifications_service.Templates;

namespace api_server.Mfa
{
    /// <summary>What happened when a code email was queued.</summary>
    public enum MfaSendResult
    {
        /// <summary>The email is in the caller's repository; it goes out when the caller saves.</summary>
        Queued,
        /// <summary>The user has no usable email address (empty or malformed). Nothing was written.</summary>
        NoAddress,
        /// <summary>The email could not be queued: the email transport is off, the template is missing or wrong, or the message was refused. Nothing was written.</summary>
        Unavailable,
    }

    /// <summary>Delivers an MFA code to the user's email address (spec 4.5).</summary>
    public interface IMfaCodeSender
    {
        /// <summary>
        /// Queues the "mfa-code" email for the user into the repository this sender was given, without saving it: the caller saves the
        /// challenge, the email and the audit event in one <c>SaveAsync</c>, so either all of them exist or none (transactional outbox).
        /// Only the queuing can fail here; a delivery that fails later is not visible, and the user presses Resend.
        /// The code exists in plain text only here and in the queued message (wrapped in secure tags, so the stored copy is masked).
        /// </summary>
        Task<MfaSendResult> QueueAsync(User user, string code, TimeSpan validFor, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Queues the code email through the notifications outbox (<see cref="INotificationSender.CreateEmailFromTemplateAsync{TModel}"/>), in
    /// the default template language. There is deliberately no fallback that writes the code to the log when email is off.
    /// </summary>
    public sealed class MfaCodeSender(INotificationSender sender, IRepository repository, ILogger<MfaCodeSender> logger) : IMfaCodeSender
    {
        public async Task<MfaSendResult> QueueAsync(User user, string code, TimeSpan validFor, CancellationToken cancellationToken)
        {
            // The address is typed in by the user and never verified, so a malformed one is expected: refused here instead of by the sender.
            var address = user.Email?.Trim();
            if (!UserEmailDestinationResolver.IsBareAddress(address))
            {
                logger.LogWarning("MFA code not sent to user {UserId}: no usable email address", user.Id);
                return MfaSendResult.NoAddress;
            }

            var name = displayName(user);
            var data = new MfaCodeData
            {
                UserName = name,
                Code = code,
                ValidMinutes = Math.Max(1, (int)Math.Ceiling(validFor.TotalMinutes)),
            };
            var envelope = new EmailEnvelope { To = address!, ToName = name, Ref = $"mfa-code-{user.Id}" };

            try
            {
                await sender.CreateEmailFromTemplateAsync(repository, envelope, data, null, cancellationToken);
                return MfaSendResult.Queued;
            }
            catch (Exception ex) when (ex is InvalidOperationException or TemplateNotFoundException or TemplateModelException or TemplateRenderException or ArgumentException)
            {
                // Only the type and the user: the library never puts a value in its messages, but the code must not get near a log by accident.
                logger.LogWarning("MFA code email for user {UserId} could not be queued: {Reason}", user.Id, ex.GetType().Name);
                return MfaSendResult.Unavailable;
            }
        }

        /// <summary>The display name, else the first name; control characters dropped (a name with a line break would be refused by the sender) and the length capped.</summary>
        private static string displayName(User user)
        {
            var name = string.IsNullOrWhiteSpace(user.DisplayName) ? user.FirstName : user.DisplayName;
            var clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
            return clean.Length == 0 ? "there" : clean.Length > 200 ? clean[..200] : clean;
        }
    }
}
