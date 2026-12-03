/* =====================================================================
   Проєкт №2 — CatalogDb (контекст «Каталог»), SQL Server.
   Цільова схема; у Лаб. 03 генерується EF Core Code First (Fluent API + міграції),
   цей скрипт — еквівалент початкової міграції InitialCreate.
   6 сутностей: Brands, Categories, Products, ProductDetails, ProductImages, ProductCategories
     1:N  Brands   -> Products
     1:1  Products <-> ProductDetails   (PK = FK)
     1:N  Products -> ProductImages
     M:N  Products <-> Categories через ProductCategories (власне поле AddedAt)
   Каталог — ВЛАСНИК даних про товар (Name, Price). Інші сервіси тримають копії/знімки.
   ===================================================================== */
IF DB_ID(N'CatalogDb') IS NULL CREATE DATABASE CatalogDb;
GO
USE CatalogDb;
GO

IF OBJECT_ID(N'dbo.Brands', N'U') IS NULL
CREATE TABLE dbo.Brands (
    Id   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Brands PRIMARY KEY,
    Name NVARCHAR(100) NOT NULL CONSTRAINT UQ_Brands_Name UNIQUE
);
GO
IF OBJECT_ID(N'dbo.Categories', N'U') IS NULL
CREATE TABLE dbo.Categories (
    Id          INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Categories PRIMARY KEY,
    Name        NVARCHAR(100) NOT NULL CONSTRAINT UQ_Categories_Name UNIQUE,
    Description NVARCHAR(500) NULL
);
GO
IF OBJECT_ID(N'dbo.Products', N'U') IS NULL
CREATE TABLE dbo.Products (
    Id             INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Products PRIMARY KEY,
    Name           NVARCHAR(200) NOT NULL,
    Sku            NVARCHAR(50)  NOT NULL,
    Price          DECIMAL(18,2) NOT NULL,
    AvailableStock INT           NOT NULL CONSTRAINT DF_Products_Stock DEFAULT 0,
    BrandId        INT           NOT NULL,
    CreatedAt      DATETIME2(3)  NOT NULL CONSTRAINT DF_Products_CreatedAt DEFAULT SYSUTCDATETIME(),
    UpdatedAt      DATETIME2(3)  NULL,
    RowVersion     ROWVERSION    NOT NULL,
    CONSTRAINT UQ_Products_Sku   UNIQUE (Sku),
    CONSTRAINT CK_Products_Price CHECK (Price > 0),
    CONSTRAINT CK_Products_Stock CHECK (AvailableStock >= 0),
    CONSTRAINT FK_Products_Brands FOREIGN KEY (BrandId) REFERENCES dbo.Brands(Id) ON DELETE NO ACTION
);
GO
IF OBJECT_ID(N'dbo.ProductDetails', N'U') IS NULL
CREATE TABLE dbo.ProductDetails (
    ProductId    INT NOT NULL CONSTRAINT PK_ProductDetails PRIMARY KEY,
    Description  NVARCHAR(2000) NOT NULL,
    Manufacturer NVARCHAR(200) NULL,
    WeightGrams  INT NULL CONSTRAINT CK_ProductDetails_Weight CHECK (WeightGrams > 0),
    CONSTRAINT FK_ProductDetails_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id) ON DELETE CASCADE
);
GO
IF OBJECT_ID(N'dbo.ProductImages', N'U') IS NULL
CREATE TABLE dbo.ProductImages (
    Id        INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ProductImages PRIMARY KEY,
    ProductId INT NOT NULL,
    Url       NVARCHAR(500) NOT NULL,
    SortOrder INT NOT NULL CONSTRAINT DF_ProductImages_Sort DEFAULT 0,
    CONSTRAINT FK_ProductImages_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id) ON DELETE CASCADE
);
GO
IF OBJECT_ID(N'dbo.ProductCategories', N'U') IS NULL
CREATE TABLE dbo.ProductCategories (
    ProductId  INT NOT NULL,
    CategoryId INT NOT NULL,
    AddedAt    DATETIME2(3) NOT NULL CONSTRAINT DF_ProductCategories_AddedAt DEFAULT SYSUTCDATETIME(), -- власне поле M:N
    CONSTRAINT PK_ProductCategories PRIMARY KEY (ProductId, CategoryId),
    CONSTRAINT FK_PC_Products   FOREIGN KEY (ProductId)  REFERENCES dbo.Products(Id)   ON DELETE CASCADE,
    CONSTRAINT FK_PC_Categories FOREIGN KEY (CategoryId) REFERENCES dbo.Categories(Id) ON DELETE CASCADE
);
GO
-- Індекси: пошук товарів за назвою (фільтр Search), товари бренду, товари категорії за датою додавання
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Products_Name')
    CREATE INDEX IX_Products_Name ON dbo.Products (Name);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Products_BrandId')
    CREATE INDEX IX_Products_BrandId ON dbo.Products (BrandId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ProductCategories_CategoryId_AddedAt')
    CREATE INDEX IX_ProductCategories_CategoryId_AddedAt ON dbo.ProductCategories (CategoryId, AddedAt DESC);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ProductImages_ProductId_Sort')
    CREATE INDEX IX_ProductImages_ProductId_Sort ON dbo.ProductImages (ProductId, SortOrder);
GO
