namespace Fookbase.Api.Modules.Search.DTOs.Responses;

public sealed record ImageSearchPostResponse(Guid PostId, string Snippet, string? AuthorName, string ImageUrl);
