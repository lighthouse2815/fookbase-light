using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fookbase.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDenormalizedStatistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FollowerCount",
                table: "Pages",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MemberCount",
                table: "Groups",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AdminDailyStats",
                columns: table => new
                {
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    NewUsers = table.Column<int>(type: "integer", nullable: false),
                    VisiblePosts = table.Column<int>(type: "integer", nullable: false),
                    NewReports = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdminDailyStats", x => x.Day);
                });

            migrationBuilder.CreateTable(
                name: "HashtagDailyStats",
                columns: table => new
                {
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    HashtagId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContainerType = table.Column<int>(type: "integer", nullable: false),
                    ContainerId = table.Column<Guid>(type: "uuid", nullable: false),
                    PostCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HashtagDailyStats", x => new { x.Day, x.HashtagId, x.ContainerType, x.ContainerId });
                    table.ForeignKey(
                        name: "FK_HashtagDailyStats_Hashtags_HashtagId",
                        column: x => x.HashtagId,
                        principalTable: "Hashtags",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PostStats",
                columns: table => new
                {
                    PostId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommentCount = table.Column<int>(type: "integer", nullable: false),
                    ShareCount = table.Column<int>(type: "integer", nullable: false),
                    ReactionsByType = table.Column<int[]>(type: "integer[]", nullable: false, defaultValueSql: "ARRAY[0, 0, 0, 0, 0, 0]"),
                    ViewCount = table.Column<long>(type: "bigint", nullable: false),
                    CompletionCount = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PostStats", x => x.PostId);
                    table.ForeignKey(
                        name: "FK_PostStats_Posts_PostId",
                        column: x => x.PostId,
                        principalTable: "Posts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HashtagDailyStats_HashtagId",
                table: "HashtagDailyStats",
                column: "HashtagId");

            // Prevent writes between backfilling the counters and installing their triggers.
            migrationBuilder.Sql("""
                LOCK TABLE "AspNetUsers", "Comments", "ContentReports", "GroupMembers", "PageFollowers",
                    "PostHashtags", "PostReactions", "PostShares", "Posts", "ReelViews" IN SHARE ROW EXCLUSIVE MODE;
                """);
            AddCommunityCounters(migrationBuilder);
            AddPostStats(migrationBuilder);
            AddAdminDailyStats(migrationBuilder);
            AddHashtagDailyStats(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER maintain_follower_count ON "PageFollowers";
                DROP TRIGGER maintain_member_count ON "GroupMembers";
                DROP TRIGGER initialize_post_stats ON "Posts";
                DROP TRIGGER maintain_comment_stats ON "Comments";
                DROP TRIGGER maintain_share_stats ON "PostShares";
                DROP TRIGGER maintain_reaction_stats ON "PostReactions";
                DROP TRIGGER maintain_reel_stats ON "ReelViews";
                DROP TRIGGER maintain_daily_user_stats ON "AspNetUsers";
                DROP TRIGGER maintain_daily_post_stats ON "Posts";
                DROP TRIGGER maintain_daily_report_stats ON "ContentReports";
                DROP TRIGGER maintain_hashtag_assignment_stats ON "PostHashtags";
                DROP TRIGGER maintain_post_hashtag_stats ON "Posts";

                DROP FUNCTION maintain_community_count();
                DROP FUNCTION initialize_post_stats();
                DROP FUNCTION maintain_post_stats();
                DROP FUNCTION maintain_admin_daily_stats();
                DROP FUNCTION maintain_hashtag_assignment_stats();
                DROP FUNCTION maintain_post_hashtag_stats();
                DROP FUNCTION adjust_hashtag_daily_stats("Posts", uuid, integer);
                DROP FUNCTION get_hashtag_stats_container("Posts");
                """);

            migrationBuilder.DropTable(
                name: "AdminDailyStats");

            migrationBuilder.DropTable(
                name: "HashtagDailyStats");

            migrationBuilder.DropTable(
                name: "PostStats");

            migrationBuilder.DropColumn(
                name: "FollowerCount",
                table: "Pages");

            migrationBuilder.DropColumn(
                name: "MemberCount",
                table: "Groups");
        }

        private static void AddCommunityCounters(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            UPDATE "Pages" AS page SET "FollowerCount" = counts.total
            FROM (SELECT "PageId", count(*)::integer AS total FROM "PageFollowers" GROUP BY "PageId") AS counts
            WHERE page."Id" = counts."PageId";

            UPDATE "Groups" AS community SET "MemberCount" = counts.total
            FROM (SELECT "GroupId", count(*)::integer AS total FROM "GroupMembers" GROUP BY "GroupId") AS counts
            WHERE community."Id" = counts."GroupId";

            CREATE FUNCTION maintain_community_count() RETURNS trigger LANGUAGE plpgsql AS $function$
            DECLARE
                previous_id uuid := CASE WHEN TG_OP <> 'INSERT' THEN (to_jsonb(OLD) ->> TG_ARGV[2])::uuid END;
                next_id uuid := CASE WHEN TG_OP <> 'DELETE' THEN (to_jsonb(NEW) ->> TG_ARGV[2])::uuid END;
                counter_update text := format('UPDATE %I SET %I = %I + $1 WHERE "Id" = $2', TG_ARGV[0], TG_ARGV[1], TG_ARGV[1]);
            BEGIN
                IF previous_id IS NOT NULL AND previous_id IS DISTINCT FROM next_id THEN
                    EXECUTE counter_update USING -1, previous_id;
                END IF;
                IF next_id IS NOT NULL AND next_id IS DISTINCT FROM previous_id THEN
                    EXECUTE counter_update USING 1, next_id;
                END IF;
                RETURN NULL;
            END;
            $function$;

            CREATE TRIGGER maintain_follower_count AFTER INSERT OR UPDATE OF "PageId" OR DELETE ON "PageFollowers"
            FOR EACH ROW EXECUTE FUNCTION maintain_community_count('Pages', 'FollowerCount', 'PageId');

            CREATE TRIGGER maintain_member_count AFTER INSERT OR UPDATE OF "GroupId" OR DELETE ON "GroupMembers"
            FOR EACH ROW EXECUTE FUNCTION maintain_community_count('Groups', 'MemberCount', 'GroupId');
            """);

        private static void AddPostStats(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            INSERT INTO "PostStats" ("PostId", "CommentCount", "ShareCount", "ReactionsByType", "ViewCount", "CompletionCount")
            SELECT post."Id", coalesce(comments.total, 0), coalesce(shares.total, 0),
                   coalesce(reactions.totals, ARRAY[0, 0, 0, 0, 0, 0]), coalesce(views.total, 0), coalesce(views.completed, 0)
            FROM "Posts" AS post
            LEFT JOIN (SELECT "PostId", count(*)::integer AS total FROM "Comments"
                       WHERE "DeletedAtUtc" IS NULL GROUP BY "PostId") AS comments ON comments."PostId" = post."Id"
            LEFT JOIN (SELECT "OriginalPostId", count(*)::integer AS total FROM "PostShares"
                       GROUP BY "OriginalPostId") AS shares ON shares."OriginalPostId" = post."Id"
            LEFT JOIN (
                SELECT "PostId", ARRAY[
                    count(*) FILTER (WHERE "Type" = 0), count(*) FILTER (WHERE "Type" = 1),
                    count(*) FILTER (WHERE "Type" = 2), count(*) FILTER (WHERE "Type" = 3),
                    count(*) FILTER (WHERE "Type" = 4), count(*) FILTER (WHERE "Type" = 5)
                ]::integer[] AS totals
                FROM "PostReactions" GROUP BY "PostId"
            ) AS reactions ON reactions."PostId" = post."Id"
            LEFT JOIN (SELECT "ReelPostId", count(*) AS total, count(*) FILTER (WHERE "Completed") AS completed
                       FROM "ReelViews" GROUP BY "ReelPostId") AS views ON views."ReelPostId" = post."Id";

            CREATE FUNCTION initialize_post_stats() RETURNS trigger LANGUAGE plpgsql AS $function$
            BEGIN
                INSERT INTO "PostStats" ("PostId", "CommentCount", "ShareCount", "ViewCount", "CompletionCount")
                VALUES (NEW."Id", 0, 0, 0, 0);
                RETURN NULL;
            END;
            $function$;

            CREATE FUNCTION maintain_post_stats() RETURNS trigger LANGUAGE plpgsql AS $function$
            DECLARE
                before_row jsonb := CASE WHEN TG_OP <> 'INSERT' THEN to_jsonb(OLD) END;
                after_row jsonb := CASE WHEN TG_OP <> 'DELETE' THEN to_jsonb(NEW) END;
                changed_row jsonb;
                delta integer;
                target_post_id uuid;
                reaction_index integer;
            BEGIN
                FOR changed_row, delta IN
                    SELECT entry, change FROM (VALUES (before_row, -1), (after_row, 1)) AS rows(entry, change)
                    WHERE entry IS NOT NULL
                LOOP
                    target_post_id := (changed_row ->> TG_ARGV[0])::uuid;
                    CASE TG_TABLE_NAME
                    WHEN 'Comments' THEN
                        IF changed_row ->> 'DeletedAtUtc' IS NULL THEN
                            UPDATE "PostStats" SET "CommentCount" = "CommentCount" + delta WHERE "PostId" = target_post_id;
                        END IF;
                    WHEN 'PostShares' THEN
                        UPDATE "PostStats" SET "ShareCount" = "ShareCount" + delta WHERE "PostId" = target_post_id;
                    WHEN 'PostReactions' THEN
                        reaction_index := (changed_row ->> 'Type')::integer + 1;
                        UPDATE "PostStats" SET "ReactionsByType"[reaction_index] =
                            coalesce("ReactionsByType"[reaction_index], 0) + delta WHERE "PostId" = target_post_id;
                    WHEN 'ReelViews' THEN
                        UPDATE "PostStats" SET "ViewCount" = "ViewCount" + delta,
                            "CompletionCount" = "CompletionCount" + delta * (changed_row ->> 'Completed')::boolean::integer
                        WHERE "PostId" = target_post_id;
                    END CASE;
                END LOOP;
                RETURN NULL;
            END;
            $function$;

            CREATE TRIGGER initialize_post_stats AFTER INSERT ON "Posts"
            FOR EACH ROW EXECUTE FUNCTION initialize_post_stats();

            CREATE TRIGGER maintain_comment_stats AFTER INSERT OR UPDATE OF "PostId", "DeletedAtUtc" OR DELETE ON "Comments"
            FOR EACH ROW EXECUTE FUNCTION maintain_post_stats('PostId');

            -- The post card's share count includes soft-deleted shares, as before.
            CREATE TRIGGER maintain_share_stats AFTER INSERT OR UPDATE OF "OriginalPostId" OR DELETE ON "PostShares"
            FOR EACH ROW EXECUTE FUNCTION maintain_post_stats('OriginalPostId');

            CREATE TRIGGER maintain_reaction_stats AFTER INSERT OR UPDATE OF "PostId", "Type" OR DELETE ON "PostReactions"
            FOR EACH ROW EXECUTE FUNCTION maintain_post_stats('PostId');

            CREATE TRIGGER maintain_reel_stats AFTER INSERT OR UPDATE OF "ReelPostId", "Completed" OR DELETE ON "ReelViews"
            FOR EACH ROW EXECUTE FUNCTION maintain_post_stats('ReelPostId');
            """);

        private static void AddAdminDailyStats(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            INSERT INTO "AdminDailyStats" ("Day", "NewUsers", "VisiblePosts", "NewReports")
            SELECT day, sum(users)::integer, sum(posts)::integer, sum(reports)::integer
            FROM (
                SELECT ("CreatedAt" AT TIME ZONE 'UTC')::date AS day, count(*) AS users, 0 AS posts, 0 AS reports
                FROM "AspNetUsers" GROUP BY day
                UNION ALL
                SELECT ("CreatedAtUtc" AT TIME ZONE 'UTC')::date, 0, count(*), 0
                FROM "Posts" WHERE "DeletedAtUtc" IS NULL GROUP BY 1
                UNION ALL
                SELECT ("CreatedAtUtc" AT TIME ZONE 'UTC')::date, 0, 0, count(*)
                FROM "ContentReports" GROUP BY 1
            ) AS activity GROUP BY day;

            CREATE FUNCTION maintain_admin_daily_stats() RETURNS trigger LANGUAGE plpgsql AS $function$
            DECLARE
                before_row jsonb := CASE WHEN TG_OP <> 'INSERT' THEN to_jsonb(OLD) END;
                after_row jsonb := CASE WHEN TG_OP <> 'DELETE' THEN to_jsonb(NEW) END;
                activity_day date;
                delta integer;
            BEGIN
                FOR activity_day, delta IN
                    SELECT ((entry ->> TG_ARGV[0])::timestamptz AT TIME ZONE 'UTC')::date, sum(change)::integer
                    FROM (VALUES (before_row, -1), (after_row, 1)) AS rows(entry, change)
                    WHERE entry IS NOT NULL AND (TG_TABLE_NAME <> 'Posts' OR entry ->> 'DeletedAtUtc' IS NULL)
                    GROUP BY 1 HAVING sum(change) <> 0 ORDER BY 1
                LOOP
                    INSERT INTO "AdminDailyStats" AS stats ("Day", "NewUsers", "VisiblePosts", "NewReports")
                    VALUES (activity_day, delta * (TG_TABLE_NAME = 'AspNetUsers')::integer,
                            delta * (TG_TABLE_NAME = 'Posts')::integer, delta * (TG_TABLE_NAME = 'ContentReports')::integer)
                    ON CONFLICT ("Day") DO UPDATE SET "NewUsers" = stats."NewUsers" + EXCLUDED."NewUsers",
                        "VisiblePosts" = stats."VisiblePosts" + EXCLUDED."VisiblePosts",
                        "NewReports" = stats."NewReports" + EXCLUDED."NewReports";
                END LOOP;
                RETURN NULL;
            END;
            $function$;

            CREATE TRIGGER maintain_daily_user_stats AFTER INSERT OR UPDATE OF "CreatedAt" OR DELETE ON "AspNetUsers"
            FOR EACH ROW EXECUTE FUNCTION maintain_admin_daily_stats('CreatedAt');

            CREATE TRIGGER maintain_daily_post_stats AFTER INSERT OR UPDATE OF "CreatedAtUtc", "DeletedAtUtc" OR DELETE ON "Posts"
            FOR EACH ROW EXECUTE FUNCTION maintain_admin_daily_stats('CreatedAtUtc');

            CREATE TRIGGER maintain_daily_report_stats AFTER INSERT OR UPDATE OF "CreatedAtUtc" OR DELETE ON "ContentReports"
            FOR EACH ROW EXECUTE FUNCTION maintain_admin_daily_stats('CreatedAtUtc');
            """);

        private static void AddHashtagDailyStats(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            -- A profile post contributes only while public. Group and page visibility is checked at read time.
            CREATE FUNCTION get_hashtag_stats_container(post "Posts") RETURNS uuid LANGUAGE sql IMMUTABLE AS $function$
                SELECT CASE
                    WHEN post."DeletedAtUtc" IS NOT NULL OR post."PostType" NOT IN (0, 1) THEN NULL
                    WHEN post."ContainerType" IN (1, 2) THEN post."ContainerId"
                    WHEN post."ContainerType" = 0 AND post."Privacy" = 0 THEN '00000000-0000-0000-0000-000000000000'::uuid
                END;
            $function$;

            INSERT INTO "HashtagDailyStats" ("Day", "HashtagId", "ContainerType", "ContainerId", "PostCount")
            SELECT (post."CreatedAtUtc" AT TIME ZONE 'UTC')::date, tag."HashtagId", post."ContainerType",
                   get_hashtag_stats_container(post), count(*)::integer
            FROM "PostHashtags" AS tag JOIN "Posts" AS post ON post."Id" = tag."PostId"
            WHERE get_hashtag_stats_container(post) IS NOT NULL
            GROUP BY 1, 2, 3, 4;

            CREATE FUNCTION adjust_hashtag_daily_stats(post "Posts", tag_id uuid, delta integer)
            RETURNS void LANGUAGE plpgsql AS $function$
            DECLARE
                stats_day date := (post."CreatedAtUtc" AT TIME ZONE 'UTC')::date;
                container_id uuid := get_hashtag_stats_container(post);
                remaining integer;
            BEGIN
                IF container_id IS NULL THEN
                    RETURN;
                END IF;

                IF delta > 0 THEN
                    INSERT INTO "HashtagDailyStats" AS stats ("Day", "HashtagId", "ContainerType", "ContainerId", "PostCount")
                    VALUES (stats_day, tag_id, post."ContainerType", container_id, delta)
                    ON CONFLICT ("Day", "HashtagId", "ContainerType", "ContainerId") DO UPDATE
                        SET "PostCount" = stats."PostCount" + EXCLUDED."PostCount";
                ELSE
                    UPDATE "HashtagDailyStats" SET "PostCount" = "PostCount" + delta
                    WHERE "Day" = stats_day AND "HashtagId" = tag_id
                      AND "ContainerType" = post."ContainerType" AND "ContainerId" = container_id
                    RETURNING "PostCount" INTO remaining;

                    IF remaining = 0 THEN
                        DELETE FROM "HashtagDailyStats" WHERE "Day" = stats_day AND "HashtagId" = tag_id
                          AND "ContainerType" = post."ContainerType" AND "ContainerId" = container_id;
                    END IF;
                END IF;
            END;
            $function$;

            CREATE FUNCTION maintain_hashtag_assignment_stats() RETURNS trigger LANGUAGE plpgsql AS $function$
            DECLARE post "Posts";
            BEGIN
                -- Serialize tag changes with changes to the post's privacy or deletion.
                IF TG_OP <> 'INSERT' THEN
                    SELECT * INTO post FROM "Posts" WHERE "Id" = OLD."PostId" FOR NO KEY UPDATE;
                    PERFORM adjust_hashtag_daily_stats(post, OLD."HashtagId", -1);
                END IF;
                IF TG_OP <> 'DELETE' THEN
                    SELECT * INTO post FROM "Posts" WHERE "Id" = NEW."PostId" FOR NO KEY UPDATE;
                    PERFORM adjust_hashtag_daily_stats(post, NEW."HashtagId", 1);
                END IF;
                RETURN NULL;
            END;
            $function$;

            CREATE FUNCTION maintain_post_hashtag_stats() RETURNS trigger LANGUAGE plpgsql AS $function$
            DECLARE tag_id uuid;
            BEGIN
                IF TG_OP = 'UPDATE' AND
                    (OLD."CreatedAtUtc" AT TIME ZONE 'UTC')::date = (NEW."CreatedAtUtc" AT TIME ZONE 'UTC')::date AND
                    OLD."ContainerType" = NEW."ContainerType" AND
                    get_hashtag_stats_container(OLD) IS NOT DISTINCT FROM get_hashtag_stats_container(NEW) THEN
                    RETURN NEW;
                END IF;

                FOR tag_id IN SELECT "HashtagId" FROM "PostHashtags" WHERE "PostId" = OLD."Id" ORDER BY "HashtagId"
                LOOP
                    PERFORM adjust_hashtag_daily_stats(OLD, tag_id, -1);
                    IF TG_OP = 'UPDATE' THEN
                        PERFORM adjust_hashtag_daily_stats(NEW, tag_id, 1);
                    END IF;
                END LOOP;
                IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
                RETURN NEW;
            END;
            $function$;

            CREATE TRIGGER maintain_hashtag_assignment_stats AFTER INSERT OR UPDATE OF "PostId", "HashtagId" OR DELETE ON "PostHashtags"
            FOR EACH ROW EXECUTE FUNCTION maintain_hashtag_assignment_stats();

            CREATE TRIGGER maintain_post_hashtag_stats BEFORE UPDATE OF "CreatedAtUtc", "ContainerType", "ContainerId",
                "PostType", "Privacy", "DeletedAtUtc" OR DELETE ON "Posts"
            FOR EACH ROW EXECUTE FUNCTION maintain_post_hashtag_stats();
            """);
    }
}
