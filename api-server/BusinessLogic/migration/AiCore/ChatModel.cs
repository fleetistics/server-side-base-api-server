namespace api_server.AiCore
{
	// Ported from mf5 (mf\AskFleet\ChatModel.cs). The tool types stay so a tool-calling assistant (the mf5 "Ask" pattern)
	// can use the same client later; Ask Bart and the AI Agent send plain requests without tools.

	public sealed record ChatToolSpec(string Name, string Description, string ParametersJson);

	/// <summary><paramref name="ThoughtSignature"/>: Gemini 3 sends an opaque signature with a function call and requires it back when the call is replayed; null for every other provider.</summary>
	public sealed record ChatToolCall(string Id, string Name, string ArgumentsJson, string? ThoughtSignature = null);

	public sealed record ChatMessage(string Role, string? Content, IReadOnlyList<ChatToolCall>? ToolCalls = null, string? ToolCallId = null)
	{
		public static ChatMessage System(string text) => new("system", text);
		public static ChatMessage User(string text) => new("user", text);
		public static ChatMessage Assistant(string? text, IReadOnlyList<ChatToolCall>? calls) => new("assistant", text, calls);
		public static ChatMessage Tool(string callId, string content) => new("tool", content, null, callId);
	}

	/// <summary>
	/// One chat-completions request. Without tools it is plain text in, text out (no tools and no tool choice are sent).
	/// <paramref name="MaxOutputTokens"/> replaces the setting for this request only. <paramref name="JsonSchema"/>: the reply must be one JSON object;
	/// how strongly the endpoint is asked for it is the setting <see cref="AiModelSettings.Structured"/> (the caller still validates the reply).
	/// <paramref name="Model"/>: null = the configured model.
	/// </summary>
	public sealed record ChatRequest(IReadOnlyList<ChatMessage> Messages, IReadOnlyList<ChatToolSpec>? Tools = null, int? MaxOutputTokens = null,
		string? JsonSchema = null, string? Model = null)
	{
		public IReadOnlyList<ChatToolSpec> ToolList => Tools ?? [];
	}

	/// <summary><paramref name="Provider"/> is the upstream provider that served the call when the endpoint says so (OpenRouter); null otherwise.</summary>
	public sealed record ChatReply(string? Content, IReadOnlyList<ChatToolCall> ToolCalls, int PromptTokens, int CompletionTokens,
		string? Model, string? FinishReason, string? Provider = null);

	/// <summary>One call to a chat model. Assistants only know this interface, so the vendor is replaceable by configuration.</summary>
	public interface IChatModelClient
	{
		/// <summary>The model's reply. Throws <see cref="ChatModelException"/> when the service cannot be reached, refuses, times out or is not configured.</summary>
		Task<ChatReply> CompleteAsync(ChatRequest request, CancellationToken cancellationToken);
	}

	public sealed class ChatModelException : Exception
	{
		public ChatModelException(string message, bool isTransient = false, bool isNotConfigured = false, int? statusCode = null, bool isTimeout = false, Exception? inner = null)
			: base(message, inner)
		{
			IsTransient = isTransient;
			IsNotConfigured = isNotConfigured;
			StatusCode = statusCode;
			IsTimeout = isTimeout;
		}

		/// <summary>Worth one retry (network, rate limit, provider outage). A timeout is transient but is not retried by the assistants (the user has waited long enough).</summary>
		public bool IsTransient { get; }
		public bool IsNotConfigured { get; }
		public bool IsTimeout { get; }
		public int? StatusCode { get; }
	}
}
