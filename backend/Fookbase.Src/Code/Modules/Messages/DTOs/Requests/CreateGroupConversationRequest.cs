using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.Common;
using Fookbase.Api.Modules.Messages.Services;

namespace Fookbase.Api.Modules.Messages.DTOs.Requests;

public sealed record CreateGroupConversationRequest(
    [Required(ErrorMessage = "Tên cuộc trò chuyện nhóm là bắt buộc.")]
    [TrimmedStringLength(120, MinimumLength = 1, ErrorMessage = "Tên cuộc trò chuyện nhóm phải có từ {2} đến {1} ký tự.")]
    string Title,

    [Required(ErrorMessage = "Danh sách thành viên là bắt buộc.")]
    [MinLength(1, ErrorMessage = "Hãy chọn ít nhất {1} thành viên.")]
    [MaxLength(ConversationsService.MaximumGroupSize - 1, ErrorMessage = "Chỉ được chọn tối đa {1} thành viên.")]
    [DistinctMessageIds(ErrorMessage = "Danh sách ID phải khác rỗng và không được trùng nhau.")]
    IReadOnlyList<Guid> ParticipantUserIds,

    Guid? PhotoMediaId = null);
