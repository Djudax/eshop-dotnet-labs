var builder = DistributedApplication.CreateBuilder(args);

// ---------- Інфраструктура: контейнери з постійним сховищем ----------
// SQL Server: пароль — параметр-секрет (user-secrets / Dashboard); том + Persistent lifetime → дані переживають перезапуск.
var sqlPassword = builder.AddParameter("sql-password", secret: true);
var sql = builder.AddSqlServer("sql", sqlPassword)
    .WithDataVolume("eshop-sql-data")
    .WithLifetime(ContainerLifetime.Persistent);

// Ім'я ресурсу БД = ім'я рядка підключення в appsettings.json сервісу → Aspire передає ConnectionStrings__<Name>
// і сервіси інтегруються без змін у коді доступу до даних.
var ordersDb = sql.AddDatabase("OrdersDb");
var catalogDb = sql.AddDatabase("CatalogDb");

var mongo = builder.AddMongoDB("mongo")
    .WithDataVolume("eshop-mongo-data")
    .WithLifetime(ContainerLifetime.Persistent);
var reviewsDb = mongo.AddDatabase("ReviewsDb");

// Redis: L2-кеш Каталогу та кеш агрегованих відповідей; том → кеш переживає перезапуск контейнера.
var redis = builder.AddRedis("redis")
    .WithDataVolume("eshop-redis-data")
    .WithLifetime(ContainerLifetime.Persistent);

// ---------- Мікросервіси ----------
var ordersApi = builder.AddProject<Projects.Orders_Api>("orders-api")
    .WithReference(ordersDb)
    .WaitFor(ordersDb)
    .WithHttpHealthCheck("/health/ready");      // Dashboard: Healthy / Degraded / Unhealthy; WaitFor чекає Healthy

var catalogApi = builder.AddProject<Projects.Catalog_Api>("catalog-api")
    .WithReference(catalogDb)
    .WaitFor(catalogDb)
    .WithReference(redis)
    .WaitFor(redis)                        // міграції та сідінг застосовує сам сервіс
    .WithHttpHealthCheck("/health/ready");

var reviewsApi = builder.AddProject<Projects.Reviews_WebApi>("reviews-api")
    .WithReference(reviewsDb)
    .WaitFor(reviewsDb)                        // індекси та сідінг — MongoInitializer
    .WithHttpHealthCheck("/health/ready");

// ---------- Aggregator: typed HttpClients через service discovery (логічні імена ресурсів) ----------
var aggregator = builder.AddProject<Projects.Platform_Aggregator>("aggregator")
    .WithReference(redis).WaitFor(redis)
    .WithReference(ordersApi).WaitFor(ordersApi)
    .WithReference(catalogApi).WaitFor(catalogApi)
    .WithReference(reviewsApi).WaitFor(reviewsApi)     // WaitFor тепер чекає Healthy (WithHttpHealthCheck), а не лише запуск
    .WithHttpHealthCheck("/health/ready");

// ---------- API Gateway (YARP): єдина точка входу на фіксованому порту http://localhost:5000 ----------
builder.AddProject<Projects.Platform_ApiGateway>("api-gateway")
    .WithEndpoint("http", e => { e.Port = 5000; e.IsProxied = false; })
    .WithReference(ordersApi).WaitFor(ordersApi)
    .WithReference(catalogApi).WaitFor(catalogApi)
    .WithReference(reviewsApi).WaitFor(reviewsApi)
    .WithReference(aggregator).WaitFor(aggregator)
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints();

builder.Build().Run();
