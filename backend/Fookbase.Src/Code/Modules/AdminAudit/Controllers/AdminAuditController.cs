using Fookbase.Api.Modules.AdminAudit.DTOs.Requests;
using Fookbase.Api.Modules.AdminAudit.DTOs.Responses;
using Fookbase.Api.Modules.AdminAudit.Services;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.AdminAudit.Controllers;

[ApiController]
[Route("api/admin/audit-log")]
[Authorize(Policy = AdminPolicy.Name)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AdminAuditController(AdminAuditService service) : ControllerBase
{
    [HttpGet]
    public Task<AdminAuditPageResponse> GetAsync(
        [FromQuery] AdminAuditPageRequest request,
        CancellationToken cancellationToken) => service.ListAsync(request, cancellationToken);
}
