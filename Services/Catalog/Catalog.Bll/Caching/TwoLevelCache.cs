using StackExchange.Redis;
using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Catalog.Bll.Caching;

/// <summary>Передбачувані ключі кешу та TTL за типом даних.</summary>
public static class CacheKeys
{
    public const string Prefix = "catalog:";
    public static string Product(int id) => $"{Prefix}product:{id}";
    public static string ProductList(string generation, string queryHash) => $"{Prefix}products:list:{generation}:{queryHash}";
    public const string ListGeneration = Prefix + "products:list:generation";
    public static string Categories => $"{Prefix}categories:all";

    /// <summary>Політики: L1 (пам'ять) завжди коротший за L2 (Redis).</summary>
    public static readonly CachePolicy ProductCard = new(L1: TimeSpan.FromSeconds(30), L2: TimeSpan.FromMinutes(10), Sliding: TimeSpan.FromSeconds(15));
    public static readonly CachePolicy ProductPage = new(L1: TimeSpan.FromSeconds(10), L2: TimeSpan.FromMinutes(2), Sliding: TimeSpan.FromSeconds(5));
    public static readonly CachePolicy Reference = new(L1: TimeSpan.FromMinutes(5), L2: TimeSpan.FromHours(1), Sliding: TimeSpan.FromMinutes(2));
}

public sealed record CachePolicy(TimeSpan L1, TimeSpan L2, TimeSpan Sliding);

/// <summary>Метрики кешу: лічильники cache.hits / cache.misses з тегами рівня (L1/L2) і типу ключа.</summary>
public sealed class CacheMetrics
{
    public const string MeterName = "Platform.Cache";
    private readonly Counter<long> _hits;
    private readonly Counter<long> _misses;

    public CacheMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _hits = meter.CreateCounter<long>("cache.hits", description: "Cache hits by level");
        _misses = meter.CreateCounter<long>("cache.misses", description: "Cache misses by level");
    }

    public void Hit(string level, string service) => _hits.Add(1, new("cache.level", level), new("service", service));
    public void Miss(string level, string service) => _misses.Add(1, new("cache.level", level), new("service", service));
}

public interface ITwoLevelCache
{
    Task<T> GetOrCreateAsync<T>(string key, CachePolicy policy, Func<CancellationToken, Task<T>> factory, CancellationToken ct = default);
    Task RemoveAsync(string key, string reason, CancellationToken ct = default);
    Task<string> GetListGenerationAsync(CancellationToken ct = default);
    Task InvalidateListsAsync(string reason, CancellationToken ct = default);
}

/// <summary>
/// Дворівневий cache-aside: L1 IMemoryCache (Size + sliding + absolute) → L2 Redis (IDistributedCache, System.Text.Json)
/// → БД. На зворотному шляху заповнюються обидва рівні; при попаданні в L2 — «підігрівається» L1.
/// </summary>
public sealed class TwoLevelCache(IMemoryCache l1, IDistributedCache l2, CacheMetrics metrics, ILogger<TwoLevelCache> logger) : ITwoLevelCache
{
    private const string Service = "catalog";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<T> GetOrCreateAsync<T>(string key, CachePolicy policy, Func<CancellationToken, Task<T>> factory, CancellationToken ct = default)
    {
        if (l1.TryGetValue(key, out T? cached) && cached is not null)
        {
            metrics.Hit("L1", Service);
            logger.LogInformation("Cache hit {CacheLevel} {CacheKey} (L1 TTL {Ttl})", "L1", key, policy.L1);
            return cached;
        }
        metrics.Miss("L1", Service);

        var bytes = await TryL2Async(() => l2.GetAsync(key, ct), key);
        if (bytes is not null)
        {
            var fromL2 = JsonSerializer.Deserialize<T>(bytes, Json)!;
            metrics.Hit("L2", Service);
            logger.LogInformation("Cache hit {CacheLevel} {CacheKey}, {SizeBytes} bytes (L2 TTL {Ttl})", "L2", key, bytes.Length, policy.L2);
            SetL1(key, fromL2, policy);
            return fromL2;
        }
        metrics.Miss("L2", Service);
        logger.LogInformation("Cache miss {CacheLevel} {CacheKey}, loading from database", "L1+L2", key);

        var value = await factory(ct);
        if (value is not null)
        {
            await TryL2Async(async () =>
            {
                await l2.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(value, Json),
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = policy.L2 }, ct);
                return (byte[]?)null;
            }, key);
            SetL1(key, value, policy);
        }
        return value;
    }

    public async Task RemoveAsync(string key, string reason, CancellationToken ct = default)
    {
        l1.Remove(key);
        await TryL2Async(async () => { await l2.RemoveAsync(key, ct); return (byte[]?)null; }, key);
        logger.LogInformation("Cache invalidated {CacheKey}: {Reason}", key, reason);
    }

    /// <summary>Списки інвалідуються зміною «покоління» — усі старі ключі сторінок стають недосяжними.</summary>
    public async Task<string> GetListGenerationAsync(CancellationToken ct = default)
    {
        if (l1.TryGetValue(CacheKeys.ListGeneration, out string? gen) && gen is not null) return gen;
        var bytes = await TryL2Async(() => l2.GetAsync(CacheKeys.ListGeneration, ct), CacheKeys.ListGeneration);
        gen = bytes is null ? "0" : System.Text.Encoding.UTF8.GetString(bytes);
        l1.Set(CacheKeys.ListGeneration, gen, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(5) });
        return gen;
    }

    public async Task InvalidateListsAsync(string reason, CancellationToken ct = default)
    {
        var gen = Guid.NewGuid().ToString("N")[..8];
        l1.Set(CacheKeys.ListGeneration, gen, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(5) });
        await TryL2Async(async () => { await l2.SetStringAsync(CacheKeys.ListGeneration, gen, ct); return (byte[]?)null; }, CacheKeys.ListGeneration);
        logger.LogInformation("Product list caches invalidated (generation {Generation}): {Reason}", gen, reason);
    }

    private void SetL1<T>(string key, T value, CachePolicy policy)
        => l1.Set(key, value, new MemoryCacheEntryOptions
        {
            Size = 1,                                            // AddMemoryCache(SizeLimit) рахує записи
            AbsoluteExpirationRelativeToNow = policy.L1,
            SlidingExpiration = policy.Sliding,
            Priority = CacheItemPriority.Normal
        });

    /// <summary>
    /// Graceful degradation (Лаб. 07): Redis — необов'язкова залежність. Збій кешу логується (Warning),
    /// але НЕ провалює запит: GetOrCreateAsync отримує null і читає з бази даних (factory), запис у кеш пропускається.
    /// Перепідключенням ConnectionMultiplexer керує Aspire-інтеграція Redis.
    /// </summary>
    private async Task<byte[]?> TryL2Async(Func<Task<byte[]?>> action, string key)
    {
        try { return await action(); }
        catch (Exception ex) when (ex is RedisConnectionException or RedisTimeoutException)
        {
            logger.LogWarning(ex, "Redis unavailable, falling back to database for {CacheKey}", key);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "L2 cache (Redis) error for {CacheKey}, falling back to database", key);
            return null;
        }
    }
}
