using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Modules.AdminAudit.Entities;
using Fookbase.Api.Modules.Ads.Entities;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Photos.Entities;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Reels.Entities;
using Fookbase.Api.Modules.Stories.Entities;
using Fookbase.Api.Modules.Profile.Entities;
using Fookbase.Api.Persistence.Conventions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Persistence;

public sealed class FookbaseDbContext(DbContextOptions<FookbaseDbContext> options)
    : IdentityDbContext<User, IdentityRole<Guid>, Guid>(options), IEfCoreDbContext
{
    internal const string CommunityModerationFilter = "CommunityModeration";

    Task<int> IEfCoreDbContext.SaveChangesOnDbContextAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken) =>
        base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();

    public DbSet<TwoFactorLoginChallenge> TwoFactorLoginChallenges => Set<TwoFactorLoginChallenge>();

    public DbSet<ExternalLoginTicket> ExternalLoginTickets => Set<ExternalLoginTicket>();

    public DbSet<RegistrationChallenge> RegistrationChallenges => Set<RegistrationChallenge>();

    public DbSet<PasswordResetOtp> PasswordResetOtps => Set<PasswordResetOtp>();

    public DbSet<ContentReport> ContentReports => Set<ContentReport>();
    internal DbSet<AdminDailyStats> AdminDailyStats => Set<AdminDailyStats>();
    public DbSet<ModerationAction> ModerationActions => Set<ModerationAction>();
    public DbSet<AdminAuditEntry> AdminAuditEntries => Set<AdminAuditEntry>();
    public DbSet<UserModerationState> UserModerationStates => Set<UserModerationState>();

    public DbSet<AdBanner> AdBanners => Set<AdBanner>();
    public DbSet<AdProposal> AdProposals => Set<AdProposal>();

    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();

    public DbSet<UserPrivacySettings> UserPrivacySettings => Set<UserPrivacySettings>();

    public DbSet<FriendRequest> FriendRequests => Set<FriendRequest>();

    public DbSet<Friendship> Friendships => Set<Friendship>();

    public DbSet<UserFollow> UserFollows => Set<UserFollow>();

    public DbSet<BlockedUser> BlockedUsers => Set<BlockedUser>();

    public DbSet<Event> Events => Set<Event>();
    public DbSet<EventParticipant> EventParticipants => Set<EventParticipant>();
    public DbSet<EventInvitation> EventInvitations => Set<EventInvitation>();
    public DbSet<Group> Groups => Set<Group>();

    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();

    public DbSet<GroupJoinRequest> GroupJoinRequests => Set<GroupJoinRequest>();

    public DbSet<GroupInvite> GroupInvites => Set<GroupInvite>();

    public DbSet<GroupRule> GroupRules => Set<GroupRule>();

    public DbSet<Page> Pages => Set<Page>();

    public DbSet<PageMember> PageMembers => Set<PageMember>();

    public DbSet<PageRoleInvitation> PageRoleInvitations => Set<PageRoleInvitation>();

    public DbSet<PageFollower> PageFollowers => Set<PageFollower>();

    public DbSet<PhotoAlbum> PhotoAlbums => Set<PhotoAlbum>();

    public DbSet<AlbumMedia> AlbumMedia => Set<AlbumMedia>();

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<ConversationParticipant> ConversationParticipants => Set<ConversationParticipant>();

    public DbSet<Message> Messages => Set<Message>();

    public DbSet<MessageAttachment> MessageAttachments => Set<MessageAttachment>();

    public DbSet<MessageReaction> MessageReactions => Set<MessageReaction>();

    public DbSet<MessageNotification> MessageNotifications => Set<MessageNotification>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<SystemAnnouncement> SystemAnnouncements => Set<SystemAnnouncement>();

    public DbSet<PushDevice> PushDevices => Set<PushDevice>();
    public DbSet<PushDeliveryReceipt> PushDeliveryReceipts => Set<PushDeliveryReceipt>();

    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostStats> PostStats => Set<PostStats>();

    public DbSet<Comment> Comments => Set<Comment>();

    public DbSet<CommentReaction> CommentReactions => Set<CommentReaction>();

    public DbSet<PostReaction> PostReactions => Set<PostReaction>();

    public DbSet<PostMedia> PostMedia => Set<PostMedia>();

    public DbSet<PostSave> PostSaves => Set<PostSave>();

    public DbSet<PostShare> PostShares => Set<PostShare>();

    public DbSet<PostMention> PostMentions => Set<PostMention>();

    public DbSet<CommentMention> CommentMentions => Set<CommentMention>();

    public DbSet<Hashtag> Hashtags => Set<Hashtag>();

    public DbSet<PostHashtag> PostHashtags => Set<PostHashtag>();
    internal DbSet<HashtagDailyStats> HashtagDailyStats => Set<HashtagDailyStats>();

    public DbSet<ReelView> ReelViews => Set<ReelView>();

    public DbSet<Story> Stories => Set<Story>();

    public DbSet<StoryView> StoryViews => Set<StoryView>();

    public DbSet<StoryReaction> StoryReactions => Set<StoryReaction>();

    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();

    public DbSet<ObjectDeletion> ObjectDeletions => Set<ObjectDeletion>();

    public DbSet<MediaProcessingJob> MediaProcessingJobs => Set<MediaProcessingJob>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Conventions.Add(services => new DefaultValueAttributeConvention(
            services.GetRequiredService<ProviderConventionSetBuilderDependencies>()));
        configurationBuilder.Conventions.Add(_ => new IndexFilterAttributeConvention());
        configurationBuilder.Conventions.Add(_ => new CheckConstraintAttributeConvention());
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Notification>().HasIndex(notification => notification.EntityId)
            .HasFilter($"\"EntityType\" = {(int)NotificationEntityType.SYSTEM_ANNOUNCEMENT}");

        builder.Entity<User>(entity =>
        {
            entity.HasIndex(user => user.NormalizedEmail)
                .HasDatabaseName("EmailIndex")
                .IsUnique();

            entity.HasIndex(user => user.PhoneNumber)
                .HasDatabaseName("PhoneNumberIndex")
                .IsUnique();
        });

        builder.Entity<Post>(entity =>
        {
            entity.HasIndex(post => new { post.AuthorUserId, post.CreatedAtUtc, post.Id })
                .HasFilter("\"DeletedAtUtc\" IS NULL");
            entity.HasIndex(post => new { post.AuthorUserId, post.IsPinned, post.CreatedAtUtc, post.Id })
                .HasFilter("\"DeletedAtUtc\" IS NULL");
            entity.HasIndex(post => new { post.ContainerType, post.ContainerId, post.CreatedAtUtc, post.Id })
                .HasFilter("\"DeletedAtUtc\" IS NULL");
            entity.HasIndex(post => new { post.PostType, post.CreatedAtUtc, post.Id })
                .HasFilter("\"DeletedAtUtc\" IS NULL");
            entity.HasIndex(post => new { post.PostType, post.AuthorUserId, post.CreatedAtUtc, post.Id })
                .HasFilter("\"DeletedAtUtc\" IS NULL");
        });

        builder.Entity<Page>(entity =>
        {
            entity.HasIndex(page => page.Username).HasFilter("\"DeletedAtUtc\" IS NULL");
            entity.HasIndex(page => new { page.Status, page.Name, page.Id }).HasFilter("\"DeletedAtUtc\" IS NULL");
            entity.HasIndex(page => new { page.CreatedByUserId, page.CreatedAtUtc }).HasFilter("\"DeletedAtUtc\" IS NULL");
        });

        builder.Entity<PostStats>(entity =>
        {
            entity.HasOne<Post>().WithOne().HasForeignKey<PostStats>(stats => stats.PostId);
            entity.Property(stats => stats.ReactionsByType).HasDefaultValueSql("ARRAY[0, 0, 0, 0, 0, 0]");
        });

        builder.Entity<HashtagDailyStats>(entity =>
        {
            entity.HasOne<Hashtag>().WithMany().HasForeignKey(stats => stats.HashtagId);
        });

        builder.Entity<Group>().HasQueryFilter(CommunityModerationFilter, group => group.ModerationRestrictedAtUtc == null);
        builder.Entity<GroupMember>().HasQueryFilter(CommunityModerationFilter, member => member.Group.ModerationRestrictedAtUtc == null);
        builder.Entity<GroupInvite>().HasQueryFilter(CommunityModerationFilter, invite => invite.Group.ModerationRestrictedAtUtc == null);
        builder.Entity<GroupJoinRequest>().HasQueryFilter(CommunityModerationFilter, request => request.Group.ModerationRestrictedAtUtc == null);
        builder.Entity<GroupRule>().HasQueryFilter(CommunityModerationFilter, rule => rule.Group.ModerationRestrictedAtUtc == null);
        builder.Entity<Page>().HasQueryFilter(CommunityModerationFilter, page => page.ModerationRestrictedAtUtc == null);
        builder.Entity<PageMember>().HasQueryFilter(CommunityModerationFilter, member => member.Page.ModerationRestrictedAtUtc == null);
        builder.Entity<PageFollower>().HasQueryFilter(CommunityModerationFilter, follower => follower.Page.ModerationRestrictedAtUtc == null);
        builder.Entity<PageRoleInvitation>().HasQueryFilter(CommunityModerationFilter, invite => invite.Page.ModerationRestrictedAtUtc == null);

        builder.Entity<PageRoleInvitation>()
            .HasIndex(invitation => new { invitation.PageId, invitation.InviteeUserId })
            .HasFilter("\"Status\" = 0");

        builder.ApplyConfigurationsFromAssembly(
            typeof(FookbaseDbContext).Assembly,
            type => type.Namespace?.StartsWith(
                "Fookbase.Api.Modules.",
                StringComparison.Ordinal) == true &&
                    type.Namespace.EndsWith(".Data.Configurations", StringComparison.Ordinal));
    }
}
