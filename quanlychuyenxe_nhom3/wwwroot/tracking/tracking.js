(() => {
  const VN_TIME_ZONE = "Asia/Ho_Chi_Minh";

  const state = {
    trips: [],
    selectedTripId: null,
    routePlan: null,
    gpsLogs: [],
    summary: null,
    activeFilter: "all",
    lastSimulatedBatch: null,
    hasFittedInitialBounds: false
  };

  // DOM Elements
  const tripSelect = document.getElementById("tripSelect");
  const btnRefresh = document.getElementById("btnRefresh");
  const btnFitBounds = document.getElementById("btnFitBounds");
  const btnFocusTruck = document.getElementById("btnFocusTruck");
  const btnSimulateBatch = document.getElementById("btnSimulateBatch");
  const btnResendBatch = document.getElementById("btnResendBatch");
  const globalAlert = document.getElementById("globalAlert");
  const syncFeedbackBanner = document.getElementById("syncFeedbackBanner");
  const syncJsonOutput = document.getElementById("syncJsonOutput");
  const logsTableBody = document.getElementById("logsTableBody");
  const logsCountLabel = document.getElementById("logsCountLabel");

  // Leaflet Map Init (TP.HCM center)
  const map = L.map("map", { zoomControl: true }).setView([10.802, 106.755], 12);
  L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
    maxZoom: 19,
    attribution: "&copy; OpenStreetMap contributors"
  }).addTo(map);

  const plannedLayer = L.layerGroup().addTo(map);
  const trackLayer = L.layerGroup().addTo(map);
  const markerLayer = L.layerGroup().addTo(map);

  let truckMarker = null;
  let allMapBounds = null;

  // Helpers định dạng giờ Việt Nam (UTC+7)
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

  function formatVnFullTime(isoUtc) {
    if (!isoUtc) return "--:--:--";
    const d = new Date(isoUtc);
    if (Number.isNaN(d.getTime())) return "--:--:--";
    return new Intl.DateTimeFormat("vi-VN", {
      timeZone: VN_TIME_ZONE,
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit",
      day: "2-digit",
      month: "2-digit",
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

  function showGlobalError(message) {
    globalAlert.textContent = message;
    globalAlert.classList.remove("hidden");
  }

  function clearGlobalError() {
    globalAlert.classList.add("hidden");
    globalAlert.textContent = "";
  }

  function generateUuid() {
    if (window.crypto && typeof window.crypto.randomUUID === "function") {
      return window.crypto.randomUUID();
    }
    return "xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx".replace(/[xy]/g, (c) => {
      const r = (Math.random() * 16) | 0;
      const v = c === "x" ? r : (r & 0x3) | 0x8;
      return v.toString(16);
    });
  }

  async function fetchJson(url, options = {}) {
    const res = await fetch(url, options);
    const text = await res.text();
    let payload = null;
    try {
      payload = text ? JSON.parse(text) : null;
    } catch {
      payload = { message: text };
    }
    if (!res.ok) {
      const errMsg = payload?.message || payload?.title || `HTTP ${res.status}`;
      throw new Error(errMsg);
    }
    return payload;
  }

  // 1. Tải danh sách chuyến từ PostgreSQL
  async function loadTripsList(preserveSelection = true) {
    try {
      clearGlobalError();
      const trips = await fetchJson("/api/tracking/trips");
      state.trips = Array.isArray(trips) ? trips : [];

      if (state.trips.length === 0) {
        tripSelect.innerHTML = `<option value="">Chưa có chuyến xe trong PostgreSQL</option>`;
        showGlobalError(
          "Bảng trips trong PostgreSQL đang trống. Hãy kiểm tra chuỗi kết nối trong appsettings.Development.json và chạy Update-Database để DbSeeder tự nạp 2 chuyến mẫu."
        );
        return;
      }

      const prevId = preserveSelection ? state.selectedTripId : null;
      tripSelect.innerHTML = state.trips
        .map(
          (t) =>
            `<option value="${t.tripId}">${escapeHtml(t.tripCode)} • ${escapeHtml(t.vehiclePlate)} (${t.gpsLogCount} GPS)</option>`
        )
        .join("");

      const exists = state.trips.some((t) => t.tripId === prevId);
      state.selectedTripId = exists ? prevId : state.trips[0].tripId;
      tripSelect.value = String(state.selectedTripId);

      await loadTripDashboard(state.selectedTripId, !preserveSelection);
    } catch (err) {
      showGlobalError(
        `Không thể kết nối PostgreSQL qua API /api/tracking/trips: ${err.message}. Hãy đảm bảo PostgreSQL đang chạy, mật khẩu trong appsettings.Development.json chính xác và đã chạy migration.`
      );
    }
  }

  // 2. Tải toàn bộ dữ liệu thật của chuyến đang chọn
  async function loadTripDashboard(tripId, fitMap = false) {
    if (!tripId) return;
    try {
      clearGlobalError();
      const [routePlan, gpsLogs, summary] = await Promise.all([
        fetchJson(`/api/trips/${tripId}/route-plan`),
        fetchJson(`/api/trips/${tripId}/gps-logs`),
        fetchJson(`/api/trips/${tripId}/tracking-summary`)
      ]);

      state.routePlan = routePlan;
      state.gpsLogs = Array.isArray(gpsLogs) ? gpsLogs : [];
      state.summary = summary;

      renderEtaBanner(summary, routePlan);
      renderKpiPanel(summary, routePlan);
      renderMap(routePlan, state.gpsLogs, summary, fitMap || !state.hasFittedInitialBounds);
      renderLogsTable();

      state.hasFittedInitialBounds = true;
    } catch (err) {
      showGlobalError(`Lỗi tải dữ liệu hành trình chuyến #${tripId}: ${err.message}`);
    }
  }

  // 3. Render thanh ETA kiểu Xanh SM
  function renderEtaBanner(summary, routePlan) {
    const etaTimeVn = formatVnHourMinute(summary.estimatedArrivalUtc);
    const remainMin = summary.estimatedRemainingMinutes ?? 0;
    const remainKm = Number(summary.remainingDistanceKm ?? 0).toFixed(2);

    document.getElementById("tripHeaderMeta").textContent =
      `${summary.tripCode} • Tài xế ${summary.driverName} • Xe ${summary.vehiclePlate}`;

    document.getElementById("etaHeadline").textContent =
      remainMin <= 0 && summary.totalGpsPoints > 0
        ? `Xe đã tới điểm giao hàng • Đã đi ${Number(summary.traveledDistanceKm).toFixed(2)} km`
        : `Dự kiến giao lúc ${etaTimeVn} (giờ VN) • Còn ${remainMin} phút • ${remainKm} km`;

    // Nhãn trạng thái tín hiệu / kết nối
    const badge = document.getElementById("trackingStatusBadge");
    const badgeText = document.getElementById("trackingStatusText");
    badge.className = "status-pill";
    if (summary.trackingStatus === "TUNNEL_WARNING") {
      badge.classList.add("status-tunnel");
      badgeText.textContent = "Cảnh báo qua hầm";
    } else if (summary.trackingStatus === "OFFLINE_SYNCED") {
      badge.classList.add("status-offline");
      badgeText.textContent = "Đã đồng bộ Offline";
    } else {
      badge.classList.add("status-online");
      badgeText.textContent = "Trực tuyến";
    }

    const pct = Math.min(100, Math.max(0, Number(summary.completionPercent ?? 0)));
    document.getElementById("originLabel").textContent = routePlan.originName || summary.originName;
    document.getElementById("destLabel").textContent = routePlan.destName || summary.destName;
    document.getElementById("progressPercentText").textContent = `${pct.toFixed(1)}%`;
    document.getElementById("progressBarFill").style.width = `${pct}%`;

    document.getElementById("subTraveledKm").textContent = `${Number(summary.traveledDistanceKm).toFixed(2)} km`;
    document.getElementById("subRemainingKm").textContent = `${remainKm} km`;
    document.getElementById("subEffectiveSpeed").textContent = `${Number(summary.effectiveSpeedForEtaKmh).toFixed(1)} km/h`;
    document.getElementById("subLastTime").textContent = summary.latestRecordedAtUtc
      ? formatVnFullTime(summary.latestRecordedAtUtc)
      : "Chưa có tín hiệu";
  }

  // 4. Render thẻ KPI bên phải
  function renderKpiPanel(summary, routePlan) {
    document.getElementById("infoDriverName").textContent = summary.driverName;
    document.getElementById("infoVehiclePlate").textContent = summary.vehiclePlate;
    document.getElementById("infoTripCode").textContent = summary.tripCode;
    document.getElementById("tripStatusPill").textContent = summary.tripStatus;

    document.getElementById("kpiProgress").textContent = `${Number(summary.completionPercent).toFixed(1)}%`;
    document.getElementById("kpiDistanceSub").textContent =
      `${Number(summary.traveledDistanceKm).toFixed(2)} / ${Number(routePlan.estimatedDistanceKm).toFixed(2)} km`;

    document.getElementById("kpiAvgSpeed").textContent = `${Number(summary.averageSpeedKmh).toFixed(1)} km/h`;
    document.getElementById("kpiCurSpeedSub").textContent = `Hiện tại: ${Number(summary.currentSpeedKmh).toFixed(1)} km/h`;

    document.getElementById("kpiEtaTime").textContent = `${formatVnHourMinute(summary.estimatedArrivalUtc)} VN`;
    document.getElementById("kpiEtaRemainSub").textContent = `Còn ${summary.estimatedRemainingMinutes} phút`;

    document.getElementById("kpiTotalPoints").textContent = String(summary.totalGpsPoints);
    document.getElementById("kpiOfflinePoints").textContent = String(summary.offlineGpsPoints);
    document.getElementById("kpiTunnelCount").textContent = String(summary.tunnelWarningCount);
  }

  // 5. Vẽ bản đồ Leaflet + OpenStreetMap
  function createPinIcon(className, labelHtml) {
    return L.divIcon({
      className: "",
      html: `<div class="custom-pin ${className}">${labelHtml}</div>`,
      iconSize: [32, 32],
      iconAnchor: [16, 16],
      popupAnchor: [0, -16]
    });
  }

  function renderMap(routePlan, gpsLogs, summary, shouldFitBounds) {
    plannedLayer.clearLayers();
    trackLayer.clearLayers();
    markerLayer.clearLayers();
    truckMarker = null;

    const boundsCoords = [];

    // A. Vẽ tuyến đường dự kiến (nét đứt xanh dương) bám đường thật
    const plannedCoords = (routePlan.polylinePoints || []).map((p) => [p.lat, p.lng]);
    if (plannedCoords.length >= 2) {
      L.polyline(plannedCoords, {
        color: "#2563eb",
        weight: 4,
        opacity: 0.72,
        dashArray: "9, 8"
      })
        .bindTooltip(`Tuyến dự kiến: ${routePlan.tripCode} (${routePlan.estimatedDistanceKm} km)`, { sticky: true })
        .addTo(plannedLayer);

      plannedCoords.forEach((c) => boundsCoords.push(c));
    }

    // B. Marker Kho xuất phát & Điểm đích
    const originPos = [routePlan.originLat, routePlan.originLng];
    const destPos = [routePlan.destLat, routePlan.destLng];
    boundsCoords.push(originPos, destPos);

    L.marker(originPos, { icon: createPinIcon("pin-origin", "K") })
      .bindPopup(`<strong>Điểm xuất phát (Kho)</strong><br/>${escapeHtml(routePlan.originName)}`)
      .addTo(markerLayer);

    L.marker(destPos, { icon: createPinIcon("pin-dest", "Đ") })
      .bindPopup(`<strong>Điểm giao hàng</strong><br/>${escapeHtml(routePlan.destName)}`)
      .addTo(markerLayer);

    // C. Vẽ vệt di chuyển thực tế tách màu Online (xanh lá) / Offline (cam)
    for (let i = 1; i < gpsLogs.length; i++) {
      const prev = gpsLogs[i - 1];
      const curr = gpsLogs[i];
      const segColor = curr.isOfflineLog ? "#f97316" : "#10b981";
      const segLabel = curr.isOfflineLog
        ? "Đoạn ghi Offline (SQLite đồng bộ sau)"
        : "Đoạn trực tuyến có 4G";

      L.polyline(
        [
          [prev.latitude, prev.longitude],
          [curr.latitude, curr.longitude]
        ],
        {
          color: segColor,
          weight: 5.5,
          opacity: 0.95
        }
      )
        .bindTooltip(segLabel, { sticky: true })
        .addTo(trackLayer);
    }

    // D. Điểm nhỏ cho từng log & Marker cảnh báo đặc biệt cho SIGNAL_LOST_TUNNEL
    gpsLogs.forEach((log, idx) => {
      const pos = [log.latitude, log.longitude];
      boundsCoords.push(pos);

      const timeVn = formatVnFullTime(log.recordedAtUtc);
      const sourceText = log.isOfflineLog ? "Ghi Offline (SQLite)" : "Trực tuyến 4G";

      if (log.signalState === "SIGNAL_LOST_TUNNEL") {
        L.marker(pos, { icon: createPinIcon("pin-tunnel", "⚠") })
          .bindPopup(
            `<div style="min-width:190px">
              <strong style="color:#dc2626">⚠ Cảnh báo mất GPS / Qua hầm</strong><br/>
              <strong>Giờ ghi (VN):</strong> ${timeVn}<br/>
              <strong>Vận tốc:</strong> ${Number(log.speedKmh).toFixed(1)} km/h<br/>
              <strong>Sai số GPS:</strong> ±${Number(log.accuracyM).toFixed(1)} m<br/>
              <strong>Trạng thái:</strong> ${escapeHtml(log.signalState)}<br/>
              <strong>Nguồn:</strong> ${sourceText}
            </div>`
          )
          .addTo(markerLayer);
      } else {
        L.circleMarker(pos, {
          radius: 4.5,
          color: "#ffffff",
          weight: 1.5,
          fillColor: log.isOfflineLog ? "#f97316" : "#10b981",
          fillOpacity: 1
        })
          .bindPopup(
            `<strong>Điểm GPS #${idx + 1}</strong><br/>
             Giờ (VN): ${timeVn}<br/>
             Vận tốc: ${Number(log.speedKmh).toFixed(1)} km/h<br/>
             Nguồn: ${sourceText}<br/>
             Tín hiệu: ${escapeHtml(log.signalState)}`
          )
          .addTo(trackLayer);
      }
    });

    // E. Marker vị trí xe hiện tại
    if (gpsLogs.length > 0) {
      const latest = gpsLogs[gpsLogs.length - 1];
      truckMarker = L.marker([latest.latitude, latest.longitude], {
        icon: createPinIcon("pin-truck", "🚚"),
        zIndexOffset: 1000
      })
        .bindPopup(
          `<div style="min-width:200px">
            <strong>🚚 Vị trí hiện tại (${escapeHtml(summary.vehiclePlate)})</strong><br/>
            <strong>Tài xế:</strong> ${escapeHtml(summary.driverName)}<br/>
            <strong>Vận tốc:</strong> ${Number(latest.speedKmh).toFixed(1)} km/h<br/>
            <strong>Cập nhật (VN):</strong> ${formatVnFullTime(latest.recordedAtUtc)}<br/>
            <strong>Dự kiến giao:</strong> ${formatVnHourMinute(summary.estimatedArrivalUtc)} (còn ${summary.estimatedRemainingMinutes} phút)
          </div>`
        )
        .addTo(markerLayer);
    }

    allMapBounds = boundsCoords.length > 0 ? L.latLngBounds(boundsCoords) : null;
    if (shouldFitBounds && allMapBounds) {
      map.fitBounds(allMapBounds, { padding: [36, 36] });
    }
  }

  // 6. Bảng nhật ký GPS có bộ lọc
  function renderLogsTable() {
    let filtered = state.gpsLogs;
    if (state.activeFilter === "offline") {
      filtered = state.gpsLogs.filter((x) => x.isOfflineLog);
    } else if (state.activeFilter === "tunnel") {
      filtered = state.gpsLogs.filter((x) => x.signalState === "SIGNAL_LOST_TUNNEL");
    }

    logsCountLabel.textContent = `${filtered.length}/${state.gpsLogs.length}`;

    if (filtered.length === 0) {
      logsTableBody.innerHTML = `<tr><td colspan="5" class="empty-cell">Không có điểm GPS nào khớp bộ lọc.</td></tr>`;
      return;
    }

    // Hiển thị mới nhất lên trên để tiện quan sát khi vừa đồng bộ xong
    const rows = [...filtered].reverse().map((log) => {
      const badges = [];
      badges.push(
        log.isOfflineLog
          ? `<span class="badge badge-offline">Offline</span>`
          : `<span class="badge badge-online">4G</span>`
      );
      if (log.signalState === "SIGNAL_LOST_TUNNEL") {
        badges.push(`<span class="badge badge-tunnel">⚠ Hầm</span>`);
      }

      return `
        <tr data-lat="${log.latitude}" data-lng="${log.longitude}" title="Bấm để xem vị trí trên bản đồ">
          <td>#${log.id}</td>
          <td>${formatVnFullTime(log.recordedAtUtc)}</td>
          <td>${log.latitude.toFixed(4)}, ${log.longitude.toFixed(4)}</td>
          <td><strong>${Number(log.speedKmh).toFixed(1)}</strong></td>
          <td>${badges.join(" ")}</td>
        </tr>
      `;
    });

    logsTableBody.innerHTML = rows.join("");
  }

  // 7. Tạo lô 3 điểm GPS mới bám theo phần còn lại của tuyến đường
  function buildNextSimulatedBatch() {
    const polyline = state.routePlan?.polylinePoints || [];
    if (polyline.length < 2) {
      throw new Error("Tuyến đường chưa có đủ tọa độ để giả lập.");
    }

    // Xác định chỉ số gần nhất trên polyline của điểm GPS cuối cùng
    let startIdx = 0;
    if (state.gpsLogs.length > 0) {
      const last = state.gpsLogs[state.gpsLogs.length - 1];
      let bestDist = Infinity;
      polyline.forEach((p, idx) => {
        const d = Math.hypot(p.lat - last.latitude, p.lng - last.longitude);
        if (d < bestDist) {
          bestDist = d;
          startIdx = idx;
        }
      });
    }

    // Lấy 3 điểm tiến về phía đích
    const picked = [];
    for (let step = 1; step <= 3; step++) {
      const targetIdx = Math.min(startIdx + step, polyline.length - 1);
      const pt = polyline[targetIdx];
      // Nếu đã chạm điểm đích, dịch cực nhỏ để vẫn mô phỏng thêm tọa độ hợp lệ
      const jitter = startIdx + step > polyline.length - 1 ? (step * 0.00012) : 0;
      picked.push({
        lat: Number((pt.lat - jitter).toFixed(6)),
        lng: Number((pt.lng + jitter).toFixed(6))
      });
    }

    // Thời gian ghi nối tiếp sau điểm cuối cùng (hoặc hiện tại)
    let baseTimeMs = Date.now() - 90_000;
    if (state.gpsLogs.length > 0) {
      const lastMs = new Date(state.gpsLogs[state.gpsLogs.length - 1].recordedAtUtc).getTime();
      if (!Number.isNaN(lastMs) && lastMs > baseTimeMs) {
        baseTimeMs = lastMs + 30_000;
      }
    }

    return {
      logs: [
        {
          clientLogId: generateUuid(),
          latitude: picked[0].lat,
          longitude: picked[0].lng,
          speedKmh: 34.5,
          accuracyM: 6.8,
          isOfflineLog: false,
          signalState: "OK",
          recordedAtUtc: new Date(baseTimeMs + 30_000).toISOString()
        },
        {
          clientLogId: generateUuid(),
          latitude: picked[1].lat,
          longitude: picked[1].lng,
          speedKmh: 28.4,
          accuracyM: 11.2,
          isOfflineLog: true,
          signalState: "OK",
          recordedAtUtc: new Date(baseTimeMs + 60_000).toISOString()
        },
        {
          clientLogId: generateUuid(),
          latitude: picked[2].lat,
          longitude: picked[2].lng,
          speedKmh: 19.6,
          accuracyM: 39.5,
          isOfflineLog: true,
          signalState: "SIGNAL_LOST_TUNNEL",
          recordedAtUtc: new Date(baseTimeMs + 90_000).toISOString()
        }
      ]
    };
  }

  async function submitBatch(payload, isIdempotentReplay) {
    if (!state.selectedTripId) return;

    btnSimulateBatch.disabled = true;
    btnResendBatch.disabled = true;

    try {
      const result = await fetchJson(`/api/trips/${state.selectedTripId}/gps-logs/batch`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload)
      });

      syncJsonOutput.textContent = JSON.stringify(result, null, 2);
      syncFeedbackBanner.classList.remove("hidden", "ok", "idempotent", "err");

      if (isIdempotentReplay) {
        syncFeedbackBanner.classList.add("idempotent");
        syncFeedbackBanner.textContent =
          `✔ Kiểm chứng chống trùng thành công: nhận ${result.receivedCount}, chèn mới ${result.insertedCount}, bỏ qua trùng ${result.duplicateSkippedCount}.`;
      } else {
        syncFeedbackBanner.classList.add("ok");
        syncFeedbackBanner.textContent =
          `✔ Đã đồng bộ lên PostgreSQL: nhận ${result.receivedCount}, thêm mới ${result.insertedCount}, bỏ qua trùng ${result.duplicateSkippedCount}. Đang cập nhật bản đồ & ETA...`;
      }

      // Tự động gọi lại /gps-logs và /tracking-summary (và cập nhật số GPS ở dropdown)
      await loadTripDashboard(state.selectedTripId, false);
      if (truckMarker) {
        map.panTo(truckMarker.getLatLng(), { animate: true });
      }
      // Cập nhật nhẹ dropdown đếm số GPS mà không reset state
      const trips = await fetchJson("/api/tracking/trips");
      if (Array.isArray(trips) && trips.length > 0) {
        state.trips = trips;
        tripSelect.innerHTML = trips
          .map(
            (t) =>
              `<option value="${t.tripId}">${escapeHtml(t.tripCode)} • ${escapeHtml(t.vehiclePlate)} (${t.gpsLogCount} GPS)</option>`
          )
          .join("");
        tripSelect.value = String(state.selectedTripId);
      }
    } catch (err) {
      syncFeedbackBanner.classList.remove("hidden", "ok", "idempotent");
      syncFeedbackBanner.classList.add("err");
      syncFeedbackBanner.textContent = `✖ Lỗi đồng bộ: ${err.message}`;
      syncJsonOutput.textContent = JSON.stringify({ error: err.message }, null, 2);
    } finally {
      btnSimulateBatch.disabled = false;
      btnResendBatch.disabled = !state.lastSimulatedBatch;
    }
  }

  // Event Listeners
  tripSelect.addEventListener("change", async () => {
    const newId = Number(tripSelect.value);
    if (!newId) return;
    state.selectedTripId = newId;
    state.lastSimulatedBatch = null;
    state.hasFittedInitialBounds = false;
    btnResendBatch.disabled = true;
    syncFeedbackBanner.classList.add("hidden");
    await loadTripDashboard(newId, true);
  });

  btnRefresh.addEventListener("click", () => loadTripsList(true));

  btnFitBounds.addEventListener("click", () => {
    if (allMapBounds) {
      map.fitBounds(allMapBounds, { padding: [36, 36] });
    }
  });

  btnFocusTruck.addEventListener("click", () => {
    if (truckMarker) {
      map.setView(truckMarker.getLatLng(), 15, { animate: true });
      truckMarker.openPopup();
    }
  });

  btnSimulateBatch.addEventListener("click", async () => {
    try {
      const batch = buildNextSimulatedBatch();
      state.lastSimulatedBatch = batch;
      await submitBatch(batch, false);
    } catch (err) {
      syncFeedbackBanner.classList.remove("hidden", "ok", "idempotent");
      syncFeedbackBanner.classList.add("err");
      syncFeedbackBanner.textContent = `✖ ${err.message}`;
    }
  });

  btnResendBatch.addEventListener("click", async () => {
    if (!state.lastSimulatedBatch) return;
    await submitBatch(state.lastSimulatedBatch, true);
  });

  document.querySelectorAll(".filter-btn").forEach((btn) => {
    btn.addEventListener("click", () => {
      document.querySelectorAll(".filter-btn").forEach((b) => b.classList.remove("active"));
      btn.classList.add("active");
      state.activeFilter = btn.dataset.filter || "all";
      renderLogsTable();
    });
  });

  logsTableBody.addEventListener("click", (e) => {
    const row = e.target.closest("tr[data-lat]");
    if (!row) return;
    const lat = Number(row.dataset.lat);
    const lng = Number(row.dataset.lng);
    if (!Number.isNaN(lat) && !Number.isNaN(lng)) {
      map.setView([lat, lng], 16, { animate: true });
    }
  });

  // Khởi động
  loadTripsList(false);
})();
