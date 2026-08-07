# TaskApp production operations

Этот каталог содержит server-side конфигурацию, но не содержит production-секретов.

## Что уже готово

- `Caddyfile` — reverse proxy, automatic HTTPS, security headers и запрет публичного Hangfire Dashboard.
- `backup.sh` — PostgreSQL custom-format backup с закрытыми правами файла.
- `deploy.sh` — immutable release по 40-символьному commit SHA: config validation, image pull, backup, migration, `up -d`, readiness probe.
- `otel-collector.yaml` — локальный OTLP receiver с debug summary и Prometheus exporter.

## Файлы на VPS

В `/opt/taskapp` должны находиться:

- `compose.production.yaml`;
- `ops/Caddyfile`, `ops/backup.sh`, `ops/deploy.sh`;
- `.env.production`, созданный вручную из `.env.production.example`;
- каталог `backups` с режимом `700`.

Скриптам требуется executable bit:

```bash
chmod 750 ops/backup.sh ops/deploy.sh
```

Если GHCR packages приватные, deploy-пользователь должен один раз выполнить `docker login ghcr.io` с отдельным read-only token, имеющим только `read:packages`. Этот token не хранится в репозитории и не передаётся в Compose.

Для PostgreSQL, RabbitMQ и JWT используйте независимые длинные значения из URL-safe набора символов. RabbitMQ password входит в AMQP URI, поэтому произвольные `:`, `@`, `/`, `#` и `$` без корректного escaping использовать нельзя. `deploy.sh` отклоняет example-домен и placeholder-секреты.

## GitHub Environment `production`

Repository variable:

- `PRODUCTION_DEPLOY_ENABLED=false` до первого успешного ручного deploy;
- `PRODUCTION_DOMAIN` — публичный домен без `https://`.

Environment secrets:

- `PRODUCTION_SSH_HOST`;
- `PRODUCTION_SSH_USER`;
- `PRODUCTION_SSH_KEY`;
- `PRODUCTION_SSH_KNOWN_HOSTS` — заранее проверенная строка host key, не результат слепого `ssh-keyscan` внутри workflow.

После первого ручного релиза и smoke test переменную `PRODUCTION_DEPLOY_ENABLED` можно изменить на `true`.

## Ручная проверка release

```bash
cd /opt/taskapp
./ops/deploy.sh 0123456789abcdef0123456789abcdef01234567
docker compose --env-file .env.production -f compose.production.yaml ps
docker compose --env-file .env.production -f compose.production.yaml logs --tail=200 api notifier scheduler
```

Migration выполняется после backup и до запуска новых процессов. Автоматический database rollback намеренно отсутствует: несовместимую миграцию нельзя безопасно откатить простой сменой container tag. Последний успешный image SHA сохраняется в `.last-successful-image` для контролируемого container rollback после анализа схемы.

## Restore drill

Restore сначала проверяется в отдельной временной базе. Production database нельзя перезаписывать, пока backup не подтверждён и не согласовано окно обслуживания.
