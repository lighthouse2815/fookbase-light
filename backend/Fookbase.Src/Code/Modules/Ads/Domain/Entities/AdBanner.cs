using Volo.Abp.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Media.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Ads.Entities;

public sealed class AdBanner : Entity
{
    public const int MaximumSponsorNameLength = 120;
    public const int MaximumAltTextLength = 240;
    public const int MaximumTargetUrlLength = 2_048;

    [Key]
    public Guid Id { get; private set; }

    public Guid? UserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User? User { get; private set; }

    public Guid? SourceProposalId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public AdProposal? SourceProposal { get; private set; }

    [Required]
    [MaxLength(MaximumSponsorNameLength)]
    public string SponsorName { get; private set; } = string.Empty;

    [Required]
    [MaxLength(MaximumAltTextLength)]
    public string AltText { get; private set; } = string.Empty;

    public Guid MediaId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public MediaAsset Media { get; private set; } = null!;

    [Required]
    [MaxLength(MaximumTargetUrlLength)]
    public string TargetUrl { get; private set; } = string.Empty;

    public bool Enabled { get; private set; }
    public Guid UpdatedByUserId { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    private AdBanner() { }

    public AdBanner(
        Guid id,
        Guid? userId,
        string sponsorName,
        string altText,
        Guid mediaId,
        string targetUrl,
        bool enabled,
        Guid updatedByUserId,
        DateTimeOffset updatedAtUtc,
        Guid? sourceProposalId = null)
    {
        Id = id;
        Update(userId, sponsorName, altText, mediaId, targetUrl, enabled, updatedByUserId, updatedAtUtc, sourceProposalId);
    }

    public override object[] GetKeys() => [Id];

    internal void Disable(Guid actorUserId, DateTimeOffset updatedAtUtc)
    {
        Enabled = false;
        UpdatedByUserId = actorUserId;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void Update(
        Guid? userId,
        string sponsorName,
        string altText,
        Guid mediaId,
        string targetUrl,
        bool enabled,
        Guid updatedByUserId,
        DateTimeOffset updatedAtUtc,
        Guid? sourceProposalId = null)
    {
        UserId = userId;
        SourceProposalId = sourceProposalId;
        SponsorName = sponsorName;
        AltText = altText;
        MediaId = mediaId;
        TargetUrl = targetUrl;
        Enabled = enabled;
        UpdatedByUserId = updatedByUserId;
        UpdatedAtUtc = updatedAtUtc;
    }
}
