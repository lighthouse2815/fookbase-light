using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Fookbase.Api.Modules.Events.Common;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Events.DTOs.Requests;

public sealed record UpdateEventRequest(
    [Required(ErrorMessage = "Tên sự kiện là bắt buộc.")]
    [TrimmedStringLength(160, ErrorMessage = "Tên sự kiện không được vượt quá {1} ký tự.")]
    string Name,

    [TrimmedStringLength(10_000, ErrorMessage = "Mô tả không được vượt quá {1} ký tự.")]
    string? Description,

    [Required(ErrorMessage = "Quyền riêng tư là bắt buộc.")]
    [EnumDataType(typeof(EventPrivacy), ErrorMessage = "Quyền riêng tư phải là public hoặc private.")]
    [property: JsonConverter(typeof(JsonStringEnumConverter<EventPrivacy>))]
    EventPrivacy? Privacy,

    [Required(ErrorMessage = "Loại địa điểm là bắt buộc.")]
    [EnumDataType(typeof(EventLocationType), ErrorMessage = "Địa điểm phải là physical hoặc online.")]
    [property: JsonConverter(typeof(JsonStringEnumConverter<EventLocationType>))]
    EventLocationType? LocationType,
    string? LocationName,
    string? Address,

    [EventOnlineUrl(ErrorMessage = "Sự kiện trực tuyến cần URL http hoặc https hợp lệ.")]
    string? OnlineUrl,

    [EventStartTime(ErrorMessage = "Thời gian bắt đầu là bắt buộc.")]
    DateTimeOffset StartsAtUtc,

    [EventEndTime(ErrorMessage = "Thời gian kết thúc phải sau thời gian bắt đầu.")]
    DateTimeOffset? EndsAtUtc,

    [OptionalNonEmptyGuid(ErrorMessage = "Mã định danh không được để trống.")]
    Guid? CoverMediaId = null,
    bool RemoveCover = false);
