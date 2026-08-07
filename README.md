# TaskApp

Учебный многопользовательский SaaS backend на .NET 10, PostgreSQL и Clean Architecture.

## Статус проекта

- Этап 1 «Проектирование» — завершён.
- Этап 2 «API, БД, авторизация» — завершён 23 июля 2026 года.
- Этап 3 «Очередь, кеш и фоновые задачи» — завершён 23 июля 2026 года.
- Следующий этап — deployment, CI/CD и observability.

## Реализовано на этапе 2

- Domain, Application, Infrastructure и Minimal API разделены по направлению зависимостей Clean Architecture.
- Регистрация, login, JWT access token, ротация и отзыв хешируемых refresh tokens.
- Workspace, роли Owner/Admin/Member, участники и приглашения.
- CRUD задач, исполнитель, статус, приоритет, срок, пагинация, фильтры, сортировка и поиск.
- Добавление, просмотр и удаление комментариев.
- Tenant isolation и проверки ролей выполняются внутри use cases.
- PostgreSQL/EF Core, миграция `InitialCreate`, Problem Details, OpenAPI и rate limiting auth endpoint'ов.
- 11 unit-тестов Domain/Application, 3 PostgreSQL Testcontainers integration tests и 2 architecture tests.

## Реализовано на этапе 3

- Domain events сохраняются в PostgreSQL Transactional Outbox тем же `SaveChanges` и публикуются типизированными контрактами через MassTransit `IBus`.
- Контракты `WorkspaceInvitationCreatedV1`, `TaskAssignedV1` и `TaskDeadlineApproachingV1` версионированы и не содержат токенов, webhook URL или других секретов.
- MassTransit управляет durable RabbitMQ topology и acknowledgements; Notifier выполняет три interval retry, после чего сообщение попадает в стандартную durable error/DLQ `taskapp-notifier-v1_error`.
- Отдельный `TaskApp.Notifier` ведёт channel-level Inbox и безопасно пишет локальные email-уведомления в структурированный лог без тела письма и секретов.
- Slack Incoming Webhook реализован как опциональный adapter; отсутствие `Notifications__SlackWebhookUrl` является нормальным состоянием.
- Redis кеширует чтение одной задачи и страниц поиска, а versioned invalidation выполняется после create/update/delete. Недоступность Redis превращается в cache miss и не блокирует PostgreSQL.
- Отдельный `TaskApp.Scheduler` использует Hangfire PostgreSQL и каждые 30 минут ищет назначенные незавершённые задачи со сроком в ближайшие 24 часа.
- Уникальный marker `(TaskId, DueAt, WindowMinutes)` и Hangfire distributed lock защищают от повторной генерации deadline-событий.
- Миграция `AddAsyncProcessingAndDeadlineNotifications` добавляет Outbox, Inbox и deadline markers.
- Локальный `compose.yaml` поднимает PostgreSQL, RabbitMQ, Redis, API, Notifier и Scheduler; API автоматически применяет EF Core migrations.
- Hangfire Dashboard доступен на `/hangfire` только с Basic Auth, credentials читаются из runtime-переменных.
- GitHub Actions workflow выполняет format check, Release build и все Testcontainers integration tests.

Production deployment и полный observability-стек остаются этапу 4.

## Требования

- .NET SDK 10
- PostgreSQL 18 или совместимая поддерживаемая версия
- RabbitMQ 4.1 или совместимая версия
- Redis 8 или совместимая версия
- Docker Desktop для integration tests

## Настройка

Development-значения в `src/TaskApp.Api/appsettings.json` предназначены только для локального запуска. Для реальной среды задайте секреты через переменные окружения или secret store:

```powershell
$env:ConnectionStrings__Database = "Host=localhost;Port=5432;Database=taskapp;Username=postgres;Password=change-me"
$env:Jwt__SigningKey = "replace-with-at-least-32-random-bytes"
$env:ConnectionStrings__Redis = "localhost:6379"
$env:RabbitMq__ConnectionString = "amqp://guest:guest@localhost:5672"
# Необязательно: отсутствие переменной отключает только Slack-канал.
$env:Notifications__SlackWebhookUrl = "https://hooks.slack.com/services/..."
```

## Запуск всего локального стека

Один раз создайте локальный файл переменных и замените все `change-this-*` значения. Файл `.env` игнорируется Git:

```powershell
Copy-Item .env.example .env
```

После первоначальной настройки весь стек запускается одной командой:

```powershell
docker compose up --build
```

Доступные адреса:

- API и OpenAPI: `http://localhost:8080`, `http://localhost:8080/openapi/v1.json`;
- Hangfire Dashboard: `http://localhost:8080/hangfire` с `TASKAPP_HANGFIRE_USER` и `TASKAPP_HANGFIRE_PASSWORD`;
- RabbitMQ Management: `http://localhost:15672` с `TASKAPP_RABBITMQ_USER` и `TASKAPP_RABBITMQ_PASSWORD`.

API ждёт healthchecks PostgreSQL, RabbitMQ и Redis, применяет migrations, после чего запускаются Notifier и Scheduler. Hangfire Dashboard и Scheduler используют одно PostgreSQL storage, поэтому recurring job виден в dashboard. Остановить стек можно командой `docker compose down`; named volumes при этом сохраняются.

## Сборка и миграции

```powershell
dotnet tool restore --configfile NuGet.Config
dotnet restore TaskApp.slnx --configfile NuGet.Config
dotnet build TaskApp.slnx --no-restore
dotnet ef database update --project src/TaskApp.Infrastructure --startup-project src/TaskApp.Api
dotnet run --project src/TaskApp.Api
dotnet run --project src/TaskApp.Notifier
dotnet run --project src/TaskApp.Scheduler
```

В development OpenAPI JSON доступен по `/openapi/v1.json`.

## Тесты

```powershell
dotnet test TaskApp.slnx --no-restore
```

Integration tests автоматически запускают одноразовые PostgreSQL, RabbitMQ и Redis через Testcontainers и применяют настоящие EF Core migrations.

Текущий набор содержит 28 тестов: 14 unit, 10 integration и 4 architecture tests.

## Стиль кода

Единые правила C# находятся в корневом `.editorconfig`, а общие настройки анализаторов — в `Directory.Build.props`.

```powershell
dotnet format TaskApp.slnx --no-restore
dotnet format TaskApp.slnx --no-restore --verify-no-changes
```

Правила применяются и во время сборки через `EnforceCodeStyleInBuild`. Для xUnit-тестов разрешены описательные имена с подчёркиваниями; StyleCop намеренно не подключён.

Проекты `TaskApp.Domain`, `TaskApp.Application` и `TaskApp.Api` включают `RequireXmlDocumentation=true`: CS1591 считается ошибкой сборки для их публичных контрактов. Сгенерированные XML-файлы используются IntelliSense и обогащают схемы и параметры OpenAPI. Русские summaries операций задаются атрибутами `EndpointSummary` на обработчиках и проверяются интеграционным тестом.

## Основные маршруты

- `/api/auth/register`, `/login`, `/refresh`, `/revoke`
- `/api/workspaces`
- `/api/workspaces/{workspaceId}/members`
- `/api/workspaces/{workspaceId}/invitations`
- `/api/invitations/{token}/accept`
- `/api/workspaces/{workspaceId}/tasks`
- `/api/workspaces/{workspaceId}/tasks/{taskId}/comments`
- `/api/admin/statistics`

Все workspace/task/comment endpoint'ы требуют Bearer JWT. Созданный invitation token возвращается один раз в ответе API для локального тестирования; в базе хранится только SHA-256 hash.

## Системный администратор

Новые пользователи создаются с `IsSystemAdmin=false`. Публичного endpoint для самостоятельного повышения прав намеренно нет. На этапе 2 значение можно назначить только доверенным административным способом в БД; после изменения пользователь должен получить новый access token, чтобы JWT содержал claim `system_admin=true`. Контролируемый bootstrap администратора и управление активностью учётных записей можно добавить на одном из следующих этапов.
