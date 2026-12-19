using Fookbase.Api.Modules.Ai.Mappers;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Fookbase.Api.Modules.Ai.Config;
using Fookbase.Api.Modules.Ai.DTOs.Requests;
using Fookbase.Api.Modules.Ai.DTOs.Responses;
using Fookbase.Api.Modules.Search.DTOs.Requests;
using Fookbase.Api.Modules.Search.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Google.GenAI;
using Google.GenAI.Types;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Repositories;

namespace Fookbase.Api.Modules.Ai.Services;

public sealed class AiChatService(
    IHttpClientFactory httpClientFactory,
    AiChatOptions aiChatOptions,
    SearchService searchService,
    MediaRepository mediaRepository,
    AiImageEmbeddingService imageEmbeddingService,
    AiImageRerankingService imageRerankingService,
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

        if (request.ImageMediaId is { } imageMediaId)
        {
            return await SearchImageAsync(imageMediaId, viewerUserId, cancellationToken);
        }

        var input = BuildInput(request.History, request.Message!.Trim());
        using var client = new Client(
            vertexAI: false,
            apiKey: provider.ApiKey,
            httpOptions: new HttpOptions
            {
                BaseUrl = provider.ApiBaseUrl.TrimEnd('/'),
                ApiVersion = "v1beta",
                RetryOptions = new HttpRetryOptions { Attempts = 1 }
            },
            clientOptions: new ClientOptions
            {
                HttpClientFactory = () => httpClientFactory.CreateClient("ai-chat-gemini")
            });
        var response = await client.Models.GenerateContentAsync(
            provider.Model, input, BuildGenerationConfig(), cancellationToken);
        if (response.FunctionCalls?.FirstOrDefault() is { } functionCall)
        {
            return await SearchUsersAsync(functionCall, viewerUserId, cancellationToken);
        }

        var content = response.Candidates?
            .Select(candidate => string.Concat(candidate.Content?.Parts?
                .Where(part => part.Thought != true)
                .Select(part => part.Text) ?? []))
            .FirstOrDefault(text => !string.IsNullOrWhiteSpace(text));
        if (string.IsNullOrWhiteSpace(content))
        {
            logger.LogWarning("Gemini returned no output text.");
            throw new BusinessException(ErrorCode.AI_CHAT_PROVIDERS_UNAVAILABLE);
        }

        return AiMapper.ToChatResponse(provider, content);
    }

    private GenerateContentConfig BuildGenerationConfig() => new()
    {
        AutomaticContinuation = false,
        SystemInstruction = new Content
        {
            Parts = [new Part { Text = aiChatOptions.Instructions + "\n" +
                "Khi người dùng muốn tìm tài khoản trong Fookbase theo tên, hãy gọi search_users. " +
                "Nếu người dùng chỉ nhập một tên riêng mà không đặt câu hỏi khác, hãy hiểu là muốn tìm tài khoản theo tên đó. " +
                "Nếu chưa có tên, hãy hỏi tên cần tìm. Không tự bịa tài khoản, ID hoặc liên kết hồ sơ. " +
                "Mỗi lượt chỉ tìm một tên; kết quả tìm kiếm sẽ được ứng dụng hiển thị trực tiếp." }]
        },
        Tools =
        [
            new Tool
            {
                FunctionDeclarations =
                [
                    new FunctionDeclaration
                    {
                        Name = SearchUsersFunction,
                        Description = "Tìm tài khoản Fookbase theo tên hiển thị. Chỉ truyền tên cần tìm, bỏ các từ yêu cầu như tìm người dùng. Mỗi lượt chỉ gọi một lần.",
                        Parameters = new Schema
                        {
                            Type = Google.GenAI.Types.Type.Object,
                            Properties = new Dictionary<string, Schema>
                            {
                                ["query"] = new()
                                {
                                    Type = Google.GenAI.Types.Type.String,
                                    Description = "Tên cần tìm, từ 2 đến 100 ký tự."
                                }
                            },
                            Required = ["query"]
                        }
                    }
                ]
            }
        ]
    };

    private async Task<AiChatResponse> SearchImageAsync(Guid mediaId, Guid viewerUserId, CancellationToken cancellationToken)
    {
        if (!aiChatOptions.ImageSearch.Enabled)
        {
            throw new BusinessException(ErrorCode.INVALID_REQUEST with { Message = "Chức năng tìm bài bằng ảnh chưa được bật." });
        }

        var asset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not { IsReady: true, MediaType: MediaType.IMAGE } || asset.OwnerUserId != viewerUserId)
        {
            throw new BusinessException(ErrorCode.INVALID_ATTACHMENT_MEDIA);
        }

        try
        {
            var queryImage = await imageEmbeddingService.DownloadAsync(asset, cancellationToken);
            var embedding = asset.ImageEmbeddingModel == aiChatOptions.ImageSearch.IndexKey && asset.ImageEmbedding is not null
                ? asset.ImageEmbedding
                : await imageEmbeddingService.CreateAsync(queryImage, cancellationToken);
            var (candidates, pending) = await searchService.SearchPostsByImageAsync(viewerUserId, embedding,
                aiChatOptions.ImageSearch.IndexKey, aiChatOptions.ImageSearch.MinimumSimilarity,
                aiChatOptions.ImageSearch.CandidateLimit, cancellationToken);
            var posts = await imageRerankingService.RankAsync(queryImage, candidates, cancellationToken);
            var content = posts.Count == 0
                ? "Chưa tìm thấy bài viết có ảnh đủ tương đồng với ảnh bạn gửi."
                : $"Tìm thấy {posts.Count} bài viết có ảnh tương tự. Bạn có thể mở bài bên dưới.";
            if (pending) content += " Một số ảnh bài viết đang được lập chỉ mục; bạn có thể thử lại sau để có thêm kết quả.";
            return new AiChatResponse(content, aiChatOptions.ImageSearch.Model) { Posts = posts };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is not BusinessException)
        {
            logger.LogWarning(exception, "Image search failed for media {MediaId}.", mediaId);
            throw new BusinessException(ErrorCode.AI_CHAT_PROVIDERS_UNAVAILABLE);
        }
    }

    private async Task<AiChatResponse> SearchUsersAsync(
        FunctionCall functionCall,
        Guid viewerUserId,
        CancellationToken cancellationToken)
    {
        if (functionCall.Name != SearchUsersFunction || functionCall.Args is not { } args)
        {
            throw new BusinessException(ErrorCode.AI_CHAT_PROVIDER_FAILED);
        }

        args.TryGetValue("query", out var queryValue);
        var query = queryValue switch
        {
            string value => value.Trim(),
            JsonElement { ValueKind: JsonValueKind.String } value => value.GetString()?.Trim(),
            _ => null
        };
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

    private List<Content> BuildInput(
        IReadOnlyList<AiChatHistoryMessage>? history,
        string message)
    {
        var input = new List<Content>();
        foreach (var item in (history ?? []).TakeLast(aiChatOptions.MaximumHistoryMessages))
        {
            var validationContext = new ValidationContext(item);
            validationContext.InitializeServiceProvider(type => type == typeof(AiChatOptions) ? aiChatOptions : null);
            if (!Validator.TryValidateObject(item, validationContext, null, validateAllProperties: true))
            {
                continue;
            }

            input.Add(new Content
            {
                Role = item.Role == "assistant" ? "model" : "user",
                Parts = [new Part { Text = item.Content!.Trim() }]
            });
        }

        input.Add(new Content { Role = "user", Parts = [new Part { Text = message }] });
        return input;
    }
}
