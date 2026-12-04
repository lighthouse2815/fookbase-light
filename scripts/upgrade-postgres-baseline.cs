#:project ../backend/Fookbase.Src/Fookbase.Api.csproj

using CloudinaryDotNet;
using Npgsql;
using NpgsqlTypes;

const string baselineId = "20261203053846_InitialFookbaseBaseline";

if (args is not [var database] || string.IsNullOrWhiteSpace(database))
{
    Console.Error.WriteLine("Usage: dotnet run --file scripts/upgrade-postgres-baseline.cs -- <restored-database>");
    return 2;
}

var connectionString = new NpgsqlConnectionStringBuilder(Required("ConnectionStrings__FookbaseDatabase"));
if (string.Equals(database, connectionString.Database, StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("Supply a restored copy with a database name different from the source connection.");
    return 2;
}
connectionString.Database = database;

await using var connection = new NpgsqlConnection(connectionString.ConnectionString);
await connection.OpenAsync();
await using var transaction = await connection.BeginTransactionAsync();
await using var history = new NpgsqlCommand("""
    SET LOCAL lock_timeout = '10s';
    SET LOCAL search_path = public;
    LOCK TABLE "__EFMigrationsHistory" IN ACCESS EXCLUSIVE MODE;
    SELECT array_agg("MigrationId" ORDER BY "MigrationId") FROM "__EFMigrationsHistory";
    """, connection, transaction);
if (await history.ExecuteScalarAsync() is not string[] migrations)
    throw new InvalidOperationException("The restored database has no EF migration history.");

if (migrations is [baselineId, ..])
{
    Console.WriteLine("The restored database already has the new baseline.");
    return 0;
}

if (migrations is not ["20261130144612_InitialFookbaseBaseline", "20261130145811_MoveBirthdayVisibilityToPrivacySettings",
    "20261130154152_RemoveUserProfileUsername", "20261201112019_AddStoryReactionUpdatedAtUtc", "20261201175902_AddAdBanners",
    "20261201182212_SeedSystemRoles", "20261201190036_AddAdProposals", "20261201192151_AddCommunityModeration",
    "20261201213604_AddAdminAuditLog", "20261201231145_AllowMissingLegacyBirthDates", "20261202030526_AddDenormalizedStatistics",
    "20261202224349_RequireUserProfileBirthDate", "20261202225715_AddSystemAnnouncements"])
    throw new InvalidOperationException("The restored database must end at the production AddSystemAnnouncements migration.");

var cloudinary = new Cloudinary(new Account(Required("Cloudinary__CloudName"), Required("Cloudinary__ApiKey"),
    Required("Cloudinary__ApiSecret")));
cloudinary.Api.SignatureAlgorithm = SignatureAlgorithm.SHA256;

await ExecuteAsync("""
    LOCK TABLE "MediaAssets", "MediaProcessingJobs", "ObjectDeletions" IN ACCESS EXCLUSIVE MODE;
    DO $check$
    BEGIN
        IF EXISTS (SELECT FROM "ObjectDeletions" WHERE "ProcessedAtUtc" IS NULL AND "FailedAtUtc" IS NULL)
            OR EXISTS (SELECT FROM "MediaAssets" WHERE "Status" NOT IN (1, 2, 3) AND "DeletedAtUtc" IS NULL) THEN
            RAISE EXCEPTION 'Let the old media workers finish uploads and deletions before taking the backup.';
        END IF;
        IF EXISTS (SELECT FROM "MediaAssets" WHERE "MediaType" NOT IN (0, 1) OR btrim("ObjectKey") = '' OR
            ("Status" = 1 AND "DeletedAtUtc" IS NULL AND ("ActualSizeBytes" IS NULL OR "ActualSizeBytes" <= 0 OR
             ("MediaType" = 1 AND (nullif(btrim("ProcessedObjectKey"), '') IS NULL OR nullif(btrim("PosterObjectKey"), '') IS NULL
              OR coalesce("DurationMs", 0) <= 0 OR coalesce("Width", 0) <= 0 OR coalesce("Height", 0) <= 0))))) THEN
            RAISE EXCEPTION 'A media asset has invalid type, size, object key, or video metadata.';
        END IF;
    END
    $check$;

    ALTER TABLE "MediaAssets" RENAME COLUMN "ActualSizeBytes" TO "SizeBytes";
    ALTER TABLE "MediaAssets" ADD COLUMN "Url" text, ADD COLUMN "PosterUrl" text, ADD COLUMN "ProcessingFailed" boolean;
    UPDATE "MediaAssets" SET "SizeBytes" = coalesce(nullif("SizeBytes", 0), "DeclaredSizeBytes"),
        "CreatedAtUtc" = coalesce("UploadedAtUtc", "CreatedAtUtc"),
        "DeletedAtUtc" = coalesce("DeletedAtUtc", CASE WHEN "Status" <> 1 THEN coalesce("UploadedAtUtc", "CreatedAtUtc") END),
        "ProcessingFailed" = ("MediaType" = 1 AND "Status" = 2);
    """);

var media = new List<(Guid Id, string Url, string? PosterUrl)>();
await using (var assets = new NpgsqlCommand("""
    SELECT "Id", "MediaType", coalesce(nullif("ProcessedObjectKey", ''), "ObjectKey"), nullif("PosterObjectKey", '')
    FROM "MediaAssets";
    """, connection, transaction))
await using (var reader = await assets.ExecuteReaderAsync())
{
    while (await reader.ReadAsync())
    {
        var isVideo = reader.GetInt32(1) == 1;
        media.Add((reader.GetGuid(0), SignedUrl(reader.GetString(2), isVideo),
            isVideo && !reader.IsDBNull(3) ? SignedUrl(reader.GetString(3), false) : null));
    }
}

await using var update = new NpgsqlCommand("""
    UPDATE "MediaAssets" SET "Url" = $1, "PosterUrl" = $2 WHERE "Id" = $3;
    """, connection, transaction);
var url = update.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text });
var poster = update.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text });
var id = update.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid });
await update.PrepareAsync();
foreach (var asset in media)
{
    url.Value = asset.Url;
    poster.Value = (object?)asset.PosterUrl ?? DBNull.Value;
    id.Value = asset.Id;
    await update.ExecuteNonQueryAsync();
}

await ExecuteAsync($$"""
    ALTER TABLE "MediaAssets" ALTER COLUMN "Url" SET NOT NULL, ALTER COLUMN "SizeBytes" SET NOT NULL,
        ALTER COLUMN "ProcessingFailed" SET NOT NULL, DROP COLUMN "Status", DROP COLUMN "DeclaredSizeBytes",
        DROP COLUMN "UploadExpiresAtUtc", DROP COLUMN "UploadedAtUtc", DROP COLUMN "ProcessedObjectKey",
        DROP COLUMN "PosterObjectKey", DROP COLUMN "ProcessingError", DROP COLUMN "ProcessedAtUtc";
    ALTER TABLE "Groups" ALTER COLUMN "MemberCount" DROP DEFAULT;
    ALTER TABLE "Pages" ALTER COLUMN "FollowerCount" DROP DEFAULT;
    DROP TABLE "MediaProcessingJobs", "ObjectDeletions";

    DELETE FROM "__EFMigrationsHistory";
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('{{baselineId}}', '10.0.11');
    """);

await transaction.CommitAsync();
Console.WriteLine($"Upgraded {database} to {baselineId}. Converted {media.Count} media records.");
return 0;

string SignedUrl(string objectKey, bool isVideo) =>
    (isVideo ? cloudinary.Api.UrlVideoUp : cloudinary.Api.UrlImgUp)
        .Secure(true).Type("authenticated").Signed(true)
        .Format(Path.GetExtension(objectKey).TrimStart('.')).BuildUrl(objectKey);

async Task ExecuteAsync(string sql)
{
    await using var command = new NpgsqlCommand(sql, connection, transaction);
    await command.ExecuteNonQueryAsync();
}

static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value : throw new InvalidOperationException($"{name} is required.");
