using System.Text.Json.Serialization;

namespace Fookbase.Api.Modules.Profile.DTOs.Requests;

public sealed record UpdateUserProfileImageRequest([property: JsonRequired] Guid MediaId);
