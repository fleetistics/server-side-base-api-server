using System.Text.Json.Nodes;
using api_server.AiCore;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The AI model client's wire format (AiCore/OpenAiCompatibleChatClient), settings and reply parsing. Pure, no network.</summary>
public sealed class AiChatClientTests
{
	private const string Schema = """{"type":"object","properties":{"findings":{"type":"array","minItems":1,"maxItems":8,"items":{"type":"string"}}},"required":["findings"]}""";

	private static ChatRequest jsonRequest() => new([ChatMessage.System("rules"), ChatMessage.User("question")], JsonSchema: Schema);

	[Fact]
	public void Gemini_is_the_default_with_its_endpoint_model_reasoning_effort_and_a_json_object_reply()
	{
		var settings = new AiModelSettings();
		settings.EffectiveBaseUrl.ShouldBe(AiModelSettings.GeminiBaseUrl);
		settings.EffectiveModel.ShouldBe(AiModelSettings.DefaultGeminiModel);

		var body = OpenAiCompatibleChatClient.BuildRequestBody(jsonRequest(), settings);

		body["model"]!.GetValue<string>().ShouldBe(AiModelSettings.DefaultGeminiModel);
		body["reasoning_effort"]!.GetValue<string>().ShouldBe("low");
		body["response_format"]!["type"]!.GetValue<string>().ShouldBe("json_object");
		body["messages"]!.AsArray().Count.ShouldBe(2);
		body.ContainsKey("tools").ShouldBeFalse();
		body.ContainsKey("provider").ShouldBeFalse();
	}

	[Fact]
	public void Json_schema_mode_sends_the_schema_strict_without_array_limits_and_none_sends_nothing()
	{
		var body = OpenAiCompatibleChatClient.BuildRequestBody(jsonRequest(), new AiModelSettings { Structured = "json_schema" });
		var format = body["response_format"]!;
		format["type"]!.GetValue<string>().ShouldBe("json_schema");
		format["json_schema"]!["strict"]!.GetValue<bool>().ShouldBeTrue();
		var findings = format["json_schema"]!["schema"]!["properties"]!["findings"]!.AsObject();
		findings.ContainsKey("minItems").ShouldBeFalse();
		findings.ContainsKey("maxItems").ShouldBeFalse();

		OpenAiCompatibleChatClient.BuildRequestBody(jsonRequest(), new AiModelSettings { Structured = "none" }).ContainsKey("response_format").ShouldBeFalse();
	}

	[Fact]
	public void Reasoning_off_is_minimal_on_gemini_and_a_request_model_wins_over_the_setting()
	{
		var body = OpenAiCompatibleChatClient.BuildRequestBody(new ChatRequest([ChatMessage.User("q")], Model: "other-model"), new AiModelSettings { Reasoning = "off" });
		body["reasoning_effort"]!.GetValue<string>().ShouldBe("minimal");
		body["model"]!.GetValue<string>().ShouldBe("other-model");
		body.ContainsKey("response_format").ShouldBeFalse();
	}

	[Fact]
	public void Openrouter_gets_its_routing_object_and_reasoning_object()
	{
		var settings = new AiModelSettings { Provider = "openrouter", Model = "some/model" };
		var body = OpenAiCompatibleChatClient.BuildRequestBody(jsonRequest(), settings);
		body["provider"]!["data_collection"]!.GetValue<string>().ShouldBe("deny");
		body["provider"]!["sort"]!.GetValue<string>().ShouldBe("latency");
		body["reasoning"]!["effort"]!.GetValue<string>().ShouldBe("low");
		body.ContainsKey("reasoning_effort").ShouldBeFalse();
	}

	[Fact]
	public void Missing_endpoint_model_or_an_unknown_value_is_a_not_configured_error()
	{
		Should.Throw<ChatModelException>(() => new AiModelSettings { Provider = "generic", Model = "m" }.Validate()).IsNotConfigured.ShouldBeTrue();
		Should.Throw<ChatModelException>(() => new AiModelSettings { Provider = "openrouter" }.Validate()).IsNotConfigured.ShouldBeTrue();
		Should.Throw<ChatModelException>(() => new AiModelSettings { Provider = "vertex" }.Validate()).IsNotConfigured.ShouldBeTrue();
		Should.Throw<ChatModelException>(() => new AiModelSettings { Structured = "xml" }.Validate()).IsNotConfigured.ShouldBeTrue();
		new AiModelSettings { Provider = "generic", BaseUrl = "http://localhost:11434/v1", Model = "llama" }.Validate();
	}

	[Fact]
	public void The_key_setting_wins_and_the_description_never_contains_the_key()
	{
		var settings = new AiModelSettings { ApiKey = "  secret-value  " };
		settings.ResolveApiKey().ShouldBe("secret-value");
		settings.Describe().ShouldNotContain("secret-value");
		settings.Describe().ShouldContain("Ai:Model:ApiKey setting");
	}

	[Fact]
	public void A_reply_gives_its_text_tokens_and_model()
	{
		var reply = OpenAiCompatibleChatClient.ParseReply("""
			{"model":"gemini-x","choices":[{"message":{"role":"assistant","content":"{\"findings\":[\"a\"]}"},"finish_reason":"stop"}],
			 "usage":{"prompt_tokens":1200,"completion_tokens":150}}
			""");
		reply.Content.ShouldBe("""{"findings":["a"]}""");
		reply.PromptTokens.ShouldBe(1200);
		reply.CompletionTokens.ShouldBe(150);
		reply.Model.ShouldBe("gemini-x");
		reply.FinishReason.ShouldBe("stop");
		reply.ToolCalls.ShouldBeEmpty();
	}

	[Fact]
	public void An_error_object_in_a_200_and_a_reply_without_choices_throw()
	{
		var error = Should.Throw<ChatModelException>(() => OpenAiCompatibleChatClient.ParseReply("""[{"error":{"code":503,"message":"overloaded"}}]"""));
		error.IsTransient.ShouldBeTrue();
		error.StatusCode.ShouldBe(503);
		Should.Throw<ChatModelException>(() => OpenAiCompatibleChatClient.ParseReply("""{"choices":[]}"""));
		Should.Throw<ChatModelException>(() => OpenAiCompatibleChatClient.ParseReply("not json"));
	}

	[Fact]
	public void Extra_request_json_is_merged_into_the_body()
	{
		var body = OpenAiCompatibleChatClient.BuildRequestBody(jsonRequest(), new AiModelSettings { ExtraRequestJson = """{"seed":7,"temperature":0.2}""" });
		body["seed"]!.GetValue<int>().ShouldBe(7);
		body["temperature"]!.GetValue<double>().ShouldBe(0.2);
		JsonNode.Parse(body.ToJsonString()).ShouldNotBeNull();
	}
}
