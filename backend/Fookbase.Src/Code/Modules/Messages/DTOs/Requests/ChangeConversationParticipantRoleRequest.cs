using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Messages.Common;

namespace Fookbase.Api.Modules.Messages.DTOs.Requests;

public sealed record ChangeConversationParticipantRoleRequest(
    [Required(ErrorMessage = "Vai trò thành viên là bắt buộc.")]
    [ConversationParticipantRole(ErrorMessage = "Vai trò phải là admin hoặc member.")]
    string Role);
