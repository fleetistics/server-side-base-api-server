namespace api_server.AiCore
{
	/// <summary>The wire dialect of the chat endpoint (see <see cref="AiModelSettings.Provider"/>).</summary>
	public enum AiModelProvider
	{
		/// <summary>Google Gemini through its OpenAI-compatible endpoint (reasoning_effort). The default.</summary>
		Gemini,
		/// <summary>OpenRouter: its routing and reasoning objects and its attribution headers.</summary>
		OpenRouter,
		/// <summary>A plain OpenAI-compatible server (OpenAI, Azure OpenAI, vLLM, Ollama ...): the standard fields only.</summary>
		Generic,
	}

	/// <summary>
	/// How the chat model is reached, configuration section <c>Ai:Model</c>. One <see cref="OpenAiCompatibleChatClient"/> serves every assistant (Ask Bart, the AI Agent).
	/// Ported from mf5's AskModelSettings without its legacy "AskFleet" fallback.
	/// <para>
	/// The API key is never logged or returned. Priority: the <c>Ai:Model:ApiKey</c> setting, else the environment variable <see cref="ApiKeyEnvironmentVariable"/>.
	/// A key written in a settings file therefore wins over the environment: a deployment that should use the environment must not have ApiKey in its settings.
	/// </para>
	/// </summary>
	public sealed class AiModelSettings
	{
		public const string SectionName = "Ai:Model";
		public const string ApiKeyEnvironmentVariable = "AI_MODEL_API_KEY";
		public const string GeminiBaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai";
		public const string OpenRouterBaseUrl = "https://openrouter.ai/api/v1";
		/// <summary>The model mf5's Ask assistants were last measured with (167/167 on its eval). Re-measure with this project's own eval before relying on it.</summary>
		public const string DefaultGeminiModel = "gemini-3.5-flash-lite";

		/// <summary>"gemini" (the default), "openrouter" or "generic". Case-insensitive.</summary>
		public string Provider { get; set; } = "gemini";
		/// <summary>The chat-completions base URL. Empty = the provider's own (Gemini, OpenRouter); required for "generic".</summary>
		public string? BaseUrl { get; set; }
		/// <summary>The model id as the endpoint names it. Empty = <see cref="DefaultGeminiModel"/> for "gemini"; required otherwise.</summary>
		public string? Model { get; set; }
		/// <summary>Optional. When set (non-blank) it is used instead of the environment variable.</summary>
		public string? ApiKey { get; set; }
		public double Temperature { get; set; } = 0;
		/// <summary>Includes any reasoning the model does, so keep headroom for reasoning models.</summary>
		public int MaxOutputTokens { get; set; } = 2000;
		/// <summary>The request is aborted after this many seconds. Ask Bart's handoff asks for 15 s.</summary>
		public int TimeoutSeconds { get; set; } = 15;
		/// <summary>
		/// How a request that wants JSON asks for it: "json_object" (the default: response_format {"type":"json_object"}), "json_schema" (the request's schema as
		/// response_format, strict) or "none" (the prompt alone). The reply is validated by the assistant in every case. Not yet measured on Gemini.
		/// </summary>
		public string Structured { get; set; } = "json_object";
		/// <summary>"low" (the default), "medium", "high", "off" (Gemini: "minimal"), or empty (send nothing). Reasoning tokens count towards MaxOutputTokens.</summary>
		public string? Reasoning { get; set; } = "low";
		/// <summary>"auto" or "required"; only sent with tools.</summary>
		public string ToolChoice { get; set; } = "auto";

		// OpenRouter only
		/// <summary>OpenRouter: "deny" only uses providers that do not store or train on prompts. Meaningless for Gemini, where the key's plan decides.</summary>
		public string? DataCollection { get; set; } = "deny";
		public string? ProviderSort { get; set; } = "latency";
		public string? ProviderOrder { get; set; }
		public bool ProviderAllowFallbacks { get; set; } = true;
		public string? AppReferer { get; set; }
		public string? AppTitle { get; set; } = "Fleetistics AI";

		/// <summary>A JSON object whose properties are merged into every request body, for provider-specific knobs without a code change.</summary>
		public string? ExtraRequestJson { get; set; }

		public static AiModelSettings Load(IConfiguration configuration)
		{
			var settings = new AiModelSettings();
			configuration.GetSection(SectionName).Bind(settings);
			return settings;
		}

		/// <summary>The provider as an enum. An unknown value is a configuration error that names the allowed values.</summary>
		public AiModelProvider ResolveProvider()
		{
			var text = Provider?.Trim();
			if (string.IsNullOrEmpty(text) || text.Equals("gemini", StringComparison.OrdinalIgnoreCase)) return AiModelProvider.Gemini;
			if (text.Equals("openrouter", StringComparison.OrdinalIgnoreCase)) return AiModelProvider.OpenRouter;
			if (text.Equals("generic", StringComparison.OrdinalIgnoreCase)) return AiModelProvider.Generic;
			throw new InvalidOperationException($"{SectionName}:Provider '{Provider}' is not known. Allowed values: gemini, openrouter, generic.");
		}

		/// <summary>The endpoint to call: BaseUrl when set, else the provider's own. Null for "generic" without a BaseUrl (a configuration error).</summary>
		public string? EffectiveBaseUrl
		{
			get
			{
				if (!string.IsNullOrWhiteSpace(BaseUrl)) return BaseUrl.Trim();
				return ResolveProvider() switch
				{
					AiModelProvider.Gemini => GeminiBaseUrl,
					AiModelProvider.OpenRouter => OpenRouterBaseUrl,
					_ => null,
				};
			}
		}

		/// <summary>The model id to call: Model when set, else the Gemini default for "gemini"; null for the other providers without a Model (a configuration error).</summary>
		public string? EffectiveModel =>
			!string.IsNullOrWhiteSpace(Model) ? Model.Trim() : ResolveProvider() == AiModelProvider.Gemini ? DefaultGeminiModel : null;

		/// <summary>Throws a not-configured <see cref="ChatModelException"/> when the provider is unknown, or the endpoint, model or Structured value is missing or wrong.</summary>
		public void Validate()
		{
			try { ResolveProvider(); }
			catch (InvalidOperationException ex) { throw new ChatModelException(ex.Message, isNotConfigured: true, inner: ex); }
			if (EffectiveBaseUrl == null)
				throw new ChatModelException($"{SectionName}:BaseUrl is required for provider '{Provider}'.", isNotConfigured: true);
			if (EffectiveModel == null)
				throw new ChatModelException($"{SectionName}:Model is required for provider '{Provider}'.", isNotConfigured: true);
			if (ResolveStructured() == null)
				throw new ChatModelException($"{SectionName}:Structured '{Structured}' is not known. Allowed values: json_object, json_schema, none.", isNotConfigured: true);
		}

		/// <summary>"json_object", "json_schema" or "none"; null for an unknown value.</summary>
		public string? ResolveStructured()
		{
			var text = string.IsNullOrWhiteSpace(Structured) ? "json_object" : Structured.Trim().ToLowerInvariant();
			return text is "json_object" or "json_schema" or "none" ? text : null;
		}

		/// <summary>The ApiKey setting, else the <see cref="ApiKeyEnvironmentVariable"/> environment variable; null when neither is set. Trimmed.</summary>
		public string? ResolveApiKey()
		{
			if (!string.IsNullOrWhiteSpace(ApiKey)) return ApiKey.Trim();
			var fromEnvironment = Environment.GetEnvironmentVariable(ApiKeyEnvironmentVariable);
			return string.IsNullOrWhiteSpace(fromEnvironment) ? null : fromEnvironment.Trim();
		}

		/// <summary>One line for the start-up log: provider, model and WHERE the key comes from. Never any part of the key.</summary>
		public string Describe()
		{
			string provider;
			try { provider = ResolveProvider().ToString().ToLowerInvariant(); }
			catch (InvalidOperationException ex) { return "AI model: " + ex.Message; }
			var key = !string.IsNullOrWhiteSpace(ApiKey) ? $"from the {SectionName}:ApiKey setting"
				: ResolveApiKey() != null ? $"from the {ApiKeyEnvironmentVariable} environment variable"
				: $"none ({SectionName}:ApiKey and {ApiKeyEnvironmentVariable} are not set; model calls fail and the assistants use their built-in answers)";
			return $"AI model: provider {provider}, model {EffectiveModel ?? "(not set)"}, API key {key}";
		}
	}
}
