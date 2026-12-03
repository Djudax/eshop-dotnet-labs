using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reviews.Application.Common;
using Reviews.Domain.Interfaces;
using Reviews.Infrastructure.Persistence;
using Reviews.Infrastructure.ReadModels;
using Reviews.Infrastructure.Repositories;

namespace Reviews.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, string connectionString)
    {
        services.AddOptions<MongoDbSettings>()
            .Bind(configuration.GetSection(MongoDbSettings.SectionName))
            // Рядок підключення приходить з ConnectionStrings:ReviewsDb (Aspire) і має пріоритет над секцією MongoDb.
            .PostConfigure(s => s.ConnectionString = connectionString)
            .Validate(s => !string.IsNullOrWhiteSpace(s.ConnectionString) && !string.IsNullOrWhiteSpace(s.DatabaseName),
                "MongoDb settings are invalid")
            .ValidateOnStart();

        BsonMappings.Register();                                   // реєстрація мапінгу один раз при старті

        services.AddSingleton<MongoDbContext>();
        services.AddScoped<IReviewRepository, ReviewRepository>();
        services.AddScoped<IReviewQueries, ReviewQueries>();
        services.AddScoped<MongoIndexService>();
        services.AddScoped<IDataSeeder, ReviewsDataSeeder>();
        services.AddHostedService<MongoInitializer>();
        services.AddAutoMapper(cfg => cfg.AddProfile<ReadModelProfile>());
        return services;
    }
}
