/* =====================================================================
   Проєкт №1 — OrdersDb (контекст «Замовлення»)
   SQL Server. Доступ із сервісу Orders.Api через ADO.NET + Dapper (Лаб. 02).
   Скрипт ідемпотентний: створює БД і об'єкти лише якщо їх ще немає.

   Зв'язки всередині бази:
     1:N  Customers -> Orders            (FK Orders.CustomerId на боці «багатьох»)
     1:1  Orders    <-> OrderDetails     (OrderDetails.OrderId = PK і водночас FK)
     M:N  Orders    <-> Products         (проміжна таблиця OrderItems з двома FK
                                           і власними полями ProductName/UnitPrice/Units)
     1:N  Orders    -> OrderStatusHistory

   Між базами FOREIGN KEY немає: dbo.Products — локальна копія довідника
   Каталогу (CatalogDb), Id збігається з Products.Id у Каталозі, але
   зовнішнього ключа на іншу базу немає (див. README, політика дублювання).

   Первинні ключі: BIGINT IDENTITY — записи створює лише цей сервіс
   (одне джерело вставки), послідовні ключі дають компактний кластерний індекс
   без фрагментації. Виняток — Products.Id: його призначає Каталог (без IDENTITY).
   ===================================================================== */

IF DB_ID(N'OrdersDb') IS NULL
    CREATE DATABASE OrdersDb;
GO
USE OrdersDb;
GO

/* ---------- Customers (покупці) ---------- */
IF OBJECT_ID(N'dbo.Customers', N'U') IS NULL
CREATE TABLE dbo.Customers (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customers PRIMARY KEY,
    Email       NVARCHAR(256) NOT NULL,
    FullName    NVARCHAR(200) NOT NULL,
    Phone       NVARCHAR(30)  NULL,
    -- аудит + м'яке видалення
    CreatedAt   DATETIME2(3)  NOT NULL CONSTRAINT DF_Customers_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy   NVARCHAR(100) NULL,
    UpdatedAt   DATETIME2(3)  NULL,
    UpdatedBy   NVARCHAR(100) NULL,
    IsDeleted   BIT           NOT NULL CONSTRAINT DF_Customers_IsDeleted DEFAULT 0,
    -- оптимістична конкурентність: профіль може редагувати клієнт і менеджер одночасно
    RowVersion  ROWVERSION    NOT NULL,
    CONSTRAINT UQ_Customers_Email UNIQUE (Email),
    CONSTRAINT CK_Customers_Email CHECK (Email LIKE N'%_@_%._%')
);
GO

/* ---------- Products (локальна копія довідника Каталогу) ---------- */
IF OBJECT_ID(N'dbo.Products', N'U') IS NULL
CREATE TABLE dbo.Products (
    Id          BIGINT        NOT NULL CONSTRAINT PK_Products PRIMARY KEY, -- той самий Id, що в CatalogDb (без FK!)
    Sku         NVARCHAR(50)  NOT NULL,
    Name        NVARCHAR(200) NOT NULL,   -- копія, оновлюється подіями ProductUpdated з Каталогу
    Price       DECIMAL(18,2) NOT NULL,   -- копія, оновлюється подіями ProductPriceChanged
    Stock       INT           NOT NULL CONSTRAINT DF_Products_Stock DEFAULT 0,
    CreatedAt   DATETIME2(3)  NOT NULL CONSTRAINT DF_Products_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy   NVARCHAR(100) NULL,
    UpdatedAt   DATETIME2(3)  NULL,
    UpdatedBy   NVARCHAR(100) NULL,
    IsDeleted   BIT           NOT NULL CONSTRAINT DF_Products_IsDeleted DEFAULT 0,
    -- залишок зменшують паралельні підтвердження замовлень
    RowVersion  ROWVERSION    NOT NULL,
    CONSTRAINT UQ_Products_Sku   UNIQUE (Sku),
    CONSTRAINT CK_Products_Price CHECK (Price > 0),
    CONSTRAINT CK_Products_Stock CHECK (Stock >= 0)
);
GO

/* ---------- Orders (1:N від Customers) ---------- */
IF OBJECT_ID(N'dbo.Orders', N'U') IS NULL
CREATE TABLE dbo.Orders (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Orders PRIMARY KEY,
    CustomerId  BIGINT        NOT NULL,
    Status      NVARCHAR(30)  NOT NULL CONSTRAINT DF_Orders_Status DEFAULT N'Submitted',
    OrderDate   DATETIME2(3)  NOT NULL CONSTRAINT DF_Orders_OrderDate DEFAULT SYSUTCDATETIME(),
    TotalAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_Orders_Total DEFAULT 0,
    CreatedAt   DATETIME2(3)  NOT NULL CONSTRAINT DF_Orders_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy   NVARCHAR(100) NULL,
    UpdatedAt   DATETIME2(3)  NULL,
    UpdatedBy   NVARCHAR(100) NULL,
    IsDeleted   BIT           NOT NULL CONSTRAINT DF_Orders_IsDeleted DEFAULT 0,
    -- статус змінюють клієнт (скасування), склад (підтвердження), оплата — паралельно
    RowVersion  ROWVERSION    NOT NULL,
    -- клієнта з історією замовлень НЕ видаляємо каскадно (NO ACTION) — лише soft delete
    CONSTRAINT FK_Orders_Customers FOREIGN KEY (CustomerId)
        REFERENCES dbo.Customers(Id) ON DELETE NO ACTION,
    CONSTRAINT CK_Orders_Status CHECK (Status IN (N'Submitted', N'AwaitingValidation',
        N'StockConfirmed', N'Paid', N'Shipped', N'Cancelled')),
    CONSTRAINT CK_Orders_Total CHECK (TotalAmount >= 0)
);
GO

/* ---------- OrderDetails (1:1 з Orders: PK = FK) ---------- */
IF OBJECT_ID(N'dbo.OrderDetails', N'U') IS NULL
CREATE TABLE dbo.OrderDetails (
    OrderId         BIGINT         NOT NULL CONSTRAINT PK_OrderDetails PRIMARY KEY,
    ShippingAddress NVARCHAR(400)  NOT NULL,
    City            NVARCHAR(100)  NOT NULL,
    PostalCode      NVARCHAR(20)   NULL,
    Comment         NVARCHAR(1000) NULL,
    -- деталі не існують без замовлення -> каскад усвідомлений
    CONSTRAINT FK_OrderDetails_Orders FOREIGN KEY (OrderId)
        REFERENCES dbo.Orders(Id) ON DELETE CASCADE
);
GO

/* ---------- OrderItems (M:N Orders <-> Products) ---------- */
IF OBJECT_ID(N'dbo.OrderItems', N'U') IS NULL
CREATE TABLE dbo.OrderItems (
    OrderId     BIGINT        NOT NULL,
    ProductId   BIGINT        NOT NULL,
    ProductName NVARCHAR(200) NOT NULL,   -- ЗНІМОК на момент замовлення (не оновлюється)
    UnitPrice   DECIMAL(18,2) NOT NULL,   -- ЗНІМОК на момент замовлення (не оновлюється)
    Discount    DECIMAL(18,2) NOT NULL CONSTRAINT DF_OrderItems_Discount DEFAULT 0,
    Units       INT           NOT NULL,
    CONSTRAINT PK_OrderItems PRIMARY KEY (OrderId, ProductId),
    -- позиції живуть лише в межах замовлення -> CASCADE
    CONSTRAINT FK_OrderItems_Orders FOREIGN KEY (OrderId)
        REFERENCES dbo.Orders(Id) ON DELETE CASCADE,
    -- товар, що фігурує в замовленнях, видаляти не можна -> NO ACTION
    CONSTRAINT FK_OrderItems_Products FOREIGN KEY (ProductId)
        REFERENCES dbo.Products(Id) ON DELETE NO ACTION,
    CONSTRAINT CK_OrderItems_UnitPrice CHECK (UnitPrice > 0),
    CONSTRAINT CK_OrderItems_Discount  CHECK (Discount >= 0 AND Discount <= UnitPrice),
    CONSTRAINT CK_OrderItems_Units     CHECK (Units > 0)
);
GO

/* ---------- OrderStatusHistory (1:N від Orders, журнал переходів) ---------- */
IF OBJECT_ID(N'dbo.OrderStatusHistory', N'U') IS NULL
CREATE TABLE dbo.OrderStatusHistory (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_OrderStatusHistory PRIMARY KEY,
    OrderId     BIGINT        NOT NULL,
    FromStatus  NVARCHAR(30)  NULL,
    ToStatus    NVARCHAR(30)  NOT NULL,
    ChangedAt   DATETIME2(3)  NOT NULL CONSTRAINT DF_OSH_ChangedAt DEFAULT SYSUTCDATETIME(),
    ChangedBy   NVARCHAR(100) NULL,
    CONSTRAINT FK_OSH_Orders FOREIGN KEY (OrderId)
        REFERENCES dbo.Orders(Id) ON DELETE CASCADE
);
GO

/* ---------- Індекси (кожен — під конкретний запит) ---------- */
-- Запит: «замовлення клієнта з певним статусом» (GET /api/orders?customerId=&status=)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_CustomerId_Status')
    CREATE INDEX IX_Orders_CustomerId_Status ON dbo.Orders (CustomerId, Status)
        INCLUDE (OrderDate, TotalAmount);              -- покриваючий
GO
-- Запит: «активні (не видалені) замовлення клієнта, нові першими» — фільтрований
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_Active')
    CREATE INDEX IX_Orders_Active ON dbo.Orders (CustomerId, OrderDate DESC)
        WHERE IsDeleted = 0;
GO
-- Запит: «черга складу» — замовлення в статусі Submitted/AwaitingValidation за датою
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_Status_OrderDate')
    CREATE INDEX IX_Orders_Status_OrderDate ON dbo.Orders (Status, OrderDate)
        WHERE IsDeleted = 0;
GO
-- Запит: «в яких замовленнях фігурує товар» (перевірка перед видаленням/зміною товару)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OrderItems_ProductId')
    CREATE INDEX IX_OrderItems_ProductId ON dbo.OrderItems (ProductId) INCLUDE (Units);
GO
-- Запит: «історія статусів замовлення в хронологічному порядку»
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OSH_OrderId_ChangedAt')
    CREATE INDEX IX_OSH_OrderId_ChangedAt ON dbo.OrderStatusHistory (OrderId, ChangedAt);
GO
-- Запит: «пошук товару за назвою при оформленні» (лише активні)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Products_Name')
    CREATE INDEX IX_Products_Name ON dbo.Products (Name) INCLUDE (Price, Stock)
        WHERE IsDeleted = 0;
GO

/* ---------- Представлення для читання (денормалізоване) ---------- */
CREATE OR ALTER VIEW dbo.vw_OrderSummary AS
SELECT o.Id, o.CustomerId, c.FullName AS CustomerName, c.Email,
       o.Status, o.OrderDate, o.TotalAmount,
       (SELECT COUNT(*) FROM dbo.OrderItems i WHERE i.OrderId = o.Id) AS ItemsCount,
       d.City, d.ShippingAddress
FROM dbo.Orders o
JOIN dbo.Customers c ON c.Id = o.CustomerId
LEFT JOIN dbo.OrderDetails d ON d.OrderId = o.Id
WHERE o.IsDeleted = 0;
GO

/* ---------- Логін застосунку з найменшими привілеями ---------- */
-- Сервіс Orders.Api працює під окремим користувачем лише з правом
-- читання/запису та виконання процедур у ЦІЙ базі.
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'orders_app')
BEGIN
    CREATE ROLE orders_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO orders_app;
    GRANT EXECUTE ON SCHEMA::dbo TO orders_app;
END
GO
