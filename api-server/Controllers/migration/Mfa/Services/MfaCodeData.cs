using exs.notifications_service.Templates;

namespace api_server.Mfa
{
    /// <summary>
    /// The data of the "mfa-code" email: what its template ({{ UserName }}, {{ Code }}, {{ ValidMinutes }}, named exactly as the properties
    /// below) can use. The wording lives in the notification_template row with the key below, one per language (a starting English one is
    /// in main-database/custom-sql/insert-notification-template-mfa-code.sql).
    ///
    /// The code is a credential until it is used or expires, so every part of the template that shows it must wrap it in
    /// <c>&lt;secure&gt;...&lt;/secure&gt;</c>: the email sender removes the tags before sending and keeps the message with the code masked.
    /// </summary>
    public sealed class MfaCodeData : ITemplateModel
    {
        public static string TemplateKey => "mfa-code";

        /// <summary>How the email greets the user.</summary>
        public required string UserName { get; init; }

        /// <summary>The code, digits only. Never logged.</summary>
        public required string Code { get; init; }

        /// <summary>Whole minutes the code stays valid.</summary>
        public required int ValidMinutes { get; init; }
    }
}
