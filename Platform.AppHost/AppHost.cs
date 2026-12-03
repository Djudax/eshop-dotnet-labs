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

builder.Build().Run();
