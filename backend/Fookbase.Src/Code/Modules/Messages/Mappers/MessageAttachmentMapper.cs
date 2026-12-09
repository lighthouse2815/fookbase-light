using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Messages.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class MessageAttachmentMapper
{
    internal static partial MessageAttachmentResponse ToAttachmentResponse(MessageAttachment attachment);
}
