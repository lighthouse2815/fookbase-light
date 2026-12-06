using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Messages.DTOs.Requests;

public sealed record UpdateConversationRequest(
    [TrimmedStringLength(120, MinimumLength = 1, ErrorMessage = "Tên cuộc trò chuyện nhóm phải có từ {2} đến {1} ký tự.")]
    string? Title = null,

    Guid? PhotoMediaId = null,
    bool RemovePhoto = false,
    DateTimeOffset? MutedUntilUtc = null,
    bool? Archived = null,

    [TrimmedStringLength(80, ErrorMessage = "Biệt danh không được vượt quá {1} ký tự.")]
    string? Nickname = null);
