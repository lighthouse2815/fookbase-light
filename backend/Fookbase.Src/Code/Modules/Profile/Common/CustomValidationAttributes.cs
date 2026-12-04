using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Profile.Common;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class OptionalHttpUrlAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is null ||
        value is string text &&
        (string.IsNullOrWhiteSpace(text) ||
         Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) &&
         (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps));
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class ValidProfileBirthDateAttribute : ValidationAttribute
{
    public override bool IsValid(object? value)
    {
        if (value is UpdateUserProfileRequest request &&
            request.DateOfBirth > DateOnly.FromDateTime(DateTime.Today))
        {
            // Preserve the endpoint's existing error code.
            throw new BusinessException(ErrorCode.PROFILE_BIRTH_DATE_IN_FUTURE);
        }

        return true;
    }
}
