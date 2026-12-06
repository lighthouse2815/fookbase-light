using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Identity.Common;
using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Modules.Groups.DTOs.Requests;

public sealed record CreateGroupRuleRequest(
    [Required(ErrorMessage = "Tiêu đề nội quy là bắt buộc.")]
    [TrimmedStringLength(GroupRule.MaximumTitleLength, ErrorMessage = "Tiêu đề nội quy không được vượt quá {1} ký tự.")]
    string Title,

    [TrimmedStringLength(GroupRule.MaximumDescriptionLength, ErrorMessage = "Mô tả nội quy không được vượt quá {1} ký tự.")]
    string? Description,

    int SortOrder);
