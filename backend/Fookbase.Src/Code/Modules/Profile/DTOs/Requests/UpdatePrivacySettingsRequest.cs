using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Profile.DTOs.Requests;

public sealed record UpdatePrivacySettingsRequest(

    [property: JsonConverter(typeof(NullableEnumTextJsonConverter<PostPrivacy>))]
    [EnumDataType(typeof(PostPrivacy), ErrorMessage = "Quyền riêng tư mặc định của bài viết không hợp lệ.")]
    PostPrivacy? DefaultPostPrivacy = null,

    [property: JsonConverter(typeof(NullableEnumTextJsonConverter<FriendRequestPolicy>))]
    [EnumDataType(typeof(FriendRequestPolicy), ErrorMessage = "Chính sách lời mời kết bạn không hợp lệ.")]
    FriendRequestPolicy? FriendRequestPolicy = null,

    [property: JsonConverter(typeof(NullableEnumTextJsonConverter<RelationshipListVisibility>))]
    [EnumDataType(typeof(RelationshipListVisibility), ErrorMessage = "Quyền hiển thị danh sách bạn bè không hợp lệ.")]
    RelationshipListVisibility? FriendListVisibility = null,

    [property: JsonConverter(typeof(NullableEnumTextJsonConverter<RelationshipListVisibility>))]
    [EnumDataType(typeof(RelationshipListVisibility), ErrorMessage = "Quyền hiển thị danh sách theo dõi không hợp lệ.")]
    RelationshipListVisibility? FollowListVisibility = null,

    [property: JsonConverter(typeof(NullableEnumTextJsonConverter<BirthdayVisibility>))]
    [EnumDataType(typeof(BirthdayVisibility), ErrorMessage = "Quyền hiển thị ngày sinh không hợp lệ.")]
    BirthdayVisibility? BirthdayVisibility = null);
