using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Fookbase.Api.Modules.Messages.DTOs.Requests;

public sealed class MessagePageRequest
{
    [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu phải không âm.")]
    public int Offset { get; init; }

    [BindRequired]
    [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
    public int Limit { get; init; }
}
