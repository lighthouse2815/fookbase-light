using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Security.Cryptography;
using System.Text.Json;
using Fookbase.Api.Modules.Ads.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Media.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Ads.Entities;

[Index(nameof(UserId), nameof(CreatedAtUtc), nameof(Id))]
[Index(nameof(Status), nameof(CreatedAtUtc), nameof(Id))]
public sealed class AdProposal : Entity
{
    public const int MaximumRejectionReasonLength = 500;

    [Key]
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User User { get; private set; } = null!;

    [Required, MaxLength(AdBanner.MaximumSponsorNameLength)]
    public string SponsorName { get; private set; } = string.Empty;

    [Required, MaxLength(AdBanner.MaximumAltTextLength)]
    public string AltText { get; private set; } = string.Empty;

    public Guid MediaId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public MediaAsset Media { get; private set; } = null!;

    [Required, MaxLength(AdBanner.MaximumTargetUrlLength)]
    public string TargetUrl { get; private set; } = string.Empty;

    [ConcurrencyCheck]
    public AdProposalStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }

    [MaxLength(MaximumRejectionReasonLength)]
    public string? RejectionReason { get; private set; }

    [NotMapped]
    public string ContentVersion => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new { Id, SponsorName, AltText, MediaId, TargetUrl })));

    private AdProposal() { }

    public AdProposal(Guid id, Guid userId, string sponsorName, string altText, Guid mediaId,
        string targetUrl, DateTimeOffset createdAtUtc)
    {
        Id = id;
        UserId = userId;
        SponsorName = sponsorName;
        AltText = altText;
        MediaId = mediaId;
        TargetUrl = targetUrl;
        Status = AdProposalStatus.PENDING;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [Id];

    internal void Resubmit(string sponsorName, string altText, Guid mediaId, string targetUrl)
    {
        SponsorName = sponsorName;
        AltText = altText;
        MediaId = mediaId;
        TargetUrl = targetUrl;
        Status = AdProposalStatus.PENDING;
        ReviewedByUserId = null;
        ReviewedAtUtc = null;
        RejectionReason = null;
    }

    public void Review(Guid reviewerUserId, DateTimeOffset reviewedAtUtc, string? rejectionReason)
    {
        if (Status != AdProposalStatus.PENDING)
        {
            throw new InvalidOperationException("Only pending ad proposals may be reviewed.");
        }

        Status = rejectionReason is null ? AdProposalStatus.APPROVED : AdProposalStatus.REJECTED;
        ReviewedByUserId = reviewerUserId;
        ReviewedAtUtc = reviewedAtUtc;
        RejectionReason = rejectionReason;
    }
}
