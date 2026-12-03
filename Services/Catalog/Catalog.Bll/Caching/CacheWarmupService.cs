using Catalog.Bll.Dto;
using Catalog.Bll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Catalog.Bll.Caching;

/// <summary>
/// Прогрівання кешу: на старті й кожні 10 хв завантажує найчастіше запитувані дані
/// (список категорій і першу сторінку каталогу) у L1/L2, щоб перші клієнти не чекали БД.
/// </summary>
public sealed class CacheWarmupService(IServiceScopeFactory scopes, ILogger<CacheWarmupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);           // дати застосувати міграції
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                var categories = await scope.ServiceProvider.GetRequiredService<ICategoryService>().GetAllAsync(stoppingToken);
                var firstPage = await scope.ServiceProvider.GetRequiredService<IProductService>().GetListAsync(new ProductQuery(), stoppingToken);
                logger.LogInformation("Cache warm-up done: {Categories} categories, {Products} products on first page in {ElapsedMs:0} ms",
                    categories.Count, firstPage.Items.Count, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("Cache warm-up failed: {Error}", ex.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
