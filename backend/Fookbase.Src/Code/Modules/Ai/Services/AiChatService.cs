using Fookbase.Api.Modules.Ai.Mappers;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using Fookbase.Api.Modules.Ai.Config;
using Fookbase.Api.Modules.Ai.DTOs.Requests;
using Fookbase.Api.Modules.Ai.DTOs.Responses;
using Fookbase.Api.Modules.Search.DTOs.Requests;
using Fookbase.Api.Modules.Search.Services;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Ai.Services;

public sealed class AiChatService(
    IHttpClientFactory httpClientFactory,
    AiChatOptions aiChatOptions,
    SearchService searchService,
    ILogger<AiChatService> logger)
{
    private const string SearchUsersFunction = "search_users";

    public async Task<AiChatResponse> ChatAsync(AiChatRequest request, Guid viewerUserId, CancellationToken cancellationToken)
    {
        if (!aiChatOptions.Enabled)
        {
            throw new BusinessException(ErrorCode.AI_CHAT_DISABLED);
        }

        var provider = aiChatOptions.Gemini;
        if (string.IsNullOrWhiteSpace(provider.ApiKey))
        {
            throw new BusinessException(ErrorCode.AI_CHAT_PROVIDER_NOT_CONFIGURED);
        }

        var input = BuildInput(request.History, request.Message.Trim());
        try
        {
            var client = httpClientFactory.CreateClient("ai-chat-gemini");
            using var response = await SendGeminiAsync(client, provider, input, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Gemini returned status {StatusCode}.", (int)response.StatusCode);
                throw new BusinessException(
                    response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500
                        ? ErrorCode.AI_CHAT_PROVIDERS_UNAVAILABLE
                        : ErrorCode.AI_CHAT_PROVIDER_FAILED);
            }

            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            if (TryReadFunctionCall(document.RootElement, out var functionCall))
            {
                return await SearchUsersAsync(functionCall, viewerUserId, cancellationToken);
            }

            var content = ReadGeminiOutputText(document.RootElement);
            if (string.IsNullOrWhiteSpace(content))
            {
                logger.LogWarning("Gemini returned no output text.");
                throw new BusinessException(ErrorCode.AI_CHAT_PROVIDERS_UNAVAILABLE);
            }

            return AiMapper.ToChatResponse(provider, content);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Gemini timed out.");
            throw new BusinessException(ErrorCode.AI_CHAT_PROVIDERS_UNAVAILABLE);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Gemini could not be reached.");
            throw new BusinessException(ErrorCode.AI_CHAT_PROVIDERS_UNAVAILABLE);
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Gemini returned an invalid response.");
            throw new BusinessException(ErrorCode.AI_CHAT_PROVIDERS_UNAVAILABLE);
        }
    }

    private Task<HttpResponseMessage> SendGeminiAsync(
        HttpClient client,
        AiChatProviderOptions provider,
        IReadOnlyList<AiInputMessage> input,
        CancellationToken cancellationToken)
    {
        var contents = input.Select(item => new
        {
            role = item.Role == "assistant" ? "model" : "user",
            parts = new[] { new { text = item.Content } }
        });
        var body = new
        {
            systemInstruction = new { parts = new[] { new { text = aiChatOptions.Instructions + "\n" +
                "Khi người dùng muốn tìm tài khoản trong Fookbase theo tên, hãy gọi search_users. " +
                "Nếu người dùng chỉ nhập một tên riêng mà không đặt câu hỏi khác, hãy hiểu là muốn tìm tài khoản theo tên đó. " +
                "Nếu chưa có tên, hãy hỏi tên cần tìm. Không tự bịa tài khoản, ID hoặc liên kết hồ sơ. " +
                "Mỗi lượt chỉ tìm một tên; kết quả tìm kiếm sẽ được ứng dụng hiển thị trực tiếp." } } },
            contents,
            tools = new[]
            {
                new
                {
                    functionDeclarations = new[]
                    {
                        new
                        {
                            name = SearchUsersFunction,
                            description = "Tìm tài khoản Fookbase theo tên hiển thị. Chỉ truyền tên cần tìm, bỏ các từ yêu cầu như tìm người dùng. Mỗi lượt chỉ gọi một lần.",
                            parameters = new
                            {
                                type = "OBJECT",
                                properties = new { query = new { type = "STRING", description = "Tên cần tìm, từ 2 đến 100 ký tự." } },
                                required = new[] { "query" }
                            }
                        }
                    }
                }
            }
        };
        return client.PostAsJsonAsync($"v1beta/models/{Uri.EscapeDataString(provider.Model)}:generateContent", body, cancellationToken);
    }

    private async Task<AiChatResponse> SearchUsersAsync(
        JsonElement functionCall,
        Guid viewerUserId,
        CancellationToken cancellationToken)
    {
        if (functionCall.GetPropertyOrNull("name") != SearchUsersFunction ||
            !functionCall.TryGetProperty("args", out var args) || args.ValueKind != JsonValueKind.Object)
        {
            throw new BusinessException(ErrorCode.AI_CHAT_PROVIDER_FAILED);
        }

        var query = args.GetPropertyOrNull("query")?.Trim();
        if (query is null || query.Length is < 2 or > 100)
        {
            return AiMapper.ToChatResponse(aiChatOptions.Gemini, "Bạn hãy nhập tên cần tìm từ 2 đến 100 ký tự.");
        }

        // Use the authenticated viewer's search rules; never accept an actor ID from the model.
        var results = await searchService.SearchAsync(
            viewerUserId, new SearchRequest(Query: query, Type: "people", Limit: 5), cancellationToken);
        var users = results.People.Select(AiMapper.ToUserSearchResponse).ToList();
        var content = users.Count == 0
            ? $"Không tìm thấy người dùng phù hợp với tên “{query}”. Bạn có thể thử tên khác."
            : $"Tìm thấy {users.Count} người dùng phù hợp với tên “{query}”" +
                (results.NextCursor is null ? "." : " (hiển thị tối đa 5 kết quả).") +
                " Bạn có thể mở hồ sơ bên dưới.";

        return new AiChatResponse(content, aiChatOptions.Gemini.Model) { Users = users };
    }

    private static bool TryReadFunctionCall(JsonElement response, out JsonElement functionCall)
    {
        functionCall = default;
        if (!response.TryGetProperty("candidates", out var candidates) || candidates.ValueKind != JsonValueKind.Array ||
            candidates.GetArrayLength() == 0 ||
            !candidates[0].TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object ||
            !content.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var part in parts.EnumerateArray())
        {
            if (part.ValueKind == JsonValueKind.Object && part.TryGetProperty("functionCall", out functionCall))
            {
                if (functionCall.ValueKind != JsonValueKind.Object)
                {
                    throw new BusinessException(ErrorCode.AI_CHAT_PROVIDER_FAILED);
                }

                return true;
            }
        }

        return false;
    }

    private IReadOnlyList<AiInputMessage> BuildInput(
        IReadOnlyList<AiChatHistoryMessage>? history,
        string message)
    {
        var input = new List<AiInputMessage>();
        foreach (var item in (history ?? []).TakeLast(aiChatOptions.MaximumHistoryMessages))
        {
            var validationContext = new ValidationContext(item);
            validationContext.InitializeServiceProvider(type => type == typeof(AiChatOptions) ? aiChatOptions : null);
            if (!Validator.TryValidateObject(item, validationContext, null, validateAllProperties: true))
            {
                continue;
            }

            input.Add(new AiInputMessage(item.Role!, item.Content!.Trim()));
        }

        input.Add(new AiInputMessage("user", message));
        return input;
    }

    private static string? ReadGeminiOutputText(JsonElement response)
    {
        if (!response.TryGetProperty("candidates", out var candidates) || candidates.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var candidate in candidates.EnumerateArray())
        {
            if (!candidate.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object ||
                !content.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var text = parts.EnumerateArray()
                .Select(part => part.GetPropertyOrNull("text"))
                .Where(part => !string.IsNullOrWhiteSpace(part));
            var output = string.Concat(text);
            if (!string.IsNullOrWhiteSpace(output))
            {
                return output;
            }
        }

        return null;
    }

    private sealed record AiInputMessage(string Role, string Content);
}

internal static class JsonElementExtensions
{
    public static string? GetPropertyOrNull(this JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
}
