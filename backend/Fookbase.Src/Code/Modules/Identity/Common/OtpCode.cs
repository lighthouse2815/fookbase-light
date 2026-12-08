using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Fookbase.Api.Modules.Identity.Common;

internal static class OtpCode
{
    internal static string Create() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    internal static bool IsValid(string? code) =>
        code is { Length: 6 } && code.All(char.IsAsciiDigit);

    internal static string Hash(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    internal static bool MatchesHash(string expected, string supplied) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), Convert.FromHexString(supplied));
}
