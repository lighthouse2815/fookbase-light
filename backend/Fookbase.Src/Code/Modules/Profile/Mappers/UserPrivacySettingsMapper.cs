using Fookbase.Api.Modules.Profile.DTOs.Responses;
using Fookbase.Api.Modules.Profile.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Profile.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target, EnumNamingStrategy = EnumNamingStrategy.CamelCase)]
internal static partial class UserPrivacySettingsMapper
{
    internal static partial UserPrivacySettingsResponse ToPrivacySettingsResponse(UserPrivacySettings settings);
}
