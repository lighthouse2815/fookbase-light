namespace Fookbase.Api.Modules.Users.Common;

public static class UserProfileRoutes
{
    public const string Prefix = "api/user-profiles";

    public static string? AvatarUrl(Guid userId, Guid? mediaId) =>
        mediaId is null ? null : $"/{Prefix}/{userId}/avatar";

    public static string? CoverUrl(Guid userId, Guid? mediaId) =>
        mediaId is null ? null : $"/{Prefix}/{userId}/cover";
}
