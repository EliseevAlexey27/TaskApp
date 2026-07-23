# TaskApp

Учебный многопользовательский SaaS backend на .NET 10, PostgreSQL и Clean Architecture.

## Статус проекта

- Этап 1 «Проектирование» — завершён.
- Этап 2 «API, БД, авторизация» — завершён 23 июля 2026 года.
- Следующий этап — очередь, кеш и фоновые задачи.

## Реализовано на этапе 2

- Domain, Application, Infrastructure и Minimal API разделены по направлению зависимостей Clean Architecture.
- Регистрация, login, JWT access token, ротация и отзыв хешируемых refresh tokens.
- Workspace, роли Owner/Admin/Member, участники и приглашения.
- CRUD задач, исполнитель, статус, приоритет, срок, пагинация, фильтры, сортировка и поиск.
- Добавление, просмотр и удаление комментариев.
- Tenant isolation и проверки ролей выполняются внутри use cases.
- PostgreSQL/EF Core, миграция `InitialCreate`, Problem Details, OpenAPI и rate limiting auth endpoint'ов.
- 11 unit-тестов Domain/Application, 3 PostgreSQL Testcontainers integration tests и 2 architecture tests.

RabbitMQ, Redis, Hangfire, Outbox/Inbox, email, Slack, фоновые host-процессы и деплой относятся к следующему этапу и здесь не реализованы.

## Требования

- .NET SDK 10
- PostgreSQL 18 или совместимая поддерживаемая версия
- Docker Desktop для integration tests

## Настройка

Development-значения в `src/TaskApp.Api/appsettings.json` предназначены только для локального запуска. Для реальной среды задайте секреты через переменные окружения или secret store:

```powershell
$env:ConnectionStrings__Database = "Host=localhost;Port=5432;Database=taskapp;Username=postgres;Password=change-me"
$env:Jwt__SigningKey = "replace-with-at-least-32-random-bytes"
```

## Сборка и миграции

```powershell
dotnet tool restore --configfile NuGet.Config
dotnet restore TaskApp.slnx --configfile NuGet.Config
dotnet build TaskApp.slnx --no-restore
dotnet ef database update --project src/TaskApp.Infrastructure --startup-project src/TaskApp.Api
dotnet run --project src/TaskApp.Api
```

В development OpenAPI JSON доступен по `/openapi/v1.json`.

## Тесты

```powershell
dotnet test TaskApp.slnx --no-restore
```

Integration tests автоматически запускают одноразовый PostgreSQL через Testcontainers и применяют настоящую EF Core migration.

Текущий набор содержит 16 тестов: 11 unit, 3 integration и 2 architecture tests.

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
