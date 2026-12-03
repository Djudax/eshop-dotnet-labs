/* Проєкт №1 — ідемпотентний seed OrdersDb: перед вставкою перевіряється наявність. */
USE OrdersDb;
GO
SET NOCOUNT ON;

-- Customers (ключ ідемпотентності — Email)
IF NOT EXISTS (SELECT 1 FROM dbo.Customers WHERE Email = N'olena@example.com')
    INSERT dbo.Customers (Email, FullName, Phone, CreatedBy) VALUES (N'olena@example.com', N'Олена Коваль', N'+380501112233', N'seed');
IF NOT EXISTS (SELECT 1 FROM dbo.Customers WHERE Email = N'andrii@example.com')
    INSERT dbo.Customers (Email, FullName, Phone, CreatedBy) VALUES (N'andrii@example.com', N'Андрій Шевчук', NULL, N'seed');
IF NOT EXISTS (SELECT 1 FROM dbo.Customers WHERE Email = N'obrien@example.com')
    INSERT dbo.Customers (Email, FullName, CreatedBy) VALUES (N'obrien@example.com', N'Sean O''Brien', N'seed');

-- Products — копія довідника Каталогу (Id збігаються з CatalogDb)
MERGE dbo.Products AS t
USING (VALUES
    (1, N'LAP-X15', N'Ноутбук X15',          999.99, 10),
    (2, N'PHN-A7',  N'Смартфон A7',          499.00, 25),
    (3, N'HDP-Q3',  N'Навушники Q3',          79.90, 50),
    (4, N'BK-CS01', N'Книга «Чистий код»',    15.50, 100)
) AS s (Id, Sku, Name, Price, Stock)
ON t.Id = s.Id
WHEN NOT MATCHED THEN INSERT (Id, Sku, Name, Price, Stock, CreatedBy) VALUES (s.Id, s.Sku, s.Name, s.Price, s.Stock, N'seed');
GO

-- Демо-замовлення (ключ ідемпотентності — коментар у OrderDetails)
IF NOT EXISTS (SELECT 1 FROM dbo.OrderDetails WHERE Comment = N'seed-order-1')
BEGIN
    DECLARE @c BIGINT = (SELECT Id FROM dbo.Customers WHERE Email = N'olena@example.com'), @o BIGINT;
    EXEC dbo.usp_CreateOrder @CustomerId = @c, @ShippingAddress = N'вул. Головна, 1', @City = N'Чернівці',
         @PostalCode = N'58000', @Comment = N'seed-order-1', @CreatedBy = N'seed', @OrderId = @o OUTPUT;
    EXEC dbo.usp_AddOrderItem @OrderId = @o, @ProductId = 1, @Units = 1;
    EXEC dbo.usp_AddOrderItem @OrderId = @o, @ProductId = 3, @Units = 2;
END
IF NOT EXISTS (SELECT 1 FROM dbo.OrderDetails WHERE Comment = N'seed-order-2')
BEGIN
    DECLARE @c2 BIGINT = (SELECT Id FROM dbo.Customers WHERE Email = N'andrii@example.com'), @o2 BIGINT;
    EXEC dbo.usp_CreateOrder @CustomerId = @c2, @ShippingAddress = N'пр. Незалежності, 10', @City = N'Київ',
         @Comment = N'seed-order-2', @CreatedBy = N'seed', @OrderId = @o2 OUTPUT;
    EXEC dbo.usp_AddOrderItem @OrderId = @o2, @ProductId = 2, @Units = 1;
    EXEC dbo.usp_ConfirmOrder @OrderId = @o2, @ChangedBy = N'seed';
END
GO

/* Запити перевірки
SELECT * FROM dbo.vw_OrderSummary ORDER BY OrderDate DESC OFFSET 0 ROWS FETCH NEXT 10 ROWS ONLY; -- пагінація
SELECT * FROM sys.foreign_keys;  -- лише FK всередині OrdersDb
EXEC dbo.usp_ChangeOrderStatus @OrderId = 1, @NewStatus = N'Shipped'; -- 50002 */
