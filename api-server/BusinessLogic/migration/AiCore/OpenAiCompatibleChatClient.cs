using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace api_server.AiCore
{
	/// <summary>
	/// Chat-completions client for any OpenAI-compatible endpoint; Gemini's is the default. Endpoint, model, key and request options come from
	/// <see cref="AiModelSettings"/> (configuration section Ai:Model). Ported from mf5 (mf\AskFleet\OpenAiCompatibleChatClient.cs), plus JSON reply modes
	/// (<see cref="AiModelSettings.Structured"/>) and a timeout that is reported as such.
	/// </summary>
	public sealed class OpenAiCompatibleChatClient : IChatModelClient
	{
		/// <summary>The named HttpClient this client uses (registered in DiHelper).</summary>
		public const string HttpClientName = "AiModel";

		public OpenAiCompatibleChatClient(IHttpClientFactory httpClientFactory, AiModelSettings settings, ILogger<OpenAiCompatibleChatClient> logger)
		{
			mHttpClientFactory = httpClientFactory;
			mSettings = settings;
			mLogger = logger;
		}

		public async Task<ChatReply> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
		{
			mSettings.Validate();
			var provider = mSettings.ResolveProvider();
			var apiKey = mSettings.ResolveApiKey()
				?? throw new ChatModelException($"No API key: set the {AiModelSettings.SectionName}:ApiKey setting or the {AiModelSettings.ApiKeyEnvironmentVariable} environment variable.", isNotConfigured: true);

			using var message = new HttpRequestMessage(HttpMethod.Post, mSettings.EffectiveBaseUrl!.TrimEnd('/') + "/chat/completions")
			{
				Content = new StringContent(BuildRequestBody(request, mSettings).ToJsonString(), Encoding.UTF8, "application/json"),
			};
			message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
			if (provider == AiModelProvider.OpenRouter)
			{
				if (!string.IsNullOrWhiteSpace(mSettings.AppReferer)) message.Headers.TryAddWithoutValidation("HTTP-Referer", mSettings.AppReferer);
				if (!string.IsNullOrWhiteSpace(mSettings.AppTitle)) message.Headers.TryAddWithoutValidation("X-Title", mSettings.AppTitle);
			}

			// A real abort: the HTTP call itself is cancelled when the time is up (the prototype only stopped waiting).
			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, mSettings.TimeoutSeconds)));
			HttpResponseMessage response;
			string body;
			try
			{
				var client = mHttpClientFactory.CreateClient(HttpClientName);
				response = await client.SendAsync(message, timeout.Token);
				body = await response.Content.ReadAsStringAsync(timeout.Token);
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				throw new ChatModelException($"The model did not answer within {mSettings.TimeoutSeconds} s.", isTransient: true, isTimeout: true);
			}
			catch (HttpRequestException ex)
			{
				// The reason (name not resolved, connection refused, certificate ...) is in the innermost exception. Connection errors never contain the request, so the key cannot leak here.
				Exception innermost = ex;
				while (innermost.InnerException != null) innermost = innermost.InnerException;
				throw new ChatModelException($"The model service could not be reached ({innermost.GetType().Name}: {truncate(innermost.Message, 200)}).", isTransient: true, inner: ex);
			}

			using (response)
			{
				if (!response.IsSuccessStatusCode)
				{
					var code = (int)response.StatusCode;
					var description = describeFailure(code, body, apiKey);
					mLogger.LogWarning("AI model call failed: HTTP {Status}: {Description}", code, description);
					var transient = response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || code >= 500;
					throw new ChatModelException(description, transient, statusCode: code);
				}
				return ParseReply(body);
			}
		}

		/// <summary>Google's documented value for a replayed function call that has no real signature (Gemini 3 validates it, this skips the check).</summary>
		public const string DummyThoughtSignature = "skip_thought_signature_validator";

		/// <summary>The JSON sent to the endpoint. Public so tests can check the wire format without a network.</summary>
		public static JsonObject BuildRequestBody(ChatRequest request, AiModelSettings settings)
		{
			settings.Validate();
			var dialect = settings.ResolveProvider();
			var messages = new JsonArray();
			foreach (var m in request.Messages)
			{
				var node = new JsonObject { ["role"] = m.Role };
				if (m.ToolCallId != null) node["tool_call_id"] = m.ToolCallId;
				node["content"] = m.Content;
				if (m.ToolCalls is { Count: > 0 })
				{
					var calls = new JsonArray();
					foreach (var call in m.ToolCalls)
					{
						var callNode = new JsonObject
						{
							["id"] = call.Id,
							["type"] = "function",
							["function"] = new JsonObject { ["name"] = call.Name, ["arguments"] = call.ArgumentsJson },
						};
						if (dialect == AiModelProvider.Gemini)
						{
							// Gemini 3 rejects a replayed function call without a thought signature; only the first of parallel calls carries one.
							var signature = !string.IsNullOrEmpty(call.ThoughtSignature) ? call.ThoughtSignature : calls.Count == 0 ? DummyThoughtSignature : null;
							if (signature != null)
								callNode["extra_content"] = new JsonObject { ["google"] = new JsonObject { ["thought_signature"] = signature } };
						}
						calls.Add(callNode);
					}
					node["tool_calls"] = calls;
				}
				messages.Add(node);
			}

			var body = new JsonObject
			{
				["model"] = request.Model ?? settings.EffectiveModel,
				["messages"] = messages,
			};
			if (request.ToolList.Count > 0)
			{
				var tools = new JsonArray();
				foreach (var tool in request.ToolList)
				{
					tools.Add(new JsonObject
					{
						["type"] = "function",
						["function"] = new JsonObject
						{
							["name"] = tool.Name,
							["description"] = tool.Description,
							["parameters"] = JsonNode.Parse(tool.ParametersJson),
						},
					});
				}
				body["tools"] = tools;
				body["tool_choice"] = string.Equals(settings.ToolChoice?.Trim(), "required", StringComparison.OrdinalIgnoreCase) ? "required" : "auto";
			}
			if (request.JsonSchema != null)
			{
				var format = responseFormat(request.JsonSchema, settings.ResolveStructured()!);
				if (format != null) body["response_format"] = format;
			}
			body["temperature"] = settings.Temperature;
			body["max_tokens"] = request.MaxOutputTokens ?? settings.MaxOutputTokens;
			var reasoning = settings.Reasoning?.Trim().ToLowerInvariant();
			if (dialect == AiModelProvider.Gemini)
			{
				// Google's control is reasoning_effort (minimal / low / medium / high); "none" is only accepted by Gemini 2.5 Flash, so "off" maps to "minimal".
				if (reasoning == "off") body["reasoning_effort"] = "minimal";
				else if (reasoning is "low" or "medium" or "high") body["reasoning_effort"] = reasoning;
			}
			else if (dialect == AiModelProvider.OpenRouter)
			{
				if (reasoning == "off") body["reasoning"] = new JsonObject { ["enabled"] = false };
				else if (reasoning is "low" or "medium" or "high") body["reasoning"] = new JsonObject { ["effort"] = reasoning };
				addOpenRouterProvider(body, settings);
			}

			if (!string.IsNullOrWhiteSpace(settings.ExtraRequestJson) && JsonNode.Parse(settings.ExtraRequestJson) is JsonObject extra)
			{
				foreach (var property in extra.ToList())
				{
					extra.Remove(property.Key);
					body[property.Key] = property.Value;
				}
			}
			return body;
		}

		/// <summary>
		/// response_format for a request that wants JSON. json_schema sends the schema in strict mode without minItems / maxItems (strict mode rejects them;
		/// the assistant checks those limits itself). Null for "none".
		/// </summary>
		private static JsonObject? responseFormat(string schemaJson, string mode)
		{
			if (mode == "json_object") return new JsonObject { ["type"] = "json_object" };
			if (mode != "json_schema") return null;
			var schema = JsonNode.Parse(schemaJson) ?? new JsonObject();
			stripArrayLimits(schema);
			return new JsonObject
			{
				["type"] = "json_schema",
				["json_schema"] = new JsonObject { ["name"] = "answer", ["strict"] = true, ["schema"] = schema },
			};
		}

		private static void stripArrayLimits(JsonNode node)
		{
			if (node is JsonObject obj)
			{
				obj.Remove("minItems");
				obj.Remove("maxItems");
				foreach (var child in obj.Select(p => p.Value).Where(v => v != null).ToList()) stripArrayLimits(child!);
			}
			else if (node is JsonArray array)
			{
				foreach (var child in array.Where(v => v != null).ToList()) stripArrayLimits(child!);
			}
		}

		/// <summary>OpenRouter's routing preferences (data policy, order or sort) as the "provider" object; nothing when none is configured.</summary>
		private static void addOpenRouterProvider(JsonObject body, AiModelSettings settings)
		{
			var provider = new JsonObject();
			var dataCollection = settings.DataCollection?.Trim().ToLowerInvariant();
			if (dataCollection is "deny" or "allow") provider["data_collection"] = dataCollection;
			var order = (settings.ProviderOrder ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			if (order.Length > 0)
			{
				var names = new JsonArray();
				foreach (var name in order) names.Add(name);
				provider["order"] = names;
				provider["allow_fallbacks"] = settings.ProviderAllowFallbacks;
			}
			else
			{
				var sort = settings.ProviderSort?.Trim().ToLowerInvariant();
				if (sort is "latency" or "throughput" or "price") provider["sort"] = sort;
			}
			if (provider.Count > 0) body["provider"] = provider;
		}

		public static ChatReply ParseReply(string json)
		{
			JsonDocument document;
			try { document = JsonDocument.Parse(json); }
			catch (JsonException ex) { throw new ChatModelException("The model service returned something that is not JSON.", isTransient: true, inner: ex); }
			using (document)
			{
				var root = document.RootElement;
				// Some gateways answer 200 with an error object; Gemini may wrap it in an array: [{"error":{...}}]
				if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0) root = root[0];
				if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
				{
					var text = error.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : "unknown error";
					var code = error.TryGetProperty("code", out var c) && c.TryGetInt32(out var number) ? number : (int?)null;
					throw new ChatModelException($"The model service reported an error: {truncate(text, 300)}", isTransient: code is 408 or 429 or >= 500, statusCode: code);
				}
				if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
					throw new ChatModelException("The model service returned no choices.", isTransient: true);

				var choice = choices[0];
				if (!choice.TryGetProperty("message", out var msg) || msg.ValueKind != JsonValueKind.Object)
					throw new ChatModelException("The model service returned a choice without a message.", isTransient: true);
				string? content = msg.TryGetProperty("content", out var contentElement) && contentElement.ValueKind == JsonValueKind.String ? contentElement.GetString() : null;

				var calls = new List<ChatToolCall>();
				if (msg.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.ValueKind == JsonValueKind.Array)
				{
					foreach (var call in toolCalls.EnumerateArray())
					{
						if (!call.TryGetProperty("function", out var fn)) continue;
						var name = fn.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
						if (string.IsNullOrWhiteSpace(name)) continue;
						string args = "{}";
						if (fn.TryGetProperty("arguments", out var a))
						{
							// Models usually send a JSON string; a few send the object itself.
							args = a.ValueKind == JsonValueKind.String ? (a.GetString() ?? "{}") : a.ValueKind == JsonValueKind.Null ? "{}" : a.GetRawText();
						}
						var id = call.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(i.GetString()) ? i.GetString()! : "call_" + (calls.Count + 1);
						calls.Add(new ChatToolCall(id, name!, string.IsNullOrWhiteSpace(args) ? "{}" : args, readThoughtSignature(call)));
					}
				}

				int promptTokens = 0, completionTokens = 0;
				if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
				{
					if (usage.TryGetProperty("prompt_tokens", out var p) && p.TryGetInt32(out var pt)) promptTokens = pt;
					if (usage.TryGetProperty("completion_tokens", out var cpl) && cpl.TryGetInt32(out var ct)) completionTokens = ct;
				}
				var model = root.TryGetProperty("model", out var modelElement) && modelElement.ValueKind == JsonValueKind.String ? modelElement.GetString() : null;
				var finish = choice.TryGetProperty("finish_reason", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null;
				var provider = root.TryGetProperty("provider", out var providerElement) && providerElement.ValueKind == JsonValueKind.String ? providerElement.GetString() : null;
				return new ChatReply(content, calls, promptTokens, completionTokens, model, finish, string.IsNullOrWhiteSpace(provider) ? null : provider.Trim());
			}
		}

		/// <summary>Gemini's OpenAI-compatible reply puts the signature at tool_calls[].extra_content.google.thought_signature; other endpoints send none.</summary>
		private static string? readThoughtSignature(JsonElement call)
		{
			if (call.TryGetProperty("extra_content", out var extra) && extra.ValueKind == JsonValueKind.Object
				&& extra.TryGetProperty("google", out var google) && google.ValueKind == JsonValueKind.Object
				&& google.TryGetProperty("thought_signature", out var signature) && signature.ValueKind == JsonValueKind.String
				&& !string.IsNullOrEmpty(signature.GetString()))
				return signature.GetString();
			return null;
		}

		/// <summary>What went wrong, for logs (never shown to users). Includes the provider's own explanation, with the API key removed.</summary>
		private static string describeFailure(int code, string body, string apiKey)
		{
			var summary = code switch
			{
				401 or 403 => "The model service rejected the API key.",
				402 => "The model service account has no credit.",
				404 => "The model service does not know this model or endpoint.",
				429 => "The model service is rate limiting requests.",
				>= 500 => "The model service had a problem.",
				_ => "The model service refused the request.",
			};
			var detail = providerMessage(body);
			if (detail != null) detail = detail.Replace(apiKey, "***");
			return detail == null ? summary : $"{summary} Provider says: {truncate(detail, 300)}";
		}

		private static string? providerMessage(string body)
		{
			if (string.IsNullOrWhiteSpace(body)) return null;
			try
			{
				using var document = JsonDocument.Parse(body);
				var root = document.RootElement;
				if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0) root = root[0];
				if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var error))
				{
					if (error.ValueKind == JsonValueKind.String) return error.GetString();
					if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
						return message.GetString();
				}
			}
			catch (JsonException) { }
			return body.Length > 200 ? body[..200] : body;
		}

		private static string truncate(string? text, int max) => text == null ? "" : text.Length <= max ? text : text[..max] + "...";

		private readonly IHttpClientFactory mHttpClientFactory;
		private readonly AiModelSettings mSettings;
		private readonly ILogger mLogger;
	}
}
