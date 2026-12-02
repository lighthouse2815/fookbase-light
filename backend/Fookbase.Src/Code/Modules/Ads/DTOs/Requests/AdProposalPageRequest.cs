using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Modules.Ads.DTOs.Requests;

public sealed record AdProposalPageRequest(
    [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu không được âm.")] int Offset = 0,
    [Range(1, 50, ErrorMessage = "Số đề xuất phải từ {1} đến {2}.")] int Limit = 20);
