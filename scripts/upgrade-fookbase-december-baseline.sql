-- Run with psql on a restored copy of the December 6 production database.
-- The archived SQL below brings the known migration chain to the squashed baseline.
\set ON_ERROR_STOP on
BEGIN;
SET LOCAL search_path = public;
SET LOCAL lock_timeout = '10s';
LOCK TABLE "__EFMigrationsHistory" IN ACCESS EXCLUSIVE MODE;

DO $check$
DECLARE
    expected constant text[] := ARRAY[
        '20261206053221_InitialFookbaseBaseline',
        '20261206085625_AddAccountContactChangeChallenges',
        '20261207063441_ExtendUserProfileDisplayName',
        '20261207085148_UnifyAccountOtps',
        '20261207133035_RemoveContactChangeChallengeIds',
        '20261207133652_SeparatePasswordResetOtps',
        '20261208133620_MoveUserModerationToUsers'
    ];
    applied text[];
BEGIN
    SELECT array_agg("MigrationId"::text ORDER BY "MigrationId") INTO applied
    FROM "__EFMigrationsHistory";
    IF applied IS NULL OR cardinality(applied) < 2 OR applied <> expected[1:cardinality(applied)] THEN
        RAISE EXCEPTION 'Unexpected migration history. Restore a copy from the December 6 migration chain.';
    END IF;
END
$check$;

SELECT count(*) < 3 AS apply_3,
       count(*) < 4 AS apply_4,
       count(*) < 5 AS apply_5,
       count(*) < 6 AS apply_6,
       count(*) < 7 AS apply_7
FROM "__EFMigrationsHistory"
\gset

-- 20261207063441_ExtendUserProfileDisplayName
\if :apply_3
ALTER TABLE "UserProfiles" ALTER COLUMN "DisplayName" TYPE character varying(50);
\endif

-- 20261207085148_UnifyAccountOtps
\if :apply_4
CREATE TABLE "AccountOtps" (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "Purpose" integer NOT NULL,
    "ContactKind" integer NOT NULL,
    "ChallengeId" uuid,
    "Contact" character varying(256) NOT NULL,
    "CodeHash" character varying(64) NOT NULL,
    "IssuedAtUtc" timestamp with time zone NOT NULL,
    "ExpiresAtUtc" timestamp with time zone NOT NULL,
    "ConsumedAtUtc" timestamp with time zone,
    "FailedAttemptCount" integer NOT NULL,
    "SendCount" integer NOT NULL,
    "SendLimitWindowStartedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_AccountOtps" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_AccountOtps_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE UNIQUE INDEX "IX_AccountOtps_UserId_Purpose_ContactKind" ON "AccountOtps" ("UserId", "Purpose", "ContactKind");

INSERT INTO "AccountOtps" (
    "Id", "UserId", "Purpose", "ContactKind", "ChallengeId", "Contact", "CodeHash",
    "IssuedAtUtc", "ExpiresAtUtc", "ConsumedAtUtc", "FailedAttemptCount", "SendCount", "SendLimitWindowStartedAtUtc"
)
SELECT "Id", "UserId", 0, 1, NULL, "PhoneNumber", "CodeHash",
    "NextResendAllowedAtUtc" - INTERVAL '1 minute', "ExpiresAtUtc", "ConsumedAtUtc",
    "FailedAttemptCount", "SendCount", "SendLimitWindowStartedAtUtc"
FROM "PasswordResetOtps";

WITH contacts AS (
    SELECT challenge.*,
        CASE WHEN account."EmailConfirmed" THEN lower(btrim(account."Email")) END AS email,
        CASE WHEN account."PhoneNumberConfirmed"
            THEN regexp_replace(account."PhoneNumber", '[.[:space:]()-]', '', 'g') END AS phone
    FROM "ContactChangeChallenges" AS challenge
    JOIN "AspNetUsers" AS account ON account."Id" = challenge."UserId"
    WHERE octet_length(challenge."CodeHash") = 32
), normalized AS (
    SELECT contacts.*, CASE WHEN phone LIKE '0%' THEN '+84' || substr(phone, 2)
        ELSE '+' || ltrim(phone, '+') END AS normalized_phone
    FROM contacts
), recipients AS (
    SELECT normalized.*,
        CASE
            WHEN "TargetValue" <> '' AND "CurrentContactVerified" THEN "TargetValue"
            WHEN "TargetValue" = '' AND "TargetKind" = 0 THEN normalized_phone
            WHEN "TargetValue" = '' AND "TargetKind" = 1 THEN email
            WHEN "TargetKind" = 0 THEN coalesce(normalized_phone, email)
            ELSE coalesce(email, normalized_phone)
        END AS recipient
    FROM normalized
)
INSERT INTO "AccountOtps" (
    "Id", "UserId", "Purpose", "ContactKind", "ChallengeId", "Contact", "CodeHash",
    "IssuedAtUtc", "ExpiresAtUtc", "ConsumedAtUtc", "FailedAttemptCount", "SendCount", "SendLimitWindowStartedAtUtc"
)
SELECT "ChallengeId", "UserId", 1, CASE WHEN strpos(recipient, '@') > 0 THEN 0 ELSE 1 END,
    "ChallengeId", recipient, encode("CodeHash", 'hex'), "ExpiresAtUtc" - INTERVAL '10 minutes',
    "ExpiresAtUtc", NULL, "FailedAttemptCount", "StartCount", "StartLimitWindowAtUtc"
FROM recipients
WHERE recipient IS NOT NULL;

DROP TABLE "PasswordResetOtps";

ALTER TABLE "ContactChangeChallenges" DROP COLUMN "CodeHash";

ALTER TABLE "ContactChangeChallenges" DROP COLUMN "FailedAttemptCount";
\endif

-- 20261207133035_RemoveContactChangeChallengeIds
\if :apply_5
UPDATE "ContactChangeChallenges"
SET "ExpiresAtUtc" = CURRENT_TIMESTAMP
WHERE "ExpiresAtUtc" > CURRENT_TIMESTAMP;

UPDATE "AccountOtps"
SET "ConsumedAtUtc" = CURRENT_TIMESTAMP
WHERE "Purpose" = 1 AND "ConsumedAtUtc" IS NULL AND "ExpiresAtUtc" > CURRENT_TIMESTAMP;

ALTER TABLE "ContactChangeChallenges" DROP COLUMN "ChallengeId";

ALTER TABLE "AccountOtps" DROP COLUMN "ChallengeId";
\endif

-- 20261207133652_SeparatePasswordResetOtps
\if :apply_6
ALTER TABLE "ContactChangeChallenges" ADD "CodeHash" character varying(64) NOT NULL DEFAULT '';

ALTER TABLE "ContactChangeChallenges" ADD "FailedAttemptCount" integer NOT NULL DEFAULT 0;

ALTER TABLE "ContactChangeChallenges" ADD "Recipient" character varying(256) NOT NULL DEFAULT '';

CREATE TABLE "PasswordResetOtps" (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "PhoneNumber" character varying(32) NOT NULL,
    "CodeHash" character varying(64) NOT NULL,
    "IssuedAtUtc" timestamp with time zone NOT NULL,
    "ExpiresAtUtc" timestamp with time zone NOT NULL,
    "ConsumedAtUtc" timestamp with time zone,
    "FailedAttemptCount" integer NOT NULL,
    "SendCount" integer NOT NULL,
    "SendLimitWindowStartedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_PasswordResetOtps" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_PasswordResetOtps_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE UNIQUE INDEX "IX_PasswordResetOtps_UserId" ON "PasswordResetOtps" ("UserId");

INSERT INTO "PasswordResetOtps" (
    "Id", "UserId", "PhoneNumber", "CodeHash", "IssuedAtUtc", "ExpiresAtUtc",
    "ConsumedAtUtc", "FailedAttemptCount", "SendCount", "SendLimitWindowStartedAtUtc"
)
SELECT "Id", "UserId", "Contact", "CodeHash", "IssuedAtUtc", "ExpiresAtUtc",
    "ConsumedAtUtc", "FailedAttemptCount", "SendCount", "SendLimitWindowStartedAtUtc"
FROM "AccountOtps"
WHERE "Purpose" = 0 AND "ContactKind" = 1;

WITH pending_otps AS (
    SELECT DISTINCT ON (otp."UserId") otp."UserId", otp."Contact", otp."CodeHash", otp."FailedAttemptCount"
    FROM "AccountOtps" AS otp
    JOIN "ContactChangeChallenges" AS challenge ON challenge."UserId" = otp."UserId"
    WHERE otp."Purpose" = 1 AND otp."ConsumedAtUtc" IS NULL
        AND otp."ExpiresAtUtc" = challenge."ExpiresAtUtc" AND otp."ExpiresAtUtc" > CURRENT_TIMESTAMP
    ORDER BY otp."UserId", otp."IssuedAtUtc" DESC, otp."Id"
)
UPDATE "ContactChangeChallenges" AS challenge
SET "Recipient" = otp."Contact", "CodeHash" = otp."CodeHash", "FailedAttemptCount" = otp."FailedAttemptCount"
FROM pending_otps AS otp
WHERE challenge."UserId" = otp."UserId";

DROP TABLE "AccountOtps";
\endif

-- 20261208133620_MoveUserModerationToUsers
\if :apply_7
ALTER TABLE "AspNetUsers" ADD "ModerationDisabledAtUtc" timestamp with time zone;

ALTER TABLE "AspNetUsers" ADD "ModerationUpdatedAtUtc" timestamp with time zone;

ALTER TABLE "AspNetUsers" ADD "SuspendedUntilUtc" timestamp with time zone;

ALTER TABLE "AspNetUsers" ADD "WarningCount" integer NOT NULL DEFAULT 0;

LOCK TABLE "UserModerationStates" IN ACCESS EXCLUSIVE MODE;

UPDATE "AspNetUsers" AS account
SET "ModerationDisabledAtUtc" = state."DisabledAtUtc",
    "ModerationUpdatedAtUtc" = state."UpdatedAtUtc",
    "SuspendedUntilUtc" = state."SuspendedUntilUtc",
    "WarningCount" = state."WarningCount"
FROM "UserModerationStates" AS state
WHERE account."Id" = state."UserId";

DROP TABLE "UserModerationStates";
\endif

-- Drop the temporary defaults used to add required columns to existing rows.
ALTER TABLE "ContactChangeChallenges"
    ALTER COLUMN "CodeHash" DROP DEFAULT,
    ALTER COLUMN "FailedAttemptCount" DROP DEFAULT,
    ALTER COLUMN "Recipient" DROP DEFAULT;

DELETE FROM "__EFMigrationsHistory";
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261208145615_InitialFookbaseBaseline', '10.0.11');
COMMIT;
