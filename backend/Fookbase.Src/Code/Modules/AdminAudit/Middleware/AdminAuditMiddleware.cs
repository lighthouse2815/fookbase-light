using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Fookbase.Api.Modules.AdminAudit.Common;
using Fookbase.Api.Modules.AdminAudit.Services;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Shared.Observability;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Fookbase.Api.Modules.AdminAudit.Middleware;

public sealed class AdminAuditMiddleware(
    RequestDelegate next,
    IServiceScopeFactory scopeFactory,
    ILogger<AdminAuditMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.GetEndpoint() is not RouteEndpoint endpoint ||
            endpoint.Metadata.GetMetadata<AdminAuditAttribute>() is null ||
            endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is not { } action ||
            endpoint.RoutePattern.RawText is not { } route ||
            !context.User.IsInRole(IdentityModuleConstants.Roles.Admin) ||
            !Guid.TryParse(context.User.FindFirstValue(JwtRegisteredClaimNames.Sub), out var actorId))
        {
            await next(context);
            return;
        }

        var request = context.Request;
        var operation = $"{action.ControllerName}.{action.ActionName}";
        var (targetType, targetId) = GetTarget(request, action.ControllerName, actorId);
        Guid id;
        // Audit writes use an independent scope from the action's transaction.
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var audit = scope.ServiceProvider.GetRequiredService<AdminAuditService>();
            id = await audit.BeginAsync(actorId, context.User.FindFirstValue(JwtRegisteredClaimNames.UniqueName),
                operation, request.Method.ToUpperInvariant(), route, targetType, targetId,
                RequestCorrelation.GetId(context), context.RequestAborted);
        }

        context.Response.OnCompleted(() => context.Response.HasStarted
            ? FinishEntryAsync(id, context.Response.StatusCode)
            : Task.CompletedTask);
        await next(context);
    }

    private async Task FinishEntryAsync(Guid id, int statusCode)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var audit = scope.ServiceProvider.GetRequiredService<AdminAuditService>();
            await audit.CompleteAsync(id, statusCode);
        }
        catch (Exception error)
        {
            logger.LogError(error, "Could not record HTTP result for admin audit entry {AuditEntryId}", id);
        }
    }

    private static (string Type, Guid? Id) GetTarget(HttpRequest request, string controller, Guid actorId)
    {
        Guid? IdFor(string key) => Guid.TryParse(request.RouteValues[key]?.ToString(), out var id) ? id : null;

        if (IdFor("userId") is { } userId) return ("user", userId);
        if (IdFor("reportId") is { } reportId) return ("report", reportId);
        if (IdFor("postId") is { } postId) return ("post", postId);
        if (IdFor("sessionId") is { } sessionId) return ("session", sessionId);
        if (IdFor("announcementId") is { } announcementId) return ("announcement", announcementId);
        if (controller == "AdminCommunities" && IdFor("targetId") is { } targetId)
            return (request.RouteValues["kind"]?.ToString()?.Equals("page", StringComparison.OrdinalIgnoreCase) == true ? "page" : "group", targetId);
        if (controller == "AdminAds")
            return IdFor("id") is { } proposalId ? ("adProposal", proposalId) : ("adBanner", null);
        return request.Path.StartsWithSegments("/api/auth") ? ("account", actorId) : ("system", null);
    }
}
