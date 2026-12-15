using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using api_server.Mfa;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_contracts;
using exs.notifications_service.Interfaces;
using exs.notifications_service.Templates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The "mfa-code" email: the template in the seed script renders, keeps the code inside secure tags, and the sender queues it or reports why not. No database.</summary>
public sealed class MfaCodeEmailTests
{
    private const string Code = "012345";

    // ---- the template ---------------------------------------------------------------------

    private static string SeedScript([CallerFilePath] string testFile = "")
    {
        // <repo>/tests/api-server.IntegrationTests/<this file> -> <repo>/main-database/custom-sql/...
        var repo = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(testFile)!, "..", ".."));
        return File.ReadAllText(Path.Combine(repo, "main-database", "custom-sql", "insert-notification-template-mfa-code.sql"));
    }

    /// <summary>The SQL string literals of the INSERT ... SELECT (before WHERE NOT EXISTS), in order, with '' unescaped.</summary>
    private static List<string> Literals()
    {
        var script = SeedScript();
        var body = script[script.IndexOf("SELECT 'mfa-code'", StringComparison.Ordinal)..script.IndexOf("WHERE NOT EXISTS", StringComparison.Ordinal)];
        return Regex.Matches(body, "'((?:[^']|'')*)'").Select(m => m.Groups[1].Value.Replace("''", "'")).ToList();
    }

    private static TemplateProcessor Processor() =>
        new(new TemplateRegistry([typeof(MfaCodeData)]), new StaticOptions());

    private sealed class StaticOptions : IOptionsMonitor<NotificationTemplateOptions>
    {
        public NotificationTemplateOptions CurrentValue { get; } = new() { DefaultLanguage = "en" };
        public NotificationTemplateOptions Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<NotificationTemplateOptions, string?> listener) => null;
    }

    private static async Task<RenderedTemplate> RenderAsync()
    {
        // Key, language, subject, text, html, created by ("seed").
        var literals = Literals();
        literals.Count.ShouldBe(6);
        literals[0].ShouldBe("mfa-code");
        literals[1].ShouldBe("en");
        return await Processor().RenderDraftAsync("mfa-code", literals[2], literals[3], literals[4],
            new MfaCodeData { UserName = "Sam", Code = Code, ValidMinutes = 10 });
    }

    [Fact]
    public void The_model_is_registered_under_the_key_of_the_template() =>
        new TemplateRegistry([typeof(MfaCodeData)]).TryGetModelType("mfa-code", out var type).ShouldBeTrue();

    [Fact]
    public async Task The_template_renders_the_name_the_code_and_the_minutes()
    {
        var rendered = await RenderAsync();

        rendered.Text.ShouldNotBeNull();
        rendered.Html.ShouldNotBeNull();
        rendered.Text.ShouldContain("Hi Sam,");
        rendered.Text.ShouldContain("10 minutes");
        rendered.Html.ShouldContain("Hi Sam,");
        rendered.Html.ShouldContain("10 minutes");
    }

    [Fact]
    public async Task The_code_is_inside_secure_tags_in_every_part_where_it_appears()
    {
        var rendered = await RenderAsync();

        foreach (var part in new[] { rendered.Text!, rendered.Html! })
        {
            SecureMarkup.Validate(part).ShouldBeNull();
            part.ShouldContain($"<secure>{Code}</secure>");
            // Every occurrence of the code is the one inside the tags: removing the marked parts leaves none.
            SecureMarkup.Mask(part)!.ShouldNotContain(Code);
            SecureMarkup.Mask(part)!.ShouldContain("XXXX");
            // What is sent has the code and no tags.
            SecureMarkup.Strip(part)!.ShouldContain(Code);
            SecureMarkup.Strip(part)!.ShouldNotContain("<secure", Case.Insensitive);
        }
    }

    [Fact]
    public async Task The_subject_has_no_code_and_no_tags()
    {
        var rendered = await RenderAsync();

        rendered.Subject.ShouldBe("Your verification code");
        rendered.Subject.ShouldNotContain(Code);
    }

    [Fact]
    public async Task The_wording_tells_the_user_not_to_share_the_code_and_what_to_do_if_it_was_not_them()
    {
        var rendered = await RenderAsync();

        rendered.Text!.ShouldContain("Do not share it");
        rendered.Text.ShouldContain("If you did not try to sign in");
    }

    // ---- the sender -----------------------------------------------------------------------

    private static User UserWith(string? email, string displayName = "Sam Rivera") =>
        new() { Id = 7, UserName = "sam", DisplayName = displayName, FirstName = "Sam", Email = email };

    private sealed class FakeSender(Exception? failure = null) : INotificationSender
    {
        public List<(EmailEnvelope Envelope, MfaCodeData Data, string? Language)> Sent { get; } = [];

        public Task CreateEmailFromTemplateAsync<TModel>(IRepository repository, EmailEnvelope email, TModel model, string? language = null, CancellationToken cancellationToken = default) where TModel : class, ITemplateModel
        {
            if (failure is not null) throw failure;
            Sent.Add((email, (MfaCodeData)(object)model, language));
            return Task.CompletedTask;
        }

        public void CreateMobileNotification(IRepository repository, short notificationType, int entityId, string title, string body, string payload, IEnumerable<int> userIds) => throw new NotSupportedException();
        public void CreateMobileDataNotification(IRepository repository, short notificationType, int entityId, string payload, IEnumerable<int> userIds) => throw new NotSupportedException();
        public void CreateEmailNotification(IRepository repository, short notificationType, int entityId, string title, string body, string payload, IEnumerable<int> userIds) => throw new NotSupportedException();
        public void CreateEmail(IRepository repository, EmailMessage message) => throw new NotSupportedException();
        public Task CreateMobileNotificationFromTemplateAsync<TModel>(IRepository repository, short notificationType, int entityId, TModel model, string payload, IEnumerable<TemplateRecipient> recipients, CancellationToken cancellationToken = default) where TModel : class, ITemplateModel => throw new NotSupportedException();
    }

    private sealed class CapturingLogger : ILogger<MfaCodeSender>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception) + (exception is null ? "" : " | " + exception));
    }

    // The repository is only handed through to the notification sender, which the fake ignores.
    private static MfaCodeSender SenderOver(FakeSender fake, CapturingLogger log) => new(fake, null!, log);

    [Fact]
    public async Task A_valid_address_gets_the_code_in_the_default_language()
    {
        var fake = new FakeSender();
        var result = await SenderOver(fake, new CapturingLogger()).QueueAsync(UserWith("  sam@example.com "), Code, TimeSpan.FromMinutes(10), default);

        result.ShouldBe(MfaSendResult.Queued);
        var sent = fake.Sent.ShouldHaveSingleItem();
        sent.Envelope.To.ShouldBe("sam@example.com");
        sent.Envelope.ToName.ShouldBe("Sam Rivera");
        sent.Envelope.Ref.ShouldBe("mfa-code-7");
        sent.Data.Code.ShouldBe(Code);
        sent.Data.UserName.ShouldBe("Sam Rivera");
        sent.Data.ValidMinutes.ShouldBe(10);
        sent.Language.ShouldBeNull();
    }

    [Fact]
    public async Task The_valid_time_is_rounded_up_to_whole_minutes()
    {
        var fake = new FakeSender();
        await SenderOver(fake, new CapturingLogger()).QueueAsync(UserWith("sam@example.com"), Code, TimeSpan.FromSeconds(90), default);

        fake.Sent.Single().Data.ValidMinutes.ShouldBe(2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-address")]
    [InlineData("Sam <sam@example.com>")]
    [InlineData("a@example.com, b@example.com")]
    public async Task No_usable_address_means_nothing_is_queued(string? email)
    {
        var fake = new FakeSender();
        var result = await SenderOver(fake, new CapturingLogger()).QueueAsync(UserWith(email), Code, TimeSpan.FromMinutes(10), default);

        result.ShouldBe(MfaSendResult.NoAddress);
        fake.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_name_with_control_characters_is_cleaned_and_an_empty_one_gets_a_greeting()
    {
        var fake = new FakeSender();
        var sender = SenderOver(fake, new CapturingLogger());

        await sender.QueueAsync(UserWith("sam@example.com", "Sam\r\nRivera"), Code, TimeSpan.FromMinutes(10), default);
        await sender.QueueAsync(UserWith("sam@example.com", "  \t "), Code, TimeSpan.FromMinutes(10), default);

        fake.Sent[0].Data.UserName.ShouldBe("SamRivera");
        fake.Sent[1].Data.UserName.ShouldBe("Sam"); // the first name, since the display name is blank
    }

    public static TheoryData<Exception> QueueFailures() => new()
    {
        new InvalidOperationException("transport is off"),
        new TemplateNotFoundException("mfa-code", ["en"]),
        new ArgumentException("refused"),
    };

    [Theory]
    [MemberData(nameof(QueueFailures))]
    public async Task A_queuing_failure_is_reported_and_the_code_never_reaches_the_log(Exception failure)
    {
        var log = new CapturingLogger();
        var result = await SenderOver(new FakeSender(failure), log).QueueAsync(UserWith("sam@example.com"), Code, TimeSpan.FromMinutes(10), default);

        result.ShouldBe(MfaSendResult.Unavailable);
        log.Lines.ShouldNotBeEmpty();
        log.Lines.ShouldAllBe(line => !line.Contains(Code));
        log.Lines.ShouldAllBe(line => !line.Contains("sam@example.com"));
    }

    [Fact]
    public async Task A_failure_that_is_not_a_queuing_error_is_not_swallowed()
    {
        await Should.ThrowAsync<NotSupportedException>(() =>
            SenderOver(new FakeSender(new NotSupportedException()), new CapturingLogger()).QueueAsync(UserWith("sam@example.com"), Code, TimeSpan.FromMinutes(10), default));
    }
}
