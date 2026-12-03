/* Проєкт №1 — збережувані процедури OrdersDb (6 шт.)
   Помилки: 50001 — не знайдено, 50002 — бізнес-конфлікт (недопустимий перехід),
            50003 — помилка валідації. DAL (Лаб. 02) мапить їх на доменні винятки. */
USE OrdersDb;
GO

/* 1. CREATE: створення замовлення з деталями (1:1) в одній транзакції */
CREATE OR ALTER PROCEDURE dbo.usp_CreateOrder
    @CustomerId BIGINT, @ShippingAddress NVARCHAR(400), @City NVARCHAR(100),
    @PostalCode NVARCHAR(20) = NULL, @Comment NVARCHAR(1000) = NULL,
    @CreatedBy NVARCHAR(100) = NULL, @OrderId BIGINT OUTPUT
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF NOT EXISTS (SELECT 1 FROM dbo.Customers WHERE Id = @CustomerId AND IsDeleted = 0)
        THROW 50001, 'Customer not found', 1;
    BEGIN TRANSACTION;
        INSERT dbo.Orders (CustomerId, CreatedBy) VALUES (@CustomerId, @CreatedBy);
        SET @OrderId = SCOPE_IDENTITY();
        INSERT dbo.OrderDetails (OrderId, ShippingAddress, City, PostalCode, Comment)
        VALUES (@OrderId, @ShippingAddress, @City, @PostalCode, @Comment);
        INSERT dbo.OrderStatusHistory (OrderId, FromStatus, ToStatus, ChangedBy)
        VALUES (@OrderId, NULL, N'Submitted', @CreatedBy);
    COMMIT TRANSACTION;
END
GO

/* 2. Додати позицію: назва й ціна копіюються з Products як ЗНІМОК */
CREATE OR ALTER PROCEDURE dbo.usp_AddOrderItem
    @OrderId BIGINT, @ProductId BIGINT, @Units INT
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF @Units <= 0 THROW 50003, 'Units must be positive', 1;
    BEGIN TRANSACTION;
        DECLARE @Status NVARCHAR(30) =
            (SELECT Status FROM dbo.Orders WITH (UPDLOCK) WHERE Id = @OrderId AND IsDeleted = 0);
        IF @Status IS NULL THROW 50001, 'Order not found', 1;
        IF @Status <> N'Submitted' THROW 50002, 'Items can be added only to a Submitted order', 1;
        IF NOT EXISTS (SELECT 1 FROM dbo.Products WHERE Id = @ProductId AND IsDeleted = 0)
            THROW 50001, 'Product not found', 1;

        MERGE dbo.OrderItems AS t
        USING (SELECT Id, Name, Price FROM dbo.Products WHERE Id = @ProductId) AS p
            ON t.OrderId = @OrderId AND t.ProductId = p.Id
        WHEN MATCHED THEN UPDATE SET Units = t.Units + @Units
        WHEN NOT MATCHED THEN INSERT (OrderId, ProductId, ProductName, UnitPrice, Units)
             VALUES (@OrderId, p.Id, p.Name, p.Price, @Units);

        UPDATE dbo.Orders
        SET TotalAmount = (SELECT SUM((UnitPrice - Discount) * Units) FROM dbo.OrderItems WHERE OrderId = @OrderId),
            UpdatedAt = SYSUTCDATETIME()
        WHERE Id = @OrderId;
    COMMIT TRANSACTION;
END
GO

/* 3. READ: замовлення + деталі + позиції (2 набори результатів) */
CREATE OR ALTER PROCEDURE dbo.usp_GetOrderById
    @OrderId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT o.Id, o.CustomerId, o.Status, o.OrderDate, o.TotalAmount, o.RowVersion,
           d.ShippingAddress, d.City, d.PostalCode, d.Comment
    FROM dbo.Orders o LEFT JOIN dbo.OrderDetails d ON d.OrderId = o.Id
    WHERE o.Id = @OrderId AND o.IsDeleted = 0;

    SELECT OrderId, ProductId, ProductName, UnitPrice, Discount, Units
    FROM dbo.OrderItems WHERE OrderId = @OrderId;
END
GO

/* 4. Транзакційна зміна статусу з перевіркою допустимого переходу.
   Submitted -> AwaitingValidation -> StockConfirmed -> Paid -> Shipped;
   Cancelled — лише до оплати. Оптимістична перевірка RowVersion (необов'язкова). */
CREATE OR ALTER PROCEDURE dbo.usp_ChangeOrderStatus
    @OrderId BIGINT, @NewStatus NVARCHAR(30),
    @ExpectedRowVersion BINARY(8) = NULL, @ChangedBy NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRANSACTION;
        DECLARE @Status NVARCHAR(30), @Rv BINARY(8);
        SELECT @Status = Status, @Rv = RowVersion
        FROM dbo.Orders WITH (UPDLOCK, ROWLOCK) WHERE Id = @OrderId AND IsDeleted = 0;

        IF @Status IS NULL THROW 50001, 'Order not found', 1;
        IF @ExpectedRowVersion IS NOT NULL AND @ExpectedRowVersion <> @Rv
            THROW 50002, 'Order was modified by another user', 1;

        IF NOT (
               (@Status = N'Submitted'          AND @NewStatus IN (N'AwaitingValidation', N'StockConfirmed', N'Cancelled'))
            OR (@Status = N'AwaitingValidation' AND @NewStatus IN (N'StockConfirmed', N'Cancelled'))
            OR (@Status = N'StockConfirmed'     AND @NewStatus IN (N'Paid', N'Cancelled'))
            OR (@Status = N'Paid'               AND @NewStatus = N'Shipped'))
        BEGIN
            DECLARE @msg NVARCHAR(200) = CONCAT(N'Invalid status transition ', @Status, N' -> ', @NewStatus);
            THROW 50002, @msg, 1;
        END

        UPDATE dbo.Orders SET Status = @NewStatus, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @ChangedBy
        WHERE Id = @OrderId;
        INSERT dbo.OrderStatusHistory (OrderId, FromStatus, ToStatus, ChangedBy)
        VALUES (@OrderId, @Status, @NewStatus, @ChangedBy);
    COMMIT TRANSACTION;
END
GO

/* 5. Бізнес-операція: підтвердження замовлення (статус + списання залишку) */
CREATE OR ALTER PROCEDURE dbo.usp_ConfirmOrder
    @OrderId BIGINT, @ChangedBy NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRANSACTION;
        DECLARE @Status NVARCHAR(30) =
            (SELECT Status FROM dbo.Orders WITH (UPDLOCK) WHERE Id = @OrderId AND IsDeleted = 0);
        IF @Status IS NULL THROW 50001, 'Order not found', 1;
        IF @Status NOT IN (N'Submitted', N'AwaitingValidation')
            THROW 50002, 'Stock can be confirmed only for a new order', 1;
        IF NOT EXISTS (SELECT 1 FROM dbo.OrderItems WHERE OrderId = @OrderId)
            THROW 50002, 'Order has no items', 1;
        IF EXISTS (SELECT 1 FROM dbo.OrderItems i JOIN dbo.Products p WITH (UPDLOCK) ON p.Id = i.ProductId
                   WHERE i.OrderId = @OrderId AND p.Stock < i.Units)
            THROW 50002, 'Not enough stock', 1;

        UPDATE p SET p.Stock = p.Stock - i.Units, p.UpdatedAt = SYSUTCDATETIME()
        FROM dbo.Products p JOIN dbo.OrderItems i ON i.ProductId = p.Id
        WHERE i.OrderId = @OrderId;

        UPDATE dbo.Orders SET Status = N'StockConfirmed', UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @ChangedBy
        WHERE Id = @OrderId;
        INSERT dbo.OrderStatusHistory (OrderId, FromStatus, ToStatus, ChangedBy)
        VALUES (@OrderId, @Status, N'StockConfirmed', @ChangedBy);
    COMMIT TRANSACTION;
END
GO

/* 6. DELETE: м'яке видалення замовлення (лише скасованого або нового) */
CREATE OR ALTER PROCEDURE dbo.usp_SoftDeleteOrder
    @OrderId BIGINT, @DeletedBy NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRANSACTION;
        DECLARE @Status NVARCHAR(30) =
            (SELECT Status FROM dbo.Orders WITH (UPDLOCK) WHERE Id = @OrderId AND IsDeleted = 0);
        IF @Status IS NULL THROW 50001, 'Order not found', 1;
        IF @Status NOT IN (N'Submitted', N'Cancelled')
            THROW 50002, 'Only Submitted or Cancelled orders can be deleted', 1;
        UPDATE dbo.Orders SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @DeletedBy
        WHERE Id = @OrderId;
    COMMIT TRANSACTION;
END
GO

/* Перевірка (недопустимий перехід -> керована помилка 50002):
   EXEC dbo.usp_ChangeOrderStatus @OrderId = 1, @NewStatus = N'Shipped';
   -- Msg 50002: Invalid status transition Submitted -> Shipped */
