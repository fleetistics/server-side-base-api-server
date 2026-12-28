using api_server.Auth;
using api_server.Mfa;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using exs.notifications_contracts;
using exs.notifications_model.Outbox;
using exs.notifications_service.Impl;
using exs.notifications_service.Interfaces;
using exs.notifications_service.Templates;

namespace api_server.DemoAccounts
{
	/// <summary>Set by Send invitation for its one call, so that the invitation of a demo company goes out.</summary>
	public sealed class DemoInvitationPass
	{
		public bool Open { get; set; }
	}

	/// <summary>
	/// The library's sender, closed for demo companies: an email of a demo is kept only as a rejected outbox row without any address or text, and refused the way
	/// the library refuses when email is off; a push is dropped. The codes of the sign-in always go through.
	/// </summary>
	public sealed class DemoNotificationSender : INotificationSender, IDisposable
	{
		private const string InvitationRef = "join-invitation-";
		private const string Refusal = "Demo company: nothing is sent.";
		private const string ErrorKind = "demo_company";

		private readonly NotificationSender mInner;
		private readonly IHttpContextAccessor mContext;
		private readonly DemoInvitationPass mPass;
		private readonly TimeProvider mTime;

		public DemoNotificationSender(IServiceProvider services, IHttpContextAccessor context, DemoInvitationPass pass, TimeProvider time)
		{
			mInner = ActivatorUtilities.CreateInstance<NotificationSender>(services);
			mContext = context;
			mPass = pass;
			mTime = time;
		}

		public void CreateEmail(IRepository repository, EmailMessage message)
		{
			if (Closed(repository, message.Ref)) Refuse(repository);
			mInner.CreateEmail(repository, message);
		}

		public Task CreateEmailFromTemplateAsync<TModel>(IRepository repository, EmailEnvelope email, TModel model, string? language = null,
			CancellationToken cancellationToken = default) where TModel : class, ITemplateModel
		{
			if (model is not MfaCodeData && Closed(repository, email.Ref)) Refuse(repository);
			return mInner.CreateEmailFromTemplateAsync(repository, email, model, language, cancellationToken);
		}

		public void CreateEmailNotification(IRepository repository, short notificationType, int entityId, string title, string body, string payload, IEnumerable<int> userIds)
		{
			if (!Closed(repository, null)) mInner.CreateEmailNotification(repository, notificationType, entityId, title, body, payload, userIds);
		}

		public void CreateMobileNotification(IRepository repository, short notificationType, int entityId, string title, string body, string payload, IEnumerable<int> userIds)
		{
			if (!Closed(repository, null)) mInner.CreateMobileNotification(repository, notificationType, entityId, title, body, payload, userIds);
		}

		public void CreateMobileDataNotification(IRepository repository, short notificationType, int entityId, string payload, IEnumerable<int> userIds)
		{
			if (!Closed(repository, null)) mInner.CreateMobileDataNotification(repository, notificationType, entityId, payload, userIds);
		}

		public Task CreateMobileNotificationFromTemplateAsync<TModel>(IRepository repository, short notificationType, int entityId, TModel model, string payload,
			IEnumerable<TemplateRecipient> recipients, CancellationToken cancellationToken = default) where TModel : class, ITemplateModel =>
			Closed(repository, null)
				? Task.CompletedTask
				: mInner.CreateMobileNotificationFromTemplateAsync(repository, notificationType, entityId, model, payload, recipients, cancellationToken);

		/// <summary>Disposing the library's sender is what wakes the email relay; the container does not do it for an object it did not make.</summary>
		void IDisposable.Dispose() => ((IDisposable)mInner).Dispose();

		/// <summary>
		/// True when this belongs to a demo company: the company of the invitation, else the company of the current request. A worker or an anonymous request has
		/// neither; those senders check for themselves.
		/// </summary>
		private bool Closed(IRepository repository, string? reference)
		{
			int companyId;
			if (reference != null && reference.StartsWith(InvitationRef, StringComparison.Ordinal) && int.TryParse(reference.AsSpan(InvitationRef.Length), out var invitationId))
			{
				if (mPass.Open) return false;
				companyId = repository.GetQueryable<UserJoinInvitation>(i => i.Id == invitationId).Select(i => i.CompanyId).FirstOrDefault();
			}
			else if (!int.TryParse(mContext.HttpContext?.User.FindFirst(TokenService.CompanyIdClaim)?.Value, out companyId))
			{
				return false;
			}
			return companyId != 0 && DemoCompanies.IsDemo(repository, companyId);
		}

		/// <summary>No address, name, reference or text is kept or put into the exception.</summary>
		private void Refuse(IRepository repository)
		{
			var now = mTime.GetUtcNow().UtcDateTime;
			repository.Create(new OutboxMessage
			{
				MessageId = Guid.NewGuid(), Channel = Channels.Email, State = OutboxState.Rejected, ErrorKind = ErrorKind, CreatedAt = now, ExpiresAt = now, CompletedAt = now,
			});
			throw new InvalidOperationException(Refusal);
		}
	}
}
