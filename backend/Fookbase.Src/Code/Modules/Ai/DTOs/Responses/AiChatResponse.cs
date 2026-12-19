namespace Fookbase.Api.Modules.Ai.DTOs.Responses;

public sealed record AiChatResponse(string Content, string Model)
{
    public IReadOnlyList<AiUserSearchResponse> Users { get; init; } = [];
}
