(() => {
  const VN_TIME_ZONE = "Asia/Ho_Chi_Minh";

  const state = {
    // Vị trí Kho mặc định (tự cập nhật bằng Geolocation thật của máy nếu người dùng cho phép)
    depotLat: 10.8018,
    depotLng: 106.7147,
    depotAddress: "Kho Tổng Nguyên Liệu Cà Phê",
    usingRealGpsDepot: false,
    pinningDestinationMode: false,
    isResetting: false,

    fleet: [],
    selectedDriverId: null,
    myRoute: null,
    myLiveState: null,
    isPeakHour: false,
    isJamAheadActive: false,
    congestionZones: [],
    mapStyle: "osm_liberty",
    tomtomEnabled: false,
    tomtomTrafficOverlayOn: false,
    previewRouteData: null,

    // Mock GPS chạy độc lập theo từng chuyến đang chạy (để khi đổi tài khoản sang tài xế khác, xe cũ VẪN tiếp tục chạy trên map!)
    activeSimulators: new Map(), // tripId -> { timer, polyline, idx, subProgress, multiplier, driverId }
    mockMultiplier: 1 // Mặc định 1x sát thời gian thực ngay khi vừa bắt đầu chạy
  };

  // ================= DOM =================
  const el = {
    signalrPill: document.getElementById("signalrPill"),
    signalrText: document.getElementById("signalrText"),
    btnUseMyLocation: document.getElementById("btnUseMyLocation"),
    btnResetAllFleet: document.getElementById("btnResetAllFleet"),
    driverSelect: document.getElementById("driverSelect"),
    globalAlert: document.getElementById("globalAlert"),
    toastContainer: document.getElementById("toastContainer"),

    bannerContext: document.getElementById("bannerContext"),
    etaHeadline: document.getElementById("etaHeadline"),
    btnPreviewRoute: document.getElementById("btnPreviewRoute"),
    btnStartDelivery: document.getElementById("btnStartDelivery"),
    trafficBadge: document.getElementById("trafficBadge"),
    trafficBadgeText: document.getElementById("trafficBadgeText"),
    advisoryBanner: document.getElementById("advisoryBanner"),
    advisoryText: document.getElementById("advisoryText"),
    progressWrap: document.getElementById("progressWrap"),
    subRemainingKm: document.getElementById("subRemainingKm"),
    subSpeed: document.getElementById("subSpeed"),
    subLastTime: document.getElementById("subLastTime"),

    mapLoadingBadge: document.getElementById("mapLoadingBadge"),
    mapLoadingText: document.getElementById("mapLoadingText"),
    btnRefreshTrafficMap: document.getElementById("btnRefreshTrafficMap"),
    btnFitAll: document.getElementById("btnFitAll"),
    btnFocusMine: document.getElementById("btnFocusMine"),
    btnToggleMapStyle: document.getElementById("btnToggleMapStyle"),
    mapStyleDropdown: document.getElementById("mapStyleDropdown"),
    tomtomKeyBadge: document.getElementById("tomtomKeyBadge"),
    chkTomTomTrafficOverlay: document.getElementById("chkTomTomTrafficOverlay"),
    btnTogglePoiLayer: document.getElementById("btnTogglePoiLayer"),
    btnPinDestination: document.getElementById("btnPinDestination"),
    btnShowAllRoutes: document.getElementById("btnShowAllRoutes"),

    demoBar: document.getElementById("demoBar"),
    btnMockToggle: document.getElementById("btnMockToggle"),
    btnTrafficCarsToggle: document.getElementById("btnTrafficCarsToggle"),
    btnJamAhead: document.getElementById("btnJamAhead"),
    btnPeakToggle: document.getElementById("btnPeakToggle"),
    btnResetTrip: document.getElementById("btnResetTrip"),

    depotCoordChip: document.getElementById("depotCoordChip"),
    depotAddressInput: document.getElementById("depotAddressInput"),
    btnSearchDepotAddress: document.getElementById("btnSearchDepotAddress"),
    fleetList: document.getElementById("fleetList"),
    myOrdersCount: document.getElementById("myOrdersCount"),
    myOrdersList: document.getElementById("myOrdersList"),
    branchPushSelect: document.getElementById("branchPushSelect"),
    cargoInput: document.getElementById("cargoInput"),
    btnPushOrder: document.getElementById("btnPushOrder")
  };

  // ================= LEAFLET MAP + TOMTOM / OPENFREEMAP VECTOR OSM =================
  const mapCardEl = document.querySelector(".map-card");
  const MAP_STYLE_STORAGE_KEY = "cafefleet_map_style_v1";
  const DEPOT_STORAGE_KEY = "cafefleet_custom_depot_v1";

  // Đọc ngay tọa độ Kho / vị trí hiện tại đã lưu TRƯỚC khi dựng bản đồ để tải đúng 1 lần duy nhất tại đúng vị trí (không giựt zoom 12->13->14!)
  let hadSavedDepotAtBoot = false;
  try {
    const rawSavedDepot = localStorage.getItem(DEPOT_STORAGE_KEY);
    if (rawSavedDepot) {
      const parsed = JSON.parse(rawSavedDepot);
      if (typeof parsed?.lat === "number" && typeof parsed?.lng === "number") {
        state.depotLat = parsed.lat;
        state.depotLng = parsed.lng;
        state.usingRealGpsDepot = !!parsed.isRealGps;
        state.depotAddress = `Kho (${parsed.label || "Đã lưu"}: ${parsed.lat.toFixed(4)}, ${parsed.lng.toFixed(4)})`;
        if (el.depotCoordChip) el.depotCoordChip.textContent = parsed.isRealGps ? "Kho: GPS thật" : "Kho: Đã lưu";
        hadSavedDepotAtBoot = true;
      }
    }
  } catch {
    // ignore storage errors
  }

  const map = L.map("map", {
    zoomControl: true,
    preferCanvas: true
  }).setView([state.depotLat, state.depotLng], 15);

  // Tự động co giãn & nạp đầy đủ 100% tile toàn khung ngay khi layout ổn định hoặc đóng màn hình đăng nhập
  const mapContainerEl = document.getElementById("map");
  if (typeof ResizeObserver !== "undefined" && mapContainerEl) {
    let resizeRaf = null;
    const ro = new ResizeObserver(() => {
      if (resizeRaf) cancelAnimationFrame(resizeRaf);
      resizeRaf = requestAnimationFrame(() => {
        map.invalidateSize({ animate: false });
        activeBaseLayer?.getMaplibreMap?.()?.resize();
      });
    });
    ro.observe(mapContainerEl);
  }

  // Pane riêng (zIndex 260: nằm TRÊN mọi nền bản đồ kể cả OSM Vector 200, và DƯỚI tuyến đường 400 / icon xe 600)
  // giúp lớp kẹt xe thật TomTom hiển thị rõ nét trên TẤT CẢ 8 loại bản đồ!
  map.createPane("trafficOverlayPane");
  const trafficOverlayPaneEl = map.getPane("trafficOverlayPane");
  if (trafficOverlayPaneEl) {
    trafficOverlayPaneEl.style.zIndex = "260";
    trafficOverlayPaneEl.style.pointerEvents = "none";
  }

  const esriStreetLayer = L.tileLayer(
    "https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}",
    {
      maxZoom: 19,
      keepBuffer: 4,
      updateWhenIdle: false,
      attribution: "Tiles &copy; Esri &mdash; OpenStreetMap"
    }
  );

  const osmRasterLayer = L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
    maxZoom: 19,
    keepBuffer: 4,
    updateWhenIdle: false,
    attribution: "&copy; OpenStreetMap contributors"
  });

  // Lớp phủ Lưu lượng giao thông thật của TomTom (512px HiDPI) phủ trực tiếp lên các nền bản đồ OSM/Esri!
  const tomtomTrafficFlowLayer = L.tileLayer("/api/map-proxy/tomtom/traffic/{z}/{x}/{y}.png?v=3", {
    pane: "trafficOverlayPane",
    tileSize: 512,
    zoomOffset: -1,
    minZoom: 1,
    maxZoom: 20,
    keepBuffer: 2,
    updateWhenZooming: false,
    updateWhenIdle: true,
    opacity: 0.85,
    attribution: "&copy; TomTom Traffic"
  });

  // Các giao diện bản đồ OpenStreetMap (đầy đủ địa điểm Việt Nam) & Esri — kết hợp dữ liệu lưu lượng TomTom
  const MAP_STYLES = [
    {
      id: "osm_liberty",
      label: "🎨 OSM Hiện đại",
      type: "vector",
      url: "https://tiles.openfreemap.org/styles/liberty",
      dark: false,
      enhancedOsm: false
    },
    {
      id: "osm_full_poi",
      label: "🇻🇳 OSM Chi tiết VN",
      type: "raster",
      layer: osmRasterLayer,
      dark: false,
      enhancedOsm: true
    },
    {
      id: "osm_positron",
      label: "✨ OSM Tối giản",
      type: "vector",
      url: "https://tiles.openfreemap.org/styles/positron",
      dark: false,
      enhancedOsm: false
    },
    {
      id: "osm_bright",
      label: "☀️ OSM Sắc nét",
      type: "vector",
      url: "https://tiles.openfreemap.org/styles/bright",
      dark: false,
      enhancedOsm: false
    },
    {
      id: "osm_dark",
      label: "🌙 OSM Ban đêm",
      type: "vector",
      url: "https://tiles.openfreemap.org/styles/dark",
      dark: true,
      enhancedOsm: false
    },
    {
      id: "esri",
      label: "🗺️ Esri Đường phố",
      type: "raster",
      layer: esriStreetLayer,
      dark: false,
      enhancedOsm: false
    }
  ];

  // Tăng mật độ hiển thị Siêu thị, Bệnh viện, Trường học & ưu tiên tên tiếng Việt ngay trên nền Vector OSM
  function enhanceVectorPoiVisibility(glMap) {
    try {
      const style = glMap.getStyle();
      if (!style?.layers) return;

      for (const layer of style.layers) {
        const srcLayer = layer["source-layer"] || "";
        const idLower = (layer.id || "").toLowerCase();

        // 1. Hạ minzoom của các lớp POI (bệnh viện, trường học, siêu thị, điểm công cộng) để hiện sớm & đầy đủ hơn
        if (srcLayer === "poi" || idLower.includes("poi")) {
          const curMin = typeof layer.minzoom === "number" ? layer.minzoom : 14;
          const boostedMin = Math.max(11.5, Math.min(curMin, 12.8));
          try {
            glMap.setLayerZoomRange(layer.id, boostedMin, 24);
          } catch {
            // ignore unsupported zoom range
          }
          if (layer.type === "symbol") {
            try {
              glMap.setLayoutProperty(layer.id, "text-padding", 1);
              glMap.setLayoutProperty(layer.id, "icon-padding", 1);
            } catch {
              // ignore
            }
          }
        }

        // 2. Ưu tiên hiển thị tên tiếng Việt (name:vi) cho đường, quận/huyện và địa điểm tại Việt Nam
        if (
          layer.type === "symbol" &&
          (srcLayer === "poi" || srcLayer === "place" || srcLayer === "transportation_name")
        ) {
          const textField = layer.layout?.["text-field"];
          if (textField && JSON.stringify(textField).includes("name")) {
            try {
              glMap.setLayoutProperty(layer.id, "text-field", [
                "coalesce",
                ["get", "name:vi"],
                ["get", "name"],
                ["get", "name:latin"]
              ]);
            } catch {
              // ignore
            }
          }
        }
      }
    } catch (err) {
      console.warn("Enhance vector POI warning:", err);
    }
  }

  let activeBaseLayer = null;
  const depotLayer = L.layerGroup().addTo(map);
  const vietnamPoiLayer = L.layerGroup().addTo(map);
  const allOtherRoutesLayer = L.layerGroup().addTo(map);
  const myRouteLayer = L.layerGroup().addTo(map);
  const myStopsLayer = L.layerGroup().addTo(map);
  const jamZoneLayer = L.layerGroup().addTo(map);
  const ambientTrafficLayer = L.layerGroup().addTo(map);
  // Trên Web Quản lý kho: MẶC ĐỊNH BẬT xem đồng thời tuyến đường của cả 3–4 xe tải đang chạy!
  let showAllDriverRoutes = true;
  let showTrafficCars = true;
  let showVietnamPois = false;
  let poiFetchTimer = null;
  let poiAbortCtrl = null;
  const poiBboxCache = new Map(); // bboxKey -> array of POIs
  const fleetMarkers = new Map(); // driverId -> L.Marker
  const markerAnimations = new Map(); // driverId -> requestAnimationFrame id
  const trafficCarsByTrip = new Map(); // tripId -> Array<TrafficCar>
  let trafficAnimTimer = null;
  const CAR_ICONS = ["🚗", "🚕", "🚙"];

  function canUseMapLibreVector() {
    try {
      if (typeof L.maplibreGL !== "function" || typeof maplibregl === "undefined") return false;
      const canvas = document.createElement("canvas");
      return !!(canvas.getContext("webgl2") || canvas.getContext("webgl"));
    } catch {
      return false;
    }
  }

  function setMapLoading(visible, message = "Đang tải tuyến đường & ước tính thời gian...") {
    if (!el.mapLoadingBadge) return;
    if (el.mapLoadingText) el.mapLoadingText.textContent = message;
    el.mapLoadingBadge.classList.toggle("hidden", !visible);
  }

  function setTomTomTrafficOverlay(enabled, { silent = false } = {}) {
    if (enabled && !state.tomtomEnabled) {
      if (el.chkTomTomTrafficOverlay) el.chkTomTomTrafficOverlay.checked = false;
      if (!silent) {
        showToast("Hãy dán TomTomApiKey vào appsettings.json rồi chạy lại để bật lớp kẹt xe thật!", "warn");
      }
      return;
    }

    state.tomtomTrafficOverlayOn = !!enabled;
    if (el.chkTomTomTrafficOverlay) el.chkTomTomTrafficOverlay.checked = state.tomtomTrafficOverlayOn;

    if (state.tomtomTrafficOverlayOn) {
      if (!map.hasLayer(tomtomTrafficFlowLayer)) tomtomTrafficFlowLayer.addTo(map);
      if (!silent) showToast("🚦 Đã bật lớp tình trạng lưu lượng giao thông thực tế!", "info");
    } else if (map.hasLayer(tomtomTrafficFlowLayer)) {
      map.removeLayer(tomtomTrafficFlowLayer);
      if (!silent) showToast("Đã tắt lớp lưu lượng giao thông phủ trên bản đồ.", "info");
    }
  }

  async function loadMapProviderConfig() {
    try {
      const res = await apiFetch("/api/map-proxy/config");
      state.tomtomEnabled = !!res?.data?.tomtomEnabled;
    } catch {
      state.tomtomEnabled = false;
    }

    const badgeText = state.tomtomEnabled ? "Sẵn sàng" : "Chưa dán Key";
    if (el.tomtomKeyBadge) {
      el.tomtomKeyBadge.textContent = badgeText;
      el.tomtomKeyBadge.classList.toggle("ready", state.tomtomEnabled);
    }
  }

  function applyMapStyle(styleId, { save = true, silent = false, redrawRoutes = true } = {}) {
    let target = MAP_STYLES.find((s) => s.id === styleId) || MAP_STYLES[0];

    if (target.type === "vector" && !canUseMapLibreVector()) {
      target = MAP_STYLES.find((s) => s.id === "esri");
    }

    if (activeBaseLayer) {
      try {
        map.removeLayer(activeBaseLayer);
      } catch {
        // ignore cleanup errors
      }
      activeBaseLayer = null;
    }

    if (target.type === "vector") {
      try {
        const glLayer = L.maplibreGL({
          style: target.url,
          pane: "tilePane",
          attribution: "&copy; OpenFreeMap &copy; OpenStreetMap contributors"
        });
        glLayer.addTo(map);
        activeBaseLayer = glLayer;

        // Dự phòng tự động chuyển sang Esri nếu máy không tải được Vector tiles
        const glMap = glLayer.getMaplibreMap?.();
        if (glMap) {
          glMap.once("style.load", () => enhanceVectorPoiVisibility(glMap));
          if (glMap.isStyleLoaded?.()) {
            enhanceVectorPoiVisibility(glMap);
          }

          let vecErrCount = 0;
          glMap.on("error", () => {
            vecErrCount += 1;
            if (vecErrCount >= 4 && state.mapStyle === target.id) {
              applyMapStyle("esri", { save: false, silent: true });
              showToast("🗺️ Đã chuyển sang nền Esri do OpenFreeMap phản hồi chậm.", "warn");
            }
          });
        }
      } catch {
        target = MAP_STYLES.find((s) => s.id === "esri");
        esriStreetLayer.addTo(map);
        activeBaseLayer = esriStreetLayer;
      }
    } else {
      target.layer.addTo(map);
      activeBaseLayer = target.layer;
    }

    state.mapStyle = target.id;
    if (el.btnToggleMapStyle) {
      el.btnToggleMapStyle.textContent = `${target.label} ▾`;
    }
    if (el.mapStyleDropdown) {
      el.mapStyleDropdown.querySelectorAll(".map-style-option").forEach((btn) => {
        btn.classList.toggle("active", btn.dataset.mapStyle === target.id);
      });
    }
    if (mapCardEl) {
      mapCardEl.classList.toggle("map-dark-mode", !!target.dark);
      mapCardEl.classList.toggle("map-osm-enhanced", !!target.enhancedOsm);
    }

    // Vẽ lại tuyến đường để viền casing (trắng/tối) hợp tông với nền sáng hoặc tối
    if (redrawRoutes) {
      if (state.myRoute) {
        renderMyRouteAndStops();
      }
      if (showAllDriverRoutes) {
        renderAllActiveDriverRoutesOverlay();
      }
    }

    if (save) {
      try {
        localStorage.setItem(MAP_STYLE_STORAGE_KEY, target.id);
      } catch {
        // ignore
      }
    }
    if (!silent) {
      showToast(`Đã đổi giao diện bản đồ sang ${target.label}`, "info");
    }
  }

  // Tự động chuyển sang OSM Raster nếu mạng chặn tile Esri
  let esriErrorCount = 0;
  esriStreetLayer.on("tileerror", () => {
    esriErrorCount += 1;
    if (esriErrorCount >= 6 && state.mapStyle === "esri") {
      esriErrorCount = 0;
      map.removeLayer(esriStreetLayer);
      osmRasterLayer.addTo(map);
      activeBaseLayer = osmRasterLayer;
      state.mapStyle = "osm_raster";
      el.btnToggleMapStyle.textContent = "🗺️ OSM Gốc";
      showToast("🗺️ Esri chậm phản hồi — đã tự chuyển sang OpenStreetMap!", "warn");
    }
  });

  // ================= ĐỘNG CƠ GIẢ LẬP XE CON LƯU THÔNG & ÙN TẮC TRÊN ĐƯỜNG =================

  function buildPolylineMetrics(polyline) {
    const cum = [0];
    for (let i = 0; i < polyline.length - 1; i++) {
      const d = haversineMeters(polyline[i].lat, polyline[i].lng, polyline[i + 1].lat, polyline[i + 1].lng);
      cum.push(cum[i] + Math.max(0.5, d));
    }
    return { cum, total: cum[cum.length - 1] };
  }

  function samplePointAtDistance(polyline, cum, targetDistM, laneOffsetMeters = 0) {
    const total = cum[cum.length - 1];
    const clamped = Math.max(0, Math.min(total, targetDistM));
    let lo = 0;
    let hi = cum.length - 2;
    while (lo < hi) {
      const mid = (lo + hi) >> 1;
      if (cum[mid + 1] < clamped) lo = mid + 1;
      else hi = mid;
    }
    const segLen = Math.max(0.5, cum[lo + 1] - cum[lo]);
    const t = Math.max(0, Math.min(1, (clamped - cum[lo]) / segLen));
    const a = polyline[lo];
    const b = polyline[lo + 1];
    let lat = a.lat + (b.lat - a.lat) * t;
    let lng = a.lng + (b.lng - a.lng) * t;

    // Lệch làn nhỏ (~5m) cho xe đi ngược chiều nhìn thật và không đè lên icon xe tải
    if (laneOffsetMeters !== 0) {
      const dLat = b.lat - a.lat;
      const dLng = b.lng - a.lng;
      const norm = Math.hypot(dLat, dLng) || 1;
      const perpLat = -dLng / norm;
      const perpLng = dLat / norm;
      lat += perpLat * (laneOffsetMeters / 111132);
      lng += perpLng * (laneOffsetMeters / (111320 * Math.cos((lat * Math.PI) / 180)));
    }

    return { lat, lng, isMajorRoad: !!(a.isMajorRoad || b.isMajorRoad) };
  }

  function clearTrafficCarsForTrip(tripId) {
    const cars = trafficCarsByTrip.get(tripId);
    if (!cars) return;
    cars.forEach((c) => {
      if (c.marker) ambientTrafficLayer.removeLayer(c.marker);
    });
    trafficCarsByTrip.delete(tripId);
    if (trafficCarsByTrip.size === 0 && trafficAnimTimer) {
      clearInterval(trafficAnimTimer);
      trafficAnimTimer = null;
    }
  }

  function clearAllTrafficCars() {
    for (const tripId of Array.from(trafficCarsByTrip.keys())) {
      clearTrafficCarsForTrip(tripId);
    }
    ambientTrafficLayer.clearLayers();
  }

  function syncTrafficCarsForTrip(tripId, polyline) {
    clearTrafficCarsForTrip(tripId);
    if (!showTrafficCars || !Array.isArray(polyline) || polyline.length < 2) return;

    const metrics = buildPolylineMetrics(polyline);
    if (metrics.total < 120) return;

    const cars = [];
    const normalCount = Math.max(5, Math.min(12, Math.round(metrics.total / 480)));

    // 1. Xe con lưu thông bình thường dọc tuyến (cả cùng chiều phía trước và ngược chiều)
    for (let i = 0; i < normalCount; i++) {
      const ratio = (i + 0.65) / (normalCount + 0.5);
      const dir = i % 3 === 0 ? -1 : 1; // ~67% cùng chiều, ~33% ngược chiều
      const emoji = CAR_ICONS[i % CAR_ICONS.length];
      const baseSpeedKmh = 23 + ((i * 5) % 14); // 23 - 36 km/h
      // Thỉnh thoảng 1-2 xe phía trước chạy hơi chậm (13-16 km/h) tạo cảm giác đông xe tự nhiên theo giai đoạn
      const naturalSlow = dir === 1 && i === Math.floor(normalCount / 2);

      const car = {
        tripId,
        polyline,
        cum: metrics.cum,
        totalLenM: metrics.total,
        distM: metrics.total * ratio,
        dir,
        emoji,
        baseSpeedKmh: naturalSlow ? 14 : baseSpeedKmh,
        currentSpeedKmh: naturalSlow ? 14 : baseSpeedKmh,
        isJamCar: false,
        visualState: naturalSlow ? "slow" : "flowing",
        marker: null
      };

      const pos = samplePointAtDistance(polyline, metrics.cum, car.distM, dir < 0 ? 6 : 0);
      car.marker = createTrafficCarMarker(pos.lat, pos.lng, car);
      cars.push(car);
    }

    // 2. Nếu có vùng kẹt xe đang BẬT (VD: DEMO_AHEAD) -> tạo ngay cụm 5 xe con nối đuôi kẹt cứng tại đúng vùng đó!
    const activeZones = state.congestionZones.filter((z) => z.isActive);
    if (activeZones.length > 0) {
      const sampleStep = Math.max(60, metrics.total / 60);
      let jamAnchorDist = null;
      for (let d = sampleStep; d < metrics.total - sampleStep; d += sampleStep) {
        const pt = samplePointAtDistance(polyline, metrics.cum, d, 0);
        if (activeZones.some((z) => haversineMeters(pt.lat, pt.lng, z.latitude, z.longitude) <= (z.radiusMeters || 600))) {
          jamAnchorDist = d;
          break;
        }
      }

      if (jamAnchorDist !== null) {
        for (let k = 0; k < 5; k++) {
          const jamDist = Math.min(metrics.total - 40, jamAnchorDist + k * 42);
          const car = {
            tripId,
            polyline,
            cum: metrics.cum,
            totalLenM: metrics.total,
            distM: jamDist,
            dir: 1,
            emoji: CAR_ICONS[(k + 1) % CAR_ICONS.length],
            baseSpeedKmh: 7.0,
            currentSpeedKmh: 6.5,
            isJamCar: true,
            visualState: "jammed",
            marker: null
          };
          const pos = samplePointAtDistance(polyline, metrics.cum, car.distM, (k % 2 === 0 ? -2.5 : 2.5));
          car.marker = createTrafficCarMarker(pos.lat, pos.lng, car);
          cars.push(car);
        }
      }
    }

    trafficCarsByTrip.set(tripId, cars);
    ensureTrafficAnimationLoop();
  }

  function createTrafficCarMarker(lat, lng, car) {
    const cls = car.visualState === "jammed" ? "jammed" : car.visualState === "slow" ? "slow" : "";
    const icon = L.divIcon({
      className: "",
      html: `<div class="traffic-car-marker ${cls}">${car.emoji}</div>`,
      iconSize: [24, 24],
      iconAnchor: [12, 12]
    });
    const m = L.marker([lat, lng], { icon, zIndexOffset: 240 })
      .bindTooltip(
        car.isJamCar
          ? "🚗 Xe con đang kẹt cứng phía trước (~6–8 km/h)"
          : car.dir > 0
          ? "🚗 Xe con đang lưu thông cùng chiều"
          : "🚕 Xe con lưu thông ngược chiều",
        { direction: "top" }
      )
      .addTo(ambientTrafficLayer);
    m._visualState = car.visualState;
    return m;
  }

  let lastTrafficTickMs = Date.now();

  function ensureTrafficAnimationLoop() {
    if (trafficAnimTimer || !showTrafficCars) return;
    lastTrafficTickMs = Date.now();
    trafficAnimTimer = setInterval(tickTrafficCars, 180);
  }

  function tickTrafficCars() {
    if (!showTrafficCars) return;
    const nowMs = Date.now();
    const realDtSec = Math.min(30, Math.max(0.05, (nowMs - lastTrafficTickMs) / 1000));
    lastTrafficTickMs = nowMs;
    const activeZones = state.congestionZones.filter((z) => z.isActive);
    const dtSec = realDtSec * Math.min(state.mockMultiplier, 12); // Giữ xe con lướt mượt theo thời gian thực ngay cả sau khi đổi tab

    for (const [, cars] of trafficCarsByTrip.entries()) {
      for (const car of cars) {
        const curPos = samplePointAtDistance(car.polyline, car.cum, car.distM, car.dir < 0 ? 6 : 0);

        let inJam = false;
        let jamLimit = 99;
        for (const z of activeZones) {
          if (haversineMeters(curPos.lat, curPos.lng, z.latitude, z.longitude) <= (z.radiusMeters || 600)) {
            inJam = true;
            jamLimit = Math.min(jamLimit, z.congestionSpeedKmh || 7.5);
          }
        }

        let targetSpeed;
        let nextVisual = "flowing";
        if (inJam || car.isJamCar) {
          targetSpeed = Math.min(jamLimit, 7.5);
          nextVisual = "jammed";
        } else if (state.isPeakHour && curPos.isMajorRoad) {
          targetSpeed = Math.min(car.baseSpeedKmh, 15.5);
          nextVisual = "slow";
        } else {
          targetSpeed = car.baseSpeedKmh;
          nextVisual = targetSpeed <= 16 ? "slow" : "flowing";
        }

        car.currentSpeedKmh = car.currentSpeedKmh * 0.7 + targetSpeed * 0.3;
        const moveM = ((car.currentSpeedKmh * 1000) / 3600) * dtSec;
        car.distM += car.dir * moveM;

        // Vòng lặp mượt khi xe con đi hết tuyến
        if (car.distM >= car.totalLenM - 20) {
          car.distM = 30;
        } else if (car.distM <= 20) {
          car.distM = car.totalLenM - 30;
        }

        const nextPos = samplePointAtDistance(car.polyline, car.cum, car.distM, car.dir < 0 ? 6 : 0);
        if (car.marker) {
          car.marker.setLatLng([nextPos.lat, nextPos.lng]);
          if (car.marker._visualState !== nextVisual) {
            car.marker._visualState = nextVisual;
            const elNode = car.marker.getElement()?.querySelector(".traffic-car-marker");
            if (elNode) {
              elNode.classList.toggle("jammed", nextVisual === "jammed");
              elNode.classList.toggle("slow", nextVisual === "slow");
            }
          }
        }
      }
    }
  }

  // Kiểm tra xem ngay trước đầu xe tải (10m..140m cùng chiều) có xe con đang chạy chậm/ùn tắc hay không
  function getSlowestCarAheadKmh(tripId, truckDistM) {
    if (!showTrafficCars) return null;
    const cars = trafficCarsByTrip.get(tripId);
    if (!cars || cars.length === 0) return null;

    let slowest = null;
    for (const car of cars) {
      if (car.dir !== 1) continue;
      const gap = car.distM - truckDistM;
      if (gap >= 8 && gap <= 140 && car.currentSpeedKmh <= 18) {
        if (slowest === null || car.currentSpeedKmh < slowest) {
          slowest = car.currentSpeedKmh;
        }
      }
    }
    return slowest;
  }

  // ================= LỚP ĐỊA ĐIỂM THỰC TẾ TOÀN VIỆT NAM (OVERPASS OSM: BỆNH VIỆN, TRƯỜNG HỌC, SIÊU THỊ, CÀ PHÊ) =================
  function classifyOsmPoi(tags = {}) {
    if (tags.amenity === "hospital" || tags.amenity === "clinic" || tags.healthcare === "hospital") {
      return { kind: "hospital", icon: "🏥", label: "Bệnh viện / Y tế", cls: "poi-hospital" };
    }
    if (tags.amenity === "university" || tags.amenity === "college" || tags.amenity === "school") {
      return { kind: "school", icon: "🏫", label: "Trường học / Đại học", cls: "poi-school" };
    }
    if (
      tags.shop === "supermarket" ||
      tags.shop === "mall" ||
      tags.shop === "department_store" ||
      tags.amenity === "marketplace"
    ) {
      return { kind: "market", icon: "🛒", label: "Siêu thị / TTTM / Chợ", cls: "poi-market" };
    }
    if (tags.amenity === "cafe") {
      return { kind: "cafe", icon: "☕", label: "Quán Cà phê", cls: "poi-cafe" };
    }
    return null;
  }

  async function fetchAndRenderVietnamPois({ showLoadingToast = false } = {}) {
    if (!showVietnamPois) {
      vietnamPoiLayer.clearLayers();
      return;
    }

    const zoom = map.getZoom();
    if (zoom < 13) {
      vietnamPoiLayer.clearLayers();
      if (showLoadingToast) {
        showToast("🔍 Hãy phóng to bản đồ (zoom gần hơn 1 chút) để hiện đầy đủ Bệnh viện, Trường học, Siêu thị!", "warn");
      }
      return;
    }

    const bounds = map.getBounds();
    const s = bounds.getSouth().toFixed(3);
    const w = bounds.getWest().toFixed(3);
    const n = bounds.getNorth().toFixed(3);
    const e = bounds.getEast().toFixed(3);
    const cacheKey = `${s},${w},${n},${e}`;

    if (poiBboxCache.has(cacheKey)) {
      renderVietnamPoiMarkers(poiBboxCache.get(cacheKey));
      return;
    }

    if (poiAbortCtrl) poiAbortCtrl.abort();
    poiAbortCtrl = new AbortController();

    if (el.btnTogglePoiLayer) {
      el.btnTogglePoiLayer.textContent = "⏳ Đang tải địa điểm...";
    }

    const query = `[out:json][timeout:12];
(
  nwr["amenity"~"^(hospital|clinic|school|university|college|marketplace|cafe)$"](${s},${w},${n},${e});
  nwr["shop"~"^(supermarket|mall|department_store)$"](${s},${w},${n},${e});
);
out center 140;`;

    const endpoints = [
      "https://overpass-api.de/api/interpreter",
      "https://overpass.kumi.systems/api/interpreter"
    ];

    let elements = null;
    for (const url of endpoints) {
      try {
        const res = await fetch(url, {
          method: "POST",
          headers: { "Content-Type": "application/x-www-form-urlencoded;charset=UTF-8" },
          body: `data=${encodeURIComponent(query)}`,
          signal: poiAbortCtrl.signal
        });
        if (!res.ok) continue;
        const json = await res.json();
        if (Array.isArray(json?.elements)) {
          elements = json.elements;
          break;
        }
      } catch (err) {
        if (err?.name === "AbortError") return;
      }
    }

    if (el.btnTogglePoiLayer) {
      el.btnTogglePoiLayer.textContent = showVietnamPois ? "🏥 Địa điểm VN: BẬT" : "🏥 Địa điểm VN: Tắt";
    }

    if (!elements) {
      showToast("⚠️ Máy chủ dữ liệu địa điểm OSM đang bận, thử kéo nhẹ bản đồ để tải lại nhé.", "warn");
      return;
    }

    const parsed = [];
    const seenNames = new Set();

    for (const item of elements) {
      const tags = item.tags || {};
      const name = (tags["name:vi"] || tags.name || "").trim();
      if (!name) continue;

      const meta = classifyOsmPoi(tags);
      if (!meta) continue;

      const lat = typeof item.lat === "number" ? item.lat : item.center?.lat;
      const lng = typeof item.lon === "number" ? item.lon : item.center?.lon;
      if (typeof lat !== "number" || typeof lng !== "number") continue;

      const dedupeKey = `${meta.kind}|${name.toLowerCase()}`;
      if (seenNames.has(dedupeKey)) continue;
      seenNames.add(dedupeKey);

      const addrParts = [tags["addr:housenumber"], tags["addr:street"], tags["addr:suburb"], tags["addr:district"]]
        .filter(Boolean)
        .join(", ");

      parsed.push({
        lat,
        lng,
        name,
        address: addrParts || meta.label,
        meta
      });
    }

    // Giới hạn cache 20 khung nhìn gần nhất để không tốn RAM trình duyệt
    if (poiBboxCache.size >= 20) {
      const firstKey = poiBboxCache.keys().next().value;
      poiBboxCache.delete(firstKey);
    }
    poiBboxCache.set(cacheKey, parsed);

    renderVietnamPoiMarkers(parsed);
    if (showLoadingToast) {
      showToast(`🏥 Đã tải ${parsed.length} địa điểm thực tế (Bệnh viện, Trường học, Siêu thị, Cà phê) quanh khu vực này!`, "info");
    }
  }

  function renderVietnamPoiMarkers(pois) {
    vietnamPoiLayer.clearLayers();
    if (!showVietnamPois || !Array.isArray(pois)) return;

    // Ưu tiên hiển thị Bệnh viện, Trường học, Siêu thị trước, sau đó tới Quán cà phê để bản đồ gọn gàng không bị rối
    const priority = { hospital: 1, market: 2, school: 3, cafe: 4 };
    const sorted = [...pois].sort((a, b) => (priority[a.meta.kind] || 9) - (priority[b.meta.kind] || 9));
    const maxToShow = map.getZoom() >= 15 ? 90 : 45;

    sorted.slice(0, maxToShow).forEach((p) => {
      const icon = L.divIcon({
        className: "",
        html: `<div class="poi-badge-marker ${p.meta.cls}">
                 <span class="poi-dot">${p.meta.icon}</span>
                 <span class="poi-name">${escapeHtml(p.name)}</span>
               </div>`,
        iconSize: null,
        iconAnchor: [14, 12]
      });

      const marker = L.marker([p.lat, p.lng], { icon, zIndexOffset: 150 }).addTo(vietnamPoiLayer);

      const popupNode = document.createElement("div");
      popupNode.style.minWidth = "200px";
      popupNode.innerHTML = `
        <div style="font-size:11px;font-weight:700;color:#64748b;">${p.meta.icon} ${escapeHtml(p.meta.label)}</div>
        <div style="font-size:13.5px;font-weight:800;margin-top:2px;">${escapeHtml(p.name)}</div>
        <div style="font-size:11.5px;color:#475569;margin-top:2px;">${escapeHtml(p.address)}</div>
        <div class="poi-popup-actions">
          <button type="button" class="poi-popup-btn js-poi-deliver">🎯 Ghim điểm đến</button>
          <button type="button" class="poi-popup-btn secondary js-poi-depot">🏭 Đặt làm Kho</button>
        </div>
      `;

      popupNode.querySelector(".js-poi-deliver")?.addEventListener("click", async () => {
        map.closePopup();
        const me = getSelectedMember();
        if (!me) return;
        if (me.activeTripId) stopSimulator(me.activeTripId);
        await previewRouteForDriver(me.driverId, {
          destLat: Number(p.lat.toFixed(6)),
          destLng: Number(p.lng.toFixed(6)),
          destLabel: `${p.name} (${p.address})`
        });
      });

      popupNode.querySelector(".js-poi-depot")?.addEventListener("click", async () => {
        map.closePopup();
        applyNewDepotCoords(p.lat, p.lng, p.name, false);
        el.depotCoordChip.textContent = `Kho: ${p.name}`;
        showToast(`🏭 Đã đặt Kho tại "${p.name}" & gom các xe chờ về đây!`, "info");
        await refreshFleetBoard(true);
      });

      marker.bindPopup(popupNode);
    });
  }

  map.on("moveend zoomend", () => {
    if (!showVietnamPois) return;
    if (poiFetchTimer) clearTimeout(poiFetchTimer);
    poiFetchTimer = setTimeout(() => fetchAndRenderVietnamPois({ showLoadingToast: false }), 450);
  });

  function animateMarkerSmoothly(driverId, marker, targetLat, targetLng, durationMs = 950) {
    const prevRaf = markerAnimations.get(driverId);
    if (prevRaf) cancelAnimationFrame(prevRaf);

    // Nếu tab đang ẩn (chuyển sang tab/ứng dụng khác) -> cập nhật thẳng tọa độ, không chờ requestAnimationFrame bị trình duyệt tạm ngưng!
    if (document.hidden) {
      marker.setLatLng([targetLat, targetLng]);
      return;
    }

    const startLatLng = marker.getLatLng();
    const startLat = startLatLng.lat;
    const startLng = startLatLng.lng;
    const dist = haversineMeters(startLat, startLng, targetLat, targetLng);

    // Nếu khoảng cách quá nhỏ (< 1m) hoặc nhảy quá xa (> 3000m khi reset) -> đặt thẳng luôn
    if (dist < 1 || dist > 3000) {
      marker.setLatLng([targetLat, targetLng]);
      return;
    }

    const startTime = performance.now();
    function tick(now) {
      const elapsed = now - startTime;
      const t = Math.min(1, elapsed / durationMs);
      // Ease-out nhẹ cho chuyển động xe mượt như ngoài đời
      const lat = startLat + (targetLat - startLat) * t;
      const lng = startLng + (targetLng - startLng) * t;
      marker.setLatLng([lat, lng]);

      if (t < 1) {
        markerAnimations.set(driverId, requestAnimationFrame(tick));
      } else {
        markerAnimations.delete(driverId);
      }
    }

    markerAnimations.set(driverId, requestAnimationFrame(tick));
  }

  // ================= SIGNALR =================
  let hubConnection = null;

  async function initSignalR() {
    if (typeof signalR === "undefined") {
      setConnStatus("offline", "SignalR chưa tải CDN");
      el.signalrPill.title = "Không tải được thư viện signalr.min.js từ CDN (kiểm tra mạng Internet).";
      return;
    }

    const hubUrl = `${window.location.origin}/hubs/tracking`;
    hubConnection = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl)
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .configureLogging(signalR.LogLevel.Warning)
      .build();

    // Nhận vị trí real-time của BẤT KỲ xe nào trong 4 xe đang chạy!
    hubConnection.on("ReceiveLiveTrackingUpdate", (u) => {
      handleLiveTrackingUpdate(u);
    });

    hubConnection.on("ReceiveSimulationStateChanged", async (simState) => {
      if (!simState) return;
      state.isPeakHour = !!simState.isPeakHour;
      state.congestionZones = simState.congestionZones || [];
      state.isJamAheadActive = state.congestionZones.some((z) => z.code === "DEMO_AHEAD" && z.isActive);

      updateDemoButtonsState();
      renderJamZonesOnMap();

      if (state.isResetting) return;

      const myMember = getSelectedMember();
      if (myMember && myMember.state === "IN_TRANSIT" && myMember.activeTripId) {
        await loadMyActiveRouteAndLiveState(myMember.activeTripId);
        if (state.myRoute?.polyline) {
          syncTrafficCarsForTrip(myMember.activeTripId, state.myRoute.polyline);
        }
      }
    });

    hubConnection.on("ReceiveDriverOrdersUpdated", async () => {
      await refreshFleetBoard(true);
      window.dispatchEvent(new CustomEvent("cafefleet:realtime-sync"));
    });

    hubConnection.on("ReceiveScheduleUpdated", async (payload) => {
      await refreshFleetBoard(true);
      window.dispatchEvent(new CustomEvent("cafefleet:realtime-sync", { detail: payload }));
    });

    hubConnection.onreconnecting((err) => {
      setConnStatus("connecting", "Đang nối lại...");
      el.signalrPill.title = err ? `Đang nối lại SignalR: ${err.message}` : "Đang nối lại SignalR...";
    });
    hubConnection.onreconnected(async () => {
      setConnStatus("online", "SignalR Trực tiếp");
      el.signalrPill.title = `Đã kết nối ${hubUrl}`;
      await hubConnection.invoke("JoinAdminDashboard").catch(() => {});
    });
    hubConnection.onclose((err) => {
      setConnStatus("offline", "Mất SignalR");
      el.signalrPill.title = err ? `Mất kết nối SignalR: ${err.message}` : "Đã đóng kết nối SignalR";
    });

    try {
      await hubConnection.start();
      setConnStatus("online", "SignalR Trực tiếp");
      el.signalrPill.title = `Đã kết nối ${hubUrl}`;
      await hubConnection.invoke("JoinAdminDashboard");
    } catch (err) {
      const reason = err?.message || String(err);
      setConnStatus("offline", "REST Fallback");
      el.signalrPill.title = `Lỗi kết nối SignalR (${hubUrl}): ${reason}`;
      console.error("SignalR start error:", err);
      showToast(`⚠️ SignalR lỗi (${reason}) — hệ thống tự chuyển sang REST Fallback.`, "warn");
    }
  }

  function setConnStatus(mode, text) {
    el.signalrPill.className = `conn-pill conn-${mode}`;
    el.signalrText.textContent = text;
  }

  function handleLiveTrackingUpdate(u) {
    if (!u) return;

    // 1. Cập nhật vị trí marker & thông tin realtime trên bản đồ chung cho ĐÚNG chiếc xe đó
    const member = state.fleet.find((f) => f.activeTripId === u.tripId);
    if (member) {
      member.currentLat = u.lat;
      member.currentLng = u.lng;
      member.currentSpeedKmh = u.smoothedSpeedKmh;
      member.state = "IN_TRANSIT";
      member.estimatedArrivalUtc = u.broadcastEtaUtc;
      member.estimatedRemainingMinutes = u.estimatedRemainingMinutes;
      member.trafficAdvisoryMessage = u.trafficAdvisoryMessage;
      renderSingleTruckMarker(member);
    }

    if (showAllDriverRoutes && u.wasRerouted) {
      renderAllActiveDriverRoutesOverlay();
    }

    // Phát sự kiện đồng bộ Live ETA realtime sang tab Lịch biểu hôm nay để khớp 100% với Bản đồ!
    window.dispatchEvent(new CustomEvent("cafefleet:live-eta-update", { detail: u }));

    // 2. CHỈ vẽ tuyến & cập nhật Live ETA nếu đúng là chuyến của TÀI KHOẢN ĐANG CHỌN!
    const myMember = getSelectedMember();
    if (myMember && myMember.activeTripId === u.tripId) {
      if (u.wasRerouted && u.updatedRoute) {
        state.myRoute = u.updatedRoute;
        renderMyRouteAndStops();
        const sim = state.activeSimulators.get(u.tripId);
        if (sim) {
          sim.polyline = u.updatedRoute.polyline;
          sim.cumLen = buildPolylineMetrics(u.updatedRoute.polyline).cum;
          sim.idx = 0;
          sim.subProgress = 0;
        }
        if (showTrafficCars) {
          syncTrafficCarsForTrip(u.tripId, u.updatedRoute.polyline);
        }
        showToast("🔀 Lệch tuyến > 50m: Backend đã tự gọi OSRM vẽ lại tuyến mới!", "warn");
      }
      renderMyLiveBanner(u);

      // Cập nhật live thẻ ETA của đơn hàng ở cột bên phải khớp với banner
      if (u.nextStop?.orderId) {
        const orderEtaChip = el.myOrdersList?.querySelector(
          `.eta-chip[data-order-id="${u.nextStop.orderId}"]`
        );
        if (orderEtaChip) {
          orderEtaChip.textContent = `ETA ${formatVnHourMinute(u.nextStop.estimatedArrivalUtc || u.broadcastEtaUtc)}`;
        }
      }
    }
  }

  function formatRemainingDistance(meters, { detailed = false } = {}) {
    const m = Math.max(0, Number(meters ?? 0));
    if (m < 1000) {
      return `${Math.round(m)} m`;
    }
    const kmStr = (m / 1000).toFixed(2);
    return detailed ? `${kmStr} km (${Math.round(m).toLocaleString("vi-VN")} m)` : `${kmStr} km`;
  }

  function setMockSpeedMultiplier(multiplier, { silent = false } = {}) {
    const m = Number.isFinite(Number(multiplier)) && Number(multiplier) >= 1 ? Number(multiplier) : 1;
    state.mockMultiplier = m;
    document.querySelectorAll(".speed-pill").forEach((b) => {
      b.classList.toggle("active", Number(b.dataset.multiplier) === m);
    });
    if (!silent) {
      showToast(
        m === 1
          ? "⏱️ Chế độ 1x: vận hành theo thời gian thực 1:1."
          : `⏩ Đã chuyển tốc độ quan sát sang ${m}x.`,
        "info"
      );
    }
  }

  // ================= HELPERS =================
  function getSelectedMember() {
    return state.fleet.find((f) => f.driverId === state.selectedDriverId) || null;
  }

  function formatVnHourMinute(isoUtc) {
    if (!isoUtc) return "--:--";
    const d = new Date(isoUtc);
    if (Number.isNaN(d.getTime())) return "--:--";
    return new Intl.DateTimeFormat("vi-VN", {
      timeZone: VN_TIME_ZONE,
      hour: "2-digit",
      minute: "2-digit",
      hour12: false
    }).format(d);
  }

  function formatVnTimeSec(isoUtc) {
    if (!isoUtc) return "--:--:--";
    const d = new Date(isoUtc);
    if (Number.isNaN(d.getTime())) return "--:--:--";
    return new Intl.DateTimeFormat("vi-VN", {
      timeZone: VN_TIME_ZONE,
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit",
      hour12: false
    }).format(d);
  }

  function escapeHtml(str) {
    return String(str ?? "")
      .replaceAll("&", "&amp;")
      .replaceAll("<", "&lt;")
      .replaceAll(">", "&gt;")
      .replaceAll('"', "&quot;");
  }

  function showGlobalError(msg) {
    el.globalAlert.textContent = msg;
    el.globalAlert.classList.remove("hidden");
  }

  function clearGlobalError() {
    el.globalAlert.classList.add("hidden");
  }

  function showToast(msg, type = "info") {
    const node = document.createElement("div");
    node.className = `toast ${type === "warn" ? "toast-warn" : type === "error" ? "toast-error" : ""}`;
    node.textContent = msg;
    el.toastContainer.appendChild(node);
    setTimeout(() => node.remove(), 3800);
  }

  async function apiFetch(url, options = {}) {
    const res = await fetch(url, options);
    const text = await res.text();
    let json = null;
    try {
      json = text ? JSON.parse(text) : null;
    } catch {
      json = { message: text };
    }
    if (!res.ok) {
      throw new Error(json?.message || json?.title || `HTTP ${res.status}`);
    }
    return json;
  }

  function haversineMeters(lat1, lng1, lat2, lng2) {
    const R = 6371000;
    const toRad = (deg) => (deg * Math.PI) / 180;
    const dLat = toRad(lat2 - lat1);
    const dLng = toRad(lng2 - lng1);
    const a =
      Math.sin(dLat / 2) ** 2 +
      Math.cos(toRad(lat1)) * Math.cos(toRad(lat2)) * Math.sin(dLng / 2) ** 2;
    return R * 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
  }

  // ================= GEOLOCATION: XÁC ĐỊNH VỊ TRÍ HIỆN TẠI LÀM KHO TRƯỚC KHI GOM 4 XE =================

  function applyNewDepotCoords(lat, lng, sourceLabel, isRealGps) {
    state.depotLat = Number(lat.toFixed(6));
    state.depotLng = Number(lng.toFixed(6));
    state.usingRealGpsDepot = isRealGps;
    state.depotAddress = `Kho (${sourceLabel}: ${state.depotLat.toFixed(4)}, ${state.depotLng.toFixed(4)})`;
    el.depotCoordChip.textContent = isRealGps ? "Kho: GPS thật" : "Kho: Đã chọn";
    el.btnUseMyLocation.textContent = isRealGps ? "📍 Kho = Vị trí thật ✓" : "📍 Lấy vị trí hiện tại";

    try {
      localStorage.setItem(
        DEPOT_STORAGE_KEY,
        JSON.stringify({ lat: state.depotLat, lng: state.depotLng, label: sourceLabel, isRealGps })
      );
    } catch {
      // ignore storage errors
    }
  }

  function loadSavedDepotIfAny() {
    try {
      const raw = localStorage.getItem(DEPOT_STORAGE_KEY);
      if (!raw) return false;
      const parsed = JSON.parse(raw);
      if (typeof parsed?.lat === "number" && typeof parsed?.lng === "number") {
        state.depotLat = parsed.lat;
        state.depotLng = parsed.lng;
        state.usingRealGpsDepot = !!parsed.isRealGps;
        state.depotAddress = `Kho (${parsed.label || "Đã lưu"}: ${parsed.lat.toFixed(4)}, ${parsed.lng.toFixed(4)})`;
        el.depotCoordChip.textContent = parsed.isRealGps ? "Kho: GPS thật" : "Kho: Đã lưu";
        return true;
      }
    } catch {
      // ignore
    }
    return false;
  }

  async function snapCoordsToRoad(lat, lng) {
    try {
      const res = await apiFetch(`/api/routes/nearest-road?lat=${lat}&lng=${lng}`);
      if (res?.data && res.data.offsetMeters <= 300) {
        return {
          lat: res.data.snappedLat,
          lng: res.data.snappedLng,
          roadName: res.data.roadName || ""
        };
      }
    } catch {
      // fallback to raw coords
    }
    return { lat, lng, roadName: "" };
  }

  function getFastBrowserPositionPromise(timeoutMs = 3000) {
    return new Promise((resolve, reject) => {
      if (!navigator.geolocation) {
        reject(new Error("UNSUPPORTED"));
        return;
      }

      let settled = false;
      const timer = setTimeout(() => {
        if (!settled) {
          settled = true;
          reject({ code: 3 });
        }
      }, timeoutMs + 200);

      // Dùng enableHighAccuracy: false + maximumAge: 60000 để Laptop Windows / Edge / Chrome
      // trả vị trí cực nhanh (< 0.5s - 3s) thay vì treo chờ chip GPS vệ tinh!
      navigator.geolocation.getCurrentPosition(
        (pos) => {
          if (settled) return;
          settled = true;
          clearTimeout(timer);
          resolve(pos);
        },
        (err) => {
          if (settled) return;
          settled = true;
          clearTimeout(timer);
          reject(err);
        },
        {
          enableHighAccuracy: false,
          timeout: timeoutMs,
          maximumAge: 60_000
        }
      );
    });
  }

  async function detectAndSetCurrentLocationAsDepot({ interactive = false } = {}) {
    el.btnUseMyLocation.disabled = true;
    el.btnUseMyLocation.textContent = "⏳ Đang định vị...";

    try {
      const pos = await getFastBrowserPositionPromise(3000);
      const accuracyM = Math.round(pos.coords.accuracy || 0);
      const lat = pos.coords.latitude;
      const lng = pos.coords.longitude;
      const label = accuracyM > 0 ? `Vị trí hiện tại (±${accuracyM}m)` : "Vị trí hiện tại";

      applyNewDepotCoords(lat, lng, label, true);
      el.depotCoordChip.textContent = accuracyM > 0 ? `Kho: ±${accuracyM}m` : "Kho: GPS thật";

      if (accuracyM > 1500) {
        showToast(
          `📍 Đã đặt Kho theo vị trí mạng (±${(accuracyM / 1000).toFixed(1)} km). Bạn có thể kéo icon 🏭 hoặc gõ địa chỉ vào ô "🔍 Gõ địa chỉ Kho" để chuẩn tới từng mét!`,
          "info"
        );
      } else if (interactive) {
        showToast(`📍 Đã định vị Kho tại ${label} & gom các xe chờ về đây!`, "info");
      }

      if (interactive) {
        await refreshFleetBoard(true);
        map.setView([state.depotLat, state.depotLng], 15, { animate: true });
      }
      return true;
    } catch {
      // Dự phòng tức thì (~300ms) qua Backend IP-Geolocation khi Windows/trình duyệt tắt Location Services
      try {
        const approxRes = await apiFetch("/api/map-proxy/approx-location");
        const loc = approxRes?.data;
        if (loc && typeof loc.lat === "number" && typeof loc.lng === "number") {
          applyNewDepotCoords(loc.lat, loc.lng, loc.label || "Vị trí khu vực", false);
          el.depotCoordChip.textContent = "Kho: Khu vực IP";
          el.btnUseMyLocation.textContent = "📍 Vị trí Kho";
          if (interactive) {
            showToast(
              `📍 Đã định vị nhanh tại ${loc.label}. Kéo thả icon 🏭 hoặc gõ vào ô "🔍 Gõ địa chỉ Kho" nếu muốn chính xác tới số nhà!`,
              "info"
            );
            await refreshFleetBoard(true);
            map.setView([state.depotLat, state.depotLng], 14, { animate: true });
          }
          return true;
        }
      } catch {
        // ignore and fall back to saved depot
      }

      el.btnUseMyLocation.textContent = "📍 Vị trí Kho";
      const hadSaved = loadSavedDepotIfAny();
      if (interactive) {
        showToast(
          '⚠️ Máy chưa bật Location Services — bạn hãy gõ tên đường vào ô "🔍 Gõ địa chỉ Kho" hoặc kéo icon 🏭 Kho trên bản đồ nhé!',
          "warn"
        );
      }
      return hadSaved;
    } finally {
      el.btnUseMyLocation.disabled = false;
    }
  }

  async function searchAndSetDepotByAddress() {
    const query = el.depotAddressInput.value.trim();
    if (!query) return;

    el.btnSearchDepotAddress.disabled = true;
    el.btnSearchDepotAddress.textContent = "⏳";

    try {
      // Tìm địa chỉ toàn Việt Nam qua Backend Proxy (ưu tiên TomTom Search khi có key, dự phòng Nominatim)
      const q = encodeURIComponent(query);
      const res = await apiFetch(`/api/map-proxy/search?q=${q}`);
      const hit = res?.data;

      if (!hit || typeof hit.lat !== "number" || typeof hit.lng !== "number") {
        showToast(`Không tìm thấy địa chỉ "${query}". Hãy thử gõ rõ hơn (VD: Vinhomes Grand Park Quận 9).`, "warn");
        return;
      }

      const shortName = query;
      applyNewDepotCoords(hit.lat, hit.lng, shortName, false);
      el.depotCoordChip.textContent = `Kho: ${shortName}`;
      showToast(`📍 Đã đặt Kho tại "${shortName}" & gom các xe chờ về đây!`, "info");

      await refreshFleetBoard(true);
      map.setView([state.depotLat, state.depotLng], 15, { animate: true });
    } catch (err) {
      showToast(`Không tìm thấy địa chỉ "${query}": ${err.message}`, "warn");
    } finally {
      el.btnSearchDepotAddress.disabled = false;
      el.btnSearchDepotAddress.textContent = "Tìm";
    }
  }

  // ================= GIAI ĐOẠN 1: XEM TRƯỚC LỘ TRÌNH & ƯỚC TÍNH THỜI GIAN THỰC TẾ (CHƯA CHẠY EMA) =================
  async function previewRouteForDriver(driverId, { destLat = null, destLng = null, destLabel = null, forceRefresh = false } = {}) {
    setMapLoading(true, forceRefresh ? "Đang cập nhật lưu lượng giao thông mới nhất..." : "Đang tải tuyến đường & ước tính thời gian giao...");
    if (el.btnPreviewRoute) el.btnPreviewRoute.disabled = true;

    try {
      const res = await apiFetch(`/api/fleet-board/drivers/${driverId}/preview-route`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          depotLat: state.depotLat,
          depotLng: state.depotLng,
          depotAddress: state.depotAddress,
          destLat,
          destLng,
          destLabel,
          forceRefresh
        })
      });

      const preview = res?.data;
      if (!preview || !preview.route) return;

      // Vẽ ngay tuyến đường & hiển thị ước tính ban đầu tức thì (không chờ tải lại bảng sidebar!)
      state.previewRouteData = preview;
      state.myRoute = preview.route;
      renderMyRouteAndStops();
      fitMapToMyRoute();

      // Hiển thị con số ước tính ban đầu từ bản đồ trước khi tài xế xuất phát (chưa bật EMA)
      const etaStr = formatVnHourMinute(preview.estimatedArrivalUtc);
      const kmStr = Number(preview.distanceKm ?? 0).toFixed(2);
      const mins = preview.estimatedDurationMinutes ?? 0;

      el.bannerContext.textContent = `${preview.driverName} (${preview.vehiclePlate}) • Ước tính lộ trình → ${preview.destinationLabel}`;
      el.etaHeadline.textContent = `Ước tính: ~${mins} phút • ${kmStr} km (Dự kiến đến lúc ${etaStr})`;
      el.btnStartDelivery.classList.remove("hidden");
      if (el.btnPreviewRoute) el.btnPreviewRoute.classList.remove("hidden");
      el.trafficBadge.classList.add("hidden");
      el.advisoryBanner.classList.add("hidden");
      el.progressWrap.classList.add("hidden");

      showToast(`🗺️ Đã ước tính lộ trình (${kmStr} km • ~${mins} phút) — bấm "▶ Bắt đầu giao hàng" để xuất phát!`, "info");

      // Cập nhật lại danh sách đơn ở cột phải chạy ngầm song song (không làm chậm thao tác vẽ bản đồ)
      apiFetch(`/api/fleet-board/snapshot?depotLat=${state.depotLat}&depotLng=${state.depotLng}`)
        .then((boardRes) => {
          if (boardRes?.data?.fleet) {
            state.fleet = boardRes.data.fleet;
            renderDriverSelect();
            renderFleetSidebar();
            renderDepotMarker();
            renderMyOrdersList(getSelectedMember());
          }
        })
        .catch(() => {});
    } catch (err) {
      showToast(`Không ước tính được tuyến đường: ${err.message}`, "error");
    } finally {
      setMapLoading(false);
      if (el.btnPreviewRoute) el.btnPreviewRoute.disabled = false;
    }
  }

  // ================= LOAD FLEET BOARD (4 XE + 3 CHI NHÁNH) =================
  async function refreshFleetBoard(preserveDriver = true) {
    try {
      clearGlobalError();
      const [boardRes, simRes] = await Promise.all([
        apiFetch(`/api/fleet-board/snapshot?depotLat=${state.depotLat}&depotLng=${state.depotLng}`),
        apiFetch("/api/simulation")
      ]);

      const board = boardRes.data;
      state.fleet = board.fleet || [];
      state.isPeakHour = !!board.isPeakHour;
      state.isJamAheadActive = !!board.isJamAheadActive;
      state.congestionZones = simRes?.data?.congestionZones || [];

      if (state.fleet.length === 0) {
        showGlobalError("Chưa có dữ liệu 4 tài xế trong PostgreSQL. Hãy kiểm tra lại kết nối DB.");
        return;
      }

      const prevDriverId = preserveDriver ? state.selectedDriverId : null;
      const exists = state.fleet.some((f) => f.driverId === prevDriverId);
      state.selectedDriverId = exists ? prevDriverId : state.fleet[0].driverId;

      renderDriverSelect();
      renderFleetSidebar();
      renderDepotMarker();
      renderAllFourTrucksOnMap();
      renderJamZonesOnMap();

      await switchDriverView(state.selectedDriverId, { fitMap: !preserveDriver });
    } catch (err) {
      showGlobalError(`Không thể tải dữ liệu đội xe từ PostgreSQL: ${err.message}`);
    }
  }

  async function switchDriverView(driverId, { fitMap = false } = {}) {
    state.selectedDriverId = Number(driverId);
    el.driverSelect.value = String(state.selectedDriverId);

    const me = getSelectedMember();
    renderFleetSidebar();
    renderAllFourTrucksOnMap(); // Đổi highlight xe của tài khoản đang xem
    renderMyOrdersList(me);

    // Xóa sạch tuyến đường & bản xem trước của tài khoản cũ
    state.previewRouteData = null;
    state.myRoute = null;
    state.myLiveState = null;
    myRouteLayer.clearLayers();
    myStopsLayer.clearLayers();

    if (!me) return;

    if (me.state === "IN_TRANSIT" && me.activeTripId) {
      await loadMyActiveRouteAndLiveState(me.activeTripId);
      if (fitMap) fitMapToMyRoute();
    } else {
      renderIdleOrReadyBanner(me);
      el.demoBar.classList.add("hidden");
      if (fitMap) {
        map.setView([state.depotLat, state.depotLng], 15, { animate: true });
      }
    }

    if (showAllDriverRoutes) {
      await renderAllActiveDriverRoutesOverlay();
    } else {
      allOtherRoutesLayer.clearLayers();
    }

    updateDemoButtonsState();
  }

  async function renderAllActiveDriverRoutesOverlay() {
    allOtherRoutesLayer.clearLayers();
    if (!showAllDriverRoutes) return;

    try {
      const res = await apiFetch("/api/warehouse/active-routes");
      const items = res?.data || [];
      const palette = ["#2563eb", "#7c3aed", "#db2777", "#0891b2"];
      const isDarkBasemap = state.mapStyle === "osm_dark";

      items.forEach((item, idx) => {
        // Tuyến của tài xế đang chọn đã được vẽ màu ùn tắc ở myRouteLayer -> vẽ 2-3 tài xế còn lại bằng đường có viền nổi rõ
        if (item.driverId === state.selectedDriverId) return;
        const pts = item.route?.polyline || [];
        if (pts.length < 2) return;

        const color = palette[idx % palette.length];
        const latLngs = pts.map((p) => [p.lat, p.lng]);

        // Lớp viền ngoài (casing) để dễ nhìn tuyến của từng chiếc xe tải trên bản đồ Quản lý kho
        L.polyline(latLngs, {
          color: isDarkBasemap ? "#0f172a" : "#ffffff",
          weight: 7.5,
          opacity: 0.85,
          interactive: false
        }).addTo(allOtherRoutesLayer);

        const routeLine = L.polyline(latLngs, {
          color,
          weight: 4.5,
          dashArray: "10 6",
          opacity: 0.92
        })
          .bindTooltip(
            `🚚 ${item.driverName} (${item.vehiclePlate}) → ${item.destinationBranchName} • Bấm để xem chi tiết`,
            { sticky: true }
          )
          .addTo(allOtherRoutesLayer);

        routeLine.on("click", () => switchDriverView(item.driverId, { fitMap: false }));

        // Chấm đích nhỏ cùng màu tuyến của xe đó
        const endPt = pts[pts.length - 1];
        const stopIcon = L.divIcon({
          className: "",
          html: `<div class="other-stop-pin" style="background:${color};">★</div>`,
          iconSize: [22, 22],
          iconAnchor: [11, 11]
        });
        L.marker([endPt.lat, endPt.lng], { icon: stopIcon, zIndexOffset: 300 })
          .bindTooltip(`Điểm giao của ${item.driverName}: ${item.destinationBranchName}`)
          .on("click", () => switchDriverView(item.driverId, { fitMap: false }))
          .addTo(allOtherRoutesLayer);

        // Nếu bật xe con lưu thông -> thả nhẹ vài xe lưu thông trên cả tuyến của các xe tải khác!
        if (showTrafficCars && !trafficCarsByTrip.has(item.tripId)) {
          syncTrafficCarsForTrip(item.tripId, pts);
        }
      });
    } catch (err) {
      console.warn("Load all active routes error:", err);
    }
  }

  async function loadMyActiveRouteAndLiveState(tripId) {
    try {
      const liveRes = await apiFetch(`/api/tracking/trips/${tripId}/live-state`);
      const liveData = liveRes?.data;

      // Chặn tuyệt đối: nếu chuyến KHÔNG còn ở trạng thái InProgress (VD vừa bấm Về Kho) -> KHÔNG vẽ tuyến!
      const currentMe = getSelectedMember();
      if (
        state.isResetting ||
        !liveData ||
        liveData.tripStatus !== "InProgress" ||
        !currentMe ||
        currentMe.state !== "IN_TRANSIT" ||
        currentMe.activeTripId !== tripId
      ) {
        state.myRoute = null;
        state.myLiveState = null;
        myRouteLayer.clearLayers();
        myStopsLayer.clearLayers();
        return;
      }

      const routeRes = await apiFetch(`/api/routes/trips/${tripId}/cached`);

      // Kiểm tra lại lần 2 sau khi gọi OSRM xong để chống race-condition bấm Về Kho giữa chừng
      const latestMe = getSelectedMember();
      if (
        state.isResetting ||
        !latestMe ||
        latestMe.state !== "IN_TRANSIT" ||
        latestMe.activeTripId !== tripId
      ) {
        return;
      }

      state.myRoute = routeRes.data;
      state.myLiveState = liveData;

      renderMyRouteAndStops();
      if (state.myRoute?.polyline) {
        syncTrafficCarsForTrip(tripId, state.myRoute.polyline);
      }
      renderMyLiveBanner(state.myLiveState);
      el.demoBar.classList.remove("hidden");
      updateDemoButtonsState();
    } catch (err) {
      showToast(`Không tải được tuyến OSRM: ${err.message}`, "error");
    }
  }

  // ================= RENDER UI =================
  function renderDriverSelect() {
    el.driverSelect.innerHTML = state.fleet
      .map((f, idx) => {
        const icon = f.state === "IN_TRANSIT" ? "🟢" : f.state === "READY_AT_DEPOT" ? "🟡" : "⚪";
        return `<option value="${f.driverId}">${icon} Xe ${idx + 1}: ${escapeHtml(f.driverName)} (${escapeHtml(
          f.vehiclePlate
        )})</option>`;
      })
      .join("");
    el.driverSelect.value = String(state.selectedDriverId);
  }

  function renderFleetSidebar() {
    el.fleetList.innerHTML = state.fleet
      .map((f, idx) => {
        const isMe = f.driverId === state.selectedDriverId;
        const badgeClass =
          f.state === "IN_TRANSIT"
            ? "badge-running"
            : f.state === "READY_AT_DEPOT"
            ? "badge-ready"
            : "badge-idle";

        const badgeText =
          f.state === "IN_TRANSIT"
            ? `Đang giao • ${f.estimatedRemainingMinutes}p`
            : f.state === "READY_AT_DEPOT"
            ? `${f.pendingOrderCount} đơn chờ đi`
            : "Rảnh tại Kho";

        return `
          <div class="fleet-row ${isMe ? "active-account" : ""}" data-driver-id="${f.driverId}">
            <div>
              <div class="fleet-row-name">${isMe ? "👤 " : ""}Xe ${idx + 1} • ${escapeHtml(f.driverName)}</div>
              <div class="fleet-row-sub">${escapeHtml(f.vehiclePlate)}${
          f.destinationBranchName ? ` → ${escapeHtml(f.destinationBranchName)}` : " • Đang đỗ tại Kho"
        }</div>
            </div>
            <span class="fleet-badge ${badgeClass}">${badgeText}</span>
          </div>
        `;
      })
      .join("");

    el.fleetList.querySelectorAll(".fleet-row").forEach((row) => {
      row.addEventListener("click", () => {
        const dId = Number(row.dataset.driverId);
        // Giữ nguyên mức zoom & góc nhìn hiện tại trên bản đồ khi chuyển tài xế (không tự zoom xa)
        switchDriverView(dId, { fitMap: false });
      });
    });
  }

  function renderMyOrdersList(member) {
    const orders = member?.orders || [];
    el.myOrdersCount.textContent = String(orders.length);

    if (orders.length === 0) {
      el.myOrdersList.innerHTML = `<div class="empty-box">Tài xế <strong>${escapeHtml(
        member?.driverName || ""
      )}</strong> chưa có đơn hàng.<br/>Bấm <strong>+ Đẩy đơn vào DB</strong> bên dưới (giả lập kho quét ML Kit) để nhận đơn!</div>`;
      return;
    }

    el.myOrdersList.innerHTML = orders
      .map((o, idx) => {
        const seq = o.stopSequence ?? idx + 1;
        const isDone = o.status === "Delivered";
        const etaStr = member.state === "IN_TRANSIT" ? formatVnHourMinute(o.estimatedArrivalAtStopUtc) : "Chờ đi";
        return `
          <div class="order-card">
            <div class="order-seq ${isDone ? "done" : ""}">${isDone ? "✓" : seq}</div>
            <div class="order-body">
              <div class="order-title">${escapeHtml(o.customerName)}</div>
              <div class="order-meta">${escapeHtml(o.orderCode)} • ${escapeHtml(o.districtName || "")} • ${
          o.cargoWeightKg
        } kg</div>
              <div class="order-cargo">☕ ${escapeHtml(o.cargoDescription)}</div>
            </div>
            <div class="order-right">
              <span class="eta-chip" data-order-id="${o.id}">${isDone ? "Đã giao" : `ETA ${etaStr}`}</span>
              <div style="display:flex;gap:4px;">
                <button class="btn btn-ghost btn-sm btn-print-order" data-order-id="${o.id}" type="button" title="In phiếu chi tiết đơn">🖨️ In</button>
                ${
                  !isDone && member.state === "IN_TRANSIT"
                    ? `<button class="btn btn-ghost btn-sm btn-deliver-order" data-order-id="${o.id}" type="button">✓ Giao xong</button>`
                    : ""
                }
              </div>
            </div>
          </div>
        `;
      })
      .join("");

    el.myOrdersList.querySelectorAll(".btn-print-order").forEach((btn) => {
      btn.addEventListener("click", () => {
        const orderId = Number(btn.dataset.orderId);
        if (window.WarehousePortal?.openPrintOrder) {
          window.WarehousePortal.openPrintOrder(orderId);
        }
      });
    });

    el.myOrdersList.querySelectorAll(".btn-deliver-order").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const orderId = Number(btn.dataset.orderId);
        try {
          await apiFetch(`/api/orders/${orderId}/status`, {
            method: "PATCH",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ status: "Delivered" })
          });
          showToast("✅ Đã giao xong đơn nguyên liệu tại chi nhánh!", "info");
          await refreshFleetBoard(true);
        } catch (err) {
          showToast(`Lỗi: ${err.message}`, "error");
        }
      });
    });
  }

  function renderIdleOrReadyBanner(me) {
    el.progressWrap.classList.add("hidden");
    el.advisoryBanner.classList.add("hidden");
    el.trafficBadge.classList.add("hidden");

    if (me.pendingOrderCount > 0) {
      el.bannerContext.textContent = `${me.driverName} (${me.vehiclePlate}) • Sẵn sàng khởi hành từ Kho`;
      el.etaHeadline.textContent = `Có ${me.pendingOrderCount} đơn giao ${
        me.destinationBranchName || "chi nhánh"
      } • Bấm "Ước tính tuyến" hoặc "Bắt đầu giao hàng"`;
      el.btnStartDelivery.classList.remove("hidden");
      if (el.btnPreviewRoute) el.btnPreviewRoute.classList.remove("hidden");
    } else {
      el.bannerContext.textContent = `${me.driverName} (${me.vehiclePlate}) • Đang chờ tại Kho`;
      el.etaHeadline.textContent = `Chưa có đơn hàng • Hãy tạo đơn hoặc quét nhãn để phân công`;
      el.btnStartDelivery.classList.add("hidden");
      if (el.btnPreviewRoute) el.btnPreviewRoute.classList.add("hidden");
    }
  }

  function renderMyLiveBanner(u) {
    el.btnStartDelivery.classList.add("hidden");
    if (el.btnPreviewRoute) el.btnPreviewRoute.classList.add("hidden");
    el.trafficBadge.classList.remove("hidden");
    el.progressWrap.classList.remove("hidden");

    const etaStr = formatVnHourMinute(u.broadcastEtaUtc);
    const remainMins = u.estimatedRemainingMinutes ?? 0;
    const remainMeters =
      typeof u.remainingDistanceMeters === "number"
        ? u.remainingDistanceMeters
        : Number(u.remainingDistanceKm ?? 0) * 1000;
    const remainShort = formatRemainingDistance(remainMeters, { detailed: false });
    const remainDetailed = formatRemainingDistance(remainMeters, { detailed: true });

    el.bannerContext.textContent = `${u.driverName} (${u.vehiclePlate}) • ${u.tripCode}${
      u.nextStop ? ` • Điểm kế: ${u.nextStop.customerName}` : ""
    }`;
    el.etaHeadline.textContent = `Dự kiến đến lúc ${etaStr} • Còn ${remainMins} phút • ${remainShort}`;

    const level = (u.trafficLevel || "GREEN").toUpperCase();
    if (level === "RED") {
      el.trafficBadge.className = "status-pill status-red";
      el.trafficBadgeText.textContent = "Đang kẹt nặng";
    } else if (level === "ORANGE") {
      el.trafficBadge.className = "status-pill status-orange";
      el.trafficBadgeText.textContent = u.isPeakHour ? "Giờ cao điểm" : "Hơi đông";
    } else {
      el.trafficBadge.className = "status-pill status-green";
      el.trafficBadgeText.textContent = "Thông thoáng";
    }

    if (u.trafficAdvisoryMessage) {
      el.advisoryText.textContent = u.trafficAdvisoryMessage;
      el.advisoryBanner.classList.remove("hidden");
      el.advisoryBanner.classList.toggle("advisory-red", level === "RED");
    } else {
      el.advisoryBanner.classList.add("hidden");
    }

    el.subRemainingKm.textContent = remainDetailed;
    const rawSpd = Number(u.rawSpeedKmh ?? 0);
    const emaSpd = Number(u.smoothedSpeedKmh ?? 0);
    const stopTag = rawSpd <= 0.5 ? " • ⏸ Đang dừng xe" : "";
    el.subSpeed.textContent = `${emaSpd.toFixed(1)} km/h (GPS: ${rawSpd.toFixed(0)} km/h${stopTag})`;
    el.subLastTime.textContent = formatVnTimeSec(u.timestampUtc);
  }

  // ================= MAP LAYERS =================
  function renderDepotMarker() {
    depotLayer.clearLayers();

    // Gom toàn bộ các xe đang đứng chờ tại Kho thành 1 cụm duy nhất cố định theo pixel (không bị vỡ/chồng khi zoom ra vào!)
    const parkedTrucks = state.fleet.filter((f) => f.state !== "IN_TRANSIT");
    const hasSelectedInside = parkedTrucks.some((f) => f.driverId === state.selectedDriverId);

    const badgeHtml =
      parkedTrucks.length > 0
        ? `<span class="depot-cluster-count">🚚 ×${parkedTrucks.length}</span>`
        : "";

    const icon = L.divIcon({
      className: "",
      html: `<div class="depot-cluster-wrap ${hasSelectedInside ? "has-selected" : ""}" title="Kéo thả để dời vị trí Kho">
               <div class="depot-cluster-pill ${hasSelectedInside ? "has-selected" : ""}">
                 <span>🏭 Kho</span>
                 ${badgeHtml}
               </div>
               <div class="depot-cluster-arrow"></div>
               <div class="depot-cluster-anchor-dot"></div>
             </div>`,
      iconSize: [150, 56],
      iconAnchor: [75, 52]
    });

    const parkedListHtml =
      parkedTrucks.length > 0
        ? `<ul class="depot-popup-list">${parkedTrucks
            .map(
              (t) =>
                `<li class="depot-popup-item">
                   <span><strong>${escapeHtml(t.vehiclePlate)}</strong> • ${escapeHtml(t.driverName)}</span>
                   <span>${t.pendingOrderCount > 0 ? `📦 ${t.pendingOrderCount} đơn` : "Rảnh"}</span>
                 </li>`
            )
            .join("")}</ul>`
        : `<div style="margin-top:4px;font-size:12px;color:#059669;">Tất cả 4 xe đều đang xuất phát giao hàng!</div>`;

    const marker = L.marker([state.depotLat, state.depotLng], {
      icon,
      draggable: true,
      zIndexOffset: hasSelectedInside ? 900 : 400
    })
      .bindPopup(
        `<div style="min-width:230px;">
           <strong>${escapeHtml(state.depotAddress)}</strong>
           <div style="font-size:11.5px;color:#64748b;">Xe đang đỗ tại Kho: <strong>${parkedTrucks.length}</strong> xe (kéo icon để dời Kho)</div>
           ${parkedListHtml}
         </div>`
      )
      .addTo(depotLayer);

    marker.on("dragend", async (e) => {
      // Giữ NGUYÊN chính xác tọa độ người dùng vừa thả (không gọi snap để không bị giựt ngược về chỗ cũ!)
      const pos = e.target.getLatLng();
      applyNewDepotCoords(pos.lat, pos.lng, "Vị trí Kho tự chọn", false);
      el.depotCoordChip.textContent = `Kho: ${pos.lat.toFixed(4)}, ${pos.lng.toFixed(4)}`;
      showToast("🏭 Đã đặt Kho tại đúng vị trí bạn vừa thả & gom các xe chờ theo!", "info");
      await refreshFleetBoard(true);
    });
  }

  function renderAllFourTrucksOnMap() {
    // Cập nhật cụm Kho (gom tất cả xe chưa chạy lại 1 cụm sạch sẽ, bất kể mức zoom)
    renderDepotMarker();

    // CHỈ vẽ marker xe tải riêng cho những xe ĐANG CHẠY (IN_TRANSIT) để tách ra khỏi cụm Kho
    const movingMembers = state.fleet.filter((f) => f.state === "IN_TRANSIT");
    const movingIds = new Set(movingMembers.map((f) => f.driverId));

    for (const [id, marker] of fleetMarkers.entries()) {
      if (!movingIds.has(id)) {
        const raf = markerAnimations.get(id);
        if (raf) cancelAnimationFrame(raf);
        markerAnimations.delete(id);
        map.removeLayer(marker);
        fleetMarkers.delete(id);
      }
    }

    movingMembers.forEach((member) => renderSingleTruckMarker(member));
  }

  function renderSingleTruckMarker(member) {
    // Nếu xe chưa chạy (đang đỗ tại Kho) -> nằm trong cụm Kho chứ không vẽ marker rời
    if (member.state !== "IN_TRANSIT") {
      const existing = fleetMarkers.get(member.driverId);
      if (existing) {
        map.removeLayer(existing);
        fleetMarkers.delete(member.driverId);
      }
      renderDepotMarker();
      return;
    }

    const isMe = member.driverId === state.selectedDriverId;
    const circleClass = isMe ? "mine" : "other-moving";

    const shortName = member.driverName.split(" ").slice(-1)[0] || member.driverName;
    const label = isMe ? `Bạn (${member.vehiclePlate})` : `${shortName} (${member.vehiclePlate})`;

    const iconKey = `${isMe ? "me" : "other"}|${member.vehiclePlate}|${shortName}`;
    const popupHtml = `<strong>${escapeHtml(member.driverName)} • ${escapeHtml(member.vehiclePlate)}</strong><br/>
      Trạng thái: Đang giao (${member.currentSpeedKmh} km/h)`;

    let marker = fleetMarkers.get(member.driverId);
    if (!marker) {
      const icon = L.divIcon({
        className: "",
        html: `<div class="truck-marker-wrap">
                 <div class="truck-circle ${circleClass}">🚚</div>
                 <div class="truck-plate-tag ${isMe ? "mine" : ""}">${escapeHtml(label)}</div>
               </div>`,
        iconSize: [120, 54],
        iconAnchor: [60, 18]
      });
      marker = L.marker([member.currentLat, member.currentLng], {
        icon,
        zIndexOffset: isMe ? 1000 : 500
      }).addTo(map);
      marker._lastIconKey = iconKey;
      marker.bindPopup(popupHtml);
      fleetMarkers.set(member.driverId, marker);
    } else {
      animateMarkerSmoothly(member.driverId, marker, member.currentLat, member.currentLng, 950);
      // Chỉ dựng lại DOM icon khi đổi tài khoản đang chọn / biển số để tránh chớp nháy marker mỗi giây!
      if (marker._lastIconKey !== iconKey) {
        const icon = L.divIcon({
          className: "",
          html: `<div class="truck-marker-wrap">
                   <div class="truck-circle ${circleClass}">🚚</div>
                   <div class="truck-plate-tag ${isMe ? "mine" : ""}">${escapeHtml(label)}</div>
                 </div>`,
          iconSize: [120, 54],
          iconAnchor: [60, 18]
        });
        marker.setIcon(icon);
        marker._lastIconKey = iconKey;
        marker.setZIndexOffset(isMe ? 1000 : 500);
      }
      if (marker.getPopup()) {
        marker.getPopup().setContent(popupHtml);
      } else {
        marker.bindPopup(popupHtml);
      }
    }
  }

  function renderMyRouteAndStops() {
    myRouteLayer.clearLayers();
    myStopsLayer.clearLayers();

    const route = state.myRoute;
    const me = getSelectedMember();
    if (!route || !Array.isArray(route.polyline) || route.polyline.length < 2) return;

    const pts = route.polyline;
    const segments =
      Array.isArray(route.trafficSegments) && route.trafficSegments.length > 0
        ? route.trafficSegments
        : [{ fromIndex: 0, toIndex: pts.length - 1, trafficLevel: "GREEN" }];

    const isDarkBasemap = state.mapStyle === "osm_dark";
    const fullCoords = pts.map((p) => [p.lat, p.lng]);

    // Lớp viền ngoài (Casing) giúp tuyến đường nổi khối rõ nét kiểu Google Maps / Xanh SM trên mọi nền bản đồ
    L.polyline(fullCoords, {
      color: isDarkBasemap ? "#0f172a" : "#ffffff",
      weight: 10,
      opacity: isDarkBasemap ? 0.85 : 0.92,
      lineCap: "round",
      lineJoin: "round",
      interactive: false
    }).addTo(myRouteLayer);

    segments.forEach((seg) => {
      const slice = pts.slice(seg.fromIndex, seg.toIndex + 1).map((p) => [p.lat, p.lng]);
      if (slice.length < 2) return;

      const color =
        seg.trafficLevel === "RED"
          ? "#ef4444"
          : seg.trafficLevel === "ORANGE"
          ? "#f59e0b"
          : "#00b894";

      const roadLabel = seg.roadName ? `: ${seg.roadName}` : "";
      const roadType = seg.isMajorRoad ? "Đường chính" : "Đường nhánh";
      const tooltipText =
        seg.trafficLevel === "RED"
          ? `🔴 Kẹt nặng${seg.congestionZoneName ? ` (${seg.congestionZoneName})` : ""}${roadLabel}`
          : seg.trafficLevel === "ORANGE"
          ? `🟠 ${roadType} đông xe${roadLabel}`
          : `🟢 ${roadType} thông thoáng${roadLabel}`;

      L.polyline(slice, {
        color,
        weight: seg.trafficLevel === "RED" ? 6.5 : 5.8,
        opacity: 0.96,
        lineCap: "round",
        lineJoin: "round"
      })
        .bindTooltip(tooltipText, { sticky: true })
        .addTo(myRouteLayer);
    });

    // Nếu đang ở Giai đoạn 1 (Xem trước lộ trình vừa ghim), đặt ngay chấm đích #1 tại đúng tọa độ vừa ước tính
    if (state.previewRouteData && me?.state !== "IN_TRANSIT") {
      const pv = state.previewRouteData;
      const icon = L.divIcon({
        className: "",
        html: `<div class="stop-pin">1</div>`,
        iconSize: [28, 28],
        iconAnchor: [14, 14]
      });
      L.marker([pv.destinationLat, pv.destinationLng], { icon })
        .bindPopup(`<strong>${escapeHtml(pv.destinationLabel)}</strong><br/>Ước tính: ~${pv.estimatedDurationMinutes} phút • ${Number(pv.distanceKm).toFixed(2)} km`)
        .addTo(myStopsLayer);
      return;
    }

    // Vẽ marker các chi nhánh quán cà phê trong đơn của chính tài xế này
    (me?.orders || []).forEach((o, idx) => {
      const seq = o.stopSequence ?? idx + 1;
      const isDone = o.status === "Delivered";
      const icon = L.divIcon({
        className: "",
        html: `<div class="stop-pin ${isDone ? "done" : ""}">${isDone ? "✓" : seq}</div>`,
        iconSize: [28, 28],
        iconAnchor: [14, 14]
      });
      L.marker([o.deliveryLat, o.deliveryLng], { icon })
        .bindPopup(
          `<strong>${escapeHtml(o.customerName)}</strong><br/>${escapeHtml(o.deliveryAddress)}<br/>☕ ${escapeHtml(
            o.cargoDescription
          )}`
        )
        .addTo(myStopsLayer);
    });
  }

  function renderJamZonesOnMap() {
    jamZoneLayer.clearLayers();
    const myMember = getSelectedMember();
    if (!myMember || myMember.state !== "IN_TRANSIT") return;

    state.congestionZones
      .filter((z) => z.isActive)
      .forEach((z) => {
        L.circle([z.latitude, z.longitude], {
          radius: z.radiusMeters || 600,
          color: "#ef4444",
          fillColor: "#ef4444",
          fillOpacity: 0.22,
          weight: 2
        })
          .bindPopup(`<strong>🔥 ${escapeHtml(z.name)}</strong><br/>Vận tốc qua vùng: ${z.congestionSpeedKmh} km/h`)
          .addTo(jamZoneLayer);
      });
  }

  function fitMapToMyRoute() {
    if (state.myRoute?.polyline?.length >= 2) {
      const bounds = L.latLngBounds(state.myRoute.polyline.map((p) => [p.lat, p.lng]));
      map.fitBounds(bounds, { padding: [45, 45] });
    } else {
      map.setView([state.depotLat, state.depotLng], 13, { animate: true });
    }
  }

  // ================= ĐỒNG HỒ WEB WORKER CHẠY NGẦM (KHÔNG BỊ TRÌNH DUYỆT ĐÓNG BĂNG KHI CHUYỂN TAB KHÁC!) =================
  let bgTickerWorker = null;
  let bgFallbackTimer = null;

  function ensureBackgroundSimulatorTicker() {
    if (bgTickerWorker || bgFallbackTimer) return;

    const tickAllActiveSimulators = () => {
      for (const sim of state.activeSimulators.values()) {
        stepSimulator(sim);
      }
    };

    try {
      if (typeof Worker !== "undefined" && typeof Blob !== "undefined" && typeof URL !== "undefined") {
        const workerBlob = new Blob(
          ["setInterval(() => postMessage('tick'), 1000);"],
          { type: "application/javascript" }
        );
        const workerUrl = URL.createObjectURL(workerBlob);
        bgTickerWorker = new Worker(workerUrl);
        bgTickerWorker.onmessage = tickAllActiveSimulators;
        URL.revokeObjectURL(workerUrl);
        return;
      }
    } catch {
      // Fallback to standard setInterval if Worker is unavailable
    }

    bgFallbackTimer = setInterval(tickAllActiveSimulators, 1000);
  }

  function stopBackgroundTickerIfIdle() {
    if (state.activeSimulators.size > 0) return;
    if (bgTickerWorker) {
      bgTickerWorker.terminate();
      bgTickerWorker = null;
    }
    if (bgFallbackTimer) {
      clearInterval(bgFallbackTimer);
      bgFallbackTimer = null;
    }
  }

  // Khi quay lại tab: đồng bộ tức thì mọi xe đang chạy theo đúng thời gian thực đã trôi qua (không bao giờ lệch ETA!)
  document.addEventListener("visibilitychange", () => {
    if (!document.hidden && state.activeSimulators.size > 0) {
      for (const sim of state.activeSimulators.values()) {
        stepSimulator(sim);
      }
    }
  });

  // ================= HÀNH TRÌNH XE CHẠY REALTIME ĐỘC LẬP TỪNG XE =================
  function toggleMockForCurrentDriver() {
    const me = getSelectedMember();
    if (!me || !me.activeTripId || !state.myRoute?.polyline?.length) {
      showToast("Hãy bấm Bắt đầu giao hàng trước khi cho xe xuất phát!", "warn");
      return;
    }

    const tripId = me.activeTripId;
    const existingSim = state.activeSimulators.get(tripId);
    if (existingSim) {
      // KHÔNG hủy nhịp GPS khi tạm dừng: chuyển sang trạng thái paused (gửi GPS 0 km/h tại chỗ để Live ETA vẫn tự cập nhật liên tục!)
      existingSim.paused = !existingSim.paused;
      existingSim.lastTickWallMs = Date.now();
      if (existingSim.paused) {
        existingSim.pauseHeartbeatTick = 0;
        stepSimulator(existingSim); // Gửi ngay 1 nhịp 0 km/h để hiển thị Đang dừng xe
        showToast("⏸ Xe tạm dừng tại chỗ — Live ETA vẫn tiếp tục cập nhật theo đồng hồ thực!", "warn");
      } else {
        existingSim.lastSpeedKmh = 16.0; // Khởi động tăng ga mượt lại
        stepSimulator(existingSim);
        showToast("▶ Xe tiếp tục lăn bánh và cập nhật Live ETA nối tiếp!", "info");
      }
      updateDemoButtonsState();
      return;
    }

    const sim = {
      tripId,
      driverId: me.driverId,
      polyline: state.myRoute.polyline,
      cumLen: buildPolylineMetrics(state.myRoute.polyline).cum,
      idx: 0,
      subProgress: 0,
      paused: false,
      pauseHeartbeatTick: 0,
      lastSpeedKmh: 21.0,
      lastTickWallMs: Date.now()
    };

    if (showTrafficCars) {
      syncTrafficCarsForTrip(tripId, state.myRoute.polyline);
    }

    state.activeSimulators.set(tripId, sim);
    ensureBackgroundSimulatorTicker();
    stepSimulator(sim);
    updateDemoButtonsState();
    showToast(`🚚 Xe ${me.vehiclePlate} bắt đầu lăn bánh!`, "info");
  }

  function stopSimulator(tripId) {
    if (state.activeSimulators.has(tripId)) {
      state.activeSimulators.delete(tripId);
    }
    stopBackgroundTickerIfIdle();
    clearTrafficCarsForTrip(tripId);
  }

  async function stepSimulator(sim) {
    if (sim.inFlight) return;
    sim.inFlight = true;
    try {
      const nowMs = Date.now();
      // Tính ĐÚNG số giây thực tế đã trôi qua theo đồng hồ hệ thống (kể cả khi chuyển sang tab khác/ứng dụng khác!)
      const rawElapsedSec = (nowMs - (sim.lastTickWallMs || nowMs)) / 1000;
      const elapsedSec = Math.max(0.25, Math.min(3600, rawElapsedSec));
      sim.lastTickWallMs = nowMs;

      const pts = sim.polyline;
      if (!pts || pts.length < 2 || sim.idx >= pts.length - 1) {
        stopSimulator(sim.tripId);
        updateDemoButtonsState();
        showToast("🎉 Xe đã đến chi nhánh giao hàng!", "info");
        return;
      }

      const curPt = pts[sim.idx];
      const nextPt = pts[sim.idx + 1];
      const curLat = curPt.lat + (nextPt.lat - curPt.lat) * sim.subProgress;
      const curLng = curPt.lng + (nextPt.lng - curPt.lng) * sim.subProgress;

      // Khi xe ĐANG TẠM DỪNG: giữ nguyên tọa độ đứng yên và gửi nhịp GPS 0 km/h mỗi 3 giây
      // để Live ETA trên Backend tiếp tục tịnh tiến theo thời gian thực!
      if (sim.paused) {
        sim.pauseHeartbeatTick = (sim.pauseHeartbeatTick || 0) + 1;
        if (sim.pauseHeartbeatTick === 1 || sim.pauseHeartbeatTick % 3 === 0) {
          await sendGpsPing({
            tripId: sim.tripId,
            lat: Number(curLat.toFixed(6)),
            lng: Number(curLng.toFixed(6)),
            currentSpeed: 0.0,
            timestamp: new Date().toISOString()
          });
        }
        return;
      }

      // Kiểm tra xem xe có đang đi vào vùng kẹt đỏ hay đang chạy trên ĐƯỜNG CHÍNH (Major Road) không
      let inHeavyZone = false;
      let zoneLimitKmh = 99;
      for (const z of state.congestionZones.filter((x) => x.isActive)) {
        if (haversineMeters(curLat, curLng, z.latitude, z.longitude) <= (z.radiusMeters || 600)) {
          inHeavyZone = true;
          zoneLimitKmh = Math.min(zoneLimitKmh, z.congestionSpeedKmh || 7.5);
        }
      }

      const onMajorRoad = !!(curPt.isMajorRoad || nextPt.isMajorRoad);

      // Tính vị trí dọc tuyến của xe tải để tương tác thật với các xe con chạy chậm/ùn tắc ngay phía trước!
      const segLenCur = Math.max(0.5, haversineMeters(curPt.lat, curPt.lng, nextPt.lat, nextPt.lng));
      const truckDistM = (sim.cumLen?.[sim.idx] ?? 0) + segLenCur * sim.subProgress;
      const slowCarAheadKmh = getSlowestCarAheadKmh(sim.tripId, truckDistM);

      // Vận tốc xe tải nội đô TP.HCM sát thực tế:
      // - Vùng kẹt đỏ: 5.5 - 9.5 km/h
      // - Bị kẹt sau đuôi xe con chạy chậm: 7 - 15 km/h
      // - Giờ cao điểm trên ĐƯỜNG CHÍNH: 11 - 16 km/h (đường nhánh 15 - 19 km/h)
      // - Đường thông thoáng: 21 - 27 km/h trên đường chính, 15 - 20 km/h trên đường nhánh
      let speedKmh;
      if (inHeavyZone) {
        const target = zoneLimitKmh + (Math.random() - 0.5) * 2.5;
        speedKmh = Math.max(5.5, Math.min(9.5, sim.lastSpeedKmh * 0.4 + target * 0.6));
      } else if (slowCarAheadKmh !== null) {
        const target = Math.max(6.0, slowCarAheadKmh + 0.5);
        speedKmh = Math.max(6.0, Math.min(15.5, sim.lastSpeedKmh * 0.45 + target * 0.55));
      } else if (state.isPeakHour && onMajorRoad) {
        const target = 13.5 + (Math.random() - 0.5) * 4.0;
        speedKmh = Math.max(10.5, Math.min(16.5, sim.lastSpeedKmh * 0.45 + target * 0.55));
      } else if (onMajorRoad) {
        const target = 24.0 + (Math.random() - 0.5) * 5.0;
        speedKmh = Math.max(20.5, Math.min(27.5, sim.lastSpeedKmh * 0.5 + target * 0.5));
      } else {
        const target = 17.5 + (Math.random() - 0.5) * 4.0;
        speedKmh = Math.max(14.5, Math.min(20.5, sim.lastSpeedKmh * 0.5 + target * 0.5));
      }

      speedKmh = Number(speedKmh.toFixed(1));
      sim.lastSpeedKmh = speedKmh;

      const speedMps = (speedKmh * 1000) / 3600;
      // Dùng đúng elapsedSec thực tế (thay vì cứng 1.0s) để xe đi đúng quãng đường & ETA khớp tuyệt đối dù chuyển tab!
      let stepDistM = speedMps * elapsedSec * state.mockMultiplier;

      while (stepDistM > 0 && sim.idx < pts.length - 1) {
        const a = pts[sim.idx];
        const b = pts[sim.idx + 1];
        const segLen = Math.max(1, haversineMeters(a.lat, a.lng, b.lat, b.lng));
        const remain = (1 - sim.subProgress) * segLen;

        if (stepDistM < remain) {
          sim.subProgress += stepDistM / segLen;
          stepDistM = 0;
        } else {
          stepDistM -= remain;
          sim.idx += 1;
          sim.subProgress = 0;
        }
      }

      const i = Math.min(sim.idx, pts.length - 1);
      const j = Math.min(i + 1, pts.length - 1);
      const lat = i === j ? pts[i].lat : pts[i].lat + (pts[j].lat - pts[i].lat) * sim.subProgress;
      const lng = i === j ? pts[i].lng : pts[i].lng + (pts[j].lng - pts[i].lng) * sim.subProgress;

      await sendGpsPing({
        tripId: sim.tripId,
        lat: Number(lat.toFixed(6)),
        lng: Number(lng.toFixed(6)),
        currentSpeed: speedKmh,
        timestamp: new Date().toISOString()
      });
    } finally {
      sim.inFlight = false;
    }
  }

  async function sendGpsPing(payload) {
    try {
      if (hubConnection && hubConnection.state === signalR.HubConnectionState.Connected) {
        await hubConnection.invoke("SendGpsUpdate", payload);
      } else {
        const res = await apiFetch("/api/tracking/live-ping", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify(payload)
        });
        // Nếu đang ở chế độ REST Fallback, cập nhật thẳng UI từ dữ liệu trả về!
        if (res?.data) {
          handleLiveTrackingUpdate(res.data);
        }
      }
    } catch (err) {
      console.warn("Send GPS error:", err);
    }
  }

  function updateDemoButtonsState() {
    const me = getSelectedMember();
    const activeSim = me?.activeTripId ? state.activeSimulators.get(me.activeTripId) : null;

    if (!activeSim) {
      el.btnMockToggle.textContent = "▶ Xuất phát";
    } else if (activeSim.paused) {
      el.btnMockToggle.textContent = "▶ Tiếp tục";
    } else {
      el.btnMockToggle.textContent = "⏸ Tạm dừng xe";
    }
    el.btnJamAhead.classList.toggle("active", state.isJamAheadActive);
    el.btnJamAhead.textContent = state.isJamAheadActive
      ? "🚦 ĐANG ÙN TẮC (Bấm tắt)"
      : "🚦 Ùn tắc phía trước";

    el.btnPeakToggle.classList.toggle("active-toggle", state.isPeakHour);
    el.btnPeakToggle.textContent = state.isPeakHour ? "🕒 Giờ cao điểm: BẬT" : "🕒 Giờ cao điểm: Tắt";
  }

  // ================= ACTIONS =================
  el.btnUseMyLocation.addEventListener("click", () => detectAndSetCurrentLocationAsDepot({ interactive: true }));
  el.btnSearchDepotAddress.addEventListener("click", () => searchAndSetDepotByAddress());
  el.depotAddressInput.addEventListener("keydown", (e) => {
    if (e.key === "Enter") {
      e.preventDefault();
      searchAndSetDepotByAddress();
    }
  });

  if (el.btnPreviewRoute) {
    el.btnPreviewRoute.addEventListener("click", async () => {
      const me = getSelectedMember();
      if (!me) return;
      await previewRouteForDriver(me.driverId);
    });
  }

  el.btnPinDestination.addEventListener("click", () => {
    state.pinningDestinationMode = !state.pinningDestinationMode;
    el.btnPinDestination.textContent = state.pinningDestinationMode
      ? "🎯 Chọn điểm đến trên Map..."
      : "🎯 Ghim điểm đến";
    map.getContainer().style.cursor = state.pinningDestinationMode ? "crosshair" : "";
    if (state.pinningDestinationMode) {
      showToast("🎯 Hãy click 1 điểm trên bản đồ để ước tính tuyến đường & thời gian giao trước khi xuất phát!", "info");
    }
  });

  map.on("click", async (e) => {
    if (state.pinningDestinationMode) {
      state.pinningDestinationMode = false;
      el.btnPinDestination.textContent = "⏳ Đang tính tuyến...";
      el.btnPinDestination.disabled = true;
      map.getContainer().style.cursor = "";

      const me = getSelectedMember();
      if (!me) {
        el.btnPinDestination.disabled = false;
        el.btnPinDestination.textContent = "🎯 Ghim điểm đến";
        return;
      }

      if (me.activeTripId) stopSimulator(me.activeTripId);

      try {
        // Giai đoạn 1: chỉ ước tính & vẽ sẵn tuyến đường từ Kho tới điểm ghim (chưa chạy EMA cho tới khi bấm Bắt đầu giao!)
        await previewRouteForDriver(me.driverId, {
          destLat: Number(e.latlng.lat.toFixed(6)),
          destLng: Number(e.latlng.lng.toFixed(6))
        });
      } finally {
        el.btnPinDestination.disabled = false;
        el.btnPinDestination.textContent = "🎯 Ghim điểm đến";
      }
    }
  });

  function clearLocalMapRouteCaches({ allDrivers = false } = {}) {
    // Hủy chế độ ghim điểm nếu đang bật
    state.pinningDestinationMode = false;
    el.btnPinDestination.textContent = "🎯 Ghim điểm đến";
    map.getContainer().style.cursor = "";

    // Xóa sạch cache tuyến đường, bản xem trước & trạng thái live phía trình duyệt
    state.previewRouteData = null;
    state.myRoute = null;
    state.myLiveState = null;
    myRouteLayer.clearLayers();
    myStopsLayer.clearLayers();
    jamZoneLayer.clearLayers();

    if (allDrivers) {
      state.fleet.forEach((f) => {
        if (f.state === "IN_TRANSIT") {
          f.state = f.pendingOrderCount > 0 ? "READY_AT_DEPOT" : "IDLE_AT_DEPOT";
        }
      });
      allOtherRoutesLayer.clearLayers();
      clearAllTrafficCars();
      for (const raf of markerAnimations.values()) cancelAnimationFrame(raf);
      markerAnimations.clear();
      for (const marker of fleetMarkers.values()) map.removeLayer(marker);
      fleetMarkers.clear();
    } else {
      const me = getSelectedMember();
      if (me) {
        if (me.state === "IN_TRANSIT") {
          me.state = me.pendingOrderCount > 0 ? "READY_AT_DEPOT" : "IDLE_AT_DEPOT";
        }
        if (me.activeTripId) clearTrafficCarsForTrip(me.activeTripId);
        const raf = markerAnimations.get(me.driverId);
        if (raf) cancelAnimationFrame(raf);
        markerAnimations.delete(me.driverId);
        const marker = fleetMarkers.get(me.driverId);
        if (marker) {
          map.removeLayer(marker);
          fleetMarkers.delete(me.driverId);
        }
      }
    }
  }

  document.addEventListener("keydown", (e) => {
    if (e.key === "Escape" && state.pinningDestinationMode) {
      state.pinningDestinationMode = false;
      el.btnPinDestination.textContent = "🎯 Ghim điểm đến";
      map.getContainer().style.cursor = "";
      showToast("Đã hủy chế độ ghim điểm đến.", "info");
    }
  });

  el.btnResetAllFleet.addEventListener("click", async () => {
    state.isResetting = true;
    for (const tripId of Array.from(state.activeSimulators.keys())) {
      stopSimulator(tripId);
    }
    clearLocalMapRouteCaches({ allDrivers: true });

    try {
      await apiFetch("/api/fleet-board/reset-all", { method: "POST" });
      showToast("↺ Đã đưa cả 4 xe về Kho & xóa sạch toàn bộ tuyến / cache trước đó!", "info");
      await refreshFleetBoard(true);
      map.setView([state.depotLat, state.depotLng], 14, { animate: true });
    } catch (err) {
      showToast(`Lỗi reset đội xe: ${err.message}`, "error");
    } finally {
      state.isResetting = false;
    }
  });

  el.driverSelect.addEventListener("change", () => {
    if (el.driverSelect.value) {
      // Giữ nguyên mức zoom & vị trí bản đồ hiện tại khi đổi tài xế trên dropdown
      switchDriverView(Number(el.driverSelect.value), { fitMap: false });
    }
  });

  el.btnStartDelivery.addEventListener("click", async () => {
    const me = getSelectedMember();
    if (!me) return;

    el.btnStartDelivery.disabled = true;
    el.btnStartDelivery.textContent = "⏳ Đang tải lộ trình...";
    setMapLoading(true, "Đang khởi tạo chuyến giao & tính dự kiến đến nơi...");
    try {
      const res = await apiFetch(`/api/fleet-board/drivers/${me.driverId}/start`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          depotLat: state.depotLat,
          depotLng: state.depotLng,
          depotAddress: state.depotAddress
        })
      });

      state.previewRouteData = null;
      showToast(`▶ ${res.message}`, "info");
      setMockSpeedMultiplier(1, { silent: true });
      await refreshFleetBoard(true);
      fitMapToMyRoute();

      // Giai đoạn 2: xe bắt đầu lăn bánh ở tốc độ 1x và kích hoạt Live ETA (EMA) realtime!
      const updatedMe = getSelectedMember();
      if (updatedMe?.activeTripId && !state.activeSimulators.has(updatedMe.activeTripId)) {
        toggleMockForCurrentDriver();
      }
    } catch (err) {
      showToast(`❌ ${err.message}`, "error");
    } finally {
      setMapLoading(false);
      el.btnStartDelivery.disabled = false;
      el.btnStartDelivery.textContent = "▶ Bắt đầu giao hàng";
    }
  });

  el.btnPushOrder.addEventListener("click", async () => {
    const me = getSelectedMember();
    if (!me) return;

    el.btnPushOrder.disabled = true;
    try {
      const res = await apiFetch("/api/fleet-board/orders/push-to-driver", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          driverId: me.driverId,
          branchCode: el.branchPushSelect.value,
          cargoDescription: el.cargoInput.value.trim() || null,
          cargoWeightKg: 190,
          depotLat: state.depotLat,
          depotLng: state.depotLng
        })
      });

      el.cargoInput.value = "";
      showToast(`📷 ${res.message}`, "info");
      await refreshFleetBoard(true);
    } catch (err) {
      showToast(`❌ ${err.message}`, "error");
    } finally {
      el.btnPushOrder.disabled = false;
    }
  });

  // Demo controls
  document.querySelectorAll(".speed-pill").forEach((btn) => {
    btn.addEventListener("click", () => {
      setMockSpeedMultiplier(btn.dataset.multiplier, { silent: false });
    });
  });

  el.btnMockToggle.addEventListener("click", () => toggleMockForCurrentDriver());

  el.btnJamAhead.addEventListener("click", async () => {
    const me = getSelectedMember();
    if (!me?.activeTripId) return;

    try {
      const enable = !state.isJamAheadActive;
      await apiFetch("/api/fleet-board/simulation/jam-ahead", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ tripId: me.activeTripId, enable })
      });
      showToast(
        enable ? "🔥 Đã tạo vùng kẹt đỏ ngay phía trước tuyến đang chạy!" : "🟢 Đã giải tỏa kẹt xe phía trước.",
        enable ? "warn" : "info"
      );
    } catch (err) {
      showToast(`Lỗi bật kẹt xe: ${err.message}`, "error");
    }
  });

  el.btnPeakToggle.addEventListener("click", async () => {
    try {
      await apiFetch("/api/simulation/peak-hour", {
        method: "PATCH",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          isPeakHour: !state.isPeakHour,
          peakHourSpeedMultiplier: 0.65,
          updatedBy: "DriverDemo"
        })
      });
    } catch (err) {
      showToast(`Lỗi giờ cao điểm: ${err.message}`, "error");
    }
  });

  if (el.btnTrafficCarsToggle) {
    el.btnTrafficCarsToggle.addEventListener("click", () => {
      showTrafficCars = !showTrafficCars;
      el.btnTrafficCarsToggle.classList.toggle("active-toggle", showTrafficCars);
      el.btnTrafficCarsToggle.textContent = showTrafficCars ? "🚗 Mật độ xe: BẬT" : "🚗 Mật độ xe: Tắt";
      if (showTrafficCars) {
        const me = getSelectedMember();
        if (me?.activeTripId && state.myRoute?.polyline) {
          syncTrafficCarsForTrip(me.activeTripId, state.myRoute.polyline);
        }
        if (showAllDriverRoutes) renderAllActiveDriverRoutesOverlay();
        showToast("🚗 Đã bật hiển thị mật độ phương tiện trên tuyến!", "info");
      } else {
        clearAllTrafficCars();
        showToast("Đã ẩn mật độ phương tiện trên bản đồ.", "info");
      }
    });
  }

  el.btnResetTrip.addEventListener("click", async () => {
    const me = getSelectedMember();
    if (!me) return;
    state.isResetting = true;
    if (me.activeTripId) stopSimulator(me.activeTripId);
    clearLocalMapRouteCaches({ allDrivers: false });

    try {
      await apiFetch(`/api/fleet-board/drivers/${me.driverId}/reset`, { method: "POST" });
      showToast(`↺ Đã đưa xe ${me.vehiclePlate} về Kho & xóa sạch tuyến / cache cũ!`, "info");
      await refreshFleetBoard(true);
      map.setView([state.depotLat, state.depotLng], 14, { animate: true });
    } catch (err) {
      showToast(`Lỗi reset: ${err.message}`, "error");
    } finally {
      state.isResetting = false;
    }
  });

  if (el.btnShowAllRoutes) {
    el.btnShowAllRoutes.addEventListener("click", async () => {
      showAllDriverRoutes = !showAllDriverRoutes;
      el.btnShowAllRoutes.textContent = showAllDriverRoutes
        ? "👁️ Tuyến tất cả xe: BẬT"
        : "👁️ Tuyến tất cả xe: Tắt";
      el.btnShowAllRoutes.classList.toggle("active-toggle", showAllDriverRoutes);
      if (showAllDriverRoutes) {
        await renderAllActiveDriverRoutesOverlay();
        showToast("👁️ Chế độ Quản lý kho: đang hiển thị tuyến của tất cả các tài xế đang chạy!", "info");
      } else {
        allOtherRoutesLayer.clearLayers();
      }
    });
  }

  if (el.btnTogglePoiLayer) {
    el.btnTogglePoiLayer.addEventListener("click", async () => {
      showVietnamPois = !showVietnamPois;
      el.btnTogglePoiLayer.classList.toggle("active-toggle", showVietnamPois);
      el.btnTogglePoiLayer.textContent = showVietnamPois ? "🏥 Địa điểm VN: BẬT" : "🏥 Địa điểm VN: Tắt";
      if (showVietnamPois) {
        if (map.getZoom() < 14) {
          map.setZoom(14);
        }
        await fetchAndRenderVietnamPois({ showLoadingToast: true });
      } else {
        if (poiAbortCtrl) poiAbortCtrl.abort();
        vietnamPoiLayer.clearLayers();
      }
    });
  }

  // ================= LÀM MỚI LƯU LƯỢNG GIAO THÔNG & BẢN ĐỒ TỨC THÌ (KHÔNG LAG, KHÔNG DỪNG XE) =================
  async function refreshRealtimeTrafficAndMap({ silent = false } = {}) {
    if (el.btnRefreshTrafficMap && !silent) {
      el.btnRefreshTrafficMap.disabled = true;
      el.btnRefreshTrafficMap.textContent = "⏳ Đang cập nhật...";
    }

    try {
      // Nếu lúc mở trang đầu tiên mạng chập chờn chưa đọc được config TomTom -> tự đọc lại & bật ngay lớp viền giao thông thật!
      if (!state.tomtomEnabled) {
        await loadMapProviderConfig();
        if (state.tomtomEnabled && !state.tomtomTrafficOverlayOn) {
          setTomTomTrafficOverlay(true, { silent: true });
        }
      }

      // 1. Làm mới nhẹ lớp phủ kẹt xe thật (TomTom Traffic Flow) bằng cách tăng version cache O(1)
      if (state.tomtomEnabled) {
        const verRes = await apiFetch("/api/map-proxy/refresh-traffic", { method: "POST" }).catch(() => null);
        const version = verRes?.data?.version || Date.now();
        if (state.tomtomTrafficOverlayOn) {
          tomtomTrafficFlowLayer.setUrl(`/api/map-proxy/tomtom/traffic/{z}/{x}/{y}.png?v=${version}`);
        }
      }

      // 2. Nếu đang xem tuyến chạy thật hoặc tuyến ước tính -> tải lại lưu lượng đông đúc mới nhất trên chính tuyến đó!
      const me = getSelectedMember();
      if (!silent && me) {
        if (me.state === "IN_TRANSIT" && me.activeTripId) {
          const freshRouteRes = await apiFetch(`/api/routes/trips/${me.activeTripId}/cached?forceReroute=true`);
          if (freshRouteRes?.data) {
            state.myRoute = freshRouteRes.data;
            renderMyRouteAndStops();
            const sim = state.activeSimulators.get(me.activeTripId);
            if (sim) {
              // Giữ nguyên tiến độ xe đang chạy, không nhảy ngược về Kho!
              sim.polyline = freshRouteRes.data.polyline;
              sim.cumLen = buildPolylineMetrics(freshRouteRes.data.polyline).cum;
              sim.idx = Math.min(sim.idx, Math.max(0, sim.polyline.length - 2));
            }
          }
          if (showAllDriverRoutes) await renderAllActiveDriverRoutesOverlay();
        } else if (state.previewRouteData) {
          await previewRouteForDriver(me.driverId, { forceRefresh: true });
        }
      }

      forceFullMapRender();

      if (!silent) {
        const delayMins = Math.round((state.myRoute?.delaySeconds || 0) / 60);
        showToast(
          delayMins >= 1
            ? `↻ Đã cập nhật lưu lượng giao thông mới nhất (độ trễ thực tế +${delayMins} phút)!`
            : "↻ Đã cập nhật bản đồ & lưu lượng giao thông thời gian thực mới nhất!",
          "info"
        );
      }
    } catch (err) {
      if (!silent) showToast(`Lỗi làm mới giao thông: ${err.message}`, "warn");
    } finally {
      if (el.btnRefreshTrafficMap && !silent) {
        el.btnRefreshTrafficMap.disabled = false;
        el.btnRefreshTrafficMap.textContent = "↻ Làm mới Map";
      }
    }
  }

  if (el.btnRefreshTrafficMap) {
    el.btnRefreshTrafficMap.addEventListener("click", () => refreshRealtimeTrafficAndMap({ silent: false }));
  }

  // Chỉ tự động làm mới lớp kẹt xe thật mỗi 3 phút KHI ĐANG CÓ XE CHẠY (nếu treo web mà không giao hàng -> 0 lượt API!)
  setInterval(() => {
    const hasRunningTruck = state.fleet.some((f) => f.state === "IN_TRANSIT");
    if (!document.hidden && hasRunningTruck && state.tomtomEnabled && state.tomtomTrafficOverlayOn) {
      refreshRealtimeTrafficAndMap({ silent: true });
    }
  }, 180_000);

  el.btnFitAll.addEventListener("click", () => fitMapToMyRoute());
  el.btnFocusMine.addEventListener("click", () => {
    const me = getSelectedMember();
    if (!me) return;
    if (me.state === "IN_TRANSIT") {
      map.setView([me.currentLat, me.currentLng], 15, { animate: true });
    } else {
      map.setView([state.depotLat, state.depotLng], 15, { animate: true });
    }
  });

  // Dropdown chọn loại bản đồ (TomTom Thực tế / OSM Hiện đại / OSM Chi tiết VN / Ban đêm / Esri)
  el.btnToggleMapStyle.addEventListener("click", (e) => {
    e.stopPropagation();
    if (!el.mapStyleDropdown) return;
    const isHidden = el.mapStyleDropdown.classList.toggle("hidden");
    el.btnToggleMapStyle.setAttribute("aria-expanded", String(!isHidden));
  });

  if (el.mapStyleDropdown) {
    el.mapStyleDropdown.addEventListener("click", (e) => e.stopPropagation());
    el.mapStyleDropdown.querySelectorAll(".map-style-option").forEach((btn) => {
      btn.addEventListener("click", () => {
        const styleId = btn.dataset.mapStyle;
        applyMapStyle(styleId, { save: true, silent: false });
        el.mapStyleDropdown.classList.add("hidden");
        el.btnToggleMapStyle.setAttribute("aria-expanded", "false");
      });
    });
  }

  if (el.chkTomTomTrafficOverlay) {
    el.chkTomTomTrafficOverlay.addEventListener("change", () => {
      setTomTomTrafficOverlay(el.chkTomTomTrafficOverlay.checked, { silent: false });
    });
  }

  document.addEventListener("click", () => {
    if (el.mapStyleDropdown && !el.mapStyleDropdown.classList.contains("hidden")) {
      el.mapStyleDropdown.classList.add("hidden");
      el.btnToggleMapStyle.setAttribute("aria-expanded", "false");
    }
  });

  // Expose minimal safe hook cho Warehouse Portal (invalidateSize khi chuyển tab Map <-> Schedule <-> CRUD)
  function forceFullMapRender() {
    map.invalidateSize({ animate: false });
    activeBaseLayer?.getMaplibreMap?.()?.resize();
    if (state.tomtomTrafficOverlayOn && map.hasLayer(tomtomTrafficFlowLayer)) {
      tomtomTrafficFlowLayer.redraw();
    }
  }

  window.CafeFleetMap = {
    invalidateMap: () => {
      setTimeout(forceFullMapRender, 60);
      setTimeout(forceFullMapRender, 320);
    },
    refreshBoard: () => refreshFleetBoard(true),
    getDepotCoords: () => ({ lat: state.depotLat, lng: state.depotLng })
  };

  // ================= BOOTSTRAP (LOAD TỨC THÌ VỊ TRÍ HIỆN TẠI ĐẦY ĐỦ 100% KHUNG BẢN ĐỒ) =================
  (async () => {
    // 1. Kết nối SignalR ĐẦU TIÊN (chạy song song không chặn giao diện bản đồ)
    initSignalR();

    // 2. Nạp cấu hình dữ liệu lưu lượng TomTom & danh sách 4 xe song song ngay lập tức tại đúng tọa độ hiện tại (zoom 15)
    // Luôn dùng nền bản đồ OSM Hiện đại (đầy đủ địa điểm Việt Nam) + tự phủ lớp lưu lượng giao thông thật của TomTom nếu có Key!
    const configPromise = loadMapProviderConfig().then(() => {
      try {
        let savedStyle = "osm_liberty";
        try {
          const s = localStorage.getItem(MAP_STYLE_STORAGE_KEY);
          if (s && MAP_STYLES.some((x) => x.id === s)) savedStyle = s;
        } catch {
          // ignore
        }
        applyMapStyle(savedStyle, { save: false, silent: true, redrawRoutes: false });
        if (state.tomtomEnabled) {
          setTomTomTrafficOverlay(true, { silent: true });
        }
      } catch (err) {
        console.error("Map style init fallback:", err);
        applyMapStyle("esri", { save: false, silent: true, redrawRoutes: false });
      }
    });

    await Promise.all([configPromise, refreshFleetBoard(false)]);

    // 3. Đảm bảo bản đồ căn đúng tâm vị trí hiện tại & nạp đủ 100% tile phủ kín toàn khung hình
    map.setView([state.depotLat, state.depotLng], 15, { animate: false });
    forceFullMapRender();
    setTimeout(forceFullMapRender, 250);

    // 4. Nếu chưa từng lưu vị trí Kho thủ công -> tự định vị GPS thật chạy nền và tự bay tới ngay khi bắt được sóng!
    if (!hadSavedDepotAtBoot) {
      detectAndSetCurrentLocationAsDepot({ interactive: true });
    }
  })();
})();
