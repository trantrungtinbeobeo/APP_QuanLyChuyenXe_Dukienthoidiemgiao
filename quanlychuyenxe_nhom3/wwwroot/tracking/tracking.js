(() => {
  const VN_TIME_ZONE = "Asia/Ho_Chi_Minh";

  const state = {
    // Vị trí Kho mặc định (tự cập nhật bằng Geolocation thật của máy nếu người dùng cho phép)
    depotLat: 10.8018,
    depotLng: 106.7147,
    depotAddress: "Kho Tổng Nguyên Liệu Cà Phê (Vị trí hiện tại)",
    usingRealGpsDepot: false,
    pickingDepotMode: false,
    pinningDestinationMode: false,

    fleet: [],
    selectedDriverId: null,
    myRoute: null,
    myLiveState: null,
    isPeakHour: false,
    isJamAheadActive: false,
    congestionZones: [],
    mapStyle: "esri",

    // Mock GPS chạy độc lập theo từng chuyến đang chạy (để khi đổi tài khoản sang tài xế khác, xe cũ VẪN tiếp tục chạy trên map!)
    activeSimulators: new Map(), // tripId -> { timer, polyline, idx, subProgress, multiplier, driverId }
    mockMultiplier: 20
  };

  // ================= DOM =================
  const el = {
    signalrPill: document.getElementById("signalrPill"),
    signalrText: document.getElementById("signalrText"),
    btnUseMyLocation: document.getElementById("btnUseMyLocation"),
    btnPickDepotOnMap: document.getElementById("btnPickDepotOnMap"),
    btnResetAllFleet: document.getElementById("btnResetAllFleet"),
    driverSelect: document.getElementById("driverSelect"),
    globalAlert: document.getElementById("globalAlert"),
    toastContainer: document.getElementById("toastContainer"),

    bannerContext: document.getElementById("bannerContext"),
    etaHeadline: document.getElementById("etaHeadline"),
    btnStartDelivery: document.getElementById("btnStartDelivery"),
    trafficBadge: document.getElementById("trafficBadge"),
    trafficBadgeText: document.getElementById("trafficBadgeText"),
    advisoryBanner: document.getElementById("advisoryBanner"),
    advisoryText: document.getElementById("advisoryText"),
    progressWrap: document.getElementById("progressWrap"),
    originLabel: document.getElementById("originLabel"),
    destLabel: document.getElementById("destLabel"),
    progressPercentText: document.getElementById("progressPercentText"),
    progressBarFill: document.getElementById("progressBarFill"),
    subRemainingKm: document.getElementById("subRemainingKm"),
    subSpeed: document.getElementById("subSpeed"),
    subLastTime: document.getElementById("subLastTime"),

    btnFitAll: document.getElementById("btnFitAll"),
    btnFocusMine: document.getElementById("btnFocusMine"),
    btnToggleMapStyle: document.getElementById("btnToggleMapStyle"),
    btnPinDestination: document.getElementById("btnPinDestination"),

    demoBar: document.getElementById("demoBar"),
    btnMockToggle: document.getElementById("btnMockToggle"),
    btnJamAhead: document.getElementById("btnJamAhead"),
    btnPeakToggle: document.getElementById("btnPeakToggle"),
    btnOffRoute: document.getElementById("btnOffRoute"),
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

  // ================= LEAFLET MAP (Esri World Street Map + OSM - Miễn phí 100%, 0 API Key) =================
  const map = L.map("map", { zoomControl: true }).setView([state.depotLat, state.depotLng], 12);

  const esriStreetLayer = L.tileLayer(
    "https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}",
    {
      maxZoom: 19,
      attribution: "Tiles &copy; Esri &mdash; OpenStreetMap"
    }
  );

  const osmLayer = L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
    maxZoom: 19,
    attribution: "&copy; OpenStreetMap contributors"
  });

  esriStreetLayer.addTo(map);

  const depotLayer = L.layerGroup().addTo(map);
  const myRouteLayer = L.layerGroup().addTo(map);
  const myStopsLayer = L.layerGroup().addTo(map);
  const jamZoneLayer = L.layerGroup().addTo(map);
  const fleetMarkers = new Map(); // driverId -> L.Marker
  const markerAnimations = new Map(); // driverId -> requestAnimationFrame id

  function animateMarkerSmoothly(driverId, marker, targetLat, targetLng, durationMs = 950) {
    const prevRaf = markerAnimations.get(driverId);
    if (prevRaf) cancelAnimationFrame(prevRaf);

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
      setConnStatus("offline", "SignalR chưa tải");
      return;
    }

    hubConnection = new signalR.HubConnectionBuilder()
      .withUrl("/hubs/tracking")
      .withAutomaticReconnect([0, 2000, 5000])
      .build();

    // Nhận vị trí real-time của BẤT KỲ xe nào trong 4 xe đang chạy!
    hubConnection.on("ReceiveLiveTrackingUpdate", (u) => {
      if (!u) return;

      // 1. Cập nhật vị trí marker trên bản đồ chung cho ĐÚNG chiếc xe đó (kể cả khi đang đăng nhập tài khoản khác!)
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

      // 2. CHỈ vẽ tuyến & cập nhật Live ETA nếu đúng là chuyến của TÀI KHOẢN ĐANG CHỌN!
      const myMember = getSelectedMember();
      if (myMember && myMember.activeTripId === u.tripId) {
        if (u.wasRerouted && u.updatedRoute) {
          state.myRoute = u.updatedRoute;
          renderMyRouteAndStops();
          const sim = state.activeSimulators.get(u.tripId);
          if (sim) {
            sim.polyline = u.updatedRoute.polyline;
            sim.idx = 0;
            sim.subProgress = 0;
          }
          showToast("🔀 Lệch tuyến > 50m: Backend đã tự gọi OSRM vẽ lại tuyến mới!", "warn");
        }
        renderMyLiveBanner(u);
      }
    });

    hubConnection.on("ReceiveSimulationStateChanged", async (simState) => {
      if (!simState) return;
      state.isPeakHour = !!simState.isPeakHour;
      state.congestionZones = simState.congestionZones || [];
      state.isJamAheadActive = state.congestionZones.some((z) => z.code === "DEMO_AHEAD" && z.isActive);

      updateDemoButtonsState();
      renderJamZonesOnMap();

      const myMember = getSelectedMember();
      if (myMember && myMember.state === "IN_TRANSIT" && myMember.activeTripId) {
        await loadMyActiveRouteAndLiveState(myMember.activeTripId);
      }
    });

    hubConnection.on("ReceiveDriverOrdersUpdated", async () => {
      await refreshFleetBoard(true);
    });

    hubConnection.onreconnecting(() => setConnStatus("connecting", "Đang nối lại..."));
    hubConnection.onreconnected(async () => {
      setConnStatus("online", "SignalR Trực tiếp");
      await hubConnection.invoke("JoinAdminDashboard").catch(() => {});
    });
    hubConnection.onclose(() => setConnStatus("offline", "Mất SignalR"));

    try {
      await hubConnection.start();
      setConnStatus("online", "SignalR Trực tiếp");
      await hubConnection.invoke("JoinAdminDashboard");
    } catch (err) {
      setConnStatus("offline", "REST Fallback");
      console.warn("SignalR start error:", err);
    }
  }

  function setConnStatus(mode, text) {
    el.signalrPill.className = `conn-pill conn-${mode}`;
    el.signalrText.textContent = text;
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
  const DEPOT_STORAGE_KEY = "cafefleet_custom_depot_v1";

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

  function watchBestPositionPromise(maxWaitMs = 4500) {
    return new Promise((resolve, reject) => {
      if (!navigator.geolocation) {
        reject(new Error("UNSUPPORTED"));
        return;
      }

      let bestPos = null;
      let settled = false;
      let watchId = null;

      const finish = () => {
        if (settled) return;
        settled = true;
        if (watchId !== null) navigator.geolocation.clearWatch(watchId);
        if (bestPos) resolve(bestPos);
        else reject({ code: 3 });
      };

      const timer = setTimeout(finish, maxWaitMs);

      watchId = navigator.geolocation.watchPosition(
        (pos) => {
          if (!bestPos || pos.coords.accuracy < bestPos.coords.accuracy) {
            bestPos = pos;
          }
          // Nếu đạt độ chính xác tốt (<= 60m) thì chốt ngay không cần chờ thêm
          if (pos.coords.accuracy <= 60) {
            clearTimeout(timer);
            finish();
          }
        },
        (err) => {
          if (!bestPos) {
            clearTimeout(timer);
            if (!settled) {
              settled = true;
              if (watchId !== null) navigator.geolocation.clearWatch(watchId);
              reject(err);
            }
          }
        },
        {
          enableHighAccuracy: true,
          timeout: maxWaitMs,
          maximumAge: 0
        }
      );
    });
  }

  async function detectAndSetCurrentLocationAsDepot({ interactive = false } = {}) {
    el.btnUseMyLocation.disabled = true;
    el.btnUseMyLocation.textContent = "⏳ Đang định vị...";

    try {
      const pos = await watchBestPositionPromise(4500);
      const accuracyM = Math.round(pos.coords.accuracy || 0);

      // Hút tọa độ vừa định vị về đúng mặt đường gần nhất bằng OSRM Nearest Service
      const snapped = await snapCoordsToRoad(pos.coords.latitude, pos.coords.longitude);
      const label = snapped.roadName
        ? `${snapped.roadName} (±${accuracyM}m)`
        : `GPS hiện tại (±${accuracyM}m)`;

      applyNewDepotCoords(snapped.lat, snapped.lng, label, true);
      el.depotCoordChip.textContent = snapped.roadName
        ? `Kho: ${snapped.roadName}`
        : `Kho: ±${accuracyM}m`;

      if (accuracyM > 1500) {
        showToast(
          `⚠️ Máy tính đang định vị theo IP mạng (sai số ~${(accuracyM / 1000).toFixed(1)} km). Bạn hãy gõ tên đường vào ô "🔍 Gõ địa chỉ Kho" hoặc kéo icon 🏭 để chuẩn xác tới từng mét!`,
          "warn"
        );
      } else if (interactive) {
        showToast(`📍 Đã định vị Kho tại ${label} & gom các xe chờ về đây!`, "info");
      }

      if (interactive) {
        await refreshFleetBoard(true);
        map.setView([state.depotLat, state.depotLng], 15, { animate: true });
      }
      return true;
    } catch (err) {
      el.btnUseMyLocation.textContent = "📍 Lấy vị trí hiện tại";

      const code = err?.code;
      let reason = "Không lấy được GPS từ Windows/trình duyệt.";
      if (code === 1) {
        reason = "Trình duyệt đang chặn quyền Vị trí (bấm ổ khóa trên thanh URL → Cho phép Location).";
      } else if (code === 2) {
        reason = "Windows Location Services đang tắt.";
      } else if (code === 3) {
        reason = "Máy tính không trả về tín hiệu GPS.";
      }

      const hadSaved = loadSavedDepotIfAny();
      showToast(
        `${reason} Hãy gõ địa chỉ vào ô "🔍 Gõ địa chỉ Kho" hoặc bấm "📌 Chọn Kho trên Map"!`,
        "warn"
      );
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
      const q = encodeURIComponent(`${query}, TP. Hồ Chí Minh, Việt Nam`);
      const url = `https://nominatim.openstreetmap.org/search?format=json&limit=1&countrycodes=vn&q=${q}`;
      const res = await fetch(url, { headers: { Accept: "application/json" } });
      const items = await res.json();

      if (!Array.isArray(items) || items.length === 0) {
        showToast(`Không tìm thấy địa chỉ "${query}". Hãy thử gõ tên đường rõ hơn (VD: 188 Lê Văn Việt, Quận 9).`, "warn");
        return;
      }

      const rawLat = Number(items[0].lat);
      const rawLng = Number(items[0].lon);
      const snapped = await snapCoordsToRoad(rawLat, rawLng);
      const shortName = snapped.roadName || query;

      applyNewDepotCoords(snapped.lat, snapped.lng, shortName, false);
      el.depotCoordChip.textContent = `Kho: ${shortName}`;
      showToast(`📍 Đã đặt Kho chính xác tại "${shortName}" & gom 4 xe về đây!`, "info");

      await refreshFleetBoard(true);
      map.setView([state.depotLat, state.depotLng], 15, { animate: true });
    } catch (err) {
      showToast(`Lỗi tìm địa chỉ: ${err.message}`, "error");
    } finally {
      el.btnSearchDepotAddress.disabled = false;
      el.btnSearchDepotAddress.textContent = "Tìm";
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

    // Xóa sạch tuyến đường của tài khoản cũ (CHỈ vẽ tuyến của chính tài khoản đang chọn khi đã bấm Bắt đầu!)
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
        map.setView([state.depotLat, state.depotLng], 13, { animate: true });
      }
    }

    updateDemoButtonsState();
  }

  async function loadMyActiveRouteAndLiveState(tripId) {
    try {
      const [routeRes, liveRes] = await Promise.all([
        apiFetch(`/api/routes/trips/${tripId}/cached`),
        apiFetch(`/api/tracking/trips/${tripId}/live-state`)
      ]);

      state.myRoute = routeRes.data;
      state.myLiveState = liveRes.data;

      renderMyRouteAndStops();
      if (state.myLiveState) {
        renderMyLiveBanner(state.myLiveState);
      }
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
        switchDriverView(dId, { fitMap: true });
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
              <span class="eta-chip">${isDone ? "Đã giao" : `ETA ${etaStr}`}</span>
              ${
                !isDone && member.state === "IN_TRANSIT"
                  ? `<button class="btn btn-ghost btn-sm btn-deliver-order" data-order-id="${o.id}" type="button">✓ Giao xong</button>`
                  : ""
              }
            </div>
          </div>
        `;
      })
      .join("");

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
      el.bannerContext.textContent = `${me.driverName} (${me.vehiclePlate}) • Sẵn sàng khởi hành từ Vị trí hiện tại`;
      el.etaHeadline.textContent = `Có ${me.pendingOrderCount} đơn giao ${
        me.destinationBranchName || "chi nhánh"
      } • Bấm Bắt đầu để vẽ tuyến & tính ETA`;
      el.btnStartDelivery.classList.remove("hidden");
    } else {
      el.bannerContext.textContent = `${me.driverName} (${me.vehiclePlate}) • Đang chờ tại Kho`;
      el.etaHeadline.textContent = `Chưa có đơn hàng • Hãy quét ML Kit đẩy đơn vào tài khoản này`;
      el.btnStartDelivery.classList.add("hidden");
    }
  }

  function renderMyLiveBanner(u) {
    el.btnStartDelivery.classList.add("hidden");
    el.trafficBadge.classList.remove("hidden");
    el.progressWrap.classList.remove("hidden");

    const etaStr = formatVnHourMinute(u.broadcastEtaUtc);
    const remainMins = u.estimatedRemainingMinutes ?? 0;
    const remainKm = Number(u.remainingDistanceKm ?? 0).toFixed(1);

    el.bannerContext.textContent = `${u.driverName} (${u.vehiclePlate}) • ${u.tripCode}${
      u.nextStop ? ` • Điểm kế: ${u.nextStop.customerName}` : ""
    }`;
    el.etaHeadline.textContent = `Dự kiến đến lúc ${etaStr} • Còn ${remainMins} phút • ${remainKm} km`;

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

    const me = getSelectedMember();
    el.originLabel.textContent = state.usingRealGpsDepot ? "📍 Kho (GPS hiện tại)" : "📍 Kho Trung Tâm";
    el.destLabel.textContent = u.nextStop?.customerName || me?.destinationBranchName || "Chi nhánh đích";

    const pct = Math.min(100, Math.max(0, Number(u.completionPercent ?? 0)));
    el.progressPercentText.textContent = `${pct.toFixed(0)}%`;
    el.progressBarFill.style.width = `${pct}%`;

    el.subRemainingKm.textContent = `${remainKm} km`;
    const rawSpd = Number(u.rawSpeedKmh ?? 0);
    const emaSpd = Number(u.smoothedSpeedKmh ?? 0);
    const stopTag = rawSpd <= 0.5 ? " • ⏸ Đang dừng xe" : "";
    el.subSpeed.textContent = `${emaSpd.toFixed(1)} km/h (GPS: ${rawSpd.toFixed(0)} km/h${stopTag})`;
    el.subLastTime.textContent = formatVnTimeSec(u.timestampUtc);
  }

  // ================= MAP LAYERS =================
  function renderDepotMarker() {
    depotLayer.clearLayers();
    const icon = L.divIcon({
      className: "",
      html: `<div class="depot-pin" title="Kéo thả để dời vị trí Kho">🏭</div>`,
      iconSize: [34, 34],
      iconAnchor: [17, 17]
    });
    const marker = L.marker([state.depotLat, state.depotLng], { icon, draggable: true })
      .bindPopup(
        `<strong>${escapeHtml(state.depotAddress)}</strong><br/>Tọa độ: ${state.depotLat}, ${state.depotLng}<br/><em>(Kéo icon này để đổi vị trí Kho &amp; gom 4 xe theo)</em>`
      )
      .addTo(depotLayer);

    marker.on("dragend", async (e) => {
      const pos = e.target.getLatLng();
      applyNewDepotCoords(pos.lat, pos.lng, "Vị trí Kho đã chọn", false);
      showToast("🏭 Đã dời Kho & gom các xe đang chờ về vị trí mới!", "info");
      await refreshFleetBoard(true);
    });
  }

  function renderAllFourTrucksOnMap() {
    const activeIds = new Set(state.fleet.map((f) => f.driverId));
    for (const [id, marker] of fleetMarkers.entries()) {
      if (!activeIds.has(id)) {
        map.removeLayer(marker);
        fleetMarkers.delete(id);
      }
    }
    state.fleet.forEach((member) => renderSingleTruckMarker(member));
  }

  function renderSingleTruckMarker(member) {
    const isMe = member.driverId === state.selectedDriverId;
    const circleClass = isMe
      ? "mine"
      : member.state === "IN_TRANSIT"
      ? "other-moving"
      : "other-idle";

    const shortName = member.driverName.split(" ").slice(-1)[0] || member.driverName;
    const label = isMe ? `Bạn (${member.vehiclePlate})` : `${shortName} (${member.vehiclePlate})`;

    const icon = L.divIcon({
      className: "",
      html: `<div class="truck-marker-wrap">
               <div class="truck-circle ${circleClass}">🚚</div>
               <div class="truck-plate-tag ${isMe ? "mine" : ""}">${escapeHtml(label)}</div>
             </div>`,
      iconSize: [110, 52],
      iconAnchor: [55, 22]
    });

    const statusStr =
      member.state === "IN_TRANSIT"
        ? `Đang giao (${member.currentSpeedKmh} km/h)`
        : member.state === "READY_AT_DEPOT"
        ? "Đang chờ xuất phát tại Kho"
        : "Đang rảnh tại Kho";

    const popupHtml = `<strong>${escapeHtml(member.driverName)} • ${escapeHtml(member.vehiclePlate)}</strong><br/>
      Trạng thái: ${statusStr}${
      !isMe && member.state === "IN_TRANSIT" ? "<br/><em>(Chế độ xem đồng nghiệp: ẩn tuyến để bản đồ gọn)</em>" : ""
    }`;

    let marker = fleetMarkers.get(member.driverId);
    if (!marker) {
      marker = L.marker([member.currentLat, member.currentLng], {
        icon,
        zIndexOffset: isMe ? 1000 : 500
      }).addTo(map);
      fleetMarkers.set(member.driverId, marker);
    } else {
      animateMarkerSmoothly(member.driverId, marker, member.currentLat, member.currentLng, 950);
      marker.setIcon(icon);
      marker.setZIndexOffset(isMe ? 1000 : 500);
    }
    marker.bindPopup(popupHtml);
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

    segments.forEach((seg) => {
      const slice = pts.slice(seg.fromIndex, seg.toIndex + 1).map((p) => [p.lat, p.lng]);
      if (slice.length < 2) return;

      const color =
        seg.trafficLevel === "RED"
          ? "#ef4444"
          : seg.trafficLevel === "ORANGE"
          ? "#f59e0b"
          : "#10b981";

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
        weight: seg.trafficLevel === "RED" ? 7 : 6,
        opacity: 0.92,
        lineCap: "round"
      })
        .bindTooltip(tooltipText, { sticky: true })
        .addTo(myRouteLayer);
    });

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

  // ================= DEMO MOCK GPS (CHẠY ĐỘC LẬP TỪNG XE ĐỂ CHUYỂN TÀI KHOẢN VẪN THẤY XE KIA CHẠY!) =================
  function toggleMockForCurrentDriver() {
    const me = getSelectedMember();
    if (!me || !me.activeTripId || !state.myRoute?.polyline?.length) {
      showToast("Hãy bấm Bắt đầu giao hàng trước khi chạy thử!", "warn");
      return;
    }

    const tripId = me.activeTripId;
    const existingSim = state.activeSimulators.get(tripId);
    if (existingSim) {
      // KHÔNG hủy nhịp GPS khi tạm dừng: chuyển sang trạng thái paused (gửi GPS 0 km/h tại chỗ để Live ETA vẫn tự cập nhật liên tục!)
      existingSim.paused = !existingSim.paused;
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
      idx: 0,
      subProgress: 0,
      paused: false,
      pauseHeartbeatTick: 0,
      lastSpeedKmh: 24.0,
      timer: null
    };

    sim.timer = setInterval(() => stepSimulator(sim), 1000);
    state.activeSimulators.set(tripId, sim);
    stepSimulator(sim);
    updateDemoButtonsState();
    showToast(`🚚 Xe ${me.vehiclePlate} bắt đầu chạy realtime!`, "info");
  }

  function stopSimulator(tripId) {
    const sim = state.activeSimulators.get(tripId);
    if (sim) {
      clearInterval(sim.timer);
      state.activeSimulators.delete(tripId);
    }
  }

  async function stepSimulator(sim) {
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

    // Vận tốc biến thiên tự nhiên êm ái theo loại đường & tình trạng giao thông (KHÔNG random dừng vô lý):
    // - Vùng kẹt đỏ: 6 - 10 km/h
    // - Giờ cao điểm trên ĐƯỜNG CHÍNH: 14 - 20 km/h (đường nhánh/hẻm vẫn 24 - 30 km/h)
    // - Đường thông thoáng: 27 - 37 km/h trên đường chính, 22 - 30 km/h trên đường nhánh
    let speedKmh;
    if (inHeavyZone) {
      const target = zoneLimitKmh + (Math.random() - 0.5) * 3.0;
      speedKmh = Math.max(5.5, Math.min(11.0, sim.lastSpeedKmh * 0.4 + target * 0.6));
    } else if (state.isPeakHour && onMajorRoad) {
      const target = 17.0 + (Math.random() - 0.5) * 5.0;
      speedKmh = Math.max(12.0, Math.min(22.0, sim.lastSpeedKmh * 0.45 + target * 0.55));
    } else if (onMajorRoad) {
      const target = 33.0 + (Math.random() - 0.5) * 8.0;
      speedKmh = Math.max(25.0, Math.min(39.0, sim.lastSpeedKmh * 0.5 + target * 0.5));
    } else {
      const target = 26.0 + (Math.random() - 0.5) * 6.0;
      speedKmh = Math.max(20.0, Math.min(31.0, sim.lastSpeedKmh * 0.5 + target * 0.5));
    }

    speedKmh = Number(speedKmh.toFixed(1));
    sim.lastSpeedKmh = speedKmh;

    const speedMps = (speedKmh * 1000) / 3600;
    let stepDistM = speedMps * 1.0 * state.mockMultiplier;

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
  }

  async function sendGpsPing(payload) {
    try {
      if (hubConnection && hubConnection.state === signalR.HubConnectionState.Connected) {
        await hubConnection.invoke("SendGpsUpdate", payload);
      } else {
        await apiFetch("/api/tracking/live-ping", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify(payload)
        });
      }
    } catch (err) {
      console.warn("Send GPS error:", err);
    }
  }

  function updateDemoButtonsState() {
    const me = getSelectedMember();
    const activeSim = me?.activeTripId ? state.activeSimulators.get(me.activeTripId) : null;

    if (!activeSim) {
      el.btnMockToggle.textContent = "▶ Chạy thử";
    } else if (activeSim.paused) {
      el.btnMockToggle.textContent = "▶ Chạy tiếp";
    } else {
      el.btnMockToggle.textContent = "⏸ Tạm dừng xe";
    }
    el.btnJamAhead.classList.toggle("active", state.isJamAheadActive);
    el.btnJamAhead.textContent = state.isJamAheadActive
      ? "🔥 ĐANG KẸT XE (Bấm để tắt)"
      : "🔥 Kẹt xe phía trước";

    el.btnPeakToggle.classList.toggle("active-toggle", state.isPeakHour);
    el.btnPeakToggle.textContent = state.isPeakHour ? "🚦 Giờ cao điểm: BẬT" : "🚦 Giờ cao điểm: Tắt";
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

  el.btnPickDepotOnMap.addEventListener("click", () => {
    state.pinningDestinationMode = false;
    el.btnPinDestination.textContent = "🎯 Ghim điểm đến & Chạy";

    state.pickingDepotMode = !state.pickingDepotMode;
    el.btnPickDepotOnMap.classList.toggle("active-toggle", state.pickingDepotMode);
    el.btnPickDepotOnMap.textContent = state.pickingDepotMode
      ? "📌 Đang chọn... (Click lên Map)"
      : "📌 Chọn Kho trên Map";
    map.getContainer().style.cursor = state.pickingDepotMode ? "crosshair" : "";
    if (state.pickingDepotMode) {
      showToast("👆 Hãy click vào bất kỳ vị trí nào trên bản đồ để đặt Kho & gom 4 xe về đó!", "info");
    }
  });

  el.btnPinDestination.addEventListener("click", () => {
    state.pickingDepotMode = false;
    el.btnPickDepotOnMap.classList.remove("active-toggle");
    el.btnPickDepotOnMap.textContent = "📌 Chọn Kho trên Map";

    state.pinningDestinationMode = !state.pinningDestinationMode;
    el.btnPinDestination.textContent = state.pinningDestinationMode
      ? "🎯 Click điểm đến trên Map..."
      : "🎯 Ghim điểm đến & Chạy";
    map.getContainer().style.cursor = state.pinningDestinationMode ? "crosshair" : "";
    if (state.pinningDestinationMode) {
      showToast("🎯 Hãy click 1 điểm bất kỳ trên bản đồ — hệ thống sẽ tìm đường ngắn nhất từ Kho & cho xe chạy thật!", "info");
    }
  });

  map.on("click", async (e) => {
    if (state.pickingDepotMode) {
      state.pickingDepotMode = false;
      el.btnPickDepotOnMap.classList.remove("active-toggle");
      el.btnPickDepotOnMap.textContent = "📌 Chọn Kho trên Map";
      map.getContainer().style.cursor = "";

      const snapped = await snapCoordsToRoad(e.latlng.lat, e.latlng.lng);
      const label = snapped.roadName || "Vị trí Kho đã chọn";
      applyNewDepotCoords(snapped.lat, snapped.lng, label, false);
      el.depotCoordChip.textContent = `Kho: ${label}`;
      showToast(`📍 Đã đặt Kho sát mặt đường "${label}" & gom các xe chờ về đây!`, "info");
      await refreshFleetBoard(true);
      map.setView([state.depotLat, state.depotLng], Math.max(map.getZoom(), 15), { animate: true });
      return;
    }

    if (state.pinningDestinationMode) {
      state.pinningDestinationMode = false;
      el.btnPinDestination.textContent = "⏳ Đang tìm đường ngắn nhất...";
      el.btnPinDestination.disabled = true;
      map.getContainer().style.cursor = "";

      const me = getSelectedMember();
      if (!me) {
        el.btnPinDestination.disabled = false;
        el.btnPinDestination.textContent = "🎯 Ghim điểm đến & Chạy";
        return;
      }

      if (me.activeTripId) stopSimulator(me.activeTripId);

      try {
        const res = await apiFetch(`/api/fleet-board/drivers/${me.driverId}/start-to-pin`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            depotLat: state.depotLat,
            depotLng: state.depotLng,
            depotAddress: state.depotAddress,
            destLat: Number(e.latlng.lat.toFixed(6)),
            destLng: Number(e.latlng.lng.toFixed(6))
          })
        });

        showToast(`🎯 Đã tìm tuyến đường ngắn nhất tới điểm ghim (${res.data?.route?.provider || "OSRM"}) — xe đang chạy realtime!`, "info");
        await refreshFleetBoard(true);
        fitMapToMyRoute();

        const updatedMe = getSelectedMember();
        if (updatedMe?.activeTripId && !state.activeSimulators.has(updatedMe.activeTripId)) {
          toggleMockForCurrentDriver();
        }
      } catch (err) {
        showToast(`❌ Lỗi tìm tuyến tới điểm ghim: ${err.message}`, "error");
      } finally {
        el.btnPinDestination.disabled = false;
        el.btnPinDestination.textContent = "🎯 Ghim điểm đến & Chạy";
      }
    }
  });

  el.btnResetAllFleet.addEventListener("click", async () => {
    for (const tripId of Array.from(state.activeSimulators.keys())) {
      stopSimulator(tripId);
    }
    try {
      await apiFetch("/api/fleet-board/reset-all", { method: "POST" });
      showToast("↺ Đã đưa cả 4 xe về trạng thái đứng chờ tại Kho!", "info");
      await refreshFleetBoard(true);
      map.setView([state.depotLat, state.depotLng], 14, { animate: true });
    } catch (err) {
      showToast(`Lỗi reset đội xe: ${err.message}`, "error");
    }
  });

  el.driverSelect.addEventListener("change", () => {
    if (el.driverSelect.value) {
      switchDriverView(Number(el.driverSelect.value), { fitMap: true });
    }
  });

  el.btnStartDelivery.addEventListener("click", async () => {
    const me = getSelectedMember();
    if (!me) return;

    el.btnStartDelivery.disabled = true;
    el.btnStartDelivery.textContent = "⏳ Đang vẽ tuyến OSRM...";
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

      showToast(`▶ ${res.message}`, "info");
      await refreshFleetBoard(true);
      fitMapToMyRoute();

      // Tự động cho xe lăn bánh và đẩy GPS real-time qua SignalR ngay khi tài xế bấm Bắt đầu!
      const updatedMe = getSelectedMember();
      if (updatedMe?.activeTripId && !state.activeSimulators.has(updatedMe.activeTripId)) {
        toggleMockForCurrentDriver();
      }
    } catch (err) {
      showToast(`❌ ${err.message}`, "error");
    } finally {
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
      document.querySelectorAll(".speed-pill").forEach((b) => b.classList.remove("active"));
      btn.classList.add("active");
      const m = Number(btn.dataset.multiplier);
      state.mockMultiplier = Number.isFinite(m) && m >= 1 ? m : 1;
      showToast(
        state.mockMultiplier === 1
          ? "⏱️ Chế độ 1x: xe đang chạy đúng tốc độ thời gian thực 1:1 ngoài đời!"
          : `⏩ Đã chuyển tốc độ mô phỏng sang ${state.mockMultiplier}x.`,
        "info"
      );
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

  el.btnOffRoute.addEventListener("click", async () => {
    const me = getSelectedMember();
    if (!me?.activeTripId) return;

    // Dịch ngang ~200m (> 50m) để kích hoạt OSRM Reroute
    const offLat = Number((me.currentLat + 0.0017).toFixed(6));
    const offLng = Number((me.currentLng - 0.0014).toFixed(6));
    await sendGpsPing({
      tripId: me.activeTripId,
      lat: offLat,
      lng: offLng,
      currentSpeed: 22.0,
      timestamp: new Date().toISOString()
    });
  });

  el.btnResetTrip.addEventListener("click", async () => {
    const me = getSelectedMember();
    if (!me) return;
    if (me.activeTripId) stopSimulator(me.activeTripId);

    try {
      await apiFetch(`/api/fleet-board/drivers/${me.driverId}/reset`, { method: "POST" });
      showToast(`↺ Đã đưa xe ${me.vehiclePlate} về lại Kho chờ xuất phát.`, "info");
      await refreshFleetBoard(true);
    } catch (err) {
      showToast(`Lỗi reset: ${err.message}`, "error");
    }
  });

  el.btnFitAll.addEventListener("click", () => fitMapToMyRoute());
  el.btnFocusMine.addEventListener("click", () => {
    const me = getSelectedMember();
    if (me) {
      map.setView([me.currentLat, me.currentLng], 15, { animate: true });
    }
  });

  el.btnToggleMapStyle.addEventListener("click", () => {
    if (state.mapStyle === "esri") {
      map.removeLayer(esriStreetLayer);
      osmLayer.addTo(map);
      state.mapStyle = "osm";
      el.btnToggleMapStyle.textContent = "🗺️ Nền: OSM";
    } else {
      map.removeLayer(osmLayer);
      esriStreetLayer.addTo(map);
      state.mapStyle = "esri";
      el.btnToggleMapStyle.textContent = "🗺️ Nền: Esri";
    }
  });

  // ================= BOOTSTRAP =================
  (async () => {
    await initSignalR();
    // 1. Xác định vị trí hiện tại làm Kho TRƯỚC (nhanh qua Wi-Fi/mạng, fallback localStorage/TP.HCM)
    await detectAndSetCurrentLocationAsDepot({ interactive: false });
    // 2. Sau khi có tọa độ Kho -> tải đội 4 xe gom về đúng vị trí Kho đó và căn bản đồ vào Kho
    await refreshFleetBoard(false);
    map.setView([state.depotLat, state.depotLng], 14, { animate: true });
  })();
})();
