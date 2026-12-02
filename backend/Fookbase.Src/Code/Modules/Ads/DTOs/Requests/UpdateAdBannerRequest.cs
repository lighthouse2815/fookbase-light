using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Fookbase.Api.Modules.Ads.Common;
using Fookbase.Api.Modules.Ads.Entities;
using Fookbase.Api.Modules.Events.Common;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Ads.DTOs.Requests;

public sealed record UpdateAdBannerRequest(
    [OptionalNonEmptyGuid(ErrorMessage = "Mã người dùng của banner không hợp lệ.")]
    Guid? UserId,

    [Required(ErrorMessage = "Tên nhà tài trợ là bắt buộc.")]
    [TrimmedStringLength(AdBanner.MaximumSponsorNameLength, ErrorMessage = "Tên nhà tài trợ không được vượt quá {1} ký tự.")]
    string SponsorName,

    [Required(ErrorMessage = "Mô tả ảnh là bắt buộc.")]
    [TrimmedStringLength(AdBanner.MaximumAltTextLength, ErrorMessage = "Mô tả ảnh không được vượt quá {1} ký tự.")]
    string AltText,

    [NonEmptyGuid(ErrorMessage = "Mã ảnh banner là bắt buộc.")]
    Guid MediaId,

    [Required(ErrorMessage = "Liên kết đích là bắt buộc.")]
    [TrimmedStringLength(AdBanner.MaximumTargetUrlLength, ErrorMessage = "Liên kết đích không được vượt quá {1} ký tự.")]
    [AdTargetUrl]
    string TargetUrl,

    [property: JsonRequired]
    bool Enabled);
