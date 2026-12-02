namespace Fookbase.Api.Modules.Admin.Domain.Enums;

public enum ModerationActionType
{
    DISMISS_REPORT,
    REMOVE_POST,
    REMOVE_COMMENT,
    REMOVE_STORY,
    WARN_USER,
    SUSPEND_USER,
    DISABLE_USER,
    UNSUSPEND_USER,
    ENABLE_USER,
    HIDE_PAGE,
    RESTORE_PAGE,
    LOCK_GROUP,
    UNLOCK_GROUP
}
