using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using quanlychuyenxe_nhom3.Options;
using quanlychuyenxe_nhom3.Services.Implementations;

namespace quanlychuyenxe_nhom3.Controllers.Api;

/// <summary>
/// Proxy an toàn + RAM Cache tốc độ cao cho TomTom Map Display Tiles (512px), Traffic Flow Tiles và Geocoding Search.
/// Giữ TomTomApiKey hoàn toàn ở Backend (không bao giờ lộ API Key xuống trình duyệt hay GitHub).
/// </summary>
[Route("api/map-proxy")]
public class MapTilesProxyController(
    IHttpClientFactory httpClientFactory,
    IOptions<RoutingOptions> routingOptions,
    MapTileMemoryCache tileCache,
    ILogger<MapTilesProxyController> logger) : ApiControllerBase
{
    private static readonly string[] TomTomSubdomains = ["a", "b", "c", "d"];
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    [HttpGet("config")]
    public IActionResult GetMapConfig()
    {
        var opts = routingOptions.Value;
        var hasKey = !string.IsNullOrWhiteSpace(opts.TomTomApiKey);
        return Ok(new
        {
            success = true,
            data = new
            {
                tomtomEnabled = hasKey,
                tomtomTrafficEnabled = hasKey && opts.EnableTomTomTraffic,
                routingEngine = hasKey ? "TomTom Live Traffic" : "Định tuyến đô thị Việt Nam"
            }
        });
    }

    /// <summary>
    /// Tile nền bản đồ TomTom 512px HiDPI (giảm 4 lần số request so với 256px, có RAM cache phản hồi ~1ms).
    /// </summary>
    [HttpGet("tomtom/base/{z:int}/{x:int}/{y:int}.png")]
    public Task<IActionResult> GetTomTomBaseTile(int z, int x, int y, CancellationToken cancellationToken)
    {
        var cz = Math.Clamp(z, 0, 22);
        return ProxyTomTomTileAsync(
            cacheKey: $"tt:base:{cz}:{x}:{y}",
            relativePathWithQuery: $"map/1/tile/basic/main/{cz}/{x}/{y}.png?tileSize=512&view=Unified&language=NGT",
            browserCacheSeconds: 86_400,
            serverCacheTtl: TimeSpan.FromHours(6),
            shardSeed: x + y,
            cancellationToken);
    }

    /// <summary>
    /// Tile nền bản đồ TomTom chế độ ban đêm 512px.
    /// </summary>
    [HttpGet("tomtom/night/{z:int}/{x:int}/{y:int}.png")]
    public Task<IActionResult> GetTomTomNightTile(int z, int x, int y, CancellationToken cancellationToken)
    {
        var cz = Math.Clamp(z, 0, 22);
        return ProxyTomTomTileAsync(
            cacheKey: $"tt:night:{cz}:{x}:{y}",
            relativePathWithQuery: $"map/1/tile/basic/night/{cz}/{x}/{y}.png?tileSize=512&view=Unified&language=NGT",
            browserCacheSeconds: 86_400,
            serverCacheTtl: TimeSpan.FromHours(6),
            shardSeed: x + y,
            cancellationToken);
    }

    /// <summary>
    /// Làm mới tức thì lớp phủ giao thông thực tế (chỉ xóa cache traffic tile O(1), giữ nguyên cache khác để không lag).
    /// </summary>
    [HttpPost("refresh-traffic")]
    public IActionResult RefreshTrafficOverlay()
    {
        var version = tileCache.BumpTrafficGeneration();
        return Ok(new { success = true, data = new { version } });
    }

    /// <summary>
    /// Lớp phủ Lưu lượng giao thông thời gian thực 512px (vệt Xanh / Vàng / Đỏ ngoài đời thật tại TP.HCM & Việt Nam).
    /// </summary>
    [HttpGet("tomtom/traffic/{z:int}/{x:int}/{y:int}.png")]
    public Task<IActionResult> GetTomTomTrafficTile(int z, int x, int y, CancellationToken cancellationToken)
    {
        var cz = Math.Clamp(z, 0, 22);
        var gen = tileCache.TrafficGeneration;
        return ProxyTomTomTileAsync(
            cacheKey: $"tt:traffic:{gen}:{cz}:{x}:{y}",
            relativePathWithQuery: $"traffic/map/4/tile/flow/relative0/{cz}/{x}/{y}.png?tileSize=512",
            browserCacheSeconds: 60,
            serverCacheTtl: TimeSpan.FromSeconds(60),
            shardSeed: x + y,
            cancellationToken);
    }

    /// <summary>
    /// Proxy + RAM Cache 24h cho OpenStreetMap Chi tiết Việt Nam (tránh lỗi bị OSM chặn HTTP 403 trên ứng dụng di động Flutter).
    /// </summary>
    [HttpGet("osm/standard/{z:int}/{x:int}/{y:int}.png")]
    public Task<IActionResult> GetOsmStandardTile(int z, int x, int y, CancellationToken cancellationToken)
    {
        var cz = Math.Clamp(z, 0, 19);
        return ProxyExternalRasterTileAsync(
            cacheKey: $"osm:std:{cz}:{x}:{y}",
            fullUrl: $"https://tile.openstreetmap.org/{cz}/{x}/{y}.png",
            browserCacheSeconds: 86_400,
            serverCacheTtl: TimeSpan.FromHours(24),
            cancellationToken);
    }

    /// <summary>
    /// Proxy + RAM Cache 24h cho Esri World Street Map (nền dự phòng tốc độ cao cho Web & Mobile).
    /// </summary>
    [HttpGet("esri/street/{z:int}/{x:int}/{y:int}.png")]
    public Task<IActionResult> GetEsriStreetTile(int z, int x, int y, CancellationToken cancellationToken)
    {
        var cz = Math.Clamp(z, 0, 19);
        return ProxyExternalRasterTileAsync(
            cacheKey: $"esri:street:{cz}:{x}:{y}",
            fullUrl: $"https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{cz}/{y}/{x}",
            browserCacheSeconds: 86_400,
            serverCacheTtl: TimeSpan.FromHours(24),
            cancellationToken);
    }

    /// <summary>
    /// Tìm kiếm địa chỉ / địa danh toàn Việt Nam (ưu tiên TomTom Fuzzy Search khi có key, tự dự phòng bằng Nominatim).
    /// </summary>
    [HttpGet("search")]
    public async Task<IActionResult> SearchVietnamAddress([FromQuery] string q, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return BadRequest(new { success = false, message = "Vui lòng nhập địa chỉ cần tìm." });
        }

        var query = q.Trim();
        var opts = routingOptions.Value;
        var client = httpClientFactory.CreateClient("TomTomProxy");

        if (!string.IsNullOrWhiteSpace(opts.TomTomApiKey))
        {
            try
            {
                var baseUrl = opts.TomTomBaseUrl.TrimEnd('/');
                var encoded = Uri.EscapeDataString(query);
                var url = $"{baseUrl}/search/2/search/{encoded}.json?countrySet=VN&language=vi-VN&limit=1&key={Uri.EscapeDataString(opts.TomTomApiKey.Trim())}";

                using var res = await client.GetAsync(url, cancellationToken);
                if (res.IsSuccessStatusCode)
                {
                    await using var stream = await res.Content.ReadAsStreamAsync(cancellationToken);
                    var data = await JsonSerializer.DeserializeAsync<TomTomSearchResponse>(stream, JsonOptions, cancellationToken);
                    var first = data?.Results?.FirstOrDefault();
                    if (first?.Position is not null)
                    {
                        var label = !string.IsNullOrWhiteSpace(first.Poi?.Name)
                            ? $"{first.Poi.Name} - {first.Address?.FreeformAddress}"
                            : (first.Address?.FreeformAddress ?? query);

                        return Ok(new
                        {
                            success = true,
                            data = new
                            {
                                lat = Math.Round(first.Position.Lat, 6),
                                lng = Math.Round(first.Position.Lon, 6),
                                displayName = label,
                                provider = "TomTom"
                            }
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "TomTom Search lỗi, chuyển sang Nominatim dự phòng.");
            }
        }

        // Dự phòng Nominatim toàn Việt Nam
        try
        {
            var nomUrl = $"https://nominatim.openstreetmap.org/search?format=json&limit=1&countrycodes=vn&q={Uri.EscapeDataString(query)}";
            using var nomRes = await client.GetAsync(nomUrl, cancellationToken);
            if (nomRes.IsSuccessStatusCode)
            {
                await using var stream = await nomRes.Content.ReadAsStreamAsync(cancellationToken);
                var items = await JsonSerializer.DeserializeAsync<List<NominatimSearchItem>>(stream, JsonOptions, cancellationToken);
                var hit = items?.FirstOrDefault();
                if (hit is not null &&
                    double.TryParse(hit.Lat, NumberStyles.Any, CultureInfo.InvariantCulture, out var lat) &&
                    double.TryParse(hit.Lon, NumberStyles.Any, CultureInfo.InvariantCulture, out var lng))
                {
                    return Ok(new
                    {
                        success = true,
                        data = new
                        {
                            lat = Math.Round(lat, 6),
                            lng = Math.Round(lng, 6),
                            displayName = hit.DisplayName ?? query,
                            provider = "OpenStreetMap"
                        }
                    });
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Nominatim search error.");
        }

        return NotFound(new { success = false, message = $"Không tìm thấy địa chỉ \"{query}\"." });
    }

    private async Task<IActionResult> ProxyTomTomTileAsync(
        string cacheKey,
        string relativePathWithQuery,
        int browserCacheSeconds,
        TimeSpan serverCacheTtl,
        int shardSeed,
        CancellationToken cancellationToken)
    {
        var opts = routingOptions.Value;
        if (string.IsNullOrWhiteSpace(opts.TomTomApiKey))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { success = false, message = "Chưa cấu hình TomTomApiKey trong appsettings.Development.json." });
        }

        // Phục vụ tức thì (~1ms) từ RAM cache nếu tile đã tải trước đó (không tốn quota & không dính giới hạn QPS!)
        if (tileCache.TryGet(cacheKey, out var cached) && cached is not null)
        {
            Response.Headers.CacheControl = $"public, max-age={browserCacheSeconds}";
            return File(cached.Bytes, cached.ContentType);
        }

        // Chia tải đều qua 4 máy chủ CDN a/b/c/d.api.tomtom.com để tải song song mượt hơn
        var baseUrl = opts.TomTomBaseUrl.TrimEnd('/');
        if (baseUrl.Equals("https://api.tomtom.com", StringComparison.OrdinalIgnoreCase))
        {
            var sub = TomTomSubdomains[Math.Abs(shardSeed) % TomTomSubdomains.Length];
            baseUrl = $"https://{sub}.api.tomtom.com";
        }

        var separator = relativePathWithQuery.Contains('?') ? "&" : "?";
        var fullUrl = $"{baseUrl}/{relativePathWithQuery}{separator}key={Uri.EscapeDataString(opts.TomTomApiKey.Trim())}";

        try
        {
            var client = httpClientFactory.CreateClient("TomTomProxy");
            using var response = await client.GetAsync(fullUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return StatusCode((int)response.StatusCode);
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var contentType = response.Content.Headers.ContentType?.ToString() ?? "image/png";
            tileCache.Set(cacheKey, bytes, contentType, serverCacheTtl);

            Response.Headers.CacheControl = $"public, max-age={browserCacheSeconds}";
            return File(bytes, contentType);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không tải được tile TomTom.");
            return StatusCode(StatusCodes.Status502BadGateway);
        }
    }

    private async Task<IActionResult> ProxyExternalRasterTileAsync(
        string cacheKey,
        string fullUrl,
        int browserCacheSeconds,
        TimeSpan serverCacheTtl,
        CancellationToken cancellationToken)
    {
        if (tileCache.TryGet(cacheKey, out var cached) && cached is not null)
        {
            Response.Headers.CacheControl = $"public, max-age={browserCacheSeconds}";
            return File(cached.Bytes, cached.ContentType);
        }

        try
        {
            var client = httpClientFactory.CreateClient("TomTomProxy");
            using var req = new HttpRequestMessage(HttpMethod.Get, fullUrl);
            req.Headers.TryAddWithoutValidation("Referer", "https://cafefleet.local/");
            using var response = await client.SendAsync(req, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return StatusCode((int)response.StatusCode);
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var contentType = response.Content.Headers.ContentType?.ToString() ?? "image/png";
            tileCache.Set(cacheKey, bytes, contentType, serverCacheTtl);

            Response.Headers.CacheControl = $"public, max-age={browserCacheSeconds}";
            return File(bytes, contentType);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không tải được tile bản đồ từ {Url}.", fullUrl);
            return StatusCode(StatusCodes.Status502BadGateway);
        }
    }

    private sealed class TomTomSearchResponse
    {
        [JsonPropertyName("results")]
        public List<TomTomSearchResult>? Results { get; set; }
    }

    private sealed class TomTomSearchResult
    {
        [JsonPropertyName("poi")]
        public TomTomSearchPoi? Poi { get; set; }

        [JsonPropertyName("address")]
        public TomTomSearchAddress? Address { get; set; }

        [JsonPropertyName("position")]
        public TomTomSearchPosition? Position { get; set; }
    }

    private sealed class TomTomSearchPoi
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }
    }

    private sealed class TomTomSearchAddress
    {
        [JsonPropertyName("freeformAddress")]
        public string? FreeformAddress { get; set; }
    }

    private sealed class TomTomSearchPosition
    {
        [JsonPropertyName("lat")]
        public double Lat { get; set; }

        [JsonPropertyName("lon")]
        public double Lon { get; set; }
    }

    private sealed class NominatimSearchItem
    {
        [JsonPropertyName("lat")]
        public string? Lat { get; set; }

        [JsonPropertyName("lon")]
        public string? Lon { get; set; }

        [JsonPropertyName("display_name")]
        public string? DisplayName { get; set; }
    }
}
