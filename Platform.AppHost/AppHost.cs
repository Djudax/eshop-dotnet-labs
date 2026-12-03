var builder = DistributedApplication.CreateBuilder(args);

// SQL Server у контейнері; пароль — параметр-секрет (user-secrets / Dashboard)
var sqlPassword = builder.AddParameter("sql-password", secret: true);
var sql = builder.AddSqlServer("sql", sqlPassword)
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent);

// Ім'я ресурсу = ім'я рядка підключення з appsettings.json сервісу ("OrdersDb"),
// тому Aspire передає ConnectionStrings__OrdersDb без змін у коді Orders.Api.
var ordersDb = sql.AddDatabase("OrdersDb");

builder.AddProject<Projects.Orders_Api>("orders-api")
    .WithReference(ordersDb)
    .WaitFor(ordersDb);

// Каталог (EF Core): міграції та сідінг застосовуються самим сервісом після старту.
var catalogDb = sql.AddDatabase("CatalogDb");

builder.AddProject<Projects.Catalog_Api>("catalog-api")
    .WithReference(catalogDb)
    .WaitFor(catalogDb);

// Відгуки (MongoDB): індекси й сідінг створює сам сервіс (MongoInitializer).
var reviewsDb = builder.AddMongoDB("mongo")
    .WithDataVolume()
    .AddDatabase("ReviewsDb");

builder.AddProject<Projects.Reviews_WebApi>("reviews-api")
    .WithReference(reviewsDb)
    .WaitFor(reviewsDb);

builder.Build().Run();
