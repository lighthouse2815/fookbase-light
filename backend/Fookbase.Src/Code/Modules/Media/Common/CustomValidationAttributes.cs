using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Media.Config;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.DTOs.Requests;

namespace Fookbase.Api.Modules.Media.Common;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class SupportedMediaContentTypeAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is string text && MediaFormat.SupportedFormats.ContainsKey(text.Trim());
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class MediaUploadSizeLimitAttribute : ValidationAttribute
{
    public override bool RequiresValidationContext => true;

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        var request = (CreateUploadRequest)validationContext.ObjectInstance;
        if (request.ContentType is null ||
            !MediaFormat.SupportedFormats.TryGetValue(request.ContentType.Trim(), out var format))
        {
            return ValidationResult.Success;
        }

        var mediaOptions = (MediaOptions?)validationContext.GetService(typeof(MediaOptions))
            ?? throw new InvalidOperationException("Chưa đăng ký cấu hình kiểm tra tệp tải lên.");
        var maximumSize = format.MediaType == MediaType.IMAGE
            ? mediaOptions.MaximumImageSizeBytes
            : mediaOptions.MaximumVideoSizeBytes;
        return (long)value! > maximumSize
            ? new ValidationResult($"Dung lượng tệp không được vượt quá {maximumSize} byte.")
            : ValidationResult.Success;
    }
}
