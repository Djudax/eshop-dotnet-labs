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
