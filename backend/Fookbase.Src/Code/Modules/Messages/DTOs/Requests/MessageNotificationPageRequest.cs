using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Messages.Services;

namespace Fookbase.Api.Modules.Messages.DTOs.Requests;

public sealed record MessageNotificationPageRequest(
    [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu phải không âm.")]
    int Offset = 0,

    [Range(1, MessagesService.MaximumLimit, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
    int Limit = MessagesService.MaximumLimit);
