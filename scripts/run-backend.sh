#!/usr/bin/env bash
set -eo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
env_file="${repository_root}/.env"

if [[ ! -f "${env_file}" ]]; then
  printf 'Không tìm thấy %s. Hãy tạo từ .env.example và điền cấu hình.\n' "${env_file}" >&2
  exit 1
fi

set -a
source "${env_file}"
set +a

: "${POSTGRES_USER:?Set POSTGRES_USER in .env}"
: "${POSTGRES_PASSWORD:?Set POSTGRES_PASSWORD in .env}"
database_name="${POSTGRES_DB:-fookbase_db}"
database_port="${POSTGRES_HOST_PORT:-15432}"

cd "${repository_root}"
docker compose --env-file "${env_file}" -f compose.yml up -d --wait --wait-timeout 60 postgres redis

printf -v ConnectionStrings__FookbaseDatabase 'Host=127.0.0.1;Port=%s;Database="%s";Username="%s";Password="%s"' \
    "${database_port}" "${database_name//\"/\"\"}" "${POSTGRES_USER//\"/\"\"}" "${POSTGRES_PASSWORD//\"/\"\"}"
export ConnectionStrings__FookbaseDatabase Database__ApplyMigrationsOnStartup=true
export ConnectionStrings__OutputCacheRedis="127.0.0.1:${REDIS_HOST_PORT:-16379}"

exec dotnet run --project backend/Fookbase.Src/Fookbase.Api.csproj --launch-profile http "$@"
