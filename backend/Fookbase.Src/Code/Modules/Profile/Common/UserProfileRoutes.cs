namespace Fookbase.Api.Modules.Profile.Common;

public static class UserProfileRoutes
{
    public const string Prefix = "api/user-profiles";

    public static string AvatarUrl(Guid userId) => $"/{Prefix}/{userId}/avatar";

    public static string CoverUrl(Guid userId) => $"/{Prefix}/{userId}/cover";
}
