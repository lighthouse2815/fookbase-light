using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.AdminAudit.DTOs.Requests;

public sealed record AdminAuditPageRequest(
    [StringLength(120)] string? Query = null,
    [RegularExpression("^(succeeded|failed|pending)$")] string? Outcome = null,
    [StringLength(128), ValidTimestampCursor] string? Cursor = null,
    [Range(1, 100)] int Limit = 25);
