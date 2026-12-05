using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.DTOs.Requests;
using Fookbase.Api.Modules.Posts.Config;

namespace Fookbase.Api.Modules.Events.Common;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class OptionalNonEmptyGuidAttribute : ValidationAttribute
{
    public override bool IsValid(object? validatedValue) => validatedValue is null || validatedValue is Guid identifier && identifier != Guid.Empty;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class RequiredEventHostIdAttribute : ValidationAttribute
{
    public override bool RequiresValidationContext => true;

    protected override ValidationResult? IsValid(
        object? validatedValue,
        ValidationContext validationContext)
    {
        var createEventRequest = (CreateEventRequest)validationContext.ObjectInstance;
        return validatedValue is null &&
            createEventRequest.HostType is EventHostType.GROUP or EventHostType.PAGE
                ? new ValidationResult(FormatErrorMessage(validationContext.DisplayName))
                : ValidationResult.Success;
    }
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class InitialEventStatusAttribute : ValidationAttribute
{
    public override bool IsValid(object? validatedValue) =>
        validatedValue is null or EventStatus.DRAFT or EventStatus.PUBLISHED;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class EventStartTimeAttribute : ValidationAttribute
{
    public override bool IsValid(object? validatedValue) => validatedValue is DateTimeOffset startsAtUtc && startsAtUtc != default;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class EventEndTimeAttribute : ValidationAttribute
{
    public override bool RequiresValidationContext => true;

    protected override ValidationResult? IsValid(
        object? validatedValue,
        ValidationContext validationContext)
    {
        var startsAtUtc = validationContext.ObjectInstance switch
        {
            CreateEventRequest createEventRequest => createEventRequest.StartsAtUtc,
            UpdateEventRequest updateEventRequest => updateEventRequest.StartsAtUtc,
            _ => throw new InvalidOperationException("Loại yêu cầu sự kiện không được hỗ trợ.")
        };
        return (DateTimeOffset?)validatedValue <= startsAtUtc
            ? new ValidationResult(FormatErrorMessage(validationContext.DisplayName))
            : ValidationResult.Success;
    }
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class EventOnlineUrlAttribute : ValidationAttribute
{
    public override bool RequiresValidationContext => true;

    protected override ValidationResult? IsValid(
        object? validatedValue,
        ValidationContext validationContext)
    {
        var locationType = validationContext.ObjectInstance switch
        {
            CreateEventRequest createEventRequest => createEventRequest.LocationType,
            UpdateEventRequest updateEventRequest => updateEventRequest.LocationType,
            _ => throw new InvalidOperationException("Loại yêu cầu sự kiện không được hỗ trợ.")
        };
        if (locationType != EventLocationType.ONLINE)
        {
            return ValidationResult.Success;
        }

        return Uri.TryCreate(
            (validatedValue as string)?.Trim(),
            UriKind.Absolute,
            out var onlineUri) &&
            onlineUri.Scheme is "http" or "https"
                ? ValidationResult.Success
                : new ValidationResult(FormatErrorMessage(validationContext.DisplayName));
    }
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class EventPostContentAttribute : ValidationAttribute
{
    public override bool RequiresValidationContext => true;

    protected override ValidationResult? IsValid(
        object? validatedValue,
        ValidationContext validationContext)
    {
        var createEventPostRequest = (CreateEventPostRequest)validationContext.ObjectInstance;
        return string.IsNullOrWhiteSpace(validatedValue as string) && createEventPostRequest.MediaIds is not { Count: > 0 }
            ? new ValidationResult(FormatErrorMessage(validationContext.DisplayName))
            : ValidationResult.Success;
    }
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class EventPostMediaIdsAttribute : ValidationAttribute
{
    public override bool RequiresValidationContext => true;

    protected override ValidationResult? IsValid(
        object? validatedValue,
        ValidationContext validationContext)
    {
        if (validatedValue is null)
        {
            return ValidationResult.Success;
        }

        var mediaIds = (IReadOnlyList<Guid>)validatedValue;
        var maximumAttachmentCount = (validationContext.GetService(typeof(PostsOptions)) as PostsOptions)
            ?.MaximumAttachments ?? new PostsOptions().MaximumAttachments;
        if (mediaIds.Count > maximumAttachmentCount)
        {
            return new ValidationResult($"Bài viết chỉ được có tối đa {maximumAttachmentCount} tệp đính kèm.");
        }

        return mediaIds.Contains(Guid.Empty) || mediaIds.Distinct().Count() != mediaIds.Count
            ? new ValidationResult("Mã tệp đính kèm phải hợp lệ và không được trùng lặp.")
            : ValidationResult.Success;
    }
}
