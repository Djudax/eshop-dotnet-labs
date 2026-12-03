# EShop Microservices — Технології .NET

Навчальна мікросервісна платформа «Інтернет-магазин».

## Предметна область

Інтернет-магазин електроніки та книг. **Покупці** переглядають каталог товарів, оформлюють і відстежують
замовлення та залишають відгуки й обговорення; **менеджери** ведуть каталог і обробляють замовлення
(підтвердження складу, оплата, відвантаження). Система розбита на три незалежні обмежені контексти
(Bounded Context), кожен із власною базою даних і без спільних таблиць.

| # | Контекст | БД | Технологія доступу | Сутності / колекції (власні) |
|---|---|---|---|---|
| 1 | **Замовлення** (Orders) | `OrdersDb` — SQL Server | ADO.NET + Dapper (Лаб. 02) | Customer, Order, OrderDetails, OrderItem, OrderStatusHistory, Product *(локальна копія)* |
| 2 | **Каталог** (Catalog) | `CatalogDb` — SQL Server | EF Core Code First (Лаб. 03) | Brand, Category, Product, ProductDetail, ProductImage, ProductCategory |
| 3 | **Відгуки** (Reviews) | `ReviewsDb` — MongoDB | MongoDB.Driver, Clean Architecture (Лаб. 04) | reviews, discussions, discussionMessages, productRatings |

Кожна сутність належить рівно одному контексту. **Власник товару — Каталог**; Замовлення та Відгуки
знають товар лише за `ProductId` (звичайний стовпець/поле **без FOREIGN KEY між базами**) і зберігають
знімки або копії окремих полів згідно з політикою дублювання нижче.

Детальніше: [docs/contexts.md](docs/contexts.md), ERD — [docs/erd.md](docs/erd.md), приклади документів — [docs/mongo-documents.md](docs/mongo-documents.md).

## Політика дублювання даних

| Поле | Де зберігається | Джерело (власник) | Політика узгодженості |
|---|---|---|---|
| `OrderItems.ProductName`, `OrderItems.UnitPrice` | OrdersDb | `Products` (CatalogDb) | **знімок** на момент оформлення замовлення — ніколи не оновлюється |
| `Products.Name`, `Products.Price`, `Products.Sku` (локальна копія довідника) | OrdersDb | `Products` (CatalogDb) | **копія для читання**, оновлюється подіями `ProductUpdated` / `ProductPriceChanged` з Каталогу (eventual consistency, Лаб. 08) |
| `Products.Stock` | OrdersDb | Orders (власник залишку для оформлення) | змінюється лише процедурою `usp_ConfirmOrder` у OrdersDb |
| `reviews.productName`, `productRatings.productName` | ReviewsDb | `Products.Name` (CatalogDb) | **копія для читання**, оновлюється подією `ProductUpdated` з Каталогу |
| `reviews.author.displayName` | ReviewsDb | профіль користувача (Identity, Лаб. 09) | знімок на момент написання відгуку |
| `reviews.verifiedPurchase.orderId` | ReviewsDb | `Orders.Id` (OrdersDb) | лише ідентифікатор (посилання без FK), не змінюється |
| `productRatings.average`, `count` | ReviewsDb | обчислюється з `reviews` того ж контексту | перераховується при кожному створенні/видаленні відгуку |

Немає жодного поля, яке редагується незалежно у двох сервісах (dual write заборонено).

## Розгортання баз даних

Вимоги: SQL Server 2019+ (або `mcr.microsoft.com/mssql/server:2022-latest` у Docker), MongoDB 7 + `mongosh`, `sqlcmd`.

```powershell
docker run -d --name sql -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD="Your_strong_Pass1" -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest
docker run -d --name mongo -p 27017:27017 mongo:7
```

Порядок запуску (всі скрипти ідемпотентні — повторний запуск не створює дублікатів):

1. **Проєкт №1 (OrdersDb)**
   ```powershell
   sqlcmd -S localhost -U sa -P "Your_strong_Pass1" -C -i db/p1/schema.sql
   sqlcmd -S localhost -U sa -P "Your_strong_Pass1" -C -i db/p1/procedures.sql
   sqlcmd -S localhost -U sa -P "Your_strong_Pass1" -C -i db/p1/seed.sql
   ```
2. **Проєкт №2 (CatalogDb)** — `db/p2/schema.sql`, потім `db/p2/seed.sql` (у Лаб. 03 те саме робить `dotnet ef database update` + сідінг).
3. **Проєкт №3 (ReviewsDb)**
   ```powershell
   mongosh "mongodb://localhost:27017" db/p3/collections.js
   mongosh "mongodb://localhost:27017" db/p3/seed.js
   ```

### Перевірка

```sql
USE OrdersDb;
SELECT name, OBJECT_NAME(parent_object_id) tbl, OBJECT_NAME(referenced_object_id) ref FROM sys.foreign_keys; -- лише внутрішні FK
EXEC dbo.usp_ChangeOrderStatus @OrderId = 1, @NewStatus = N'Shipped';  -- Msg 50002: Invalid status transition
EXEC dbo.usp_GetOrderById @OrderId = 1;
SELECT * FROM dbo.vw_OrderSummary ORDER BY OrderDate DESC OFFSET 0 ROWS FETCH NEXT 10 ROWS ONLY;
```

```js
db.reviews.find()               // документи з різними наборами полів
db.reviews.getIndexes()
```

## Збережувані процедури (Проєкт №1)

| Процедура | Тип | Опис |
|---|---|---|
| `usp_CreateOrder` | Create | Order + OrderDetails (1:1) + запис історії в одній транзакції |
| `usp_AddOrderItem` | Update | додає позицію, копіює `ProductName`/`UnitPrice` як знімок, перераховує суму |
| `usp_GetOrderById` | Read | замовлення з деталями + позиції (2 result sets) |
| `usp_ChangeOrderStatus` | бізнес | явна транзакція, `UPDLOCK`, перевірка допустимого переходу й RowVersion; `THROW 50002` на недопустимому |
| `usp_ConfirmOrder` | бізнес | статус → `StockConfirmed` + списання залишку атомарно |
| `usp_SoftDeleteOrder` | Delete | м'яке видалення (`IsDeleted = 1`) |

Коди помилок: `50001` — не знайдено, `50002` — бізнес-конфлікт, `50003` — валідація.

## Ключі, аудит, конкурентність

* PK — `BIGINT IDENTITY` (OrdersDb) / `INT IDENTITY` (CatalogDb): записи вставляє один сервіс, послідовні ключі не фрагментують кластерний індекс. `Products.Id` в OrdersDb не IDENTITY — його призначає Каталог. У MongoDB — `ObjectId` (генерується клієнтом, монотонно зростає).
* Аудитні колонки `CreatedAt/CreatedBy/UpdatedAt/UpdatedBy/IsDeleted` — у Customers, Products, Orders.
* `ROWVERSION` — у таблицях з паралельним записом (Orders: статус змінюють клієнт/склад/оплата; Products: залишок; Customers: профіль). У MongoDB — поле `version`.
* Каскади: `OrderItems`, `OrderDetails`, `OrderStatusHistory` — `ON DELETE CASCADE` (не існують без замовлення); `Orders → Customers` і `OrderItems → Products` — `NO ACTION` (клієнта/товар з історією не видаляємо, лише soft delete).
* Роль `orders_app` — найменші привілеї лише в межах OrdersDb.

## Структура репозиторію

```
README.md
docs/   contexts.md · erd.md · mongo-documents.md
db/p1/  schema.sql · procedures.sql · seed.sql   (OrdersDb)
db/p2/  schema.sql · seed.sql                    (CatalogDb)
db/p3/  collections.js · seed.js                 (ReviewsDb, MongoDB)
Platform.slnx                                    одне рішення на всю платформу
Platform.AppHost/                                оркестрація .NET Aspire
Services/Orders/  Orders.Api · Orders.Bll · Orders.Dal · Orders.Domain   (Лаб. 02)
```

---

## Лаб. 02 — сервіс Замовлень (тришарова архітектура, ADO.NET + Dapper)

### Схема рішення

```
Orders.Api  ──►  Orders.Bll  ──►  Orders.Dal  ──►  SQL Server (OrdersDb)
   │                 │                │
   └───────── Orders.Domain (моделі, доменні винятки) ◄─┘
```

| Проєкт | Вміст |
|---|---|
| `Orders.Api` | тонкі контролери (attribute routing, `ActionResult<T>`, `CancellationToken`), `DomainExceptionHandler` → ProblemDetails, Swagger, Serilog |
| `Orders.Bll` | сервіси `OrderService`/`CustomerService`/`ProductService`, DTO з DataAnnotations, профіль AutoMapper `OrdersProfile`, реєстрація DI |
| `Orders.Dal` | `IGenericRepository<T>`, `BaseDapperRepository<T>`; `CustomerRepository` — **чистий ADO.NET**; `OrderRepository`, `ProductRepository` — **Dapper** (multi-mapping, процедури); `UnitOfWork` |
| `Orders.Domain` | моделі `Order`, `OrderItem`, `OrderDetails`, `Customer`, `Product`; `NotFoundException`, `BusinessConflictException`, `ValidationException` |

* **Unit of Work** — одне `SqlConnection` на HTTP-запит (Scoped) і одна `SqlTransaction`, яку репозиторії отримують через `Func<SqlTransaction?>`.
* **Ізоляція** — `ReadCommitted`: менше блокувань і ризику deadlock; критичні рядки блокуються точково (`UPDLOCK` у процедурах, умовний `UPDATE ... WHERE Stock >= @Qty`). `Serializable` дав би більшу узгодженість ціною блокувань діапазонів. Таймаут команд — 30 с (`Command Timeout`).
* **Транзакційна операція** `POST /api/orders/{id}/confirm`: `usp_ChangeOrderStatus` (OrderRepository) + списання залишку (ProductRepository); брак товару → `BusinessConflictException` → `Rollback` → статус не змінюється.
* **Помилки**: `THROW 50001` → 404, `THROW 50002`/UNIQUE 2601/2627 → 409, валідація → 400, решта → 500 (ProblemDetails з `traceId`).
* **Конкурентність** — optimistic (`ROWVERSION` з Лаб. 01, перевірка в `usp_ChangeOrderStatus`).

### Запуск через .NET Aspire

Потрібно: .NET 9 SDK, Docker Desktop.

```powershell
cd Platform.AppHost
dotnet user-secrets set "Parameters:sql-password" "Your_strong_Pass1"
dotnet run
```

AppHost піднімає контейнер SQL Server, базу `OrdersDb` (ім'я ресурсу = ім'я рядка підключення) і `orders-api`.
Після першого старту застосуйте скрипти Лаб. 01 до бази контейнера (рядок підключення видно в Aspire Dashboard):

```powershell
sqlcmd -S localhost,<port> -U sa -P "Your_strong_Pass1" -C -i db/p1/schema.sql
sqlcmd -S localhost,<port> -U sa -P "Your_strong_Pass1" -C -i db/p1/procedures.sql
sqlcmd -S localhost,<port> -U sa -P "Your_strong_Pass1" -C -i db/p1/seed.sql
```

Без Aspire: `dotnet run --project Services/Orders/Orders.Api` (рядок підключення з `appsettings.json` або `ConnectionStrings__OrdersDb`). Swagger — `/swagger`.

### Приклади запитів

```bash
curl http://localhost:5101/api/orders/1                                   # 200 / 404
curl "http://localhost:5101/api/orders?customerId=1&status=Submitted"     # 200
curl -X POST http://localhost:5101/api/orders -H "Content-Type: application/json" \
     -d '{"customerId":1,"shippingAddress":"вул. Головна, 1","city":"Чернівці","items":[{"productId":2,"units":1}]}'   # 201 + Location
curl -X POST http://localhost:5101/api/orders/1/confirm                   # 204; повторно -> 409 ProblemDetails
curl -X PUT  http://localhost:5101/api/orders/1/status -H "Content-Type: application/json" -d '{"status":"Shipped"}'  # 409 (недопустимий перехід)
curl -X POST http://localhost:5101/api/customers -H "Content-Type: application/json" \
     -d '{"email":"sean@example.com","fullName":"Sean O'"'"'Brien"}'        # 201; спецсимволи безпечні (параметри)
curl -X DELETE http://localhost:5101/api/orders/1                         # 204
```

## Лаб. 03 — сервіс Каталогу (EF Core Code First, тришарова архітектура)

`Services/Catalog/Catalog.Api | Catalog.Bll | Catalog.Dal | Catalog.Domain` — та сама будова, що й Orders, але DAL на EF Core.

| Вимога | Де |
|---|---|
| Сутності з інкапсульованими правилами (`Product.ChangePrice/RemoveStock/AddStock`, private setters) | `Catalog.Domain/Entities` |
| `IEntityTypeConfiguration<T>` для кожної сутності, `ApplyConfigurationsFromAssembly` в `OnModelCreating` | `Catalog.Dal/Configurations`, `CatalogDbContext.cs` |
| 1:1 `Product↔ProductDetail`, 1:N `Product→ProductImage`, `Brand→Product`, M:N через `ProductCategory(AddedAt)` | там само |
| Міграція `InitialCreate` + ідемпотентний SQL-скрипт | `Catalog.Dal/Migrations/` |
| Async Generic Repository на `DbSet<T>` + Unit of Work (один `SaveChangesAsync`) | `Catalog.Dal/Repositories`, `UnitOfWork.cs` |
| Eager (`ProductRepository.GetWithDetailsAsync`), Explicit (`CategoryRepository.GetWithProductsAsync`), LINQ M:N (`ProductCategoryRepository`) | `Catalog.Dal/Repositories/Repositories.cs` |
| Сервіси, DTO, AutoMapper, FluentValidation | `Catalog.Bll` |
| Specification pattern (Ardalis): `ProductsFilterSpec`, `LowStockProductsSpec`, `ProductsByBrandSpec` | `Catalog.Bll/Specifications` |
| Сідінг: `HasData` (Brands, Categories) + програмний `DbInitializer` після `MigrateAsync` | `Catalog.Dal/Seeding`, `Catalog.Api/Program.cs` |
| ProblemDetails: 404 / 400 (ValidationProblemDetails) / 409 / 500 | `Catalog.Api/Infrastructure/GlobalExceptionHandler.cs` |
| Serilog: console + JSON-file, `CorrelationId`, `UserId`, `RequestPath`, SQL-команди EF Core | `Program.cs`, `appsettings*.json` |

### Запуск і міграції
```bash
dotnet tool install --global dotnet-ef
cd Services/Catalog
dotnet ef migrations add <Name> --project Catalog.Dal --startup-project Catalog.Api
dotnet ef database update --project Catalog.Dal --startup-project Catalog.Api
dotnet ef migrations script --idempotent --project Catalog.Dal --startup-project Catalog.Api -o Catalog.Dal/Migrations/InitialCreate.sql
dotnet run --project Catalog.Api          # http://localhost:5102/swagger
```
Сервіс сам застосовує міграції на старті (`Database:MigrateOnStartup`) і сідить дані, якщо середовище не Production
та `Seeding:Enabled=true` (у `appsettings.Production.json` вимкнено — сумісно з CI/CD). Повторний запуск дублів не створює
(товари вставляються лише за відсутнім SKU, довідники — `HasData` з фіксованими Id). Або через Aspire: `dotnet run --project Platform.AppHost`.

### API
| Метод | Маршрут | Коди |
|---|---|---|
| GET | `/api/products?page=2&pageSize=5&search=&minPrice=&maxPrice=&brandId=&categoryId=&inStock=&sortBy=name|price|stock|created&sortDir=asc|desc` | 200, 400 |
| GET | `/api/products/{id}` (eager loading) | 200, 404 |
| GET | `/api/products/low-stock?threshold=5`, `/api/products/by-brand/{brandId}` (специфікації) | 200, 404 |
| POST | `/api/products` | 201 + Location, 400, 409 (дубль SKU) |
| PUT | `/api/products/{id}` · PATCH `/api/products/{id}/price` | 204 / 200, 400, 404 |
| POST | `/api/products/{id}/stock/remove` · `/stock/add` | 200, 404, 409 (недостатньо залишку) |
| DELETE | `/api/products/{id}` | 204, 404 |
| GET | `/api/categories`, `/api/categories/{id}/products` (explicit), `/api/categories/{name}/recent?days=30` (M:N), `/api/categories/stats` | 200, 404 |

**Пагінація:** метадані (`items, totalCount, page, pageSize, totalPages, hasNext, hasPrevious`) — у тілі відповіді й
дублюються в заголовку `X-Pagination`. `pageSize` за замовчуванням 20, максимум 100. Фільтри, сортування (whitelist полів)
і `Skip/Take` застосовуються в специфікації до `ToListAsync()` → SQL `WHERE … ORDER BY … OFFSET … FETCH`; `totalCount` — окремий `COUNT(*)`.

**Валідація:** DataAnnotations — прості правила (`Required`, `StringLength`, `Range`) на DTO; FluentValidation —
формат SKU, точність ціни, взаємозалежні поля, параметри запиту. Валідатори викликаються явно в контролерах
(`AddValidatorsFromAssemblyContaining`, без застарілого `AddFluentValidation`) → `ValidationProblemDetails`.
Перевірки, що потребують БД (унікальність SKU → 409, існування бренду/категорії → 400), — у сервісі.

**Логи SQL:** категорія `Microsoft.EntityFrameworkCore.Database.Command` = Information: `GET /api/products/1` дає один
`SELECT … LEFT JOIN …` (eager), `GET /api/categories/1/products` — два запити (explicit).

## Лаб. 04 — сервіс Відгуків (Clean Architecture + CQRS/MediatR + MongoDB)

`Services/Reviews/Reviews.Domain ← Reviews.Application ← Reviews.Infrastructure ← Reviews.WebApi`
(Domain не має залежностей; Infrastructure реалізує інтерфейси внутрішніх шарів; WebApi — композиційний корінь).

| Шар | Вміст |
|---|---|
| Domain | `BaseEntity` (Id, аудит, Version), `ValueObject`; VO `Author`, `Rating`, `Comment` (незмінні); агрегат `Review` з приватним `_comments` і методами `Create/Edit/AddComment`; `IReviewRepository`; доменні винятки |
| Application | `Commands/` Create/Update/AddComment/Delete — окремі обробники й валідатори; `Queries/` GetById/GetList через `IReviewQueries` (пагінація в MongoDB); `Behaviors/` Logging → Validation → Performance; AutoMapper-профіль; `AddApplication()` |
| Infrastructure | `MongoDbContext` (IOptions&lt;MongoDbSettings&gt;), `BsonMappings` (BsonClassMap, conventions, без атрибутів у домені), `ReviewRepository` (ReplaceOne за `Id + version` → оптимістична конкурентність), `ReviewQueries`, `MongoInitializer` (індекси + ідемпотентний сідінг), `AddInfrastructure()` |
| WebApi | `ReviewsController` лише через `ISender`, Swagger, `GlobalExceptionHandler` (FluentValidation → 400, NotFound → 404, Concurrency/Duplicate/`MongoWriteException DuplicateKey` → 409, `MongoConnectionException`/Timeout → 503), `AddWebApi()` |

Запуск: `docker run -d -p 27017:27017 mongo:7` → `dotnet run --project Services/Reviews/Reviews.WebApi` (http://localhost:5103/swagger)
або `dotnet run --project Platform.AppHost` (Aspire підніме MongoDB і передасть `ConnectionStrings__ReviewsDb`).
Конфігурація — секція `MongoDb` у `appsettings.json` (валідується на старті).

API: `GET /api/reviews?productId=&authorUserId=&minRating=&search=&sortBy=createdAt|rating&sortDir=&page=&pageSize=`,
`GET /api/reviews/{id}`, `POST /api/reviews` (201), `PUT /api/reviews/{id}` (з `expectedVersion`, 409 при конфлікті),
`POST /api/reviews/{id}/comments`, `DELETE /api/reviews/{id}` (204).

## Лаб. 05 — платформа на .NET Aspire (YARP Gateway, Aggregator, OpenTelemetry)

| Проєкт | Роль |
|---|---|
| `Platform.AppHost` | оркестрація: SQL Server (`OrdersDb`, `CatalogDb`) і MongoDB (`ReviewsDb`) у контейнерах з томами; порядок БД → сервіси → Aggregator → Gateway (`WithReference` + `WaitFor`) |
| `Platform.ServiceDefaults` | `AddServiceDefaults()` / `MapDefaultEndpoints()`: Serilog (ServiceName, Environment, MachineName, ThreadId, CompactJson, `writeToProviders`), OpenTelemetry (ASP.NET Core, HttpClient, SqlClient, EF Core, MongoDB, власні `ActivitySource`, OTLP), CorrelationId (middleware + `DelegatingHandler`), service discovery, resilience, `/health`, `/alive` |
| `Platform.ApiGateway` | YARP: маршрути `/api/{domain}/**` на кластери `http://orders-api`, `http://catalog-api`, `http://reviews-api`, `/api/order-cards/**` → `http://aggregator` (Order = 1); логування маршрутизації; фіксований порт **5000** |
| `Platform.Aggregator` | typed HttpClients (`https+http://<сервіс>`), `GET /api/order-cards/{orderId}` — паралельні виклики (`Task.WhenAll`), часткові відмови → `warnings` замість 500 |

### Запуск
```bash
dotnet user-secrets set "Parameters:sql-password" "Your_strong_Pass1" --project Platform.AppHost
dotnet run --project Platform.AppHost          # Dashboard: посилання в консолі (трейси, логи, метрики)
```
Gateway: `http://localhost:5000`. Приклади:
```bash
curl http://localhost:5000/api/orders/1                       # → orders-api
curl "http://localhost:5000/api/products?page=1&pageSize=5"   # → catalog-api
curl "http://localhost:5000/api/reviews?productId=1"          # → reviews-api
curl -H "X-Correlation-ID: demo-123" http://localhost:5000/api/order-cards/1   # → aggregator (картка замовлення)
```
Відповідь агрегатора: замовлення + для кожної позиції `catalog` (актуальна ціна, наявність, фото) і `rating`
(середня оцінка, останні відгуки). Якщо Каталог чи Відгуки недоступні — поле опускається, а в `warnings` з'являється причина
(`isPartial: true`). Той самий `X-Correlation-ID` видно в логах Gateway, Aggregator і всіх сервісів та в одному трейсі.

## Лаб. 06 — gRPC і дворівневе кешування (Memory + Redis)

| Що | Де |
|---|---|
| Redis у AppHost: `AddRedis("redis").WithDataVolume()`; `WithReference(redis).WaitFor(redis)` для `catalog-api` і `aggregator` | `Platform.AppHost/AppHost.cs` |
| L1 `AddMemoryCache(SizeLimit = 10 000)`, L2 `AddRedisDistributedCache("redis")` | `Services/Catalog/Catalog.Api/Program.cs` |
| Дворівневий cache-aside L1 → L2 → БД, заповнення на зворотному шляху, TTL L1 < L2, System.Text.Json, префікс `catalog:` | `Catalog.Bll/Caching/TwoLevelCache.cs` |
| Ключі й TTL за типом даних: `catalog:product:{id}` (L1 30 с / L2 10 хв), сторінки списку (10 с / 2 хв), `catalog:categories:all` (5 хв / 1 год) | `Catalog.Bll/Caching/TwoLevelCache.cs` (`CacheKeys`) |
| Інвалідація одразу після `SaveChangesAsync` (картка + «покоління» списків), причина в лозі | `Catalog.Bll/Services/ProductService.cs` |
| Прогрівання кешу (категорії, перша сторінка) | `Catalog.Bll/Caching/CacheWarmupService.cs` |
| Метрики `cache.hits` / `cache.misses` з тегом `cache.level` (L1/L2), Meter `Platform.Cache` у ServiceDefaults | `Catalog.Bll/Caching/TwoLevelCache.cs`, `Platform.ServiceDefaults/Extensions.cs` |
| Контракти `.proto` (Server у сервісах, Client в Aggregator) | `Services/*/…/Protos/*.proto`, `Platform.Aggregator.csproj` |
| gRPC-адаптери над BLL з `RpcException` (InvalidArgument / NotFound) | `Catalog.Api/Grpc`, `Orders.Api/Grpc`, `Reviews.WebApi/Grpc` |
| Серверний interceptor логування (метод, peer, статус, тривалість) і клієнтський interceptor CorrelationId → gRPC Metadata | `Platform.ServiceDefaults/GrpcLoggingInterceptor.cs` |
| Aggregator: `AddGrpcClient` × 3 через service discovery, `Task.WhenAll`, `RpcException` (Unavailable/DeadlineExceeded) → warnings, кеш картки в Redis 45 с (часткові не кешуються) | `Platform.Aggregator/` |

REST і gRPC обслуговуються одним Kestrel-endpoint у режимі `Http1AndHttp2` (`appsettings.json` → `Kestrel:EndpointDefaults`).
Якщо Redis недоступний, `TwoLevelCache` логує попередження і працює з L1 + БД — сервіс не падає.

### Порівняння HTTP (Лаб. 05) і gRPC (Лаб. 06)
Методика: `dotnet run --project Platform.AppHost`, 20 разів `GET http://localhost:5000/api/order-cards/1` з
`?nocache` (або очистивши ключ `aggregator:order-card:1` у Redis), у Dashboard → Traces порівняти тривалість span-а
`GET /api/order-cards/{orderId}` для коміту гілки `lab-05` (HTTP/JSON) і `lab-06` (gRPC/HTTP2) — медіану й p95.
gRPC виграє за рахунок бінарної серіалізації Protobuf і мультиплексування паралельних викликів в одному HTTP/2-з'єднанні
(замість окремого з'єднання на кожен паралельний HTTP/1.1-запит); batch-метод `GetProductsByIds` замінює N викликів Каталогу одним.

## Лаб. 07 — Resilience (Polly), бізнес-метрики, Health Checks

### Resilience
* **Standard Resilience Handler** підключено ОДИН раз у `Platform.ServiceDefaults/Extensions.cs` через `ConfigureHttpClientDefaults` (jitter, exponential backoff, `Retry.DisableForUnsafeHttpMethods()`). Діє для всіх HttpClient і gRPC-клієнтів (спільна фабрика).
* У `Platform.Aggregator/Program.cs` кожен gRPC-клієнт спершу викликає `RemoveAllResilienceHandlers()`, потім `AddStandardResilienceHandler().Configure(...)` з власними параметрами — обробники не нашаровуються.
* **gRPC retry за статусами**: `ConfigureChannel(... ServiceConfig { MethodConfig { RetryPolicy } })` — `Unavailable`, `ResourceExhausted`; HTTP-обробник цих статусів не бачить (вони в трейлерах з HTTP 200).
* Переходи circuit breaker логуються: `OnOpened` — Error, `OnHalfOpened` — Warning, `OnClosed` — Information; кожен `OnRetry` — Warning.
* Метрики Polly: `AddMeter("Polly")` → `resilience.polly.strategy.events` (фільтр `event.name` = `OnRetry` / `OnCircuitOpened`), `resilience.polly.pipeline.duration`.

#### Обґрунтування параметрів клієнтів Aggregator

| Клієнт | Критичність | HTTP retry | Delay | Attempt / Total timeout | FailureRatio | MinThroughput | Sampling / Break | gRPC MaxAttempts | Дедлайн виклику | Чому |
|---|---|---|---|---|---|---|---|---|---|---|
| catalog-api | критичний | 5 | 200 мс exp + jitter | 2 с / 12 с | 0.3 | 10 | 30 с / 15 с | 4 | 10 с | без товарів картку не зібрати → більше повторів, чутливіший breaker |
| orders-api | критичний | 3 | 300 мс exp + jitter | 2 с / 10 с | 0.3 | 10 | 30 с / 15 с | 4 | 10 с | без замовлення відповіді немає; читання ідемпотентне |
| reviews-api | некритичний | 1 | 200 мс exp + jitter | 1.5 с / 4 с | 0.7 | 10 | 30 с / 10 с | 2 | 4 с | Aggregator повертає часткову відповідь (`isPartial`, `warnings`) — швидко здаємося |
| *-health | — | 0 (handlers removed) | — | дедлайн 2 с | — | — | — | — | 2 с | health check має показувати реальний стан, без повторів |

Узгодженість: `SamplingDuration (30 с) ≥ 2 × AttemptTimeout`; `TotalRequestTimeout ≈ AttemptTimeout × спроби + затримки`; `MinimumThroughput = 10` — навчальний стенд з малим трафіком. gRPC завжди POST, але всі три методи — ідемпотентні читання, тому повтори безпечні; для звичайних HttpClient повтори небезпечних методів вимкнено (`DisableForUnsafeHttpMethods`).

### Graceful degradation Redis
`Catalog.Bll/Caching/TwoLevelCache.cs` і `Platform.Aggregator/OrderDetailsAggregator.cs`: `catch (RedisConnectionException or RedisTimeoutException)` → Warning «Redis unavailable, falling back to database», запит виконується з БД / через gRPC, запис у кеш пропускається.

### Бізнес-метрики (Meter через `IMeterFactory`, Singleton)

| Meter | Інструмент | Тип | Теги (значення) |
|---|---|---|---|
| `Orders.Api` (`Orders.Api/Metrics/OrderMetrics.cs`) | `orders.created`, `orders.confirmed` | Counter | `order.status` (New, Confirmed) |
| | `orders.operation.duration` (ms) | Histogram | `operation` (create, confirm), `status` (success, failure) |
| | `orders.operations.active` | ObservableGauge | — |
| `Catalog.Api` (`Catalog.Api/Metrics/CatalogMetrics.cs`) | `products.created`, `products.updated` | Counter | `result`; `operation` (update, change_price, add_stock, remove_stock, delete) |
| | `catalog.operation.duration` (ms) | Histogram | `operation`, `status` |
| | `catalog.cache.l1.entries` | ObservableGauge | — |
| `Reviews.WebApi` (`Reviews.WebApi/Metrics/ReviewMetrics.cs`) | `reviews.created` | Counter | `review.rating` (1–5) |
| | `reviews.operation.duration` (ms), `reviews.operations.active` | Histogram, Gauge | `operation`, `status` |

Тривалість пишеться і для невдалих операцій. Ідентифікатори (orderId, userId) у теги не потрапляють — низька кардинальність. Нормальні діапазони: `orders.operation.duration` p95 < 300 мс; частка `status=failure` < 1 %; `OnCircuitOpened` = 0 у штатному режимі.

### Health checks

| Сервіс | Перевірка | Статус збою | Теги |
|---|---|---|---|
| orders-api | `orders-db` — `AddSqlServer` (`SELECT 1`, timeout 5 с) | Unhealthy | database, sql, ready |
| catalog-api | `catalog-db` — `AddSqlServer` (`SELECT 1`, 5 с); `redis-cache` — `AddRedis` (PING, 3 с) | Unhealthy / **Degraded** | ready |
| reviews-api | `reviews-db` — `AddMongoDb` (ping через `IMongoClient`, 5 с) | Unhealthy | database, mongodb, ready |
| aggregator | `orders-api`, `catalog-api`, `reviews-api` — `GrpcDependencyHealthCheck` (grpc.health.v1, дедлайн 2 с); `redis-cache` | Unhealthy / reviews і Redis — Degraded | grpc, downstream, ready |
| усі | `self` | — | live |

* gRPC-сервіси: `AddGrpcHealthChecks()` + `MapGrpcHealthChecksService()`.
* Endpoints (`MapDefaultEndpoints`, у всіх середовищах): `/health/live` (лише `live`, без залежностей), `/health/ready` (тег `ready`, JSON з деталями кожної перевірки), `/health/startup`, `/health`, `/alive`.
* AppHost: `WithHttpHealthCheck("/health/ready")` для сервісів і Aggregator → Dashboard показує Healthy/Degraded/Unhealthy, `WaitFor` чекає здорову залежність. Вбудовані health checks Aspire Redis вимкнено (`DisableHealthChecks`) — замість них явний `AddRedis` з Degraded.

### Перевірка
1. Зупинити `reviews-api` у Dashboard на 5–10 с → `GET /api/order-cards/1` швидко повертає `isPartial: true`; у логах `Retry … for reviews-api`, у Metrics `resilience.polly.strategy.events{event.name=OnRetry}`.
2. Серія збоїв → `Circuit for reviews-api opened` (Error), `OnCircuitOpened`; після BreakDuration — `half-opened` → `closed`.
3. Зупинити Redis → `/health/ready` catalog-api: `"status": "Degraded"`, сервіс відповідає з БД.
4. Зупинити SQL Server → `/health/live` = 200, `/health/ready` = 503.
5. Створити кілька замовлень → `orders.created` (фільтр `order.status`), розподіл `orders.operation.duration`.