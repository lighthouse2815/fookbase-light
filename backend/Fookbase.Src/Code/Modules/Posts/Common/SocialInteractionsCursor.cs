using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Fookbase.Api.Modules.Posts.Common;

internal static class SocialInteractionsCursor
{
    private const int CursorVersion = 1;

    internal static TCursor? Decode<TCursor>(
        IDataProtectionProvider protectionProvider,
        string? value,
        Guid? viewerUserId,
        string purpose)
        where TCursor : class
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            if (value.Length is < 1 or > 4096)
            {
                throw new FormatException();
            }

            var cursor = JsonSerializer.Deserialize<TCursor>(CreateProtector(protectionProvider, viewerUserId, purpose).Unprotect(value));
            return cursor ?? throw new FormatException();
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException or ArgumentException)
        {
            throw new FormatException("The cursor is invalid.", exception);
        }
    }

    internal static string Encode<TCursor>(
        IDataProtectionProvider protectionProvider,
        TCursor cursor,
        Guid? viewerUserId,
        string purpose) =>
        CreateProtector(protectionProvider, viewerUserId, purpose).Protect(JsonSerializer.Serialize(cursor));

    private static IDataProtector CreateProtector(
        IDataProtectionProvider protectionProvider,
        Guid? viewerUserId,
        string purpose) =>
        protectionProvider.CreateProtector(
            "Fookbase.SocialInteractions", CursorVersion.ToString(),
            viewerUserId?.ToString("N") ?? "anonymous", purpose);
}
