using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Modules.Ads.Common;

[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class AdTargetUrlAttribute() : ValidationAttribute("Liên kết đích phải là URL HTTPS hợp lệ.")
{
    public override bool IsValid(object? value) => value is null || value is string url &&
        (string.IsNullOrWhiteSpace(url) ||
         Uri.TryCreate(url.Trim(), UriKind.Absolute, out var target) && target.Scheme == Uri.UriSchemeHttps);
}
