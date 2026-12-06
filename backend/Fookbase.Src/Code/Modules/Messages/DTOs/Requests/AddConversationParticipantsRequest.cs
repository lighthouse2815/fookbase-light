using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Messages.Common;
using Fookbase.Api.Modules.Messages.Services;

namespace Fookbase.Api.Modules.Messages.DTOs.Requests;

public sealed record AddConversationParticipantsRequest(
    [Required(ErrorMessage = "Danh sách thành viên là bắt buộc.")]
    [MinLength(1, ErrorMessage = "Hãy chọn ít nhất {1} thành viên.")]
    [MaxLength(ConversationsService.MaximumGroupSize, ErrorMessage = "Chỉ được chọn tối đa {1} thành viên.")]
    [DistinctMessageIds(ErrorMessage = "Danh sách ID phải khác rỗng và không được trùng nhau.")]
    IReadOnlyList<Guid> UserIds);
