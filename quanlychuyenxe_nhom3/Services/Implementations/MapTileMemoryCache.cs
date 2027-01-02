using Microsoft.Extensions.Caching.Memory;

namespace quanlychuyenxe_nhom3.Services.Implementations;

/// <summary>
/// Bộ nhớ đệm RAM giới hạn dung lượng cho ảnh tile TomTom (Base & Traffic).
/// Giúp thao tác kéo/zoom bản đồ phản hồi ~1ms, giảm mạnh lượt gọi ra api.tomtom.com và tránh bị giới hạn QPS.
/// </summary>
public sealed class MapTileMemoryCache : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions
    {
        SizeLimit = 500,
        ExpirationScanFrequency = TimeSpan.FromMinutes(3)
    });

    private int _trafficGeneration = 1;

    /// <summary>
    /// Thế hệ cache hiện tại cho lớp phủ lưu lượng giao thông (tăng O(1) khi bấm Làm mới trên bản đồ).
    /// </summary>
    public int TrafficGeneration => Volatile.Read(ref _trafficGeneration);

    public int BumpTrafficGeneration() => Interlocked.Increment(ref _trafficGeneration);

    public bool TryGet(string key, out CachedTilePayload? tile)
        => _cache.TryGetValue(key, out tile);

    public void Set(string key, byte[] bytes, string contentType, TimeSpan ttl)
    {
        var options = new MemoryCacheEntryOptions
        {
            Size = 1,
            AbsoluteExpirationRelativeToNow = ttl
        };
        _cache.Set(key, new CachedTilePayload(bytes, contentType), options);
    }

    public void Dispose() => _cache.Dispose();
}

public sealed record CachedTilePayload(byte[] Bytes, string ContentType);
