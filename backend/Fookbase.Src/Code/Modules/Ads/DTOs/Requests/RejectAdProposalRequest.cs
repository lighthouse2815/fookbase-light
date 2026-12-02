using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Ads.Entities;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Ads.DTOs.Requests;

public sealed record RejectAdProposalRequest(
    [Required(ErrorMessage = "Lý do từ chối là bắt buộc.")]
    [TrimmedStringLength(AdProposal.MaximumRejectionReasonLength, ErrorMessage = "Lý do từ chối không được vượt quá {1} ký tự.")]
    string Reason);
