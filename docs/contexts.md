# Обмежені контексти та агрегати

## 1. Замовлення (OrdersDb, SQL Server, ADO.NET + Dapper)
* **Агрегат Order** = `Order` (корінь) + `OrderDetails` (1:1) + `OrderItem` (1:N) + `OrderStatusHistory`.
  Позиції й деталі не існують без замовлення і змінюються лише через нього (процедури `usp_*`).
* **Агрегат Customer** — покупець і його контакти.
* **Product (копія)** — локальний довідник товарів (Id, Sku, Name, Price) + власний `Stock`; власник Name/Price — Каталог.
* Життєвий цикл: `Submitted → AwaitingValidation → StockConfirmed → Paid → Shipped`; `Cancelled` — лише до оплати.

## 2. Каталог (CatalogDb, SQL Server, EF Core Code First)
* **Агрегат Product** = `Product` + `ProductDetail` (1:1) + `ProductImage` (1:N) + `ProductCategory` (M:N з `AddedAt`).
* Довідники: `Brand` (1:N до Product), `Category`.
* Каталог — єдиний власник назви, SKU та ціни товару; зміни публікуються подіями.

## 3. Відгуки (ReviewsDb, MongoDB, Clean Architecture)
* **Агрегат Review** = документ `reviews` з вбудованим `author` (Value Object) і масивом `comments`.
* `discussions` + `discussionMessages` — довгі обговорення (referencing: необмежена кількість повідомлень).
* `productRatings` — гібридна проєкція для читання (агрегати + посилання на топ-відгуки).

## Взаємодія контекстів
Між БД немає FK та JOIN. Посилання — лише ідентифікатори (`ProductId`, `OrderId`).
Дані, потрібні іншому контексту, дублюються за політикою з README (знімок або копія, що оновлюється подіями).
