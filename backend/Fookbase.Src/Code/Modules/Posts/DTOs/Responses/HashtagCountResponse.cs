namespace Fookbase.Api.Modules.Posts.DTOs.Responses;

public sealed record HashtagCountResponse(string Tag, string DisplayName, int PostCount);
