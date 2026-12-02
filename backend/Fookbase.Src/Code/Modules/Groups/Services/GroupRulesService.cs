using Fookbase.Api.Modules.Groups.Common;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Groups.Mappers;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupRulesService(
    GroupsRepository repository,
    FookbaseUnitOfWork unitOfWork,
    GroupPostAccessService groupPostAccessService)
{
    public async Task<ApplicationResult<IReadOnlyList<GroupRuleResponse>>> GetRulesAsync(
        Guid groupId,
        Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        if (!await groupPostAccessService.CanViewGroupAsync(groupId, viewerUserId, cancellationToken))
        {
            return ApplicationResult<IReadOnlyList<GroupRuleResponse>>.Failure(GroupErrors.NotFound);
        }

        var rules = await repository.QueryRules(groupId)
            .Select(rule => GroupsMapper.ToRuleResponse(rule))
            .ToListAsync(cancellationToken);
        return ApplicationResult<IReadOnlyList<GroupRuleResponse>>.Success(rules);
    }

    public async Task<ApplicationResult<GroupRuleResponse>> CreateRuleAsync(
        Guid actorUserId,
        Guid groupId,
        CreateGroupRuleRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await CanManageRulesAsync(actorUserId, groupId, cancellationToken))
        {
            return ApplicationResult<GroupRuleResponse>.Failure(GroupErrors.Forbidden);
        }

        var rule = new GroupRule(
            Guid.NewGuid(),
            groupId,
            request.Title,
            request.Description,
            request.SortOrder);
        repository.AddGroupRule(rule);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<GroupRuleResponse>.Success(GroupsMapper.ToRuleResponse(rule));
    }

    public async Task<ApplicationResult<GroupRuleResponse>> UpdateRuleAsync(
        Guid actorUserId,
        Guid groupId,
        Guid ruleId,
        UpdateGroupRuleRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await CanManageRulesAsync(actorUserId, groupId, cancellationToken))
        {
            return ApplicationResult<GroupRuleResponse>.Failure(GroupErrors.Forbidden);
        }

        var rule = await repository.FindRuleAsync(ruleId, groupId, cancellationToken);
        if (rule is null)
        {
            return ApplicationResult<GroupRuleResponse>.Failure(GroupErrors.NotFound);
        }

        rule.Update(request.Title, request.Description, request.SortOrder);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<GroupRuleResponse>.Success(GroupsMapper.ToRuleResponse(rule));
    }

    public async Task<ApplicationResult> DeleteRuleAsync(
        Guid actorUserId,
        Guid groupId,
        Guid ruleId,
        CancellationToken cancellationToken = default)
    {
        if (!await CanManageRulesAsync(actorUserId, groupId, cancellationToken))
        {
            return ApplicationResult.Failure(GroupErrors.Forbidden);
        }

        var rule = await repository.FindRuleAsync(ruleId, groupId, cancellationToken);
        if (rule is null)
        {
            return ApplicationResult.Failure(GroupErrors.NotFound);
        }

        repository.RemoveGroupRule(rule);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult.Success();
    }

    private async Task<bool> CanManageRulesAsync(
        Guid actorUserId,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var role = await repository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken);
        return role is GroupMemberRole.OWNER or GroupMemberRole.ADMIN &&
            await repository.FindActiveGroupAsync(groupId, cancellationToken) is not null;
    }
}
