using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Options;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

/// <summary>
/// Dịch vụ định tuyến miễn phí dùng OSRM public API + Caching 2 lớp:
/// - Lớp 1: RAM (RouteMemoryCache) có SizeLimit & tự động xóa theo TTL (Sliding/Absolute).
/// - Lớp 2: PostgreSQL (lưu bền vững trên bảng trips) để chỉ gọi OSRM 1 lần khi TripStarted hoặc khi lệch tuyến > 50m.
/// Tự động chuyển sang Fallback nội bộ nếu mất mạng/timeout.
/// </summary>
public class OsrmRoutingService(
    HttpClient httpClient,
    AppDbContext db,
    RouteMemoryCache memoryCache,
    IOptions<RoutingOptions> options,
    ILogger<OsrmRoutingService> logger) : IRoutingService
{
    private const double EarthRadiusMeters = 6_371_000.0;
    private const double DefaultUrbanSpeedKmh = 28.0;
    private const double RoadDetourFactor = 1.25;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public async Task<ComputedRouteResult> GetRouteAsync(
        IReadOnlyList<GeoCoordinate> waypoints,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        if (waypoints.Count < 2)
        {
            throw new ArgumentException("Cần ít nhất 2 tọa độ để tính tuyến đường.", nameof(waypoints));
        }

        var cacheKey = BuildWaypointsCacheKey(waypoints);
        CachedBaseRoute? baseRoute = null;
        bool fromMemory = false;

        if (!forceRefresh && memoryCache.TryGet<CachedBaseRoute>(cacheKey, out var cached) && cached is not null)
        {
            baseRoute = cached;
            fromMemory = true;
        }

        if (baseRoute is null)
        {
            baseRoute = await FetchFromOsrmOrFallbackAsync(waypoints, tripHint: null, cancellationToken);
            memoryCache.Set(cacheKey, baseRoute);
        }

        return await ApplySimulationTrafficAsync(baseRoute, fromMemoryCache: fromMemory, fromDatabaseCache: false, cancellationToken);
    }

    public async Task<ServiceResult<ComputedRouteResult>> GetOrCacheTripRouteAsync(
        int tripId,
        bool forceReroute = false,
        CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips
            .Include(t => t.Orders)
            .FirstOrDefaultAsync(t => t.Id == tripId, cancellationToken);

        if (trip is null)
        {
            return ServiceResult<ComputedRouteResult>.NotFound($"Không tìm thấy chuyến xe có mã {tripId} trong PostgreSQL.");
        }

        var tripCacheKey = BuildTripCacheKey(tripId);

        // Lớp 1: Kiểm tra RAM cache trước (tự xóa sau TTL, không tốn query DB hay gọi OSRM)
        if (!forceReroute &&
            memoryCache.TryGet<CachedBaseRoute>(tripCacheKey, out var memCached) &&
            memCached is not null)
        {
            var res = await ApplySimulationTrafficAsync(memCached, fromMemoryCache: true, fromDatabaseCache: false, cancellationToken);
            return ServiceResult<ComputedRouteResult>.Ok(res, "Lấy tuyến đường từ RAM cache.");
        }

        // Lớp 2: Kiểm tra cột cache bền vững trên bảng trips trong PostgreSQL
        if (!forceReroute &&
            !string.IsNullOrWhiteSpace(trip.CachedPolylineJson) &&
            trip.BaseDurationSeconds.HasValue &&
            trip.BaseDistanceMeters.HasValue)
        {
            var dbPolyline = DeserializePolyline(trip.CachedPolylineJson);
            if (dbPolyline.Count >= 2)
            {
                var dbCached = new CachedBaseRoute(
                    Polyline: dbPolyline,
                    TotalDistanceMeters: trip.BaseDistanceMeters.Value,
                    BaseDurationSeconds: trip.BaseDurationSeconds.Value,
                    Provider: trip.RouteProvider ?? "OSRM",
                    CachedAtUtc: trip.RouteCachedAtUtc ?? DateTimeOffset.UtcNow);

                // Nạp lại lên Lớp 1 RAM cache (có TTL tự xóa)
                memoryCache.Set(tripCacheKey, dbCached);

                var res = await ApplySimulationTrafficAsync(dbCached, fromMemoryCache: false, fromDatabaseCache: true, cancellationToken);
                return ServiceResult<ComputedRouteResult>.Ok(res, "Lấy tuyến đường từ PostgreSQL cache.");
            }
        }

        // Cache Miss hoặc lệch tuyến > 50m (forceReroute): Xây danh sách điểm dừng theo StopSequence và gọi OSRM 1 lần
        var waypoints = BuildTripWaypoints(trip);
        var freshRoute = await FetchFromOsrmOrFallbackAsync(waypoints, trip, cancellationToken);

        // Lưu bền vững vào Lớp 2 (PostgreSQL)
        trip.CachedPolylineJson = JsonSerializer.Serialize(freshRoute.Polyline, JsonOptions);
        trip.BaseDistanceMeters = Math.Round(freshRoute.TotalDistanceMeters, 1);
        trip.BaseDurationSeconds = freshRoute.BaseDurationSeconds;
        trip.RouteProvider = freshRoute.Provider;
        if (forceReroute && trip.RouteCachedAtUtc.HasValue)
        {
            trip.RouteRerouteCount += 1;
        }

        trip.RouteCachedAtUtc = freshRoute.CachedAtUtc;
        trip.PlannedDistanceKm = Math.Round((decimal)(freshRoute.TotalDistanceMeters / 1000.0), 2, MidpointRounding.AwayFromZero);
        trip.EtaSource = freshRoute.Provider == "OSRM"
            ? EtaCalculationSource.OsrmLive
            : EtaCalculationSource.OfflinePeakHourFallback;

        await db.SaveChangesAsync(cancellationToken);

        // Lưu vào Lớp 1 (RAM cache có giới hạn SizeLimit & tự xóa theo TTL)
        memoryCache.Set(tripCacheKey, freshRoute);

        var finalResult = await ApplySimulationTrafficAsync(freshRoute, fromMemoryCache: false, fromDatabaseCache: false, cancellationToken);
        return ServiceResult<ComputedRouteResult>.Ok(
            finalResult,
            forceReroute
                ? $"Đã định tuyến lại ({freshRoute.Provider}) và cập nhật cache cho chuyến {trip.TripCode}."
                : $"Đã lấy tuyến đường ({freshRoute.Provider}) và lưu cache cho chuyến {trip.TripCode}.");
    }

    public async Task<ServiceResult<ComputedRouteResult>> RerouteFromCurrentPositionAsync(
        int tripId,
        double currentLat,
        double currentLng,
        CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips
            .Include(t => t.Orders)
            .FirstOrDefaultAsync(t => t.Id == tripId, cancellationToken);

        if (trip is null)
        {
            return ServiceResult<ComputedRouteResult>.NotFound($"Không tìm thấy chuyến xe có mã {tripId} trong PostgreSQL.");
        }

        // Xây danh sách điểm từ vị trí GPS hiện tại -> các đơn chưa giao xong theo StopSequence -> (hoặc Destination)
        var waypoints = new List<GeoCoordinate>
        {
            new() { Lat = currentLat, Lng = currentLng, Label = "Vị trí hiện tại của xe" }
        };

        var remainingStops = trip.Orders
            .Where(o => o.Status is not (OrderStatus.Delivered or OrderStatus.Failed))
            .OrderBy(o => o.StopSequence ?? int.MaxValue)
            .ThenBy(o => o.Id)
            .ToList();

        if (remainingStops.Count > 0)
        {
            foreach (var stop in remainingStops)
            {
                waypoints.Add(new GeoCoordinate
                {
                    Lat = stop.DeliveryLat,
                    Lng = stop.DeliveryLng,
                    Label = stop.DeliveryAddress,
                    OrderId = stop.Id,
                    StopSequence = stop.StopSequence
                });
            }
        }
        else
        {
            waypoints.Add(new GeoCoordinate
            {
                Lat = trip.DestinationLat,
                Lng = trip.DestinationLng,
                Label = trip.DestinationAddress
            });
        }

        var freshRoute = await FetchFromOsrmOrFallbackAsync(waypoints, tripHint: null, cancellationToken);

        trip.CachedPolylineJson = JsonSerializer.Serialize(freshRoute.Polyline, JsonOptions);
        trip.BaseDistanceMeters = Math.Round(freshRoute.TotalDistanceMeters, 1);
        trip.BaseDurationSeconds = freshRoute.BaseDurationSeconds;
        trip.RouteProvider = freshRoute.Provider;
        trip.RouteCachedAtUtc = freshRoute.CachedAtUtc;
        trip.RouteRerouteCount += 1;
        trip.EtaSource = freshRoute.Provider == "OSRM"
            ? EtaCalculationSource.OsrmLive
            : EtaCalculationSource.OfflinePeakHourFallback;

        await db.SaveChangesAsync(cancellationToken);

        memoryCache.Set(BuildTripCacheKey(tripId), freshRoute);

        var finalResult = await ApplySimulationTrafficAsync(freshRoute, fromMemoryCache: false, fromDatabaseCache: false, cancellationToken);
        return ServiceResult<ComputedRouteResult>.Ok(
            finalResult,
            $"Xe lệch tuyến > 50m: đã tự động định tuyến lại ({freshRoute.Provider}) từ vị trí hiện tại.");
    }

    public void InvalidateTripMemoryCache(int tripId) => memoryCache.Remove(BuildTripCacheKey(tripId));

    public void ClearAllMemoryCache() => memoryCache.ClearAll();

    public async Task<SnappedPointDto> SnapToNearestRoadAsync(
        double lat,
        double lng,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var baseUrl = options.Value.OsrmBaseUrl.TrimEnd('/');
            var coord = string.Create(CultureInfo.InvariantCulture, $"{lng:F6},{lat:F6}");
            var url = $"{baseUrl}/nearest/v1/driving/{coord}?number=1";

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(2, options.Value.TimeoutSeconds)));

            using var response = await httpClient.GetAsync(url, timeoutCts.Token);
            if (response.IsSuccessStatusCode)
            {
                await using var stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token);
                var data = await JsonSerializer.DeserializeAsync<OsrmNearestApiResponse>(stream, JsonOptions, timeoutCts.Token);
                var wp = data?.Waypoints?.FirstOrDefault();

                if (string.Equals(data?.Code, "Ok", StringComparison.OrdinalIgnoreCase) &&
                    wp?.Location is { Count: >= 2 })
                {
                    return new SnappedPointDto
                    {
                        OriginalLat = Math.Round(lat, 6),
                        OriginalLng = Math.Round(lng, 6),
                        SnappedLat = Math.Round(wp.Location[1], 6),
                        SnappedLng = Math.Round(wp.Location[0], 6),
                        RoadName = string.IsNullOrWhiteSpace(wp.Name) ? "Đường nội đô" : wp.Name.Trim(),
                        OffsetMeters = Math.Round(wp.Distance, 1),
                        Provider = "OSRM"
                    };
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Không gọi được OSRM Nearest Service; giữ nguyên tọa độ gốc.");
        }

        return new SnappedPointDto
        {
            OriginalLat = Math.Round(lat, 6),
            OriginalLng = Math.Round(lng, 6),
            SnappedLat = Math.Round(lat, 6),
            SnappedLng = Math.Round(lng, 6),
            RoadName = "Vị trí hiện tại",
            OffsetMeters = 0,
            Provider = "Fallback"
        };
    }

    public double CalculateDistanceToPolylineMeters(double lat, double lng, IReadOnlyList<RoutePointDto> polyline)
    {
        if (polyline.Count == 0) return double.MaxValue;
        if (polyline.Count == 1) return HaversineMeters(lat, lng, polyline[0].Lat, polyline[0].Lng);

        double minMeters = double.MaxValue;
        for (int i = 0; i < polyline.Count - 1; i++)
        {
            var d = PointToSegmentDistanceMeters(
                lat, lng,
                polyline[i].Lat, polyline[i].Lng,
                polyline[i + 1].Lat, polyline[i + 1].Lng);

            if (d < minMeters)
            {
                minMeters = d;
            }
        }

        return minMeters;
    }

    private static List<GeoCoordinate> BuildTripWaypoints(Trip trip)
    {
        var waypoints = new List<GeoCoordinate>
        {
            new() { Lat = trip.OriginLat, Lng = trip.OriginLng, Label = trip.OriginAddress }
        };

        var orderedStops = trip.Orders
            .Where(o => o.Status != OrderStatus.Failed)
            .OrderBy(o => o.StopSequence ?? int.MaxValue)
            .ThenBy(o => o.Id)
            .ToList();

        if (orderedStops.Count > 0)
        {
            foreach (var order in orderedStops)
            {
                waypoints.Add(new GeoCoordinate
                {
                    Lat = order.DeliveryLat,
                    Lng = order.DeliveryLng,
                    Label = order.DeliveryAddress,
                    OrderId = order.Id,
                    StopSequence = order.StopSequence
                });
            }
        }
        else
        {
            waypoints.Add(new GeoCoordinate
            {
                Lat = trip.DestinationLat,
                Lng = trip.DestinationLng,
                Label = trip.DestinationAddress
            });
        }

        return waypoints;
    }

    private async Task<CachedBaseRoute> FetchFromOsrmOrFallbackAsync(
        IReadOnlyList<GeoCoordinate> waypoints,
        Trip? tripHint,
        CancellationToken cancellationToken)
    {
        try
        {
            var coordString = string.Join(";", waypoints.Select(w =>
                string.Create(CultureInfo.InvariantCulture, $"{w.Lng:F6},{w.Lat:F6}")));

            var baseUrl = options.Value.OsrmBaseUrl.TrimEnd('/');
            // Bật steps=true để lấy tên đường thật và phân loại Đường chính (Major Road) vs Đường nhánh/Hẻm
            var requestUrl = $"{baseUrl}/route/v1/driving/{coordString}?overview=full&geometries=geojson&steps=true";

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(2, options.Value.TimeoutSeconds)));

            using var response = await httpClient.GetAsync(requestUrl, timeoutCts.Token);
            if (response.IsSuccessStatusCode)
            {
                await using var stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token);
                var osrm = await JsonSerializer.DeserializeAsync<OsrmRouteApiResponse>(stream, JsonOptions, timeoutCts.Token);

                var bestRoute = osrm?.Routes?.FirstOrDefault();
                if (string.Equals(osrm?.Code, "Ok", StringComparison.OrdinalIgnoreCase) && bestRoute is not null)
                {
                    var polyline = ExtractAnnotatedPolylineFromSteps(bestRoute);
                    if (polyline.Count < 2 && bestRoute.Geometry?.Coordinates is { Count: >= 2 })
                    {
                        polyline = bestRoute.Geometry.Coordinates
                            .Where(c => c.Count >= 2)
                            .Select(c => new RoutePointDto { Lat = Math.Round(c[1], 6), Lng = Math.Round(c[0], 6), IsMajorRoad = true })
                            .ToList();
                    }

                    if (polyline.Count >= 2)
                    {
                        var distanceMeters = Math.Max(1.0, bestRoute.Distance);
                        var durationSeconds = Math.Max(60, (int)Math.Ceiling(bestRoute.Duration));

                        return new CachedBaseRoute(
                            Polyline: polyline,
                            TotalDistanceMeters: distanceMeters,
                            BaseDurationSeconds: durationSeconds,
                            Provider: "OSRM",
                            CachedAtUtc: DateTimeOffset.UtcNow);
                    }
                }
            }

            logger.LogWarning("OSRM phản hồi không hợp lệ (HTTP {StatusCode}). Chuyển sang Fallback nội bộ.", response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Không gọi được OSRM API (mất mạng hoặc timeout). Dùng Fallback nội bộ để đảm bảo ổn định.");
        }

        return BuildFallbackRoute(waypoints, tripHint);
    }

    private static CachedBaseRoute BuildFallbackRoute(IReadOnlyList<GeoCoordinate> waypoints, Trip? tripHint)
    {
        List<RoutePointDto> polyline;

        // Ưu tiên dùng polyline mẫu TP.HCM có sẵn nếu khớp 2 chuyến mẫu và chưa có nhiều điểm dừng tùy biến
        if (tripHint is not null && waypoints.Count <= 2)
        {
            var sample = HcmcRoutePolylines.GetPolylineForTrip(tripHint);
            polyline = sample.Count > 2 ? sample : InterpolateWaypoints(waypoints);
        }
        else
        {
            polyline = InterpolateWaypoints(waypoints);
        }

        double rawMeters = 0.0;
        for (int i = 0; i < polyline.Count - 1; i++)
        {
            rawMeters += HaversineMeters(polyline[i].Lat, polyline[i].Lng, polyline[i + 1].Lat, polyline[i + 1].Lng);
        }

        // Nếu polyline là đường chim bay nội suy -> nhân hệ số vòng vèo đường bộ 1.25
        var isInterpolated = polyline.Count <= waypoints.Count * 6;
        var estimatedRoadMeters = isInterpolated ? rawMeters * RoadDetourFactor : rawMeters;
        estimatedRoadMeters = Math.Max(100.0, estimatedRoadMeters);

        var speedMetersPerSecond = (DefaultUrbanSpeedKmh * 1000.0) / 3600.0;
        var baseDurationSeconds = Math.Max(60, (int)Math.Ceiling(estimatedRoadMeters / speedMetersPerSecond));

        return new CachedBaseRoute(
            Polyline: polyline,
            TotalDistanceMeters: Math.Round(estimatedRoadMeters, 1),
            BaseDurationSeconds: baseDurationSeconds,
            Provider: "Fallback",
            CachedAtUtc: DateTimeOffset.UtcNow);
    }

    private static List<RoutePointDto> InterpolateWaypoints(IReadOnlyList<GeoCoordinate> waypoints)
    {
        var points = new List<RoutePointDto>();
        for (int i = 0; i < waypoints.Count - 1; i++)
        {
            var a = waypoints[i];
            var b = waypoints[i + 1];
            const int subSteps = 5;

            for (int step = 0; step < subSteps; step++)
            {
                if (i > 0 && step == 0) continue;
                var t = step / (double)subSteps;
                points.Add(new RoutePointDto
                {
                    Lat = Math.Round(a.Lat + (b.Lat - a.Lat) * t, 6),
                    Lng = Math.Round(a.Lng + (b.Lng - a.Lng) * t, 6)
                });
            }
        }

        var last = waypoints[^1];
        points.Add(new RoutePointDto { Lat = Math.Round(last.Lat, 6), Lng = Math.Round(last.Lng, 6) });
        return points;
    }

    private async Task<ComputedRouteResult> ApplySimulationTrafficAsync(
        CachedBaseRoute baseRoute,
        bool fromMemoryCache,
        bool fromDatabaseCache,
        CancellationToken cancellationToken)
    {
        SimulationConfig? simConfig = null;
        List<CongestionZone> activeZones = [];

        try
        {
            simConfig = await db.SimulationConfigs
                .AsNoTracking()
                .OrderBy(x => x.Id)
                .FirstOrDefaultAsync(cancellationToken);

            activeZones = await db.CongestionZones
                .AsNoTracking()
                .Where(z => z.IsActive)
                .ToListAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không đọc được bảng SimulationConfig/CongestionZones từ PostgreSQL; giữ trạng thái thông thoáng mặc định.");
        }

        var isPeakHour = simConfig?.IsPeakHour ?? false;
        var peakSpeedMultiplier = isPeakHour && simConfig is not null && simConfig.PeakHourSpeedMultiplier > 0.1m
            ? (double)simConfig.PeakHourSpeedMultiplier
            : 1.0;

        var polyline = baseRoute.Polyline;
        var avgBaseSpeedMps = baseRoute.BaseDurationSeconds > 0
            ? Math.Max(2.0, baseRoute.TotalDistanceMeters / baseRoute.BaseDurationSeconds)
            : (DefaultUrbanSpeedKmh * 1000.0) / 3600.0;

        var rawSegments = new List<(int From, int To, string Level, string? ZoneName, string? RoadName, bool IsMajor, double DistM, double Secs)>();
        var hitZones = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Kiểm tra tuyến này có dữ liệu phân loại đường chính hay chưa (tương thích ngược cache cũ)
        var hasRoadMetadata = polyline.Any(p => p.IsMajorRoad || !string.IsNullOrWhiteSpace(p.RoadName));

        for (int i = 0; i < polyline.Count - 1; i++)
        {
            var p1 = polyline[i];
            var p2 = polyline[i + 1];
            var segDistM = HaversineMeters(p1.Lat, p1.Lng, p2.Lat, p2.Lng);
            var midLat = (p1.Lat + p2.Lat) / 2.0;
            var midLng = (p1.Lng + p2.Lng) / 2.0;
            var segIsMajor = !hasRoadMetadata || p1.IsMajorRoad || p2.IsMajorRoad;
            var segRoadName = !string.IsNullOrWhiteSpace(p1.RoadName) ? p1.RoadName : p2.RoadName;

            CongestionZone? matchedZone = null;
            foreach (var zone in activeZones)
            {
                var distToZone = HaversineMeters(midLat, midLng, zone.Latitude, zone.Longitude);
                if (distToZone <= zone.RadiusMeters)
                {
                    if (matchedZone is null || zone.Severity > matchedZone.Severity)
                    {
                        matchedZone = zone;
                    }
                }
            }

            string level;
            string? zoneName = null;
            // Mật độ đông (Giờ cao điểm) chỉ áp dụng cho các đoạn ĐƯỜNG CHÍNH, không áp dụng mù quáng vào hẻm/đường nhánh!
            double segSpeedMps = (isPeakHour && segIsMajor)
                ? avgBaseSpeedMps * peakSpeedMultiplier
                : avgBaseSpeedMps;

            if (matchedZone is not null)
            {
                zoneName = matchedZone.Name;
                hitZones.Add(matchedZone.Name);
                level = matchedZone.Severity == CongestionSeverity.Heavy ? "RED" : "ORANGE";

                var zoneSpeedKmh = Math.Max(5.0, matchedZone.CongestionSpeedKmh);
                var zoneSpeedMps = (zoneSpeedKmh * 1000.0) / 3600.0;
                segSpeedMps = Math.Min(segSpeedMps, zoneSpeedMps);
            }
            else if (isPeakHour && segIsMajor)
            {
                level = "ORANGE";
            }
            else
            {
                level = "GREEN";
            }

            var segSeconds = segDistM / Math.Max(1.39, segSpeedMps); // chặn dưới 5 km/h (~1.39 m/s)
            rawSegments.Add((i, i + 1, level, zoneName, segRoadName, segIsMajor, segDistM, segSeconds));
        }

        // Gộp các đoạn nhỏ liên tiếp cùng màu, cùng vùng nghẽn và cùng tên đường để payload trả về Frontend gọn
        var mergedSegments = new List<RouteSegmentTrafficDto>();
        foreach (var seg in rawSegments)
        {
            if (mergedSegments.Count > 0 &&
                mergedSegments[^1].TrafficLevel == seg.Level &&
                mergedSegments[^1].CongestionZoneName == seg.ZoneName &&
                mergedSegments[^1].RoadName == seg.RoadName &&
                mergedSegments[^1].IsMajorRoad == seg.IsMajor)
            {
                var last = mergedSegments[^1];
                last.ToIndex = seg.To;
                last.DistanceMeters = Math.Round(last.DistanceMeters + seg.DistM, 1);
                last.EstimatedSeconds += (int)Math.Round(seg.Secs);
            }
            else
            {
                mergedSegments.Add(new RouteSegmentTrafficDto
                {
                    FromIndex = seg.From,
                    ToIndex = seg.To,
                    TrafficLevel = seg.Level,
                    CongestionZoneName = seg.ZoneName,
                    RoadName = seg.RoadName,
                    IsMajorRoad = seg.IsMajor,
                    DistanceMeters = Math.Round(seg.DistM, 1),
                    EstimatedSeconds = (int)Math.Round(seg.Secs)
                });
            }
        }

        var rawTotalEffectiveSeconds = (int)Math.Ceiling(rawSegments.Sum(s => s.Secs));
        var effectiveDurationSeconds = Math.Max(baseRoute.BaseDurationSeconds, rawTotalEffectiveSeconds);
        var delaySeconds = Math.Max(0, effectiveDurationSeconds - baseRoute.BaseDurationSeconds);

        return new ComputedRouteResult
        {
            Polyline = polyline,
            TotalDistanceMeters = Math.Round(baseRoute.TotalDistanceMeters, 1),
            BaseDurationSeconds = baseRoute.BaseDurationSeconds,
            EffectiveDurationSeconds = effectiveDurationSeconds,
            DelaySeconds = delaySeconds,
            Provider = baseRoute.Provider,
            FromMemoryCache = fromMemoryCache,
            FromDatabaseCache = fromDatabaseCache,
            IsPeakHourApplied = isPeakHour,
            CachedAtUtc = baseRoute.CachedAtUtc,
            TrafficSegments = mergedSegments,
            ActiveCongestionZonesHit = hitZones.OrderBy(x => x).ToList()
        };
    }

    private static List<RoutePointDto> DeserializePolyline(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<RoutePointDto>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static string BuildTripCacheKey(int tripId) => $"route:trip:{tripId}";

    private static string BuildWaypointsCacheKey(IReadOnlyList<GeoCoordinate> waypoints)
    {
        var parts = waypoints.Select(w =>
            string.Create(CultureInfo.InvariantCulture, $"{Math.Round(w.Lat, 4):F4},{Math.Round(w.Lng, 4):F4}"));
        return "route:wp:" + string.Join("|", parts);
    }

    private static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
    {
        static double ToRad(double deg) => deg * Math.PI / 180.0;

        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusMeters * c;
    }

    private static double PointToSegmentDistanceMeters(
        double pLat, double pLng,
        double aLat, double aLng,
        double bLat, double bLng)
    {
        // Chiếu phẳng cục bộ (chính xác cao ở cự ly đô thị < 50km)
        var refLatRad = ((aLat + bLat) * 0.5) * Math.PI / 180.0;
        var metersPerDegLat = 111_132.0;
        var metersPerDegLng = 111_320.0 * Math.Cos(refLatRad);

        var px = (pLng - aLng) * metersPerDegLng;
        var py = (pLat - aLat) * metersPerDegLat;
        var bx = (bLng - aLng) * metersPerDegLng;
        var by = (bLat - aLat) * metersPerDegLat;

        var segLenSq = bx * bx + by * by;
        if (segLenSq < 1e-6)
        {
            return Math.Sqrt(px * px + py * py);
        }

        var t = Math.Clamp((px * bx + py * by) / segLenSq, 0.0, 1.0);
        var projX = t * bx;
        var projY = t * by;

        var dx = px - projX;
        var dy = py - projY;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private sealed record CachedBaseRoute(
        List<RoutePointDto> Polyline,
        double TotalDistanceMeters,
        int BaseDurationSeconds,
        string Provider,
        DateTimeOffset CachedAtUtc);

    private sealed class OsrmRouteApiResponse
    {
        [JsonPropertyName("code")]
        public string? Code { get; set; }

        [JsonPropertyName("routes")]
        public List<OsrmRouteItem>? Routes { get; set; }
    }

    private static readonly string[] MajorRoadKeywords =
    [
        "xa lộ", "đại lộ", "quốc lộ", "cao tốc", "vành đai",
        "điện biên phủ", "mai chí thọ", "võ nguyên giáp", "phạm văn đồng",
        "cộng hòa", "trường chinh", "cách mạng tháng", "lê văn việt",
        "nguyễn ảnh thủ", "nguyễn thị định", "võ văn kiệt", "nguyễn văn linh",
        "nguyễn hữu thọ", "lê lợi", "nguyễn huệ", "hai bà trưng", "nam kỳ khởi nghĩa",
        "xô viết nghệ tĩnh", "đinh bộ lĩnh", "kha vạn cân", "tô ký", "quang trung",
        "phan văn trị", "hồng bàng", "kinh dương vương", "3 tháng 2", "ba tháng hai",
        "lý thường kiệt", "hoàng văn thụ", "nguyễn thị minh khai", "võ thị sáu",
        "đồng văn cống", "nguyễn duy trinh", "đỗ xuân hợp", "võ văn ngân", "lê văn khương",
        "hà huy giáp", "nguyễn oanh", "bạch đằng", "lê duẩn", "pasteur", "tôn đức thắng",
        "nguyễn tất thành", "huỳnh tấn phát", "trần hưng đạo", "an dương vương", "âu cơ", "lũy bán bích"
    ];

    private static List<RoutePointDto> ExtractAnnotatedPolylineFromSteps(OsrmRouteItem route)
    {
        var result = new List<RoutePointDto>();
        if (route.Legs is null || route.Legs.Count == 0) return result;

        foreach (var leg in route.Legs)
        {
            if (leg.Steps is null) continue;
            foreach (var step in leg.Steps)
            {
                var coords = step.Geometry?.Coordinates;
                if (coords is null || coords.Count == 0) continue;

                var roadName = !string.IsNullOrWhiteSpace(step.Name)
                    ? step.Name.Trim()
                    : (!string.IsNullOrWhiteSpace(step.Ref) ? step.Ref.Trim() : null);

                var isMajor = ClassifyStepAsMajorRoad(step, roadName);

                foreach (var c in coords)
                {
                    if (c.Count < 2) continue;
                    var lat = Math.Round(c[1], 6);
                    var lng = Math.Round(c[0], 6);

                    // Bỏ điểm trùng sát ranh giữa 2 step liền kề
                    if (result.Count > 0 &&
                        Math.Abs(result[^1].Lat - lat) < 1e-6 &&
                        Math.Abs(result[^1].Lng - lng) < 1e-6)
                    {
                        if (isMajor) result[^1].IsMajorRoad = true;
                        if (string.IsNullOrWhiteSpace(result[^1].RoadName) && !string.IsNullOrWhiteSpace(roadName))
                        {
                            result[^1].RoadName = roadName;
                        }
                        continue;
                    }

                    result.Add(new RoutePointDto
                    {
                        Lat = lat,
                        Lng = lng,
                        RoadName = roadName,
                        IsMajorRoad = isMajor
                    });
                }
            }
        }

        return result;
    }

    private static bool ClassifyStepAsMajorRoad(OsrmRouteStep step, string? roadName)
    {
        // 1. Có mã hiệu Quốc lộ / Cao tốc / Tỉnh lộ (VD: QL1A, QL13, QL22, CT01) -> chắc chắn đường chính
        if (!string.IsNullOrWhiteSpace(step.Ref))
        {
            return true;
        }

        var lower = roadName?.ToLowerInvariant() ?? string.Empty;

        // 2. Đường hẻm / đường nội bộ khu dân cư -> KHÔNG phải đường chính
        if (lower.StartsWith("hẻm ") || lower.StartsWith("ngõ ") || lower.StartsWith("đường số ") || lower.StartsWith("khu "))
        {
            return false;
        }

        // 3. Trùng tên trục đường chính lớn tại TP.HCM
        if (!string.IsNullOrWhiteSpace(lower) && MajorRoadKeywords.Any(k => lower.Contains(k, StringComparison.Ordinal)))
        {
            return true;
        }

        // 4. Suy luận theo tốc độ thiết kế của OSRM (đường trục lớn có tốc độ thiết kế >= 30 km/h và đoạn dài >= 180m)
        if (step.Distance >= 180.0 && step.Duration > 0.1)
        {
            var impliedSpeedKmh = (step.Distance / step.Duration) * 3.6;
            if (impliedSpeedKmh >= 30.0)
            {
                return true;
            }
        }

        return false;
    }

    private sealed class OsrmRouteItem
    {
        [JsonPropertyName("distance")]
        public double Distance { get; set; }

        [JsonPropertyName("duration")]
        public double Duration { get; set; }

        [JsonPropertyName("geometry")]
        public OsrmGeoJsonGeometry? Geometry { get; set; }

        [JsonPropertyName("legs")]
        public List<OsrmRouteLeg>? Legs { get; set; }
    }

    private sealed class OsrmRouteLeg
    {
        [JsonPropertyName("steps")]
        public List<OsrmRouteStep>? Steps { get; set; }
    }

    private sealed class OsrmRouteStep
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("ref")]
        public string? Ref { get; set; }

        [JsonPropertyName("distance")]
        public double Distance { get; set; }

        [JsonPropertyName("duration")]
        public double Duration { get; set; }

        [JsonPropertyName("geometry")]
        public OsrmGeoJsonGeometry? Geometry { get; set; }
    }

    private sealed class OsrmGeoJsonGeometry
    {
        [JsonPropertyName("coordinates")]
        public List<List<double>>? Coordinates { get; set; }
    }

    private sealed class OsrmNearestApiResponse
    {
        [JsonPropertyName("code")]
        public string? Code { get; set; }

        [JsonPropertyName("waypoints")]
        public List<OsrmNearestWaypoint>? Waypoints { get; set; }
    }

    private sealed class OsrmNearestWaypoint
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("distance")]
        public double Distance { get; set; }

        [JsonPropertyName("location")]
        public List<double>? Location { get; set; }
    }
}
