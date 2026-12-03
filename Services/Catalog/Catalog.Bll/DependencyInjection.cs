using Catalog.Bll.Mapping;
using Catalog.Bll.Services;
using Catalog.Bll.Validation;
using Catalog.Dal;
using Catalog.Dal.Interfaces;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Catalog.Bll;

public static class DependencyInjection
{
    public static IServiceCollection AddCatalogBll(this IServiceCollection services, string connectionString, string? autoMapperLicenseKey)
    {
        services.AddDbContext<CatalogDbContext>(o => o.UseSqlServer(connectionString,
            sql => sql.EnableRetryOnFailure(3)));
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<ICategoryService, CategoryService>();

        services.AddAutoMapper(cfg =>
        {
            cfg.LicenseKey = autoMapperLicenseKey;
            cfg.AddProfile<CatalogProfile>();
        });

        // Реєстрація валідаторів без застарілого AddFluentValidation (виклик — явно в контролерах).
        services.AddValidatorsFromAssemblyContaining<CreateProductDtoValidator>();
        return services;
    }
}
