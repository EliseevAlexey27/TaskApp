#!/usr/bin/env bash
set -Eeuo pipefail

if [[ $# -ne 1 || ! "$1" =~ ^[0-9a-f]{40}$ ]]; then
  echo "Usage: $0 <40-character-git-commit-sha>" >&2
  exit 1
fi

repo_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repo_dir"

if [[ ! -f .env.production ]]; then
  echo "Missing $repo_dir/.env.production" >&2
  exit 1
fi

if grep -Eq '^(TASKAPP_POSTGRES_PASSWORD|TASKAPP_RABBITMQ_PASSWORD|TASKAPP_JWT_SIGNING_KEY)=((replace-with|change-this).*)?$' .env.production \
  || grep -Eq '^TASKAPP_DOMAIN=(api\.)?example\.(com|org|net)$' .env.production; then
  echo ".env.production still contains example credentials or domain." >&2
  exit 1
fi

export TASKAPP_IMAGE_TAG="$1"
compose=(docker compose --env-file .env.production -f compose.production.yaml)

"${compose[@]}" config --quiet
"${compose[@]}" pull api notifier scheduler migrate
"${compose[@]}" up -d --wait postgres rabbitmq redis
"$repo_dir/ops/backup.sh"
"${compose[@]}" run --rm migrate
"${compose[@]}" up -d --remove-orphans

for _ in {1..30}; do
  if "${compose[@]}" exec -T api curl --fail --silent http://localhost:8080/health/ready >/dev/null; then
    printf '%s\n' "$TASKAPP_IMAGE_TAG" > .last-successful-image
    echo "TaskApp release $TASKAPP_IMAGE_TAG is ready."
    exit 0
  fi
  sleep 5
done

echo "Deployment did not become ready; inspect docker compose logs before a container rollback." >&2
exit 1
