using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using quanlychuyenxe_nhom3.Options;

namespace quanlychuyenxe_nhom3.Services.Implementations;

/// <summary>
/// Bộ nhớ đệm RAM chuyên biệt cho tuyến đường OSRM.
/// Có giới hạn số lượng (SizeLimit) và tự động xóa khi hết hạn (Sliding + Absolute Expiration) để tránh phình RAM.
/// </summary>
public sealed class RouteMemoryCache : IDisposable
{
    private readonly MemoryCache _cache;
    private readonly RoutingOptions _options;

    public RouteMemoryCache(IOptions<RoutingOptions> options)
    {
        _options = options.Value;
        _cache = new MemoryCache(new MemoryCacheOptions
        {
            SizeLimit = Math.Max(20, _options.CacheSizeLimit),
            ExpirationScanFrequency = TimeSpan.FromMinutes(5)
        });
    }

    public bool TryGet<T>(string key, out T? value) => _cache.TryGetValue(key, out value);

    public void Set<T>(string key, T value)
    {
        var entryOptions = new MemoryCacheEntryOptions
        {
            Size = 1,
            SlidingExpiration = TimeSpan.FromMinutes(Math.Max(1, _options.CacheSlidingMinutes)),
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(Math.Max(5, _options.CacheAbsoluteMinutes))
        };

        _cache.Set(key, value, entryOptions);
    }

    public void Remove(string key) => _cache.Remove(key);

    /// <summary>
    /// Xóa sạch toàn bộ cache tuyến đường đang lưu trong RAM (dùng khi bấm Về Kho / Reset đội xe).
    /// </summary>
    public void ClearAll() => _cache.Compact(1.0);

    public void Dispose() => _cache.Dispose();
}
