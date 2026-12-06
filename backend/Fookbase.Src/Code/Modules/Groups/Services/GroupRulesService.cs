using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Groups.Mappers;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupRulesService(
    GroupsRepository groupsRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    GroupPostAccessService groupPostAccessService)
{
    public async Task<IReadOnlyList<GroupRuleResponse>> GetRulesAsync(
        Guid groupId,
        Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        if (!await groupPostAccessService.CanViewGroupAsync(groupId, viewerUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        var rules = await groupsRepository.QueryRules(groupId)
            .Select(rule => GroupsMapper.ToRuleResponse(rule))
            .ToListAsync(cancellationToken);
        return rules;
    }

    public async Task<GroupRuleResponse> CreateRuleAsync(
        Guid actorUserId,
        Guid groupId,
        CreateGroupRuleRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await CanManageRulesAsync(actorUserId, groupId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        var rule = new GroupRule(
            Guid.NewGuid(),
            groupId,
            request.Title,
            request.Description,
            request.SortOrder);
        groupsRepository.AddGroupRule(rule);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return GroupsMapper.ToRuleResponse(rule);
    }

    public async Task<GroupRuleResponse> UpdateRuleAsync(
        Guid actorUserId,
        Guid groupId,
        Guid ruleId,
        UpdateGroupRuleRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await CanManageRulesAsync(actorUserId, groupId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        var rule = await groupsRepository.FindRuleAsync(ruleId, groupId, cancellationToken);
        if (rule is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        rule.Update(request.Title, request.Description, request.SortOrder);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return GroupsMapper.ToRuleResponse(rule);
    }

    public async Task DeleteRuleAsync(
        Guid actorUserId,
        Guid groupId,
        Guid ruleId,
        CancellationToken cancellationToken = default)
    {
        if (!await CanManageRulesAsync(actorUserId, groupId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        var rule = await groupsRepository.FindRuleAsync(ruleId, groupId, cancellationToken);
        if (rule is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        groupsRepository.RemoveGroupRule(rule);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> CanManageRulesAsync(
        Guid actorUserId,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var role = await groupsRepository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken);
        return role is GroupMemberRole.OWNER or GroupMemberRole.ADMIN &&
            await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken) is not null;
    }
}
