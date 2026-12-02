using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Posts.Services;

public enum PostsServiceError
{
    NONE,
    POST_NOT_FOUND,
    COMMENT_NOT_FOUND,
    PARENT_COMMENT_NOT_FOUND,
    FORBIDDEN,
    RELATIONSHIP_BLOCKED,
    INVALID_PARENT_COMMENT,
    MEDIA_NOT_ATTACHED,
    INVALID_POST_TYPE,
    PROFILE_MEDIA_POST_NOT_EDITABLE
}

public sealed record PostsServiceResult<T>(T? Value, PostsServiceError Error)
{
    public bool Succeeded => Error == PostsServiceError.NONE;

    public static PostsServiceResult<T> Success(T value) => new(value, PostsServiceError.NONE);

    public static PostsServiceResult<T> Failure(PostsServiceError error) => new(default, error);
}

internal static class PostsServiceResultExtensions
{
    internal static ApplicationResult<T> ToApplicationResult<T>(this PostsServiceResult<T> result) =>
        result.Succeeded
            ? ApplicationResult<T>.Success(result.Value!)
            : ApplicationResult<T>.Failure(result.Error.ToApplicationError());

    internal static ApplicationResult ToApplicationResult(this PostsServiceError error) =>
        error == PostsServiceError.NONE
            ? ApplicationResult.Success()
            : ApplicationResult.Failure(error.ToApplicationError());

    internal static ApplicationError ToApplicationError(this PostsServiceError error) => error switch
    {
        PostsServiceError.POST_NOT_FOUND => new(
            "post_not_found", "The post was not found.", ApplicationErrorType.NOT_FOUND),
        PostsServiceError.COMMENT_NOT_FOUND => new(
            "comment_not_found", "The comment was not found.", ApplicationErrorType.NOT_FOUND),
        PostsServiceError.PARENT_COMMENT_NOT_FOUND => new(
            "parent_comment_not_found", "The parent comment was not found.", ApplicationErrorType.NOT_FOUND),
        PostsServiceError.FORBIDDEN => new(
            ErrorCode.FORBIDDEN, "You are not allowed to perform this operation.", ApplicationErrorType.FORBIDDEN),
        PostsServiceError.RELATIONSHIP_BLOCKED => new(
            "relationship_unavailable", "This interaction is unavailable.", ApplicationErrorType.CONFLICT),
        PostsServiceError.INVALID_PARENT_COMMENT => new(
            "invalid_parent_comment", "A reply can only target a top-level comment on the same post.", ApplicationErrorType.VALIDATION),
        PostsServiceError.MEDIA_NOT_ATTACHED => new(
            "media_not_attached", "The media is not attached to this post.", ApplicationErrorType.NOT_FOUND),
        PostsServiceError.INVALID_POST_TYPE => new(
            "invalid_post_type", "Reels must be edited through the Reels experience.", ApplicationErrorType.CONFLICT),
        PostsServiceError.PROFILE_MEDIA_POST_NOT_EDITABLE => new(
            "profile_media_post_not_editable",
            "Avatar and cover update posts cannot be edited.",
            ApplicationErrorType.CONFLICT),
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null)
    };
}
