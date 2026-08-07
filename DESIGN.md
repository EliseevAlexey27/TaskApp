# TaskApp — проектирование backend-системы

## 1. Идея проекта

TaskApp — многопользовательский SaaS backend для управления задачами внутри рабочих пространств (workspace). Пользователи регистрируются, создают команды, приглашают участников и совместно работают с задачами и комментариями через документированный HTTP API. Назначение исполнителя и приближение срока задачи инициируют асинхронные уведомления по email и, при настроенной интеграции, через Slack Incoming Webhook. Проект демонстрирует Clean Architecture, CQRS, надёжный обмен событиями, кеширование, observability, тестирование и подготовку .NET-приложения к production-развёртыванию.

## 2. Scope и ограничения MVP

### Входит в MVP

- .NET 10 backend без пользовательского UI.
- Регистрация, вход и обновление JWT-токенов.
- Создание workspace и управление участниками.
- Приглашение участников по email.
- CRUD задач: название, описание, статус, приоритет, срок и исполнитель.
- Комментарии к задачам.
- Email-уведомления о приглашении, назначении исполнителя и приближении deadline.
- Проектирование опциональной Slack-интеграции для событий задач; её реализация не блокирует завершение MVP.
- Документированный API с пагинацией, фильтрами, сортировкой и поиском.
- Административные API endpoint'ы с глобальной статистикой.
- PostgreSQL, RabbitMQ, Redis, Hangfire и observability-стек.

### Не входит в обязательный MVP

- Пользовательский или административный UI.
- Обязательная реализация Slack-интеграции: контракт и место расширения проектируются заранее, а подключение может быть отложено.
- Файловые вложения, billing, тарифы и платежи.
- Микросервисы с независимыми базами данных.
- Отдельные read/write базы для CQRS.

CQRS в MVP означает разделение команд и запросов в Application, а не физическое разделение хранилищ.

## 3. Акторы и права

### Акторы

- **Guest** — неаутентифицированный пользователь.
- **User** — зарегистрированный и аутентифицированный пользователь.
- **WorkspaceMember** — участник workspace с базовыми правами.
- **WorkspaceAdmin** — управляет участниками и любыми задачами workspace.
- **WorkspaceOwner** — владелец workspace с полным доступом.
- **SystemAdmin** — получает глобальную статистику через административный API.
- **Scheduler** — периодически инициирует поиск приближающихся deadline.
- **Notifier** — обрабатывает события и отправляет уведомления по включённым каналам: email и опционально Slack.

### Матрица прав внутри workspace

| Действие | Member | Admin | Owner |
|---|:---:|:---:|:---:|
| Просматривать workspace и задачи | Да | Да | Да |
| Создавать задачи | Да | Да | Да |
| Изменять созданную или назначенную задачу | Да | Да | Да |
| Изменять любую задачу workspace | Нет | Да | Да |
| Удалять любую задачу workspace | Нет | Да | Да |
| Добавлять комментарии | Да | Да | Да |
| Приглашать участников | Нет | Да | Да |
| Изменять роль участника | Нет | Да, кроме Owner | Да |
| Исключать участника | Нет | Да, кроме Owner | Да |
| Настраивать интеграции workspace | Нет | Да | Да |
| Передавать владение workspace | Нет | Нет | Да |
| Удалять workspace | Нет | Нет | Да |

Каждый запрос к данным workspace обязан проверять одновременно членство пользователя, его роль и совпадение `WorkspaceId`. Глобальная роль `SystemAdmin` не совпадает с ролью `WorkspaceAdmin`.

## 4. ER-диаграмма

Диаграмма показывает восемь ключевых логических таблиц. Служебные таблицы ASP.NET Core Identity, EF Core migrations и Hangfire намеренно опущены, чтобы сохранить читаемость основной модели.

```mermaid
erDiagram
    APP_USERS {
        uuid id PK
        varchar email UK
        varchar password_hash
        varchar display_name
        boolean is_system_admin
        timestamptz created_at
    }

    WORKSPACES {
        uuid id PK
        varchar name
        uuid created_by_user_id FK
        timestamptz created_at
        timestamptz updated_at
    }

    WORKSPACE_MEMBERS {
        uuid workspace_id PK,FK
        uuid user_id PK,FK
        varchar role
        timestamptz joined_at
    }

    WORKSPACE_INVITATIONS {
        uuid id PK
        uuid workspace_id FK
        uuid invited_by_user_id FK
        varchar email
        varchar token_hash UK
        varchar status
        timestamptz expires_at
        timestamptz created_at
    }

    TASK_ITEMS {
        uuid id PK
        uuid workspace_id FK
        uuid created_by_user_id FK
        uuid assignee_user_id FK
        varchar title
        text description
        varchar status
        varchar priority
        timestamptz due_at
        timestamptz created_at
        timestamptz updated_at
    }

    TASK_COMMENTS {
        uuid id PK
        uuid task_id FK
        uuid author_user_id FK
        text body
        timestamptz created_at
        timestamptz updated_at
    }

    WORKSPACE_INTEGRATIONS {
        uuid id PK
        uuid workspace_id FK
        varchar type
        text encrypted_config
        boolean is_enabled
        timestamptz created_at
        timestamptz updated_at
    }

    OUTBOX_MESSAGES {
        uuid id PK
        uuid workspace_id FK
        varchar event_type
        uuid aggregate_id
        jsonb payload
        timestamptz occurred_at
        timestamptz processed_at
        integer retry_count
        text error
    }

    APP_USERS ||--o{ WORKSPACES : creates
    APP_USERS ||--o{ WORKSPACE_MEMBERS : has
    WORKSPACES ||--o{ WORKSPACE_MEMBERS : contains
    APP_USERS ||--o{ WORKSPACE_INVITATIONS : sends
    WORKSPACES ||--o{ WORKSPACE_INVITATIONS : owns
    APP_USERS ||--o{ TASK_ITEMS : creates
    APP_USERS o|--o{ TASK_ITEMS : assigned_to
    WORKSPACES ||--o{ TASK_ITEMS : contains
    APP_USERS ||--o{ TASK_COMMENTS : writes
    TASK_ITEMS ||--o{ TASK_COMMENTS : has
    WORKSPACES ||--o{ WORKSPACE_INTEGRATIONS : configures
    WORKSPACES o|--o{ OUTBOX_MESSAGES : scopes
```

### Ограничения и индексы

- `APP_USERS.email` хранится в нормализованном виде и уникален без учёта регистра.
- `WORKSPACE_MEMBERS` имеет составной первичный ключ `(workspace_id, user_id)`.
- В каждом workspace должен существовать ровно один активный `Owner`.
- `WORKSPACE_INVITATIONS` не допускает двух активных приглашений для одной пары `(workspace_id, normalized_email)`.
- `WORKSPACE_INTEGRATIONS` допускает не более одной конфигурации каждого типа на workspace: `UNIQUE (workspace_id, type)`.
- Slack webhook URL хранится только в зашифрованном `encrypted_config`, не возвращается через API и не попадает в логи.
- `TASK_ITEMS.assignee_user_id` может быть `NULL`, но ненулевой исполнитель обязан быть участником того же workspace.
- Для задач создаются индексы `(workspace_id, status, due_at)`, `(workspace_id, assignee_user_id)` и индекс для поиска по названию/описанию.
- Для Outbox создаётся частичный индекс по `(occurred_at) WHERE processed_at IS NULL`.
- Время хранится в UTC как `timestamptz`.
- Физическое удаление пользователя не должно каскадно уничтожать историю задач и комментариев; аккаунт деактивируется или анонимизируется.
- Refresh tokens относятся к технической auth-схеме и, как таблицы Identity, не показаны на основной ER-диаграмме.

## 5. Основные use cases

| № | Actor | Action | Result |
|---:|---|---|---|
| 1 | Guest | Регистрируется с email и паролем | Создан пользователь, пароль безопасно захеширован |
| 2 | User | Выполняет вход или обновляет access token | Получает короткоживущий access token и обновляемый refresh token |
| 3 | User | Создаёт workspace | Создан workspace, пользователь добавлен как Owner |
| 4 | Owner/Admin | Приглашает участника по email | Создано ограниченное по времени приглашение и событие для Notifier |
| 5 | User | Принимает действующее приглашение | Пользователь становится Member выбранного workspace |
| 6 | Owner/Admin | Изменяет роль или исключает участника | Состав команды обновлён с соблюдением ограничений ролей |
| 7 | Member | Создаёт задачу | Задача сохранена в текущем workspace |
| 8 | Member | Запрашивает список или отдельную задачу с пагинацией, фильтрами, сортировкой и поиском | Возвращаются только разрешённые данные задач текущего workspace |
| 9 | Owner/Admin | Настраивает, проверяет или отключает Slack Incoming Webhook | Зашифрованная конфигурация канала обновлена без раскрытия webhook URL |
| 10 | Member/Admin | Изменяет разрешённые поля, статус, приоритет, срок или исполнителя | Задача обновлена; при новом назначении создано событие `TaskAssigned` |
| 11 | Admin/Owner | Удаляет задачу | Задача и её комментарии становятся недоступны пользователям |
| 12 | Member | Добавляет комментарий к доступной задаче | Комментарий сохранён с автором и временем создания |
| 13 | Scheduler | Ищет задачи с приближающимся deadline | Для ещё не уведомлённых задач создаётся `TaskDeadlineApproaching` |
| 14 | Notifier | Обрабатывает приглашение, назначение или deadline-событие | Уведомление отправлено по обязательному email-каналу и настроенному Slack-каналу либо поставлено на retry |
| 15 | SystemAdmin | Запрашивает глобальную статистику | Получает количество пользователей, workspace и задач без доступа к их содержимому |

## 6. Clean Architecture

Зависимости исходного кода направлены внутрь, к бизнес-правилам. Domain не знает о базе данных, HTTP, RabbitMQ, Redis, Hangfire, email-провайдере или Slack.

```mermaid
flowchart TB
    subgraph Hosts[Запускаемые host-проекты]
        API[TaskApp.Api\nMinimal API и JWT]
        NOTIFIER[TaskApp.Notifier\nRabbitMQ consumer]
        SCHEDULER[TaskApp.Scheduler\nHangfire recurring jobs]
    end

    INFRA[TaskApp.Infrastructure\nEF Core, PostgreSQL, RabbitMQ, Redis, email, Slack]
    APP[TaskApp.Application\nCQRS, MediatR, validation, ports]
    DOMAIN[TaskApp.Domain\nEntities, value objects, domain events]

    API --> APP
    NOTIFIER --> APP
    SCHEDULER --> APP
    API -. composition root .-> INFRA
    NOTIFIER -. composition root .-> INFRA
    SCHEDULER -. composition root .-> INFRA
    INFRA --> APP
    INFRA --> DOMAIN
    APP --> DOMAIN
```

### `TaskApp.Domain`

- Aggregate roots: `Workspace`, `TaskItem`, `User`.
- Entities и value objects: membership, comment, email, deadline, роли, статусы и приоритеты.
- Доменные правила и domain events.
- Не содержит зависимостей от остальных проектов решения.

### `TaskApp.Application`

- Commands, queries и их handlers через MediatR.
- DTO и result-модели use cases.
- FluentValidation validators.
- Интерфейсы репозиториев, unit of work, кеша, текущего пользователя, публикации событий, времени и каналов уведомлений.
- Авторизационные проверки use cases.
- Зависит только от Domain.

### `TaskApp.Infrastructure`

- EF Core `DbContext`, конфигурации сущностей, migrations и реализации репозиториев.
- Реализации JWT/refresh tokens, MassTransit/RabbitMQ, Redis, Outbox, email gateway и опционального Slack webhook client.
- Hangfire storage и инфраструктурные jobs.
- Реализует интерфейсы Application и не содержит HTTP endpoint'ов.

### `TaskApp.Api`

- Minimal API endpoints, маршрутизация и OpenAPI.
- JWT Bearer authentication, rate limiting и authorization policies.
- Защищённый Basic Auth endpoint `/hangfire`, который показывает storage Scheduler без выполнения jobs внутри API.
- Problem Details, middleware, DI и composition root.
- Не содержит бизнес-правил и прямых запросов к `DbContext`.

### `TaskApp.Notifier` и `TaskApp.Scheduler`

- Являются отдельными host-процессами, а не внутренними слоями бизнес-логики.
- Notifier читает RabbitMQ, обеспечивает Inbox/idempotency и доставляет уведомления через включённые адаптеры каналов.
- Scheduler запускает Hangfire jobs и инициирует команду поиска приближающихся deadline.

## 7. Технологические решения

| Технология | Роль и обоснование | Ограничение / компромисс |
|---|---|---|
| .NET 10 / ASP.NET Core | Современная LTS-платформа, Minimal API, встроенные DI, authentication, health checks и высокая производительность | Требует дисциплины, чтобы endpoint'ы не превратились в место бизнес-логики |
| PostgreSQL | Транзакционный источник истины; хорошо подходит для связей, ограничений, индексов, JSONB и полнотекстового поиска | Главная критическая зависимость API; для высокой доступности production потребуется managed HA или replication |
| EF Core | Типобезопасные запросы, migrations, change tracking и транзакции | Неудачные LINQ-запросы могут скрыть проблемы производительности; SQL и планы запросов нужно измерять |
| ASP.NET Core Identity Core + JWT Bearer | Проверенные password hashing и user-management primitives при stateless-доступе к API | Refresh tokens нужно хешировать, ротировать и отзывать; JWT нельзя хранить в логах |
| MediatR | Явное разделение commands/queries и pipeline behaviors для validation/logging | Не должен маскировать простую логику избыточным количеством абстракций |
| FluentValidation | Централизует проверку входных команд до выполнения use case | Не заменяет доменные инварианты и ограничения БД |
| MassTransit + RabbitMQ | Типизированные publishers/consumers, durable-очереди, acknowledgements, retries и разрыв временной связи API с email-обработчиком | Появляются eventual consistency, повторная доставка и необходимость error queue/идемпотентности |
| Transactional Outbox / Inbox | Не позволяет потерять событие между коммитом PostgreSQL и публикацией в RabbitMQ; защищает consumers от дублей | Добавляет таблицы, polling и очистку обработанных записей |
| Redis | Распределённый кеш чтения и поиска задач с versioned invalidation | Не является источником истины; при сбое система должна читать PostgreSQL; долговечная идемпотентность хранится в PostgreSQL Inbox |
| Hangfire | Persistent recurring jobs и повторные попытки для проверки deadline каждые 30 минут | Нельзя допускать параллельную генерацию одинаковых deadline-событий |
| SendGrid abstraction | Production email-провайдер скрыт за интерфейсом; локально может использоваться безопасный тестовый transport | Внешний API может быть недоступен, поэтому отправка выполняется асинхронно с retry |
| Slack Incoming Webhooks | Простой опциональный канал уведомлений workspace без полноценного Slack-приложения; реализуется отдельным адаптером Notifier | Требует Slack workspace и секретного webhook URL; интеграция может остаться только спроектированной |
| OpenTelemetry | Единая инструментализация логов, метрик и distributed tracing | Необходимо контролировать объём и исключать персональные данные и токены |
| Seq / Prometheus / Grafana / Jaeger | Seq — структурированные логи, Prometheus/Grafana — метрики, Jaeger — трассировки | Увеличивают объём локальной инфраструктуры; подключаются поэтапно |

## 8. Предварительная поверхность API

Все endpoint'ы, кроме регистрации, входа, обновления токена и принятия приглашения, требуют JWT. «Публичный API» означает внешне доступный и документированный API, а не анонимный доступ.

| Method | Route | Назначение |
|---|---|---|
| POST | `/api/auth/register` | Регистрация |
| POST | `/api/auth/login` | Получение access/refresh tokens |
| POST | `/api/auth/refresh` | Ротация refresh token |
| POST | `/api/auth/revoke` | Отзыв refresh token |
| GET/POST | `/api/workspaces` | Список и создание workspace |
| GET/DELETE | `/api/workspaces/{workspaceId}` | Просмотр или удаление workspace |
| GET | `/api/workspaces/{workspaceId}/members` | Список участников |
| PATCH/DELETE | `/api/workspaces/{workspaceId}/members/{userId}` | Роль или исключение участника |
| POST | `/api/workspaces/{workspaceId}/invitations` | Создание приглашения |
| POST | `/api/invitations/{token}/accept` | Принятие приглашения |
| GET/PUT/DELETE | `/api/workspaces/{workspaceId}/integrations/slack` | Статус, настройка или отключение Slack webhook без возврата секрета |
| GET/POST | `/api/workspaces/{workspaceId}/tasks` | Поиск/список и создание задач |
| GET/PATCH/DELETE | `/api/workspaces/{workspaceId}/tasks/{taskId}` | Работа с одной задачей |
| GET/POST | `/api/workspaces/{workspaceId}/tasks/{taskId}/comments` | Список и добавление комментариев |
| DELETE | `/api/workspaces/{workspaceId}/tasks/{taskId}/comments/{commentId}` | Удаление разрешённого комментария |
| GET | `/api/admin/statistics` | Глобальная агрегированная статистика |

Параметры списка задач: `page`, `pageSize`, `search`, `status`, `priority`, `assigneeId`, `dueFrom`, `dueTo`, `sort`. Размер страницы ограничивается сервером. Ошибки возвращаются в формате RFC 9457 Problem Details, а OpenAPI фиксирует коды ответов и схемы.

## 9. Карта событий

| Event | Publisher | Consumer | Результат | Ключ идемпотентности |
|---|---|---|---|---|
| `WorkspaceInvitationCreated` | Api через Outbox | Notifier | Email с одноразовой ссылкой-приглашением | `InvitationId` |
| `TaskAssigned` | Api через Outbox | Notifier | Email исполнителю и опциональное Slack-сообщение в канал workspace | `EventId + Channel` |
| `TaskDeadlineApproaching` | Scheduler через Outbox | Notifier | Email-напоминание и опциональное Slack-сообщение | `TaskId + Deadline + Window + Channel` |

MassTransit создаёт durable RabbitMQ receive endpoint, подтверждает сообщения после успешного `IConsumer<T>`, выполняет три interval retry и переносит исчерпавшие попытки сообщения в durable error/DLQ `taskapp-notifier-v1_error`. Payload содержит только необходимые идентификаторы и данные события; секреты, JWT и Slack webhook URL в события не помещаются. Email остаётся обязательным каналом, а отсутствие или отключение Slack-конфигурации считается нормальным состоянием. Ключ шифрования интеграций хранится отдельно от базы данных и Git. Версионирование начинается с суффикса контракта `V1` в коде.

## 10. Нефункциональные требования

### Доступность и graceful degradation

| Сбой | Ожидаемое поведение |
|---|---|
| Notifier недоступен | CRUD продолжает работать, сообщения остаются в RabbitMQ |
| RabbitMQ недоступен | API коммитит данные и Outbox; publisher повторяет доставку после восстановления |
| Redis недоступен | API читает PostgreSQL, работает медленнее и не полагается на кеш как источник истины |
| Scheduler недоступен | CRUD работает; deadline-уведомления задерживаются до восстановления scheduler |
| Email provider недоступен | Notifier выполняет retry, затем отправляет сообщение в DLQ |
| Slack webhook не настроен или недоступен | Email продолжает работать; Slack-доставка пропускается либо повторяется независимо от email |
| PostgreSQL недоступен | Основные операции API недоступны; health check сообщает `Unhealthy` |

### Производительность

- `GET /api/workspaces/{workspaceId}/tasks` должен иметь `p95 < 200 ms`.
- Тестовый набор: не менее 10 000 задач в одном PostgreSQL, release-сборка, прогретое приложение, `pageSize = 50`.
- Отдельно измеряются запрос из PostgreSQL и cache hit Redis.
- Проверка выполняется воспроизводимым performance-тестом; анализируются SQL и query plan.

### Тестирование

- Минимум 70% line coverage для Domain и Application.
- Unit tests проверяют доменные инварианты и handlers.
- Integration tests с реальным PostgreSQL через Testcontainers покрывают регистрацию, JWT, tenant isolation, роли, CRUD задач и Outbox.
- Architecture tests запрещают недопустимые зависимости между слоями.
- Контроль покрытия не заменяет проверку критических сценариев.

### Безопасность

- Access JWT передаётся через `Authorization: Bearer`, а не через автоматически отправляемую cookie.
- Refresh tokens хранятся в БД только в виде hash и ротируются при использовании.
- Все команды валидируются FluentValidation, но доменные инварианты остаются в Domain.
- Каждый запрос ограничивается `WorkspaceId` и проверкой membership; запрещены IDOR-доступы между workspace.
- Для endpoint'ов входа, регистрации и приглашений применяется rate limiting.
- Секреты, включая Slack webhook URL, не хранятся в Git и не выводятся в логи.
- JSON API уменьшает поверхность CSRF при Bearer-токенах, но не является автоматической защитой от XSS будущего UI.

### Observability

- Структурированные логи содержат `TraceId`, `UserId`, `WorkspaceId` и `RequestId`, но не содержат пароли, JWT, invitation tokens и email-body.
- Метрики: latency и error rate API, cache hit ratio, Outbox lag, глубина очереди, retries, DLQ и длительность Hangfire jobs.
- Трейсы проходят через API, PostgreSQL, Outbox publisher, RabbitMQ consumer, email gateway и подключённый Slack adapter.

## 11. Риски и компромиссы

- Для учебного MVP RabbitMQ, Redis, Hangfire и полный observability-стек создают значительную операционную сложность; они подключаются после устойчивой реализации API и БД.
- CQRS с MediatR применяется для ясного разделения use cases, но без premature split на отдельные read/write хранилища.
- Кеш списка задач требует явной стратегии invalidation после команд изменения задач.
- RabbitMQ предоставляет at-least-once delivery, поэтому consumers обязаны быть идемпотентными.
- Сбой Slack не должен переводить успешно отправленное email-уведомление в состояние общей ошибки; результаты доставки учитываются отдельно по каналам.
- Проверка deadline каждые 30 минут допускает задержку уведомления до одного интервала запуска.
- Multi-tenancy реализуется общей схемой с `WorkspaceId`; ошибка фильтрации является критической уязвимостью и проверяется интеграционными тестами.
- Единственный PostgreSQL в локальном Docker Compose не демонстрирует реальную HA; production HA обеспечивается инфраструктурой развёртывания.

## 12. План реализации

1. ✅ **Проектирование:** согласовать этот документ, ER-модель, use cases, события и API — завершено.
2. ✅ **API, БД, авторизация:** создать solution, слои, PostgreSQL/EF Core, JWT, workspace, задачи, комментарии и тесты основных сценариев — завершено 23 июля 2026 года.
3. ✅ **Очередь, кеш, фоновые задачи:** добавлены Outbox/Inbox, RabbitMQ, Notifier, Redis, Hangfire, deadline-уведомления и опциональный Slack webhook-адаптер — завершено 23 июля 2026 года.
4. ⏳ **Деплой и портфолио:** Dockerfiles, Compose, CI/CD, observability, performance evidence, README и публичный репозиторий.

## 13. Definition of Done для проектирования

- [x] Scope и исключения MVP согласованы.
- [x] Акторы, роли и матрица прав согласованы.
- [x] ER-диаграмма отображается без ошибок и содержит связи ключевых таблиц.
- [x] Use cases покрывают все функциональные требования MVP.
- [x] Зависимости Clean Architecture направлены внутрь и объяснены.
- [x] Выбор PostgreSQL, RabbitMQ, Redis, JWT и Hangfire аргументирован.
- [x] API surface и карта событий не противоречат ER-модели.
- [x] Slack спроектирован как опциональный канал и не является обязательным условием готовности MVP.
- [x] Нефункциональные требования измеримы.
- [x] Документ прошёл review и опубликован в публичном GitHub-репозитории.

## 14. Definition of Done для этапа 2

- [x] Solution разделён на Domain, Application, Infrastructure и Minimal API по правилам Clean Architecture.
- [x] Реализованы агрегаты и сущности пользователей, workspace, приглашений, задач и комментариев.
- [x] Use cases реализованы через MediatR; endpoint'ы делегируют работу Application.
- [x] PostgreSQL подключён через EF Core, добавлена и проверена миграция `InitialCreate`.
- [x] Работают регистрация, login, JWT Bearer, ротация и отзыв хешируемых refresh tokens.
- [x] Реализованы роли workspace, проверки доступа и tenant isolation.
- [x] Реализованы CRUD-сценарии workspace, участников, задач и комментариев, а также поиск и пагинация.
- [x] Ошибки API возвращаются через Problem Details; OpenAPI содержит русскую документацию контрактов.
- [x] Добавлены 11 unit-тестов, 3 integration-теста с PostgreSQL Testcontainers и 2 architecture tests.
- [x] `dotnet format`, полная сборка без предупреждений и все 16 тестов проходят.
- [x] RabbitMQ, Redis, Hangfire, Outbox/Inbox, email, Slack, фоновые процессы и деплой оставлены за границами этапа 2.

## 15. Фактически реализованный результат этапа 3

- [x] Агрегаты поднимают domain events; `AppDbContext.SaveChangesAsync` сериализует их в Transactional Outbox до того же PostgreSQL-коммита.
- [x] Outbox publisher выбирает записи через `FOR UPDATE SKIP LOCKED`, публикует типизированные V1-контракты через MassTransit `IBus` и сохраняет retry state в PostgreSQL.
- [x] Контракты `WorkspaceInvitationCreatedV1`, `TaskAssignedV1`, `TaskDeadlineApproachingV1` содержат только необходимые идентификаторы и данные события, без invitation token, JWT и webhook URL.
- [x] MassTransit управляет durable RabbitMQ topology и acknowledgements; отдельные `IConsumer<T>` выполняют не более трёх retries, затем сообщение попадает в `taskapp-notifier-v1_error`.
- [x] `TaskApp.Notifier` реализован отдельным Worker host; Inbox имеет ключ `EventId + Channel`, поэтому сбой Slack не дублирует уже отправленный email.
- [x] Обязательный локальный email adapter не отправляет данные наружу и не логирует тело/секреты; Slack adapter включается только при наличии webhook в runtime-конфигурации.
- [x] Redis кеширует чтение задачи и результаты поиска; все task-команды выполняют явную versioned invalidation, а ошибки Redis трактуются как cache miss.
- [x] `TaskApp.Scheduler` реализован отдельным Worker host с Hangfire PostgreSQL и recurring job `*/30 * * * *` для окна deadline 24 часа.
- [x] Повторные deadline-события предотвращаются distributed lock Hangfire и уникальным индексом `(TaskId, DueAt, WindowMinutes)` в PostgreSQL.
- [x] Миграция `AddAsyncProcessingAndDeadlineNotifications` создаёт `outbox_messages`, `inbox_messages` и `deadline_notifications` с необходимыми индексами.
- [x] Compose поднимает PostgreSQL, RabbitMQ, Redis, API, Notifier и Scheduler одной командой; API применяет migrations после healthchecks зависимостей.
- [x] Hangfire Dashboard размещён в API, использует общее со Scheduler PostgreSQL storage и требует Basic Auth credentials из runtime-конфигурации.
- [x] GitHub Actions выполняет format check, Release build и все Testcontainers integration tests на Docker-enabled runner.
- [x] 28 тестов покрывают domain events, Outbox/Inbox, реальный маршрут MassTransit/RabbitMQ `TaskAssigned`, retry/error queue, Redis invalidation/fallback, deadline-дедупликацию, защищённый Hangfire Dashboard, API flow и зависимости Clean Architecture.

Production deployment, registry publishing и полный observability-стек намеренно остаются этапу 4.

## 16. Текущий результат этапа 4 до покупки VPS

- [x] Добавлены раздельные liveness/readiness endpoints API, Notifier и Scheduler; readiness проверяет реальные зависимости и не раскрывает тексты исключений.
- [x] API учитывает graceful degradation RabbitMQ/Redis, но считает PostgreSQL обязательным.
- [x] Настроены trusted forwarded headers и fail-fast validation небезопасной Production-конфигурации.
- [x] Добавлен единый OpenTelemetry pipeline для traces, metrics и logs с опциональным OTLP exporter.
- [x] Подготовлены локальный collector overlay и Prometheus scrape endpoint для проверки телеметрии без VPS.
- [x] Созданы отдельные production Compose и Caddyfile; наружу публикуются только 80/443, stateful services находятся во внутренней сети.
- [x] Runtime migrations отключены в Production и вынесены в отдельный Linux migration bundle image.
- [x] CI/CD разделён на `build`, `test`, `publish`, `deploy`; публикуются API, Notifier, Scheduler и Migrator с immutable commit SHA.
- [x] Deploy использует GitHub Environment, запрещает параллельные production-релизы, делает backup до migration и ждёт readiness.
- [x] Добавлен integration test operational health endpoints; полный набор теперь содержит 29 тестов.
- [ ] Купить и подготовить VPS, настроить SSH/firewall и Docker Compose plugin.
- [ ] Направить DNS на VPS и проверить automatic HTTPS Caddy снаружи.
- [ ] Подключить Grafana Cloud, dashboards и alerts для p95 latency и 5xx rate.
- [ ] Выполнить backup/restore drill, production smoke test и базовый пользовательский сценарий.
- [ ] Добавить production URL, скриншоты, performance evidence и финальный portfolio page.
