# ERD

## Проєкт №1 — OrdersDb

```mermaid
erDiagram
    Customers ||--o{ Orders : "1:N (CustomerId, NO ACTION)"
    Orders ||--|| OrderDetails : "1:1 (OrderId = PK = FK, CASCADE)"
    Orders ||--o{ OrderItems : "1:N (CASCADE)"
    Products ||--o{ OrderItems : "1:N (NO ACTION)"
    Orders ||--o{ OrderStatusHistory : "1:N (CASCADE)"
    Customers {
        bigint Id PK
        nvarchar Email UK
        nvarchar FullName
        datetime2 CreatedAt
        bit IsDeleted
        rowversion RowVersion
    }
    Orders {
        bigint Id PK
        bigint CustomerId FK
        nvarchar Status "CHECK in statuses"
        datetime2 OrderDate
        decimal TotalAmount
        rowversion RowVersion
    }
    OrderDetails {
        bigint OrderId PK,FK
        nvarchar ShippingAddress
        nvarchar City
    }
    Products {
        bigint Id PK "= CatalogDb.Products.Id, без FK"
        nvarchar Sku UK
        nvarchar Name "копія з Каталогу"
        decimal Price "CHECK > 0"
        int Stock "CHECK >= 0"
    }
    OrderItems {
        bigint OrderId PK,FK
        bigint ProductId PK,FK
        nvarchar ProductName "знімок"
        decimal UnitPrice "знімок"
        int Units "CHECK > 0"
    }
    OrderStatusHistory {
        bigint Id PK
        bigint OrderId FK
        nvarchar FromStatus
        nvarchar ToStatus
    }
```
M:N `Orders ↔ Products` реалізовано проміжною таблицею `OrderItems` (складений PK з двох FK + власні поля).

## Проєкт №2 — CatalogDb

```mermaid
erDiagram
    Brands ||--o{ Products : "1:N"
    Products ||--o| ProductDetails : "1:1 (PK = FK)"
    Products ||--o{ ProductImages : "1:N"
    Products ||--o{ ProductCategories : ""
    Categories ||--o{ ProductCategories : "M:N"
    Brands { int Id PK
             nvarchar Name UK }
    Categories { int Id PK
                 nvarchar Name UK }
    Products { int Id PK
               nvarchar Sku UK
               nvarchar Name "IX"
               decimal Price "CHECK > 0"
               int AvailableStock "CHECK >= 0"
               int BrandId FK }
    ProductDetails { int ProductId PK,FK
                     nvarchar Description }
    ProductImages { int Id PK
                    int ProductId FK
                    nvarchar Url }
    ProductCategories { int ProductId PK,FK
                        int CategoryId PK,FK
                        datetime2 AddedAt "власне поле" }
```

## Проєкт №3 — ReviewsDb (MongoDB)

```mermaid
erDiagram
    reviews }o--o| discussions : "discussionId (reference)"
    discussions ||--o{ discussionMessages : "discussionId (reference)"
    productRatings }o--o{ reviews : "topReviewIds (reference)"
    reviews { ObjectId _id
              long productId "Каталог, без FK"
              string productName "денормалізовано"
              object author "embedded VO"
              array comments "embedded"
              int rating }
```
