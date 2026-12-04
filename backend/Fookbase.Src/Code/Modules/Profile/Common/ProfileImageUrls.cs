using Fookbase.Api.Modules.Profile.Domain.Enums;

namespace Fookbase.Api.Modules.Profile.Common;

internal static class ProfileImageUrls
{
    private const string CloudinaryBase = "https://res.cloudinary.com/zsesh7pz/image/upload/";

    internal const string DefaultCover = CloudinaryBase + "v1796268552/anhbia.gif";

    internal static string DefaultAvatar(Gender gender = Gender.PREFER_NOT_TO_SAY) => gender switch
    {
        Gender.FEMALE => CloudinaryBase + "v1796268562/nu.jpg",
        Gender.MALE => CloudinaryBase + "v1796268556/nam.jpg",
        Gender.OTHER => CloudinaryBase + "v1796268570/gioitinhthu3.jpg",
        _ => CloudinaryBase + "v1796268566/khongmuoncongkhai.jpg"
    };
}
