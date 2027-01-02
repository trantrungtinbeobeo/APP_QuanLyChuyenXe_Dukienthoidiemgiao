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
    /// Cache tươi 2 phút + dự phòng tile gần nhất 30 phút để tuyến đường xanh/vàng/đỏ không bao giờ bị mất khi mạng chập chờn.
    /// </summary>
    [HttpGet("tomtom/traffic/{z:int}/{x:int}/{y:int}.png")]
    public Task<IActionResult> GetTomTomTrafficTile(int z, int x, int y, CancellationToken cancellationToken)
    {
        var cz = Math.Clamp(z, 0, 22);
        var gen = tileCache.TrafficGeneration;
        return ProxyTomTomTileAsync(
            cacheKey: $"tt:traffic:{gen}:{cz}:{x}:{y}",
            relativePathWithQuery: $"traffic/map/4/tile/flow/relative0/{cz}/{x}/{y}.png?tileSize=512",
            browserCacheSeconds: 90,
            serverCacheTtl: TimeSpan.FromSeconds(120),
            shardSeed: x + y,
            cancellationToken: cancellationToken,
            staleCacheKey: $"tt:traffic:stale:{cz}:{x}:{y}");
    }

    /// <summary>
    /// Ước lượng nhanh vị trí khu vực hiện tại qua IP (dự phòng tức thì ~300ms khi Laptop Windows/Edge tắt Location Services).
    /// Luôn trả HTTP 200 (có cache 10 phút) để không bao giờ gây lỗi trên Web hay Flutter.
    /// </summary>
    [HttpGet("approx-location")]
    public async Task<IActionResult> GetApproxLocation(CancellationToken cancellationToken)
    {
        const string approxCacheKey = "approx:ip:location:v1";
        if (tileCache.TryGet(approxCacheKey, out var cached) && cached is not null)
        {
            return Content(System.Text.Encoding.UTF8.GetString(cached.Bytes), "application/json");
        }

        double lat = 10.8018;
        double lng = 106.7147;
        string label = "Kho Trung tâm TP.HCM (ước lượng mặc định)";
        string source = "Default";
        bool isExactCity = false;

        var client = httpClientFactory.CreateClient("TomTomProxy");

        // Nguồn 1: ipwho.is (HTTPS, miễn phí, không cần key, trả nhanh ~300ms)
        // Chỉ nhận tọa độ IP nằm trong vùng đô thị TP.HCM để tránh nhà mạng VNPT/Viettel/FPT định tuyến IP ra Hà Nội gây nhảy Kho 1.700 km!
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromMilliseconds(2500));
            using var res = await client.GetAsync("https://ipwho.is/?fields=success,latitude,longitude,city,region", cts.Token);
            if (res.IsSuccessStatusCode)
            {
                await using var stream = await res.Content.ReadAsStreamAsync(cts.Token);
                var data = await JsonSerializer.DeserializeAsync<IpWhoIsResponse>(stream, JsonOptions, cts.Token);
                if (data?.Success == true &&
                    data.Latitude is >= 10.35 and <= 11.20 &&
                    data.Longitude is >= 106.25 and <= 107.15)
                {
                    lat = Math.Round(data.Latitude.Value, 6);
                    lng = Math.Round(data.Longitude.Value, 6);
                    var city = !string.IsNullOrWhiteSpace(data.City) ? data.City.Trim() : (data.Region?.Trim() ?? "TP.HCM");
                    label = $"Khu vực {city} (ước lượng IP)";
                    source = "IP-Geo";
                    isExactCity = true;
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "ipwho.is không phản hồi kịp, thử nguồn dự phòng.");
        }

        // Nguồn 2: ip-api.com nếu nguồn 1 chậm hoặc trỏ ngoài vùng TP.HCM
        if (!isExactCity)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromMilliseconds(2500));
                using var res = await client.GetAsync("http://ip-api.com/json/?fields=status,lat,lon,city,regionName", cts.Token);
                if (res.IsSuccessStatusCode)
                {
                    await using var stream = await res.Content.ReadAsStreamAsync(cts.Token);
                    var data = await JsonSerializer.DeserializeAsync<IpApiResponse>(stream, JsonOptions, cts.Token);
                    if (data is not null &&
                        string.Equals(data.Status, "success", StringComparison.OrdinalIgnoreCase) &&
                        data.Lat is >= 10.35 and <= 11.20 &&
                        data.Lon is >= 106.25 and <= 107.15)
                    {
                        lat = Math.Round(data.Lat.Value, 6);
                        lng = Math.Round(data.Lon.Value, 6);
                        var city = !string.IsNullOrWhiteSpace(data.City) ? data.City.Trim() : (data.RegionName?.Trim() ?? "TP.HCM");
                        label = $"Khu vực {city} (ước lượng IP)";
                        source = "IP-Geo";
                        isExactCity = true;
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "ip-api.com không phản hồi kịp, dùng tọa độ TP.HCM mặc định.");
            }
        }

        var json = JsonSerializer.Serialize(new
        {
            success = true,
            data = new { lat, lng, label, source, isFallback = !isExactCity }
        });

        tileCache.Set(approxCacheKey, System.Text.Encoding.UTF8.GetBytes(json), "application/json", TimeSpan.FromMinutes(10));
        return Content(json, "application/json");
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
        CancellationToken cancellationToken,
        string? staleCacheKey = null)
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

        var rawBaseUrl = opts.TomTomBaseUrl.TrimEnd('/');
        var primaryBaseUrl = rawBaseUrl;
        if (rawBaseUrl.Equals("https://api.tomtom.com", StringComparison.OrdinalIgnoreCase))
        {
            var sub = TomTomSubdomains[Math.Abs(shardSeed) % TomTomSubdomains.Length];
            primaryBaseUrl = $"https://{sub}.api.tomtom.com";
        }

        var separator = relativePathWithQuery.Contains('?') ? "&" : "?";
        var encodedKey = Uri.EscapeDataString(opts.TomTomApiKey.Trim());
        var client = httpClientFactory.CreateClient("TomTomProxy");

        string[] attemptUrls = primaryBaseUrl == rawBaseUrl
            ? [$"{primaryBaseUrl}/{relativePathWithQuery}{separator}key={encodedKey}"]
            : [
                $"{primaryBaseUrl}/{relativePathWithQuery}{separator}key={encodedKey}",
                $"{rawBaseUrl}/{relativePathWithQuery}{separator}key={encodedKey}"
              ];

        int lastStatus = StatusCodes.Status502BadGateway;
        for (int attempt = 0; attempt < attemptUrls.Length; attempt++)
        {
            try
            {
                using var response = await client.GetAsync(attemptUrls[attempt], cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                    var contentType = response.Content.Headers.ContentType?.ToString() ?? "image/png";
                    tileCache.Set(cacheKey, bytes, contentType, serverCacheTtl);
                    if (!string.IsNullOrEmpty(staleCacheKey))
                    {
                        tileCache.Set(staleCacheKey, bytes, contentType, TimeSpan.FromMinutes(30));
                    }

                    Response.Headers.CacheControl = $"public, max-age={browserCacheSeconds}";
                    return File(bytes, contentType);
                }

                lastStatus = (int)response.StatusCode;
                if (attempt == 0 && (lastStatus == 429 || lastStatus >= 500))
                {
                    await Task.Delay(200, cancellationToken);
                    continue;
                }
                break;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Không tải được tile TomTom (lần {Attempt}).", attempt + 1);
                if (attempt == 0 && attemptUrls.Length > 1)
                {
                    await Task.Delay(200, cancellationToken);
                    continue;
                }
            }
        }

        // Nếu TomTom tạm nghẽn/rate-limit -> phục vụ tile dự phòng gần nhất để viền xanh/vàng/đỏ không bao giờ biến mất!
        if (!string.IsNullOrEmpty(staleCacheKey) &&
            tileCache.TryGet(staleCacheKey, out var staleTile) &&
            staleTile is not null)
        {
            Response.Headers.CacheControl = "public, max-age=30";
            return File(staleTile.Bytes, staleTile.ContentType);
        }

        return StatusCode(lastStatus);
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

    private sealed class IpWhoIsResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("latitude")]
        public double? Latitude { get; set; }

        [JsonPropertyName("longitude")]
        public double? Longitude { get; set; }

        [JsonPropertyName("city")]
        public string? City { get; set; }

        [JsonPropertyName("region")]
        public string? Region { get; set; }
    }

    private sealed class IpApiResponse
    {
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("lat")]
        public double? Lat { get; set; }

        [JsonPropertyName("lon")]
        public double? Lon { get; set; }

        [JsonPropertyName("city")]
        public string? City { get; set; }

        [JsonPropertyName("regionName")]
        public string? RegionName { get; set; }
    }
}
