using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.Common;
using Fookbase.Api.Modules.Messages.Services;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Messages.DTOs.Requests;

public sealed record ConversationPageRequest(
    [ValidMessageCursor<ConversationCursor>(ErrorMessage = "Con trỏ phân trang không hợp lệ.")]
    string? Before = null,

    [Range(1, MessagesService.MaximumLimit, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
    int Limit = 20,
    bool IncludeArchived = false,

    [FromQuery(Name = "q")]
    [TrimmedStringLength(120, ErrorMessage = "Từ khóa tìm kiếm không được vượt quá {1} ký tự.")]
    string? Query = null);
