using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Reviews.Domain.Entities;

namespace Reviews.Infrastructure.Persistence;

/// <summary>Налаштування MongoDB (секція "MongoDb" в appsettings; рядок підключення може прийти з ConnectionStrings:ReviewsDb від Aspire).</summary>
public sealed class MongoDbSettings
{
    public const string SectionName = "MongoDb";
    public string ConnectionString { get; set; } = "mongodb://localhost:27017";
    public string DatabaseName { get; set; } = "ReviewsDb";
    public string ReviewsCollection { get; set; } = "reviews";
    public bool SeedOnStartup { get; set; } = true;
}

/// <summary>Контекст: один MongoClient (Singleton, потокобезпечний) і типізовані колекції.</summary>
public sealed class MongoDbContext
{
    public MongoDbContext(IOptions<MongoDbSettings> options)
    {
        var settings = options.Value;
        BsonMappings.Register();
        var clientSettings = MongoClientSettings.FromConnectionString(settings.ConnectionString);
        clientSettings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
        // Трасування команд MongoDB в OpenTelemetry (ActivitySource "MongoDB.Driver.Core.Extensions.DiagnosticSources").
        clientSettings.ClusterConfigurator = cb => cb.Subscribe(
            new MongoDB.Driver.Core.Extensions.DiagnosticSources.DiagnosticsActivityEventSubscriber(new() { CaptureCommandText = true }));
        Client = new MongoClient(clientSettings);
        Database = Client.GetDatabase(settings.DatabaseName);
        Reviews = Database.GetCollection<Review>(settings.ReviewsCollection);
    }

    public IMongoClient Client { get; }
    public IMongoDatabase Database { get; }
    public IMongoCollection<Review> Reviews { get; }
}
