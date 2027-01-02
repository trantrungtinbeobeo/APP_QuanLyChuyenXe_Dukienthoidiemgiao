(() => {
  const SESSION_KEY = "cafefleet_web_manager_session_v1";
  const VN_TIME_ZONE = "Asia/Ho_Chi_Minh";

  const state = {
    session: null,
    activeView: "map",
    activeCrudTab: "drivers",
    drivers: [],
    vehicles: [],
    orders: []
  };

  const el = {
    // Login
    loginOverlay: document.getElementById("managerLoginOverlay"),
    loginForm: document.getElementById("managerLoginForm"),
    loginUsername: document.getElementById("loginUsername"),
    loginPassword: document.getElementById("loginPassword"),
    loginErrorBox: document.getElementById("loginErrorBox"),
    btnQuickFillAdmin: document.getElementById("btnQuickFillAdmin"),
    btnLoginSubmit: document.getElementById("btnLoginSubmit"),
    managerUserChip: document.getElementById("managerUserChip"),
    managerNameText: document.getElementById("managerNameText"),
    btnManagerLogout: document.getElementById("btnManagerLogout"),

    // Views
    viewMap: document.getElementById("view-map"),
    viewSchedule: document.getElementById("view-schedule"),
    viewCrud: document.getElementById("view-crud"),

    // Schedule
    scheduleDateInput: document.getElementById("scheduleDateInput"),
    btnReloadSchedule: document.getElementById("btnReloadSchedule"),
    schTotalOrders: document.getElementById("schTotalOrders"),
    schWaitingOrders: document.getElementById("schWaitingOrders"),
    schInTransitOrders: document.getElementById("schInTransitOrders"),
    schDeliveredOrders: document.getElementById("schDeliveredOrders"),
    schActiveDrivers: document.getElementById("schActiveDrivers"),
    ocrRawTextInput: document.getElementById("ocrRawTextInput"),
    btnSubmitOcrTest: document.getElementById("btnSubmitOcrTest"),
    ocrResultBanner: document.getElementById("ocrResultBanner"),
    scheduleDriversGrid: document.getElementById("scheduleDriversGrid"),
    schOrdersTableCount: document.getElementById("schOrdersTableCount"),
    scheduleOrdersBody: document.getElementById("scheduleOrdersBody"),

    // CRUD Drivers
    driverFormTitle: document.getElementById("driverFormTitle"),
    btnDriverFormReset: document.getElementById("btnDriverFormReset"),
    driverCrudForm: document.getElementById("driverCrudForm"),
    drvId: document.getElementById("drvId"),
    drvFullName: document.getElementById("drvFullName"),
    drvPhone: document.getElementById("drvPhone"),
    drvLicenseNumber: document.getElementById("drvLicenseNumber"),
    drvLicenseClass: document.getElementById("drvLicenseClass"),
    drvLicenseExpiry: document.getElementById("drvLicenseExpiry"),
    drvStatus: document.getElementById("drvStatus"),
    crudDriversBody: document.getElementById("crudDriversBody"),

    // CRUD Vehicles
    vehicleFormTitle: document.getElementById("vehicleFormTitle"),
    btnVehicleFormReset: document.getElementById("btnVehicleFormReset"),
    vehicleCrudForm: document.getElementById("vehicleCrudForm"),
    vehId: document.getElementById("vehId"),
    vehPlate: document.getElementById("vehPlate"),
    vehType: document.getElementById("vehType"),
    vehPayload: document.getElementById("vehPayload"),
    vehFuelNorm: document.getElementById("vehFuelNorm"),
    vehFuelType: document.getElementById("vehFuelType"),
    vehStatus: document.getElementById("vehStatus"),
    crudVehiclesBody: document.getElementById("crudVehiclesBody"),

    // CRUD Orders
    orderFormTitle: document.getElementById("orderFormTitle"),
    btnOrderFormReset: document.getElementById("btnOrderFormReset"),
    orderCrudForm: document.getElementById("orderCrudForm"),
    ordId: document.getElementById("ordId"),
    ordDriverSelect: document.getElementById("ordDriverSelect"),
    ordBranchSelect: document.getElementById("ordBranchSelect"),
    ordCustomerName: document.getElementById("ordCustomerName"),
    ordAddress: document.getElementById("ordAddress"),
    ordCargo: document.getElementById("ordCargo"),
    ordWeight: document.getElementById("ordWeight"),
    ordStatus: document.getElementById("ordStatus"),
    crudOrdersBody: document.getElementById("crudOrdersBody"),

    // Print modal
    printModalOverlay: document.getElementById("printModalOverlay"),
    printSlipContent: document.getElementById("printSlipContent"),
    btnPrintSlipNow: document.getElementById("btnPrintSlipNow"),
    btnClosePrintModal: document.getElementById("btnClosePrintModal")
  };

  function escapeHtml(str) {
    return String(str ?? "")
      .replaceAll("&", "&amp;")
      .replaceAll("<", "&lt;")
      .replaceAll(">", "&gt;")
      .replaceAll('"', "&quot;");
  }

  function formatVnDateTime(isoUtc) {
    if (!isoUtc) return "--";
    const d = new Date(isoUtc);
    if (Number.isNaN(d.getTime())) return "--";
    return new Intl.DateTimeFormat("vi-VN", {
      timeZone: VN_TIME_ZONE,
      hour: "2-digit",
      minute: "2-digit",
      day: "2-digit",
      month: "2-digit",
      hour12: false
    }).format(d);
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

  function calcRemainingMinutes(isoUtc) {
    if (!isoUtc) return null;
    const d = new Date(isoUtc);
    if (Number.isNaN(d.getTime())) return null;
    return Math.max(0, Math.ceil((d.getTime() - Date.now()) / 60000));
  }

  function mapOrderStatusVi(status) {
    if (status === "Delivered") return { text: "Đã giao", cls: "badge-done" };
    if (status === "InTransit") return { text: "Đang giao", cls: "badge-running" };
    return { text: "Chưa giao", cls: "badge-ready" };
  }

  function formatVnTimeOnly(isoUtc) {
    if (!isoUtc) return "--:--";
    const d = new Date(isoUtc);
    if (Number.isNaN(d.getTime())) return "--:--";
    return new Intl.DateTimeFormat("vi-VN", {
      timeZone: VN_TIME_ZONE,
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit",
      hour12: false
    }).format(d);
  }

  function getTodayVnYmd() {
    const parts = new Intl.DateTimeFormat("en-CA", {
      timeZone: VN_TIME_ZONE,
      year: "numeric",
      month: "2-digit",
      day: "2-digit"
    }).format(new Date());
    return parts;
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

  function notify(msg, isError = false) {
    const container = document.getElementById("toastContainer");
    if (!container) return;
    const node = document.createElement("div");
    node.className = `toast ${isError ? "toast-error" : ""}`;
    node.textContent = msg;
    container.appendChild(node);
    setTimeout(() => node.remove(), 3800);
  }

  // ================= AUTH (QUẢN LÝ KHO) =================
  function restoreSession() {
    try {
      const raw = sessionStorage.getItem(SESSION_KEY);
      if (!raw) return false;
      const parsed = JSON.parse(raw);
      if (parsed?.role === "WarehouseManager") {
        state.session = parsed;
        applyLoggedInUi();
        return true;
      }
    } catch {
      // ignore
    }
    return false;
  }

  function applyLoggedInUi() {
    el.loginOverlay.classList.add("hidden");
    el.managerUserChip.classList.remove("hidden");
    el.managerNameText.textContent = state.session?.displayName || "Quản lý kho";
    window.CafeFleetMap?.invalidateMap();
  }

  el.btnQuickFillAdmin.addEventListener("click", () => {
    el.loginUsername.value = "admin";
    el.loginPassword.value = "123456";
    el.loginErrorBox.classList.add("hidden");
  });

  el.loginForm.addEventListener("submit", async (e) => {
    e.preventDefault();
    el.loginErrorBox.classList.add("hidden");
    el.btnLoginSubmit.disabled = true;

    try {
      const res = await apiFetch("/api/auth/login", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          username: el.loginUsername.value.trim(),
          password: el.loginPassword.value.trim(),
          clientPlatform: "Web"
        })
      });

      state.session = res.data;
      sessionStorage.setItem(SESSION_KEY, JSON.stringify(res.data));
      applyLoggedInUi();
      notify(`👔 ${res.message}`);
    } catch (err) {
      el.loginErrorBox.textContent = err.message;
      el.loginErrorBox.classList.remove("hidden");
    } finally {
      el.btnLoginSubmit.disabled = false;
    }
  });

  el.btnManagerLogout.addEventListener("click", () => {
    sessionStorage.removeItem(SESSION_KEY);
    state.session = null;
    el.managerUserChip.classList.add("hidden");
    el.loginOverlay.classList.remove("hidden");
  });

  // ================= TOP NAVIGATION =================
  function switchPortalView(viewName) {
    state.activeView = viewName;
    document.querySelectorAll(".portal-nav-btn").forEach((b) => {
      b.classList.toggle("active", b.dataset.view === viewName);
    });

    el.viewMap.classList.toggle("hidden", viewName !== "map");
    el.viewSchedule.classList.toggle("hidden", viewName !== "schedule");
    el.viewCrud.classList.toggle("hidden", viewName !== "crud");

    if (viewName === "map") {
      window.CafeFleetMap?.invalidateMap();
    } else if (viewName === "schedule") {
      loadDailySchedule();
    } else if (viewName === "crud") {
      loadAllCrudData();
    }
  }

  document.querySelectorAll(".portal-nav-btn").forEach((btn) => {
    btn.addEventListener("click", () => switchPortalView(btn.dataset.view));
  });

  // ================= VIEW 2: LỊCH BIỂU NGÀY HÔM ĐÓ + QUÉT OCR REALTIME =================
  async function loadDailySchedule() {
    const dateVal = el.scheduleDateInput.value || getTodayVnYmd();
    try {
      const res = await apiFetch(`/api/warehouse/daily-schedule?date=${encodeURIComponent(dateVal)}`);
      const d = res.data;

      el.schTotalOrders.textContent = String(d.totalOrders);
      el.schWaitingOrders.textContent = String(d.waitingOrders);
      el.schInTransitOrders.textContent = String(d.inTransitOrders);
      el.schDeliveredOrders.textContent = String(d.deliveredOrders);
      el.schActiveDrivers.textContent = String(d.activeDriversCount);
      el.schOrdersTableCount.textContent = String(d.orders.length);

      // Render trạng thái từng tài xế trong ngày
      if (d.drivers.length === 0) {
        el.scheduleDriversGrid.innerHTML = `<div class="empty-box">Chưa có tài xế nào.</div>`;
      } else {
        el.scheduleDriversGrid.innerHTML = d.drivers
          .map((drv) => {
            const badgeClass =
              drv.liveState === "IN_TRANSIT"
                ? "badge-running"
                : drv.liveState === "READY_AT_DEPOT"
                ? "badge-ready"
                : "badge-idle";
            const badgeText =
              drv.liveState === "IN_TRANSIT"
                ? `Đang giao (${drv.activeBranchName || "TP.HCM"})`
                : drv.liveState === "READY_AT_DEPOT"
                ? "Chờ xuất phát"
                : "Rảnh tại Kho";

            const remainMin = drv.latestEtaUtc ? calcRemainingMinutes(drv.latestEtaUtc) : null;
            const etaLine =
              drv.liveState === "IN_TRANSIT" && drv.latestEtaUtc
                ? `<span data-driver-eta="${drv.driverId}">Dự kiến: <strong>${formatVnHourMinute(
                    drv.latestEtaUtc
                  )}</strong> (còn ${remainMin ?? 0}p)</span>`
                : "";

            return `
              <div class="sch-driver-card" data-driver-card="${drv.driverId}">
                <div class="sch-driver-head">
                  <strong>${escapeHtml(drv.driverName)} (${escapeHtml(drv.vehiclePlate)})</strong>
                  <span class="fleet-badge ${badgeClass}">${badgeText}</span>
                </div>
                <div class="sch-driver-stats">
                  <span>Hôm nay: <strong>${drv.totalOrdersToday}</strong></span>
                  <span>Chưa giao: <strong>${drv.waitingToday}</strong></span>
                  <span>Đang giao: <strong>${drv.inTransitToday}</strong></span>
                  <span>Đã giao: <strong>${drv.deliveredToday}</strong></span>
                  ${etaLine}
                </div>
              </div>
            `;
          })
          .join("");
      }

      // Render bảng đơn trong ngày gọn đẹp (Chưa giao / Đang giao / Đã giao + ETA khớp 100% với Bản đồ!)
      if (d.orders.length === 0) {
        el.scheduleOrdersBody.innerHTML = `<tr><td colspan="8" class="empty-cell">Chưa có đơn hàng nào trong ngày ${escapeHtml(
          d.dateVn
        )}. Hãy quét OCR hoặc tạo đơn mới!</td></tr>`;
        return;
      }

      el.scheduleOrdersBody.innerHTML = d.orders
        .map((o) => {
          const st = mapOrderStatusVi(o.status);
          let timeInfo;
          if (o.status === "Delivered") {
            timeInfo = `<span style="color:#166534;font-weight:700;">✓ Giao lúc ${formatVnHourMinute(
              o.deliveredAtUtc
            )}</span>`;
          } else if (o.status === "InTransit" && o.estimatedArrivalAtStopUtc) {
            const mins = calcRemainingMinutes(o.estimatedArrivalAtStopUtc);
            timeInfo = `<strong style="color:#008270;">Dự kiến ${formatVnHourMinute(
              o.estimatedArrivalAtStopUtc
            )}</strong> <span class="muted">(còn ${mins ?? 0}p)</span>`;
          } else {
            timeInfo = `<span class="muted">Chờ tài xế bắt đầu</span>`;
          }

          return `
            <tr data-order-trip="${o.tripId ?? ""}" data-order-id="${o.orderId}" data-order-status="${o.status}">
              <td><strong>${formatVnHourMinute(o.createdAtUtc)}</strong></td>
              <td><code>${escapeHtml(o.orderCode)}</code></td>
              <td><strong>${escapeHtml(o.districtName)}</strong><br/><span class="muted" style="font-size:11.5px;">${escapeHtml(
            o.customerName
          )}</span></td>
              <td>${escapeHtml(o.driverName)}<br/><span class="muted" style="font-size:11.5px;">${escapeHtml(
            o.vehiclePlate
          )}</span></td>
              <td style="max-width:260px;">☕ ${escapeHtml(o.cargoDescription)} • <strong>${o.cargoWeightKg} kg</strong></td>
              <td><span class="fleet-badge ${st.cls}">${st.text}</span></td>
              <td class="sch-eta-cell">${timeInfo}</td>
              <td>
                <button class="btn btn-brand btn-sm btn-sch-print" data-order-id="${o.orderId}" type="button">🖨️ In</button>
              </td>
            </tr>
          `;
        })
        .join("");

      el.scheduleOrdersBody.querySelectorAll(".btn-sch-print").forEach((btn) => {
        btn.addEventListener("click", () => openPrintOrder(Number(btn.dataset.orderId)));
      });
    } catch (err) {
      notify(`Lỗi tải lịch biểu: ${err.message}`, true);
    }
  }

  el.scheduleDateInput.addEventListener("change", () => loadDailySchedule());
  el.btnReloadSchedule.addEventListener("click", () => loadDailySchedule());

  el.btnSubmitOcrTest.addEventListener("click", async () => {
    const rawText = el.ocrRawTextInput.value.trim();
    if (!rawText) {
      notify("Hãy nhập đoạn text mẫu OCR (VD: Tài xế Hùng - Quận 9 - 25kg Arabica).", true);
      return;
    }

    el.btnSubmitOcrTest.disabled = true;
    try {
      const depot = window.CafeFleetMap?.getDepotCoords?.() || {};
      const res = await apiFetch("/api/warehouse/ocr-scan-push", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          rawText,
          depotLat: depot.lat,
          depotLng: depot.lng,
          scannedBy: state.session?.username || "admin"
        })
      });

      el.ocrRawTextInput.value = "";
      el.ocrResultBanner.textContent = `✅ ${res.data.parsedSummary} • Mã đơn: ${res.data.orderCode}`;
      el.ocrResultBanner.classList.remove("hidden");
      notify(`📷 Đã lưu đơn OCR ${res.data.orderCode} vào ngày ${res.data.recordedDateVn}!`);
      await loadDailySchedule();
    } catch (err) {
      notify(`Lỗi quét OCR: ${err.message}`, true);
    } finally {
      el.btnSubmitOcrTest.disabled = false;
    }
  });

  // ================= VIEW 3: CRUD QUẢN LÝ KHO (THÊM / SỬA / XÓA) =================
  document.querySelectorAll(".crud-tab-btn").forEach((btn) => {
    btn.addEventListener("click", () => {
      state.activeCrudTab = btn.dataset.crud;
      document.querySelectorAll(".crud-tab-btn").forEach((b) => b.classList.toggle("active", b === btn));
      document.querySelectorAll(".crud-pane").forEach((p) => p.classList.toggle("active", p.id === `crud-${state.activeCrudTab}`));
    });
  });

  async function loadAllCrudData() {
    try {
      const [drvRes, vehRes, ordRes] = await Promise.all([
        apiFetch("/api/drivers"),
        apiFetch("/api/vehicles"),
        apiFetch("/api/orders")
      ]);
      state.drivers = drvRes.data || [];
      state.vehicles = vehRes.data || [];
      state.orders = ordRes.data || [];

      renderCrudDrivers();
      renderCrudVehicles();
      renderCrudOrders();
    } catch (err) {
      notify(`Lỗi tải dữ liệu quản lý kho: ${err.message}`, true);
    }
  }

  // --- CRUD DRIVERS ---
  function renderCrudDrivers() {
    el.ordDriverSelect.innerHTML = state.drivers
      .map((d) => `<option value="${d.id}">${escapeHtml(d.fullName)} (${escapeHtml(d.phone)})</option>`)
      .join("");

    if (state.drivers.length === 0) {
      el.crudDriversBody.innerHTML = `<tr><td colspan="8" class="empty-cell">Chưa có tài xế nào.</td></tr>`;
      return;
    }

    el.crudDriversBody.innerHTML = state.drivers
      .map(
        (d) => `
      <tr>
        <td>#${d.id}</td>
        <td><strong>${escapeHtml(d.fullName)}</strong></td>
        <td>${escapeHtml(d.phone)}</td>
        <td><code>${escapeHtml(d.licenseNumber)}</code></td>
        <td>${escapeHtml(d.licenseClass)}</td>
        <td>${escapeHtml(d.licenseExpiryDate)}</td>
        <td><span class="fleet-badge badge-idle">${escapeHtml(d.status)}</span></td>
        <td class="table-actions">
          <button class="btn btn-ghost btn-sm btn-edit-drv" data-id="${d.id}" type="button">✏️ Sửa</button>
          <button class="btn btn-danger-outline btn-sm btn-del-drv" data-id="${d.id}" type="button">🗑️ Xóa</button>
        </td>
      </tr>
    `
      )
      .join("");

    el.crudDriversBody.querySelectorAll(".btn-edit-drv").forEach((btn) => {
      btn.addEventListener("click", () => {
        const d = state.drivers.find((x) => x.id === Number(btn.dataset.id));
        if (!d) return;
        el.drvId.value = String(d.id);
        el.drvFullName.value = d.fullName;
        el.drvPhone.value = d.phone;
        el.drvLicenseNumber.value = d.licenseNumber;
        el.drvLicenseClass.value = d.licenseClass;
        el.drvLicenseExpiry.value = d.licenseExpiryDate;
        el.drvStatus.value = d.status;
        el.driverFormTitle.textContent = `✏️ Sửa tài xế #${d.id}: ${d.fullName}`;
        el.btnDriverFormReset.classList.remove("hidden");
      });
    });

    el.crudDriversBody.querySelectorAll(".btn-del-drv").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const id = Number(btn.dataset.id);
        if (!confirm(`Xác nhận xóa tài xế #${id}?`)) return;
        try {
          const res = await apiFetch(`/api/drivers/${id}`, { method: "DELETE" });
          notify(`🗑️ ${res.message}`);
          await loadAllCrudData();
        } catch (err) {
          notify(err.message, true);
        }
      });
    });
  }

  function resetDriverForm() {
    el.driverCrudForm.reset();
    el.drvId.value = "";
    el.drvLicenseExpiry.value = "2029-12-31";
    el.driverFormTitle.textContent = "➕ Thêm tài xế mới";
    el.btnDriverFormReset.classList.add("hidden");
  }

  el.btnDriverFormReset.addEventListener("click", resetDriverForm);

  el.driverCrudForm.addEventListener("submit", async (e) => {
    e.preventDefault();
    const id = el.drvId.value;
    const payload = {
      fullName: el.drvFullName.value.trim(),
      phone: el.drvPhone.value.trim(),
      licenseNumber: el.drvLicenseNumber.value.trim(),
      licenseClass: el.drvLicenseClass.value,
      licenseExpiryDate: el.drvLicenseExpiry.value,
      status: el.drvStatus.value
    };

    try {
      const res = id
        ? await apiFetch(`/api/drivers/${id}`, {
            method: "PUT",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(payload)
          })
        : await apiFetch("/api/drivers", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(payload)
          });

      notify(`✅ ${res.message}`);
      resetDriverForm();
      await loadAllCrudData();
    } catch (err) {
      notify(err.message, true);
    }
  });

  // --- CRUD VEHICLES ---
  function renderCrudVehicles() {
    if (state.vehicles.length === 0) {
      el.crudVehiclesBody.innerHTML = `<tr><td colspan="7" class="empty-cell">Chưa có xe tải nào.</td></tr>`;
      return;
    }

    el.crudVehiclesBody.innerHTML = state.vehicles
      .map(
        (v) => `
      <tr>
        <td>#${v.id}</td>
        <td><strong>${escapeHtml(v.licensePlate)}</strong></td>
        <td>${escapeHtml(v.vehicleType)}</td>
        <td>${v.payloadCapacityTons} tấn</td>
        <td>${escapeHtml(v.fuelType)} (${v.fuelNormPer100Km} L/100km)</td>
        <td><span class="fleet-badge badge-idle">${escapeHtml(v.status)}</span></td>
        <td class="table-actions">
          <button class="btn btn-ghost btn-sm btn-edit-veh" data-id="${v.id}" type="button">✏️ Sửa</button>
          <button class="btn btn-danger-outline btn-sm btn-del-veh" data-id="${v.id}" type="button">🗑️ Xóa</button>
        </td>
      </tr>
    `
      )
      .join("");

    el.crudVehiclesBody.querySelectorAll(".btn-edit-veh").forEach((btn) => {
      btn.addEventListener("click", () => {
        const v = state.vehicles.find((x) => x.id === Number(btn.dataset.id));
        if (!v) return;
        el.vehId.value = String(v.id);
        el.vehPlate.value = v.licensePlate;
        el.vehType.value = v.vehicleType;
        el.vehPayload.value = v.payloadCapacityTons;
        el.vehFuelNorm.value = v.fuelNormPer100Km;
        el.vehFuelType.value = v.fuelType;
        el.vehStatus.value = v.status;
        el.vehicleFormTitle.textContent = `✏️ Sửa xe #${v.id}: ${v.licensePlate}`;
        el.btnVehicleFormReset.classList.remove("hidden");
      });
    });

    el.crudVehiclesBody.querySelectorAll(".btn-del-veh").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const id = Number(btn.dataset.id);
        if (!confirm(`Xác nhận xóa xe tải #${id}?`)) return;
        try {
          const res = await apiFetch(`/api/vehicles/${id}`, { method: "DELETE" });
          notify(`🗑️ ${res.message}`);
          await loadAllCrudData();
        } catch (err) {
          notify(err.message, true);
        }
      });
    });
  }

  function resetVehicleForm() {
    el.vehicleCrudForm.reset();
    el.vehId.value = "";
    el.vehPayload.value = "1.5";
    el.vehFuelNorm.value = "10.5";
    el.vehicleFormTitle.textContent = "➕ Thêm xe tải mới";
    el.btnVehicleFormReset.classList.add("hidden");
  }

  el.btnVehicleFormReset.addEventListener("click", resetVehicleForm);

  el.vehicleCrudForm.addEventListener("submit", async (e) => {
    e.preventDefault();
    const id = el.vehId.value;
    const payload = {
      licensePlate: el.vehPlate.value.trim(),
      vehicleType: el.vehType.value.trim(),
      payloadCapacityTons: Number(el.vehPayload.value),
      fuelNormPer100Km: Number(el.vehFuelNorm.value),
      fuelType: el.vehFuelType.value,
      status: el.vehStatus.value
    };

    try {
      const res = id
        ? await apiFetch(`/api/vehicles/${id}`, {
            method: "PUT",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(payload)
          })
        : await apiFetch("/api/vehicles", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(payload)
          });

      notify(`✅ ${res.message}`);
      resetVehicleForm();
      await loadAllCrudData();
    } catch (err) {
      notify(err.message, true);
    }
  });

  // --- CRUD ORDERS ---
  function renderCrudOrders() {
    if (state.orders.length === 0) {
      el.crudOrdersBody.innerHTML = `<tr><td colspan="7" class="empty-cell">Chưa có đơn hàng nào.</td></tr>`;
      return;
    }

    el.crudOrdersBody.innerHTML = state.orders
      .map((o) => {
        const st = mapOrderStatusVi(o.status);
        return `
      <tr>
        <td><code>${escapeHtml(o.orderCode)}</code></td>
        <td><strong>${escapeHtml(o.districtName || "")}</strong><br/><span class="muted" style="font-size:11.5px;">${escapeHtml(
          o.customerName
        )}</span></td>
        <td>☕ ${escapeHtml(o.cargoDescription)}</td>
        <td><strong>${o.cargoWeightKg} kg</strong></td>
        <td><span class="fleet-badge ${st.cls}">${st.text}</span></td>
        <td>${formatVnDateTime(o.createdAt)}</td>
        <td class="table-actions">
          <button class="btn btn-brand btn-sm btn-print-ord" data-id="${o.id}" type="button">🖨️ In</button>
          <button class="btn btn-ghost btn-sm btn-edit-ord" data-id="${o.id}" type="button">✏️ Sửa</button>
          <button class="btn btn-danger-outline btn-sm btn-del-ord" data-id="${o.id}" type="button">🗑️ Xóa</button>
        </td>
      </tr>
    `;
      })
      .join("");

    el.crudOrdersBody.querySelectorAll(".btn-print-ord").forEach((btn) => {
      btn.addEventListener("click", () => openPrintOrder(Number(btn.dataset.id)));
    });

    el.crudOrdersBody.querySelectorAll(".btn-edit-ord").forEach((btn) => {
      btn.addEventListener("click", () => {
        const o = state.orders.find((x) => x.id === Number(btn.dataset.id));
        if (!o) return;
        el.ordId.value = String(o.id);
        el.ordCustomerName.value = o.customerName;
        el.ordAddress.value = o.deliveryAddress;
        el.ordCargo.value = o.cargoDescription;
        el.ordWeight.value = o.cargoWeightKg;
        el.ordStatus.value = o.status;
        if (o.districtCode) el.ordBranchSelect.value = o.districtCode;
        el.orderFormTitle.textContent = `✏️ Sửa đơn ${o.orderCode}`;
        el.btnOrderFormReset.classList.remove("hidden");
      });
    });

    el.crudOrdersBody.querySelectorAll(".btn-del-ord").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const id = Number(btn.dataset.id);
        if (!confirm(`Xác nhận xóa đơn hàng #${id}?`)) return;
        try {
          const res = await apiFetch(`/api/orders/${id}`, { method: "DELETE" });
          notify(`🗑️ ${res.message}`);
          await loadAllCrudData();
        } catch (err) {
          notify(err.message, true);
        }
      });
    });
  }

  function resetOrderForm() {
    el.orderCrudForm.reset();
    el.ordId.value = "";
    el.ordWeight.value = "180";
    el.orderFormTitle.textContent = "➕ Tạo đơn nguyên liệu mới (gắn cho tài xế)";
    el.btnOrderFormReset.classList.add("hidden");
  }

  el.btnOrderFormReset.addEventListener("click", resetOrderForm);

  el.orderCrudForm.addEventListener("submit", async (e) => {
    e.preventDefault();
    const id = el.ordId.value;

    try {
      if (id) {
        const existing = state.orders.find((x) => x.id === Number(id));
        const res = await apiFetch(`/api/orders/${id}`, {
          method: "PUT",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            customerName: el.ordCustomerName.value.trim() || existing?.customerName || "Chi nhánh Cà phê",
            customerPhone: existing?.customerPhone || "0903100001",
            deliveryAddress: el.ordAddress.value.trim() || existing?.deliveryAddress || "TP.HCM",
            cargoDescription: el.ordCargo.value.trim(),
            cargoWeightKg: Number(el.ordWeight.value),
            status: el.ordStatus.value
          })
        });
        notify(`✅ ${res.message}`);
      } else {
        const depot = window.CafeFleetMap?.getDepotCoords?.() || {};
        const res = await apiFetch("/api/fleet-board/orders/push-to-driver", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            driverId: Number(el.ordDriverSelect.value),
            branchCode: el.ordBranchSelect.value,
            cargoDescription: el.ordCargo.value.trim(),
            cargoWeightKg: Number(el.ordWeight.value),
            depotLat: depot.lat,
            depotLng: depot.lng
          })
        });
        notify(`✅ ${res.message}`);
      }

      resetOrderForm();
      await loadAllCrudData();
    } catch (err) {
      notify(err.message, true);
    }
  });

  // ================= IN PHIẾU CHI TIẾT ĐƠN HÀNG =================
  async function openPrintOrder(orderId) {
    try {
      const res = await apiFetch(`/api/warehouse/orders/${orderId}/print-detail`);
      const p = res.data;

      el.printSlipContent.innerHTML = `
        <div class="slip-header">
          <div>
            <h2 class="slip-title">Phiếu Xuất Kho &amp; Giao Nguyên Liệu</h2>
            <div style="font-size:12.5px;margin-top:3px;">${escapeHtml(p.depotName)} • ${escapeHtml(p.depotAddress)}</div>
          </div>
          <div style="text-align:right;font-size:12.5px;">
            <div><strong>Mã đơn:</strong> ${escapeHtml(p.orderCode)}</div>
            <div><strong>Chuyến:</strong> ${escapeHtml(p.tripCode)}</div>
            <div><strong>In lúc:</strong> ${escapeHtml(p.printedAtVn)}</div>
          </div>
        </div>

        <div class="slip-meta-grid">
          <div><strong>Chi nhánh nhận:</strong> ${escapeHtml(p.customerName)}</div>
          <div><strong>Tài xế giao:</strong> ${escapeHtml(p.driverName)} (${escapeHtml(p.driverPhone)})</div>
          <div><strong>Địa chỉ giao:</strong> ${escapeHtml(p.deliveryAddress)}</div>
          <div><strong>Phương tiện:</strong> ${escapeHtml(p.vehiclePlate)} • ${escapeHtml(p.vehicleType)}</div>
          <div><strong>Khu vực:</strong> ${escapeHtml(p.districtName)} • SĐT: ${escapeHtml(p.customerPhone)}</div>
          <div><strong>Ngày tạo đơn:</strong> ${escapeHtml(p.createdAtVn)}</div>
          <div><strong>Trạng thái:</strong> ${escapeHtml(p.status)}</div>
          <div><strong>Dự kiến / Giao xong:</strong> ${escapeHtml(p.deliveredAtVn || p.estimatedArrivalVn || "Chờ xuất phát")}</div>
        </div>

        <table class="slip-table">
          <thead>
            <tr>
              <th>STT</th>
              <th>Mô tả nguyên liệu &amp; vật tư cà phê</th>
              <th>Khối lượng</th>
              <th>Thứ tự dừng</th>
            </tr>
          </thead>
          <tbody>
            <tr>
              <td>1</td>
              <td>${escapeHtml(p.cargoDescription)}</td>
              <td><strong>${p.cargoWeightKg} kg</strong></td>
              <td>#${p.stopSequence ?? 1}</td>
            </tr>
          </tbody>
        </table>

        <div class="slip-label-box">
          <strong>🏷️ Nhãn dán thùng hàng (dùng quét Google ML Kit OCR):</strong><br/>
          <code>${escapeHtml(p.labelTextForMlKit)}</code>
        </div>

        <div class="slip-signatures">
          <div><strong>Quản lý Kho</strong><br/><em>(Ký, ghi rõ họ tên)</em></div>
          <div><strong>Tài xế vận chuyển</strong><br/><em>(Ký nhận đủ hàng)</em></div>
          <div><strong>Quản lý Chi nhánh</strong><br/><em>(Ký xác nhận giao xong)</em></div>
        </div>
      `;

      el.printModalOverlay.classList.remove("hidden");
    } catch (err) {
      notify(`Không tải được phiếu in đơn #${orderId}: ${err.message}`, true);
    }
  }

  el.btnPrintSlipNow.addEventListener("click", () => window.print());
  el.btnClosePrintModal.addEventListener("click", () => el.printModalOverlay.classList.add("hidden"));

  // ================= REALTIME SYNC HOOK TỪ SIGNALR =================
  window.addEventListener("cafefleet:realtime-sync", () => {
    if (state.activeView === "schedule") {
      loadDailySchedule();
    } else if (state.activeView === "crud") {
      loadAllCrudData();
    }
  });

  // Cập nhật Live ETA liên tục trên bảng Lịch biểu hôm nay theo từng nhịp SignalR của Bản đồ!
  window.addEventListener("cafefleet:live-eta-update", (e) => {
    const u = e.detail;
    if (!u || state.activeView !== "schedule") return;

    const etaStr = formatVnHourMinute(u.broadcastEtaUtc);
    const remainMins = u.estimatedRemainingMinutes ?? 0;

    // 1. Cập nhật các dòng đơn thuộc chuyến đang chạy trong bảng
    const rows = el.scheduleOrdersBody.querySelectorAll(`tr[data-order-trip="${u.tripId}"]`);
    rows.forEach((row) => {
      if (row.dataset.orderStatus === "Delivered") return;
      const etaCell = row.querySelector(".sch-eta-cell");
      if (etaCell) {
        etaCell.innerHTML = `<strong style="color:#008270;">Dự kiến ${etaStr}</strong> <span class="muted">(còn ${remainMins}p)</span>`;
      }
    });

    // 2. Cập nhật ETA ngay trên card tài xế nếu khớp tên
    el.scheduleDriversGrid.querySelectorAll(".sch-driver-card").forEach((card) => {
      if (card.textContent.includes(u.driverName)) {
        const etaSpan = card.querySelector("[data-driver-eta]");
        if (etaSpan) {
          etaSpan.innerHTML = `Dự kiến: <strong>${etaStr}</strong> (còn ${remainMins}p)`;
        }
      }
    });
  });

  // Expose public API for tracking.js
  window.WarehousePortal = {
    openPrintOrder
  };

  // ================= INIT =================
  el.scheduleDateInput.value = getTodayVnYmd();
  el.drvLicenseExpiry.value = "2029-12-31";
  restoreSession();
})();
