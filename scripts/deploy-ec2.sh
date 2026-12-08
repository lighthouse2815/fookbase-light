#!/usr/bin/env bash
set -Eeuo pipefail

app_dir="${APP_DIR:-/srv/fookbase-light}"
env_file="${ENV_FILE:-$app_dir/.env.production}"
image="${FOOKBASE_API_IMAGE:-ghcr.io/lighthouse2815/fookbase-light-api:main}"
health_url="${FOOKBASE_HEALTH_URL:-https://13-236-68-164.sslip.io/health/ready}"
production_image=fookbase-light-api:production
previous_image=fookbase-light-api:previous

cd "$app_dir"
exec 9>"$app_dir/.deploy.lock"
flock -n 9 || exit 0

compose() {
  docker compose --env-file "$env_file" -f compose.yml -f compose.prod.yml -f compose.ec2.yml "$@"
}

compose config --quiet
docker pull "$image"
candidate=$(docker image inspect "$image" --format '{{.Id}}')
running=$(compose ps -q api)
if [[ -n "$running" && $(docker inspect "$running" --format '{{.Image}}') == "$candidate" ]]; then
  exit 0
fi

services=$(compose config --services)
if grep -Fxq redis <<< "$services"; then
  compose up -d --no-build redis
fi

files=$(mktemp -d)
container=
cleanup() {
  if [[ -n "$container" ]]; then
    docker rm "$container" >/dev/null
  fi
  rm -f -- "$files/migrations.sql" "$files/migration-ids.txt" "$files/applied-ids.txt"
  rmdir "$files"
}
trap cleanup EXIT
container=$(docker create "$candidate")
docker cp "$container:/app/deploy/migrations.sql" "$files/migrations.sql"
docker cp "$container:/app/deploy/migration-ids.txt" "$files/migration-ids.txt"
test -s "$files/migrations.sql"
test -s "$files/migration-ids.txt"

database=$(compose config --format json | python3 -c   'import json,sys; print(json.load(sys.stdin)["services"]["postgres"]["environment"]["POSTGRES_DB"])')
[[ "$database" =~ ^[a-zA-Z0-9_]+$ ]]

postgres() {
  compose exec -T postgres sh -c 'database="$1"; shift; exec psql -X -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$database" "$@"' sh "$database" "$@"
}

postgres -At > "$files/applied-ids.txt" <<'SQL'
SELECT to_regclass('public."__EFMigrationsHistory"') IS NOT NULL AS has_history
\gset
\if :has_history
SELECT "MigrationId" FROM public."__EFMigrationsHistory" ORDER BY 1;
\endif
SQL
while IFS= read -r applied; do
  if ! grep -Fxq -- "$applied" "$files/migration-ids.txt"; then
    if [[ "$applied" == 20261206053221_InitialFookbaseBaseline ]]; then
      echo 'Upgrade a restored database copy with scripts/upgrade-fookbase-december-baseline.sql before deploying this image.' >&2
    fi
    echo "Image does not contain applied migration $applied. Deployment stopped." >&2
    exit 1
  fi
done < "$files/applied-ids.txt"

if [[ -n $(comm -23 "$files/migration-ids.txt" "$files/applied-ids.txt") ]]; then
  umask 077
  install -d -m 700 "$app_dir/private"
  backup=$(mktemp "$app_dir/private/before-migration.XXXXXXXX.dump")
  compose exec -T postgres sh -c 'exec pg_dump -Fc -U "$POSTGRES_USER" -d "$1"' sh "$database" > "$backup"
  postgres -q < "$files/migrations.sql"
  postgres -Atc 'SELECT "MigrationId" FROM public."__EFMigrationsHistory" ORDER BY 1' > "$files/applied-ids.txt"
  cmp -s "$files/migration-ids.txt" "$files/applied-ids.txt" || {
    echo 'Database migration history does not match the image after applying migrations.' >&2
    exit 1
  }
fi

if docker image inspect "$production_image" >/dev/null 2>&1; then
  docker tag "$production_image" "$previous_image"
fi

rollback() {
  if docker image inspect "$previous_image" >/dev/null 2>&1; then
    docker tag "$previous_image" "$production_image"
    compose up -d --no-build --no-deps --force-recreate api
  fi
}

docker tag "$candidate" "$production_image"
if ! compose up -d --no-build --no-deps --force-recreate api; then
  rollback
  exit 1
fi

for attempt in $(seq 1 30); do
  if curl -fsS --max-time 5 "$health_url" >/dev/null; then
    echo "API is ready on $candidate."
    exit 0
  fi
  sleep 2
done

echo "API did not become ready. Reverting the image." >&2
rollback
exit 1
