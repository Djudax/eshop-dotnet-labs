using Microsoft.Extensions.DependencyInjection;
using Orders.Bll.Mapping;
using Orders.Bll.Services;
using Orders.Dal;
using Orders.Dal.Interfaces;

namespace Orders.Bll;

public static class DependencyInjection
{
    /// <summary>UoW і сервіси — Scoped: один екземпляр і одне з'єднання на HTTP-запит.</summary>
    public static IServiceCollection AddOrdersBll(this IServiceCollection services, string connectionString,
        string? autoMapperLicenseKey = null)
    {
        services.AddScoped<IUnitOfWork>(_ => new UnitOfWork(connectionString));
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddAutoMapper(cfg =>
        {
            cfg.LicenseKey = autoMapperLicenseKey;   // Community-ключ з automapper.io (AutoMapper 15+)
            cfg.AddProfile<OrdersProfile>();
        });
        return services;
    }
}
