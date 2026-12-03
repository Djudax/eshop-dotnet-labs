/* Проєкт №2 — ідемпотентні довідникові та демо-дані CatalogDb.
   Довідники (Brands, Categories) мають фіксовані Id — у Лаб. 03 це HasData. */
USE CatalogDb;
GO
SET NOCOUNT ON;

SET IDENTITY_INSERT dbo.Brands ON;
MERGE dbo.Brands t USING (VALUES (1, N'Contoso'), (2, N'Fabrikam'), (3, N'Видавництво А-БА-БА')) s (Id, Name)
ON t.Id = s.Id WHEN NOT MATCHED THEN INSERT (Id, Name) VALUES (s.Id, s.Name);
SET IDENTITY_INSERT dbo.Brands OFF;

SET IDENTITY_INSERT dbo.Categories ON;
MERGE dbo.Categories t USING (VALUES (1, N'Electronics', N'Електроніка'), (2, N'Books', N'Книги'), (3, N'Audio', N'Аудіо')) s (Id, Name, Description)
ON t.Id = s.Id WHEN NOT MATCHED THEN INSERT (Id, Name, Description) VALUES (s.Id, s.Name, s.Description);
SET IDENTITY_INSERT dbo.Categories OFF;
GO

SET IDENTITY_INSERT dbo.Products ON;
MERGE dbo.Products t USING (VALUES
    (1, N'Ноутбук X15', N'LAP-X15', 999.99, 10, 1),
    (2, N'Смартфон A7', N'PHN-A7',  499.00, 25, 2),
    (3, N'Навушники Q3', N'HDP-Q3',  79.90, 50, 2),
    (4, N'Книга «Чистий код»', N'BK-CS01', 15.50, 100, 3)
) s (Id, Name, Sku, Price, Stock, BrandId)
ON t.Sku = s.Sku
WHEN NOT MATCHED THEN INSERT (Id, Name, Sku, Price, AvailableStock, BrandId) VALUES (s.Id, s.Name, s.Sku, s.Price, s.Stock, s.BrandId);
SET IDENTITY_INSERT dbo.Products OFF;
GO

MERGE dbo.ProductDetails t USING (VALUES
    (1, N'15.6" IPS, 16 GB RAM', N'Contoso Ltd', 1800),
    (2, N'6.5" OLED, 128 GB',     N'Fabrikam Inc', 190)
) s (ProductId, Description, Manufacturer, WeightGrams)
ON t.ProductId = s.ProductId
WHEN NOT MATCHED THEN INSERT VALUES (s.ProductId, s.Description, s.Manufacturer, s.WeightGrams);

IF NOT EXISTS (SELECT 1 FROM dbo.ProductImages WHERE ProductId = 1)
    INSERT dbo.ProductImages (ProductId, Url, SortOrder) VALUES (1, N'/img/lap-x15-1.jpg', 0), (1, N'/img/lap-x15-2.jpg', 1);

MERGE dbo.ProductCategories t USING (VALUES (1,1),(2,1),(3,1),(3,3),(4,2)) s (ProductId, CategoryId)
ON t.ProductId = s.ProductId AND t.CategoryId = s.CategoryId
WHEN NOT MATCHED THEN INSERT (ProductId, CategoryId) VALUES (s.ProductId, s.CategoryId);
GO
