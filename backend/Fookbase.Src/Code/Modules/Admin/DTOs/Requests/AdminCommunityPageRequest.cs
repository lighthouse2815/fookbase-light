using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Modules.Admin.DTOs.Requests;

public sealed record AdminCommunityPageRequest(
    [StringLength(120, ErrorMessage = "Từ khóa tìm kiếm không được vượt quá {1} ký tự.")]
    string? Query = null,

    [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu không được âm.")]
    int Offset = 0,

    [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
    int Limit = 20);
