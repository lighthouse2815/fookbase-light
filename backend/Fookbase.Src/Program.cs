using Fookbase.Api.Modules.Identity.Config;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using CloudinaryDotNet;
using Fookbase.Api;
using Fookbase.Api.Shared.Caching;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Fookbase.Api.Shared.Observability;
using Fookbase.Api.Shared.Security;
using AppDataProtectionOptions = Fookbase.Api.Shared.Config.DataProtectionOptions;
using AppForwardedHeadersOptions = Fookbase.Api.Shared.Config.ForwardedHeadersOptions;
using Fookbase.Api.Shared.Config;
using Fookbase.Api.Shared.HealthChecks;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Modules.Admin.Services;
using Fookbase.Api.Modules.AdminAudit.Entities;
using Fookbase.Api.Modules.AdminAudit.Middleware;
using Fookbase.Api.Modules.AdminAudit.Repositories;
using Fookbase.Api.Modules.AdminAudit.Services;
using Fookbase.Api.Modules.Ads.Entities;
using Fookbase.Api.Modules.Ads.Repositories;
using Fookbase.Api.Modules.Ads.Services;
using Fookbase.Api.Modules.Ai.Config;
using Fookbase.Api.Modules.Ai.Services;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Events.Repositories;
using Fookbase.Api.Modules.Events.Services;
using Fookbase.Api.Modules.Feed.Config;
using Fookbase.Api.Modules.Feed.Repositories;
using Fookbase.Api.Modules.Feed.Services;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Games.Services;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Modules.Groups.Services;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Middleware;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Modules.Identity.Services;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Media.Abstractions;
using Fookbase.Api.Modules.Media.Config;
using Fookbase.Api.Modules.Media.HealthChecks;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Memories.Services;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Messages.Hubs;
using Fookbase.Api.Modules.Messages.Repositories;
using Fookbase.Api.Modules.Messages.Services;
using Fookbase.Api.Modules.Mobile.Config;
using Fookbase.Api.Modules.Mobile.Entities;
using Fookbase.Api.Modules.Mobile.Repositories;
using Fookbase.Api.Modules.Mobile.Services;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Notifications.Hubs;
using Fookbase.Api.Modules.Notifications.Repositories;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Pages.Repositories;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Photos.Entities;
using Fookbase.Api.Modules.Photos.Repositories;
using Fookbase.Api.Modules.Photos.Services;
using Fookbase.Api.Modules.Posts.Config;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Modules.Reels.Repositories;
using Fookbase.Api.Modules.Reels.Services;
using Fookbase.Api.Modules.Search.Repositories;
using Fookbase.Api.Modules.Search.Services;
using Fookbase.Api.Modules.Stories.Config;
using Fookbase.Api.Modules.Stories.Entities;
using Fookbase.Api.Modules.Stories.Repositories;
using Fookbase.Api.Modules.Stories.Services;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Fookbase.Api.Modules.Profile.Entities;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Modules.Profile.Services;
using Fookbase.Api.Modules.Games.Hubs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using StackExchange.Redis;
using System.Threading.RateLimiting;
using System.Net;
using System.Globalization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using IdentityAuthenticationService = Fookbase.Api.Modules.Identity.Services.AuthenticationService;

var builder = WebApplication.CreateBuilder(args); // này nó nạp các biến môi trường vào

if (builder.Environment.IsProduction())
{
    builder.Logging.ClearProviders(); // xóa cấu hình log cũ
    builder.Logging.AddJsonConsole(); // thêm cấu hình log dạng json vào
}

ProductionConfigurationValidator.Validate( // class kiểm tra các thuộc tính đc nạp vào
    builder.Configuration,
    builder.Environment.IsProduction()
);

var jwtOptions = builder.Configuration
                .GetSection(IdentityModuleConstants.ConfigurationSections.Jwt)
                .Get<JwtOptions>()
    ?? throw new InvalidOperationException("JWT configuration is required.");

var googleAuthenticationSection = builder.Configuration
    .GetSection(IdentityModuleConstants.ConfigurationSections.GoogleAuthentication);
var googleAuthenticationOptions = googleAuthenticationSection.Get<GoogleAuthenticationOptions>()
    ?? new GoogleAuthenticationOptions();

var dataProtectionOptions = builder.Configuration
                            .GetSection(AppDataProtectionOptions.SectionName)
                            .Get<AppDataProtectionOptions>()
    ?? new AppDataProtectionOptions();

dataProtectionOptions.Validate(builder.Environment.IsProduction());

var dataProtection = builder.Services
                    .AddDataProtection()
                    .SetApplicationName(dataProtectionOptions.ApplicationName);

if (!string.IsNullOrWhiteSpace(dataProtectionOptions.KeyRingPath))
{
    dataProtection.PersistKeysToFileSystem(
        new DirectoryInfo(dataProtectionOptions.KeyRingPath));
}

var allowedOrigins = builder.Configuration
                    .GetSection("Cors:AllowedOrigins")
                    .Get<string[]>()
    ?? [];

var forwardedHeadersOptions = builder.Configuration.GetSection(AppForwardedHeadersOptions.SectionName)
    .Get<AppForwardedHeadersOptions>() ?? new AppForwardedHeadersOptions();
forwardedHeadersOptions.Validate(builder.Environment.IsProduction());
var rateLimitPermitLimit = builder.Configuration.GetValue("RateLimiting:PermitLimit", 120);
var authenticatedReadPermitLimit = builder.Configuration.GetValue("RateLimiting:AuthenticatedReadPermitLimit", 240);
var rateLimitWindowSeconds = builder.Configuration.GetValue("RateLimiting:WindowSeconds", 60);
var authLoginPermitLimit = builder.Configuration.GetValue("RateLimiting:SensitiveAuth:LoginPermitLimit", 10);
var authRecoveryPermitLimit = builder.Configuration.GetValue("RateLimiting:SensitiveAuth:RecoveryPermitLimit", 5);
var authRateLimitWindowSeconds = builder.Configuration.GetValue(
    "RateLimiting:SensitiveAuth:WindowSeconds",
    300);
var searchPermitLimit = builder.Configuration.GetValue("RateLimiting:Search:PermitLimit", 30);
var searchRateLimitWindowSeconds = builder.Configuration.GetValue("RateLimiting:Search:WindowSeconds", 60);
var aiChatPermitLimit = builder.Configuration.GetValue("RateLimiting:AiChat:PermitLimit", 10);
var aiChatRateLimitWindowSeconds = builder.Configuration.GetValue("RateLimiting:AiChat:WindowSeconds", 60);
if (rateLimitPermitLimit <= 0 ||
    authenticatedReadPermitLimit <= 0 ||
    rateLimitWindowSeconds <= 0 ||
    authLoginPermitLimit <= 0 ||
    authRecoveryPermitLimit <= 0 ||
    authRateLimitWindowSeconds <= 0 ||
    searchPermitLimit <= 0 ||
    searchRateLimitWindowSeconds <= 0 ||
    aiChatPermitLimit <= 0 ||
    aiChatRateLimitWindowSeconds <= 0)
{
    throw new InvalidOperationException("Rate limiting values must be positive.");
}

var redisConnectionString = builder.Configuration.GetConnectionString("OutputCacheRedis");
var outputCacheEnabled = !string.IsNullOrWhiteSpace(redisConnectionString);
if (outputCacheEnabled)
{
    var cacheVersions = new CacheVersions();
    builder.Services.AddSingleton(cacheVersions);
    builder.Services.AddScoped<CacheInvalidationInterceptor>();
    builder.Services.AddSingleton<PostStatsReadCache>();
    builder.Services.AddSingleton<AdBannerReadCache>();
    builder.Services.AddKeyedHybridCache(CacheVersions.ReadCacheServiceKey, options =>
    {
        options.DistributedCacheServiceKey = CacheVersions.ReadCacheServiceKey;
        options.MaximumPayloadBytes = 64 * 1024;
    });
    builder.Services.AddOutputCache(options => RedisOutputCachePolicies.Configure(options, cacheVersions));
    var redisOptions = ConfigurationOptions.Parse(redisConnectionString!);
    redisOptions.AbortOnConnectFail = false;
    redisOptions.ConnectRetry = 1;
    redisOptions.ConnectTimeout = 1_000;
    redisOptions.AsyncTimeout = 1_000;
    redisOptions.BacklogPolicy = BacklogPolicy.FailFast;
    builder.Services.AddStackExchangeRedisOutputCache(options =>
    {
        options.ConfigurationOptions = redisOptions.Clone();
        options.InstanceName = "fookbase:output:";
    });
    builder.Services.AddKeyedSingleton<IDistributedCache>(CacheVersions.ReadCacheServiceKey, (_, _) =>
        new RedisCache(Options.Create(new RedisCacheOptions
        {
            ConfigurationOptions = redisOptions.Clone(),
            InstanceName = "fookbase:data:"
        })));
}

// Database
var connectionString = builder.Configuration.GetConnectionString("FookbaseDatabase")
    ?? throw new InvalidOperationException("Connection string 'FookbaseDatabase' is required.");
var commandTimeoutSeconds = builder.Configuration.GetValue("Database:CommandTimeoutSeconds", 30);
if (commandTimeoutSeconds <= 0)
{
    throw new InvalidOperationException("Database:CommandTimeoutSeconds must be positive.");
}

builder.Services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());
builder.Services.AddDbContext<FookbaseDbContext>((provider, options) =>
{
    options.UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>(),
        npgsql => npgsql.CommandTimeout(commandTimeoutSeconds));
    if (outputCacheEnabled)
    {
        options.AddInterceptors(provider.GetRequiredService<CacheInvalidationInterceptor>());
    }
});
builder.Services.AddScoped<FookbaseUnitOfWork>();
builder.Services.AddSingleton(TimeProvider.System);

// Identity
builder.Services.AddScoped<UserRepository>();
builder.Services.AddScoped<OtpTokenRepository>(
    Program.CreateAbpRepository<OtpToken, OtpTokenRepository>);
builder.Services.AddScoped<AuthSessionRepository>(
    Program.CreateAbpRepository<AuthSession, AuthSessionRepository>);
builder.Services.AddScoped<TwoFactorLoginChallengeRepository>(
    Program.CreateAbpRepository<TwoFactorLoginChallenge, TwoFactorLoginChallengeRepository>);
builder.Services.AddScoped<ExternalLoginTicketRepository>(
    Program.CreateAbpRepository<ExternalLoginTicket, ExternalLoginTicketRepository>);
builder.Services.AddScoped<RefreshTokenRepository>(
    Program.CreateAbpRepository<RefreshToken, RefreshTokenRepository>);
var emailOptions = builder.Configuration.GetSection(IdentityModuleConstants.ConfigurationSections.Email)
    .Get<EmailOptions>() ?? new EmailOptions();
var smsOptions = builder.Configuration.GetSection(IdentityModuleConstants.ConfigurationSections.Sms)
    .Get<SmsOptions>() ?? new SmsOptions();
Program.AddIdentityServices(builder.Services, jwtOptions, emailOptions, googleAuthenticationOptions, smsOptions);

// Profile
builder.Services.AddScoped<FookbaseDbContextProvider>();
builder.Services.AddScoped<IDbContextProvider<FookbaseDbContext>>(provider =>
    provider.GetRequiredService<FookbaseDbContextProvider>());
builder.Services.AddScoped<UserProfileRepository>(Program.CreateAbpRepository<UserProfile, UserProfileRepository>);
builder.Services.AddScoped<UserPrivacySettingsRepository>(
    Program.CreateAbpRepository<UserPrivacySettings, UserPrivacySettingsRepository>);
builder.Services.AddScoped<UserProfileService>();
builder.Services.AddScoped<UserPrivacySettingsService>();
builder.Services.AddScoped<BirthdayService>();

// Friends
builder.Services.AddScoped<FriendSuggestionsRepository>(
    Program.CreateAbpRepository<UserProfile, FriendSuggestionsRepository>);
builder.Services.AddScoped<FriendRequestRepository>(Program.CreateAbpRepository<FriendRequest, FriendRequestRepository>);
builder.Services.AddScoped<FriendshipRepository>(Program.CreateAbpRepository<Friendship, FriendshipRepository>);
builder.Services.AddScoped<UserBlockRepository>(Program.CreateAbpRepository<UserBlock, UserBlockRepository>);
builder.Services.AddScoped<UserFollowRepository>(Program.CreateAbpRepository<UserFollow, UserFollowRepository>);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<FriendRequestService>();
builder.Services.AddScoped<FriendshipService>();
builder.Services.AddScoped<UserBlockService>();
builder.Services.AddScoped<UserFollowService>();
builder.Services.AddScoped<FriendSuggestionService>();

// Feed
builder.Services.AddScoped<FeedRepository>(Program.CreateAbpRepository<Post, FeedRepository>);
var feedRankingOptions = builder.Configuration.GetSection(FeedRankingOptions.SectionName)
    .Get<FeedRankingOptions>() ?? new FeedRankingOptions();
feedRankingOptions.Validate();
builder.Services.AddSingleton(feedRankingOptions);
builder.Services.AddScoped<FeedService>();
builder.Services.AddScoped<FeedRankingService>();

// Ads
builder.Services.AddScoped<AdBannerRepository>(Program.CreateAbpRepository<AdBanner, AdBannerRepository>);
builder.Services.AddScoped<AdBannerService>();
builder.Services.AddScoped<AdProposalRepository>(Program.CreateAbpRepository<AdProposal, AdProposalRepository>);
builder.Services.AddScoped<AdProposalService>();

// Groups
builder.Services.AddScoped<GroupsRepository>(Program.CreateAbpRepository<Group, GroupsRepository>);
builder.Services.AddScoped<GroupPostAccessService>();
builder.Services.AddScoped<GroupsService>();
builder.Services.AddScoped<GroupMembershipService>();
builder.Services.AddScoped<GroupInvitationsService>();
builder.Services.AddScoped<GroupPostsService>();
builder.Services.AddScoped<GroupRulesService>();

// Pages
builder.Services.AddScoped<PagesRepository>(Program.CreateAbpRepository<Page, PagesRepository>);
builder.Services.AddScoped<PagePostAccessService>();
builder.Services.AddScoped<PagesService>();
builder.Services.AddScoped<PageMembershipService>();

// Photos
builder.Services.AddScoped<PhotoAlbumRepository>(Program.CreateAbpRepository<PhotoAlbum, PhotoAlbumRepository>);
builder.Services.AddScoped<AlbumMediaRepository>(Program.CreateAbpRepository<AlbumMedia, AlbumMediaRepository>);
builder.Services.AddScoped<PhotoAccessService>();
builder.Services.AddScoped<PhotoAlbumService>();
builder.Services.AddScoped<AlbumMediaService>();

// Messages
builder.Services.AddScoped<ConversationsRepository>(Program.CreateAbpRepository<Conversation, ConversationsRepository>);
builder.Services.AddScoped<ConversationParticipantsRepository>(
    Program.CreateAbpRepository<ConversationParticipant, ConversationParticipantsRepository>);
builder.Services.AddScoped<MessagesRepository>(Program.CreateAbpRepository<Message, MessagesRepository>);
builder.Services.AddScoped<MessageAttachmentsRepository>(
    Program.CreateAbpRepository<MessageAttachment, MessageAttachmentsRepository>);
builder.Services.AddScoped<MessageReactionsRepository>(
    Program.CreateAbpRepository<MessageReaction, MessageReactionsRepository>);
builder.Services.AddScoped<MessageNotificationsRepository>(
    Program.CreateAbpRepository<MessageNotification, MessageNotificationsRepository>);
builder.Services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();
builder.Services.AddSingleton<MessagesPresenceService>();
builder.Services.AddScoped<ConversationsService>();
builder.Services.AddScoped<ConversationParticipantsService>();
builder.Services.AddScoped<MessagesService>();
builder.Services.AddScoped<MessageResponseLoader>();
builder.Services.AddScoped<MessageAttachmentsService>();
builder.Services.AddScoped<MessageReactionsService>();
builder.Services.AddScoped<MessageNotificationsService>();

// Notifications
builder.Services.AddScoped<NotificationsRepository>(
    Program.CreateAbpRepository<Notification, NotificationsRepository>);
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<SystemAnnouncementsRepository>();
builder.Services.AddScoped<SystemAnnouncementsService>();
builder.Services.AddScoped<NotificationVisibilityService>();

// Mobile
var googleMobileOptions = googleAuthenticationSection.Get<GoogleMobileOptions>() ?? new GoogleMobileOptions();
googleMobileOptions.Validate();
builder.Services.AddSingleton(googleMobileOptions);
builder.Services.AddScoped<GoogleMobileFlow>();
builder.Services.AddScoped<PushDevicesRepository>(Program.CreateAbpRepository<PushDevice, PushDevicesRepository>);
var pushNotificationOptions = builder.Configuration.GetSection(PushNotificationOptions.SectionName)
    .Get<PushNotificationOptions>() ?? new PushNotificationOptions();
pushNotificationOptions.Validate();
builder.Services.AddSingleton(pushNotificationOptions);
builder.Services.AddHttpClient("expo-push", client =>
{
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddScoped<PushNotificationService>();
builder.Services.AddHostedService<PushReceiptWorker>();

// Posts
builder.Services.AddScoped<PostsRepository>(Program.CreateAbpRepository<Post, PostsRepository>);
builder.Services.AddScoped<PostCommentsRepository>(Program.CreateAbpRepository<Comment, PostCommentsRepository>);
builder.Services.AddScoped<PostReactionsRepository>(Program.CreateAbpRepository<PostReaction, PostReactionsRepository>);
builder.Services.AddScoped<HashtagsRepository>(Program.CreateAbpRepository<Hashtag, HashtagsRepository>);
builder.Services.AddScoped<SavedPostsRepository>(Program.CreateAbpRepository<PostSave, SavedPostsRepository>);
builder.Services.AddScoped<MentionsRepository>(Program.CreateAbpRepository<PostMention, MentionsRepository>);
builder.Services.AddScoped<IRepository<CommentReaction>>(
    Program.CreateAbpRepository<CommentReaction, EfCoreRepository<FookbaseDbContext, CommentReaction>>);
builder.Services.AddScoped<IRepository<PostMedia>>(
    Program.CreateAbpRepository<PostMedia, EfCoreRepository<FookbaseDbContext, PostMedia>>);
builder.Services.AddScoped<IRepository<PostShare>>(
    Program.CreateAbpRepository<PostShare, EfCoreRepository<FookbaseDbContext, PostShare>>);
var postsOptions = builder.Configuration.GetSection(PostsOptions.SectionName)
    .Get<PostsOptions>() ?? new PostsOptions();
postsOptions.Validate();
builder.Services.AddSingleton(postsOptions);
builder.Services.AddScoped<HashtagsService>();
builder.Services.AddScoped<SavedPostsService>();
builder.Services.AddScoped<PostSharesService>();
builder.Services.AddScoped<MentionsService>();
builder.Services.AddScoped<PostMetadataService>();
builder.Services.AddScoped<PostsService>();
builder.Services.AddScoped<PostAccessService>();
builder.Services.AddScoped<PostResponseLoader>();
builder.Services.AddScoped<PostCommentsService>();
builder.Services.AddScoped<PostReactionsService>();
builder.Services.AddScoped<PostsUseCase>();

// Media
builder.Services.AddScoped<MediaRepository>(Program.CreateAbpRepository<MediaAsset, MediaRepository>);
var cloudinaryOptions = builder.Configuration.GetSection(CloudinaryOptions.SectionName)
    .Get<CloudinaryOptions>() ?? throw new InvalidOperationException("Cloudinary configuration is required.");
var mediaOptions = builder.Configuration.GetSection(MediaOptions.SectionName)
    .Get<MediaOptions>() ?? new MediaOptions();
cloudinaryOptions.Validate();
mediaOptions.Validate();
builder.Services.AddSingleton(cloudinaryOptions);
builder.Services.AddSingleton(mediaOptions);
builder.Services.AddSingleton(_ =>
{
    var client = new Cloudinary(new Account(
        cloudinaryOptions.CloudName, cloudinaryOptions.ApiKey, cloudinaryOptions.ApiSecret));
    client.Api.SignatureAlgorithm = SignatureAlgorithm.SHA256;
    return client;
});
builder.Services.AddScoped<IObjectStorage, CloudinaryObjectStorage>();
builder.Services.AddScoped<MediaService>();
builder.Services.AddScoped<MediaReadService>();
builder.Services.AddMemoryCache();

// Reels
builder.Services.AddScoped<ReelsRepository>(Program.CreateAbpRepository<Post, ReelsRepository>);
builder.Services.AddScoped<ReelsService>();

// Stories
builder.Services.AddScoped<StoriesRepository>(Program.CreateAbpRepository<Story, StoriesRepository>);
builder.Services.AddScoped<StoryViewsRepository>(Program.CreateAbpRepository<StoryView, StoryViewsRepository>);
builder.Services.AddScoped<StoryReactionsRepository>(
    Program.CreateAbpRepository<StoryReaction, StoryReactionsRepository>);
var storiesOptions = builder.Configuration.GetSection(StoriesOptions.SectionName)
    .Get<StoriesOptions>() ?? new StoriesOptions();
storiesOptions.Validate();
builder.Services.AddSingleton(storiesOptions);
builder.Services.AddScoped<StoriesService>();
builder.Services.AddScoped<StoryReactionsService>();
builder.Services.AddScoped<StoryViewsService>();

// Admin
builder.Services.AddScoped<AdminRepository>(Program.CreateAbpRepository<ModerationAction, AdminRepository>);
builder.Services.AddScoped<ReportsRepository>(Program.CreateAbpRepository<ContentReport, ReportsRepository>);
builder.Services.AddScoped<AccountModerationService>();
builder.Services.AddScoped<AdministrationService>();
builder.Services.AddScoped<AdministrationUseCase>();
builder.Services.AddScoped<ModerationService>();
builder.Services.AddScoped<CommunityModerationService>();
builder.Services.AddScoped<ReportsService>();

// Admin audit
builder.Services.AddScoped<AdminAuditRepository>(Program.CreateAbpRepository<AdminAuditEntry, AdminAuditRepository>);
builder.Services.AddScoped<AdminAuditService>();

// Search
builder.Services.AddScoped<SearchRepository>(Program.CreateAbpRepository<Post, SearchRepository>);
builder.Services.AddScoped<SearchService>();

// Events
builder.Services.AddScoped<EventsRepository>(Program.CreateAbpRepository<Event, EventsRepository>);
builder.Services.AddScoped<EventParticipantsRepository>(
    Program.CreateAbpRepository<EventParticipant, EventParticipantsRepository>);
builder.Services.AddScoped<EventInvitationsRepository>(
    Program.CreateAbpRepository<EventInvitation, EventInvitationsRepository>);
builder.Services.AddScoped<EventAccessService>();
builder.Services.AddScoped<EventsService>();
builder.Services.AddScoped<EventParticipantsService>();
builder.Services.AddScoped<EventInvitationsService>();
builder.Services.AddScoped<EventPostsService>();

// Memories
builder.Services.AddScoped<MemoriesService>();

// AI
var aiChatOptions = builder.Configuration.GetSection(AiChatOptions.SectionName)
    .Get<AiChatOptions>() ?? new AiChatOptions();
aiChatOptions.Validate();
Program.AddAiServices(builder.Services, aiChatOptions);

// Games
Program.AddGameServices(builder.Services);

googleAuthenticationOptions.Validate(builder.Environment.IsProduction());
var authenticationBuilder = builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrWhiteSpace(accessToken)
                    && (context.HttpContext.Request.Path.StartsWithSegments("/hubs/messages") ||
                        context.HttpContext.Request.Path.StartsWithSegments("/hubs/notifications") ||
                        context.HttpContext.Request.Path.StartsWithSegments("/hubs/flappy-bird") ||
                        context.HttpContext.Request.Path.StartsWithSegments("/hubs/jumping")))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                if (context.Principal is not { } principal ||
                    !principal.IsInRole(IdentityModuleConstants.Roles.Admin))
                {
                    return;
                }

                if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId) ||
                    !Guid.TryParse(principal.FindFirstValue("sid"), out var sessionId) ||
                    !await context.HttpContext.RequestServices.GetRequiredService<AuthSessionService>()
                        .IsAdminSessionActiveAsync(userId, sessionId, context.HttpContext.RequestAborted))
                {
                    context.Fail(ErrorCode.INVALID_ACCESS_TOKEN.Message);
                }
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                var errorCode = ErrorCode.INVALID_ACCESS_TOKEN;
                if (ApiResponse.AppliesTo(context.HttpContext))
                {
                    await Results.Json(ApiResponse.Failure(
                        errorCode.Code, errorCode.Message, context.HttpContext),
                        statusCode: StatusCodes.Status401Unauthorized).ExecuteAsync(context.HttpContext);
                    return;
                }

                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/problem+json";
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title = "Unauthorized",
                    Detail = errorCode.Message
                };
                problem.Extensions["code"] = errorCode.Code;
                problem.Extensions["requestId"] = RequestCorrelation.GetId(context.HttpContext);
                await context.Response.WriteAsJsonAsync(problem);
            }
        };
    });
if (googleAuthenticationOptions.Enabled)
{
    authenticationBuilder
        .AddCookie(IdentityModuleConstants.ExternalLogin.ExternalScheme, options =>
        {
            options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        })
        .AddGoogle(IdentityModuleConstants.ExternalLogin.GoogleScheme, options =>
        {
            options.SignInScheme = IdentityModuleConstants.ExternalLogin.ExternalScheme;
            options.ClientId = googleAuthenticationOptions.ClientId;
            options.ClientSecret = googleAuthenticationOptions.ClientSecret;
            options.CallbackPath = "/signin-google";
            options.ClaimActions.MapJsonKey("sub", "sub");
            options.ClaimActions.MapJsonKey("email", "email");
            options.ClaimActions.MapJsonKey("email_verified", "email_verified");
        });
}
builder.Services.AddAuthorization(options => options.AddPolicy(AdminPolicy.Name, policy =>
    policy.RequireRole(IdentityModuleConstants.Roles.Admin)));
builder.Services.AddSignalR(options => options.AddFilter<AccountModerationHubFilter>());
if (allowedOrigins.Length > 0)
{
    builder.Services.AddCors(options => options.AddPolicy("Client", policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .WithExposedHeaders("Retry-After")
        .AllowCredentials()));
}
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = (context, _) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                Math.Max(1, (long)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        return ValueTask.CompletedTask;
    };

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var userId = context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var anonymous = string.IsNullOrWhiteSpace(userId);
        var authenticatedRead = !anonymous && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method));
        var partitionKey = anonymous
            ? $"ip:{context.Connection.RemoteIpAddress}"
            : authenticatedRead ? $"user-read:{userId}" : $"user:{userId}";
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authenticatedRead ? authenticatedReadPermitLimit : rateLimitPermitLimit,
            Window = TimeSpan.FromSeconds(rateLimitWindowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
    options.AddPolicy("auth-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            $"auth-login:{ClientAddress(context)}",
            _ => SensitiveAuthRateLimit(authLoginPermitLimit, authRateLimitWindowSeconds)));
    options.AddPolicy("auth-password-recovery", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            $"auth-password-recovery:{ClientAddress(context)}",
            _ => SensitiveAuthRateLimit(authRecoveryPermitLimit, authRateLimitWindowSeconds)));
    options.AddPolicy("auth-sensitive", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            $"auth-sensitive:{ClientAddress(context)}",
            _ => SensitiveAuthRateLimit(authLoginPermitLimit, authRateLimitWindowSeconds)));
    options.AddPolicy("search", context =>
    {
        var userId = context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var partitionKey = string.IsNullOrWhiteSpace(userId)
            ? $"search-ip:{context.Connection.RemoteIpAddress}"
            : $"search-user:{userId}";
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ =>
            SensitiveAuthRateLimit(searchPermitLimit, searchRateLimitWindowSeconds));
    });
    options.AddPolicy("ai-chat", context =>
    {
        var userId = context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var partitionKey = string.IsNullOrWhiteSpace(userId)
            ? $"ai-chat-ip:{context.Connection.RemoteIpAddress}"
            : $"ai-chat-user:{userId}";
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ =>
            SensitiveAuthRateLimit(aiChatPermitLimit, aiChatRateLimitWindowSeconds));
    });
});
builder.Services.AddHealthChecks()
    .AddCheck<FookbaseDatabaseHealthCheck>("postgresql", tags: ["ready"])
    .AddCheck<CloudinaryHealthCheck>("cloudinary", tags: ["ready"]);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
{
    // Controller errors without a body are formatted by status-code pages below.
    options.SuppressMapClientErrors = true;
    options.InvalidModelStateResponseFactory = context =>
    {
        var invalidBody = context.ModelState.Any(entry =>
            entry.Key.Length == 0 || entry.Key.StartsWith('$') ||
            entry.Value!.Errors.Any(error => error.Exception is not null));
        var error = invalidBody ? ErrorCode.INVALID_REQUEST : ErrorCode.VALIDATION_FAILED;
        if (ApiResponse.AppliesTo(context.HttpContext))
        {
            var details = invalidBody ? null : new ValidationProblemDetails(context.ModelState).Errors.ToDictionary();
            var dateOfBirthField = nameof(RegistrationVerifyRequest.DateOfBirth);
            // Nedo prefixes age errors with its validation code.
            if (details?.TryGetValue(dateOfBirthField, out var dateOfBirthErrors) == true &&
                dateOfBirthErrors is [var ageError] &&
                ageError.StartsWith("\u001eVAL-DAT-010\u001e", StringComparison.Ordinal))
            {
                if (context.ActionDescriptor.Parameters.Any(parameter => parameter.ParameterType == typeof(UpdateUserProfileRequest)))
                {
                    details.Remove(dateOfBirthField);
                    if (details.Count == 0)
                    {
                        var birthDateError = ErrorCode.PROFILE_MINIMUM_AGE_NOT_MET;
                        return new BadRequestObjectResult(ApiResponse.Failure(
                            birthDateError.Code, birthDateError.Message, context.HttpContext));
                    }
                }
                else
                {
                    dateOfBirthErrors[0] = $"Bạn phải đủ {IdentityModuleConstants.Challenges.MinimumRegistrationAge} tuổi để đăng ký.";
                }
            }

            var requestPath = context.HttpContext.Request.Path;
            var showValidationDetails = requestPath.StartsWithSegments("/api/ai") ||
                requestPath.StartsWithSegments("/api/auth/registration/start");
            var message = details is { Count: > 0 } && showValidationDetails
                ? string.Join(" ", details.Values.SelectMany(errors => errors).Distinct())
                : error.Message;
            return new BadRequestObjectResult(ApiResponse.Failure(
                error.Code, message, context.HttpContext, details));
        }

        ProblemDetails problem = invalidBody
            ? new ProblemDetails()
            : new ValidationProblemDetails(context.ModelState);
        problem.Status = StatusCodes.Status400BadRequest;
        problem.Title = invalidBody ? "Bad request" : "Validation";
        problem.Detail = error.Message;
        problem.Extensions["code"] = error.Code;
        problem.Extensions["requestId"] = RequestCorrelation.GetId(context.HttpContext);
        return new BadRequestObjectResult(problem)
        {
            ContentTypes = { "application/problem+json" }
        };
    };
});
builder.Services.AddSwaggerGen(options => options.SchemaFilter<EnumTextRequestSchemaFilter>());
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    if (context.ProblemDetails is HttpValidationProblemDetails)
    {
        context.ProblemDetails.Title = "Validation";
        context.ProblemDetails.Detail = ErrorCode.VALIDATION_FAILED.Message;
        context.ProblemDetails.Extensions["code"] = ErrorCode.VALIDATION_FAILED.Code;
    }
});
builder.Services.AddValidation();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

await builder.AddApplicationAsync<FookbaseApiModule>();
var app = builder.Build();

await app.InitializeApplicationAsync();

if (builder.Configuration.GetValue("Database:ApplyMigrationsOnStartup", false))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider
        .GetRequiredService<Fookbase.Api.Persistence.FookbaseDbContext>()
        .Database
        .MigrateAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages(async statusContext =>
{
    var context = statusContext.HttpContext;
    if (ApiResponse.AppliesTo(context))
    {
        await Results.Json(ApiResponse.Failure(context.Response.StatusCode, context),
            statusCode: context.Response.StatusCode).ExecuteAsync(context);
    }
});
if (forwardedHeadersOptions.Enabled)
{
    var forwardedHeaders = new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        ForwardLimit = forwardedHeadersOptions.ForwardLimit,
        RequireHeaderSymmetry = true
    };
    forwardedHeaders.KnownIPNetworks.Clear();
    forwardedHeaders.KnownProxies.Clear();
    foreach (var proxy in forwardedHeadersOptions.KnownProxies)
    {
        forwardedHeaders.KnownProxies.Add(IPAddress.Parse(proxy));
    }

    app.UseForwardedHeaders(forwardedHeaders);
}
if (app.Environment.IsProduction() && forwardedHeadersOptions.Enabled)
{
    app.UseHttpsRedirection();
}
app.UseMiddleware<SecurityHeadersMiddleware>();
if (allowedOrigins.Length > 0)
{
    app.UseCors("Client");
}
app.UseAuthentication();
app.UseMiddleware<RequestLoggingMiddleware>();
app.UseMiddleware<ApiResponseMiddleware>();
app.UseRateLimiter();
app.UseMiddleware<AccountModerationMiddleware>();
app.UseAuthorization();
app.UseMiddleware<AdminAuditMiddleware>();
if (outputCacheEnabled)
{
    app.UseOutputCache();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.MapHealthChecks("/health").DisableRateLimiting();
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
}).DisableRateLimiting();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
}).DisableRateLimiting();
app.MapControllers();
app.MapHub<MessagesHub>("/hubs/messages");
app.MapHub<NotificationsHub>("/hubs/notifications");
app.MapHub<FlappyBirdHub>("/hubs/flappy-bird");
app.MapHub<JumpingHub>("/hubs/jumping");

app.Run();

static FixedWindowRateLimiterOptions SensitiveAuthRateLimit(int permitLimit, int windowSeconds) =>
    new()
    {
        PermitLimit = permitLimit,
        Window = TimeSpan.FromSeconds(windowSeconds),
        QueueLimit = 0,
        AutoReplenishment = true
    };

static string ClientAddress(HttpContext context) =>
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

public partial class Program
{
    internal static TRepository CreateAbpRepository<TEntity, TRepository>(IServiceProvider provider)
        where TEntity : class, IEntity
        where TRepository : EfCoreRepository<FookbaseDbContext, TEntity>
    {
        var repository = ActivatorUtilities.CreateInstance<TRepository>(provider);
        repository.LazyServiceProvider = provider.GetRequiredService<IAbpLazyServiceProvider>();
        repository.ServiceProvider = provider;
        return repository;
    }

    internal static void AddIdentityServices(
        IServiceCollection services,
        JwtOptions jwtOptions,
        EmailOptions emailOptions,
        GoogleAuthenticationOptions googleAuthenticationOptions,
        SmsOptions smsOptions)
    {
        jwtOptions.Validate();
        emailOptions.Validate();
        googleAuthenticationOptions.Validate(production: false);
        smsOptions.Validate(production: false);

        services
            .AddIdentityCore<User>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;
                options.User.RequireUniqueEmail = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<FookbaseDbContext>()
            .AddErrorDescriber<VietnameseIdentityErrorDescriber>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<ContactChangeTokenProvider>(ContactChangeTokenProvider.ProviderName);

        services.AddSingleton(jwtOptions);
        services.AddSingleton(emailOptions);
        services.AddSingleton(googleAuthenticationOptions);
        services.AddSingleton(smsOptions);
        services.AddHttpClient(nameof(ContactSenderService), (provider, client) =>
        {
            var options = provider.GetRequiredService<SmsOptions>();
            client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", options.AccessToken);
        });
        services.AddSingleton<ContactSenderService>();
        services.AddScoped<PasswordResetOtpService>();
    services.AddScoped<PasswordService>();
        services.AddScoped<JwtTokenService>();
        services.AddScoped<IdentityAuthenticationService>();
        services.AddScoped<AuthSessionService>();
        services.AddScoped<ContactChangeOtpService>();
        services.AddScoped<UserAccountService>();
        services.AddScoped<AccountSettingsService>();
        services.AddScoped<TwoFactorService>();
        services.AddScoped<GoogleAuthenticationService>();
        services.AddScoped<IGoogleExternalIdentityReader, GoogleExternalIdentityReader>();
        services.AddScoped<RegistrationChallengeService>();
    }

    internal static void AddAiServices(IServiceCollection services, AiChatOptions options)
    {
        services.AddSingleton(options);
        services.AddHttpClient();
        foreach (var provider in options.GetConfiguredProviders())
        {
            services.AddHttpClient(provider.HttpClientName, client =>
            {
                client.BaseAddress = new Uri(provider.Options.ApiBaseUrl.TrimEnd('/') + "/");
                client.Timeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds);
                if (provider.Protocol == AiChatProviderProtocol.GEMINI)
                {
                    client.DefaultRequestHeaders.Add("x-goog-api-key", provider.Options.ApiKey);
                    return;
                }

                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", provider.Options.ApiKey);
            });
        }

        services.AddScoped<AiChatService>();
    }

    internal static void AddGameServices(IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddKeyedSingleton<GameRoomService>("flappy-bird");
        services.AddKeyedSingleton<GameRoomService>("jumping");
    }
}
