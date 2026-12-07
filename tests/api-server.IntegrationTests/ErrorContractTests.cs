using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// The error contract both clients read (ai-rules/controllers-business-logic.md §7, client-side-rules.md §5):
/// every error is a ProblemDetails with status, title, detail, a stable code and a traceId; field problems add errors.
/// One test per way an error is made: Fail, model validation (generic code), and the rate limiter.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ErrorContractTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;

    public ErrorContractTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<JsonElement> ProblemOf(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("status").GetInt32().ShouldBe((int)status);
        problem.GetProperty("title").GetString().ShouldNotBeNullOrEmpty();
        problem.GetProperty("code").GetString().ShouldBe(code);
        problem.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
        problem.TryGetProperty("message", out _).ShouldBeFalse(); // the old { message } shape is gone
        return problem;
    }

    [Fact]
    public async Task Fail_GivesDetailCodeAndTraceId()
    {
        var client = _fixture.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword + "x" });

        var problem = await ProblemOf(response, HttpStatusCode.Unauthorized, "InvalidCredentials");
        problem.GetProperty("detail").GetString().ShouldBe("Invalid username or password.");
    }

    [Fact]
    public async Task Fail_FromAnAuthenticatedEndpoint_GivesItsOwnCode()
    {
        var client = await _fixture.CreateAuthenticatedClientAsync();

        var response = await client.PutAsJsonAsync("/api/users/1", new { });

        var problem = await ProblemOf(response, HttpStatusCode.MethodNotAllowed, "UsePatch");
        problem.GetProperty("detail").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task IdempotencyFilter_WithoutTheKey_GivesItsOwnCode()
    {
        var client = await _fixture.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/users", new { }); // [Idempotent], no Idempotency-Key header

        await ProblemOf(response, HttpStatusCode.BadRequest, "IdempotencyKeyMissing");
    }

    [Fact]
    public async Task ModelValidation_GetsTheGenericCode_AndErrorsPerField()
    {
        var client = _fixture.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { Password = "x" });

        var problem = await ProblemOf(response, HttpStatusCode.BadRequest, "ValidationFailed");
        problem.GetProperty("errors").TryGetProperty("UserName", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task RateLimiter_AnswersWithAProblem_NotAnEmptyBody()
    {
        await using var factory = _fixture.WithWebHostBuilder(b =>
            b.UseSetting("RateLimiting:PasswordResetRequest:PermitLimit", "1"));
        var client = factory.CreateClient();

        (await client.PostAsJsonAsync("/api/auth/request-password-reset", new { Identifier = "nobody" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var response = await client.PostAsJsonAsync("/api/auth/request-password-reset", new { Identifier = "nobody" });

        var problem = await ProblemOf(response, HttpStatusCode.TooManyRequests, "TooManyRequests");
        problem.GetProperty("detail").GetString().ShouldNotBeNullOrEmpty();
    }
}
