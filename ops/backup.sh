#!/usr/bin/env bash
set -Eeuo pipefail

repo_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repo_dir"

if [[ ! -f .env.production ]]; then
  echo "Missing $repo_dir/.env.production" >&2
  exit 1
fi

backup_dir="$repo_dir/backups"
mkdir -p "$backup_dir"
chmod 700 "$backup_dir"
backup_file="$backup_dir/taskapp-$(date -u +%Y%m%dT%H%M%SZ).dump"
trap 'rm -f "$backup_file"' ERR

docker compose --env-file .env.production -f compose.production.yaml exec -T postgres \
  sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom' > "$backup_file"
trap - ERR
chmod 600 "$backup_file"
echo "$backup_file"
