using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Domain.Enums;

namespace Fookbase.Api.Modules.Profile.DTOs.Requests;

public sealed record UpdatePrivacySettingsRequest(

    [property: JsonConverter(typeof(OptionalPrivacyEnumJsonConverter<PostPrivacy>))]
    [EnumDataType(typeof(PostPrivacy), ErrorMessage = "Quyền riêng tư mặc định của bài viết không hợp lệ.")]
    PostPrivacy? DefaultPostPrivacy = null,

    [property: JsonConverter(typeof(OptionalPrivacyEnumJsonConverter<FriendRequestPolicy>))]
    [EnumDataType(typeof(FriendRequestPolicy), ErrorMessage = "Chính sách lời mời kết bạn không hợp lệ.")]
    FriendRequestPolicy? FriendRequestPolicy = null,

    [property: JsonConverter(typeof(OptionalPrivacyEnumJsonConverter<RelationshipListVisibility>))]
    [EnumDataType(typeof(RelationshipListVisibility), ErrorMessage = "Quyền hiển thị danh sách bạn bè không hợp lệ.")]
    RelationshipListVisibility? FriendListVisibility = null,

    [property: JsonConverter(typeof(OptionalPrivacyEnumJsonConverter<RelationshipListVisibility>))]
    [EnumDataType(typeof(RelationshipListVisibility), ErrorMessage = "Quyền hiển thị danh sách theo dõi không hợp lệ.")]
    RelationshipListVisibility? FollowListVisibility = null,

    [property: JsonConverter(typeof(OptionalPrivacyEnumJsonConverter<BirthdayVisibility>))]
    [EnumDataType(typeof(BirthdayVisibility), ErrorMessage = "Quyền hiển thị ngày sinh không hợp lệ.")]
    BirthdayVisibility? BirthdayVisibility = null);
