using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reviews.Application.Common;
using Reviews.Domain.Interfaces;
using Reviews.Infrastructure.Persistence;
using Reviews.Infrastructure.Repositories;

namespace Reviews.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MongoDbSettings>()
            .Bind(configuration.GetSection(MongoDbSettings.SectionName))
            .PostConfigure(s =>
            {
                // Aspire передає ConnectionStrings__ReviewsDb — має пріоритет над секцією MongoDb.
                var cs = configuration.GetConnectionString("ReviewsDb");
                if (!string.IsNullOrWhiteSpace(cs)) s.ConnectionString = cs;
            })
            .Validate(s => !string.IsNullOrWhiteSpace(s.ConnectionString) && !string.IsNullOrWhiteSpace(s.DatabaseName),
                "MongoDb settings are invalid")
            .ValidateOnStart();

        services.AddSingleton<MongoDbContext>();
        services.AddScoped<IReviewRepository, ReviewRepository>();
        services.AddScoped<IReviewQueries, ReviewQueries>();
        services.AddHostedService<MongoInitializer>();
        return services;
    }
}
