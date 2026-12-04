(function () {
  "use strict";

  const SESSION_KEY = "roatan_liveops_admin_key";
  const THEME_SWATCHES = {
    classic_roatan: "linear-gradient(135deg, #1F6B4E, #E8B931)",
    mahogany_gold: "linear-gradient(135deg, #5B241A, #E8B931)",
    caribbean_night: "linear-gradient(135deg, #0D2E4D, #27B6D4)",
    obsidian_bones: "linear-gradient(135deg, #191B22, #636B7E)"
  };

  const state = {
    adminKey: "",
    savedConfig: null,
    draftConfig: null,
    dirty: false,
    players: [],
    playersLoaded: false,
    healthTimer: null
  };

  // DOM References
  const el = {
    toastContainer: document.getElementById("toast-container"),
    loginGate: document.getElementById("login-gate"),
    loginForm: document.getElementById("login-form"),
    adminKeyInput: document.getElementById("admin-key-input"),
    toggleKeyVisibility: document.getElementById("toggle-key-visibility"),
    loginError: document.getElementById("login-error"),
    loginSubmitBtn: document.getElementById("login-submit-btn"),

    dashboardShell: document.getElementById("dashboard-shell"),
    healthPill: document.getElementById("health-pill"),
    healthLabel: document.getElementById("health-label"),
    configVersionBadge: document.getElementById("config-version-badge"),
    updatedAtBadge: document.getElementById("updated-at-badge"),
    updatedAtPill: document.getElementById("updated-at-pill"),
    reloadBtn: document.getElementById("reload-btn"),
    lockBtn: document.getElementById("lock-btn"),

    tabButtons: Array.from(document.querySelectorAll(".tab-btn")),
    tabPanels: Array.from(document.querySelectorAll(".tab-panel")),

    featuresTbody: document.getElementById("features-tbody"),
    addFlagForm: document.getElementById("add-flag-form"),
    newFlagKey: document.getElementById("new-flag-key"),
    newFlagLabel: document.getElementById("new-flag-label"),
    newFlagEnabled: document.getElementById("new-flag-enabled"),
    newFlagPremium: document.getElementById("new-flag-premium"),

    themesGrid: document.getElementById("themes-grid"),

    menusGrid: document.getElementById("menus-grid"),
    addMenuForm: document.getElementById("add-menu-form"),
    newMenuKey: document.getElementById("new-menu-key"),
    newMenuVisible: document.getElementById("new-menu-visible"),

    maintEnabled: document.getElementById("maint-enabled"),
    maintBadge: document.getElementById("maintenance-badge"),
    maintMessage: document.getElementById("maint-message"),
    maintAllowAdmins: document.getElementById("maint-allow-admins"),

    verMinRequired: document.getElementById("ver-min-required"),
    verLatest: document.getElementById("ver-latest"),
    verStoreUrl: document.getElementById("ver-store-url"),
    verForceMessage: document.getElementById("ver-force-message"),

    tuningTurnTimer: document.getElementById("tuning-turn-timer"),
    tuningAutoSkip: document.getElementById("tuning-auto-skip"),
    tuningPadnaPose: document.getElementById("tuning-padna-pose"),
    tuningAbandonPenalty: document.getElementById("tuning-abandon-penalty"),

    playerSearchForm: document.getElementById("player-search-form"),
    playerSearchInput: document.getElementById("player-search-input"),
    playerSearchLimit: document.getElementById("player-search-limit"),
    playersTbody: document.getElementById("players-tbody"),

    dirtyIndicator: document.getElementById("dirty-indicator"),
    discardBtn: document.getElementById("discard-btn"),
    saveConfigBtn: document.getElementById("save-config-btn"),

    banModalBackdrop: document.getElementById("ban-modal-backdrop"),
    banModalTarget: document.getElementById("ban-modal-target"),
    banModalClose: document.getElementById("ban-modal-close"),
    banCancelBtn: document.getElementById("ban-cancel-btn"),
    banConfirmBtn: document.getElementById("ban-confirm-btn"),
    banForm: document.getElementById("ban-form"),
    banUserId: document.getElementById("ban-user-id"),
    banReasonInput: document.getElementById("ban-reason-input"),
    banDurationInput: document.getElementById("ban-duration-input")
  };

  function deepClone(obj) {
    return JSON.parse(JSON.stringify(obj));
  }

  function showToast(message, type) {
    const toast = document.createElement("div");
    toast.className = "toast toast-" + (type || "info");
    toast.textContent = message;
    el.toastContainer.appendChild(toast);
    window.setTimeout(function () {
      toast.remove();
    }, 3800);
  }

  function showLoginError(message) {
    if (!message) {
      el.loginError.textContent = "";
      el.loginError.classList.add("hidden");
      return;
    }
    el.loginError.textContent = message;
    el.loginError.classList.remove("hidden");
  }

  function setDirty(isDirty) {
    state.dirty = Boolean(isDirty);
    if (state.dirty) {
      el.dirtyIndicator.textContent = "Unsaved changes";
      el.dirtyIndicator.className = "dirty-pill dirty";
      el.discardBtn.disabled = false;
    } else {
      el.dirtyIndicator.textContent = "All changes saved";
      el.dirtyIndicator.className = "dirty-pill clean";
      el.discardBtn.disabled = true;
    }
  }

  function formatUtcTimestamp(isoString) {
    if (!isoString) return "—";
    const dt = new Date(isoString);
    if (Number.isNaN(dt.getTime())) return isoString;
    return dt.toISOString().replace("T", " ").slice(0, 19) + "Z";
  }

  function humanizeKey(key) {
    return String(key || "")
      .replace(/^show_/, "")
      .split("_")
      .filter(Boolean)
      .map(function (w) {
        return w.charAt(0).toUpperCase() + w.slice(1);
      })
      .join(" ");
  }

  async function apiFetch(url, options, keyOverride) {
    const key = keyOverride !== undefined ? keyOverride : state.adminKey;
    const headers = Object.assign({}, (options && options.headers) || {});
    if (key) {
      headers["X-Admin-Key"] = key;
    }
    if (options && options.body && !headers["Content-Type"]) {
      headers["Content-Type"] = "application/json";
    }

    const resp = await fetch(url, Object.assign({}, options || {}, { headers: headers }));
    let data = null;
    const text = await resp.text();
    if (text) {
      try {
        data = JSON.parse(text);
      } catch (_) {
        data = { raw: text };
      }
    }
    return { ok: resp.ok, status: resp.status, data: data };
  }

  function lockPanel(errorMessage) {
    sessionStorage.removeItem(SESSION_KEY);
    state.adminKey = "";
    state.savedConfig = null;
    state.draftConfig = null;
    state.players = [];
    state.playersLoaded = false;
    setDirty(false);

    if (state.healthTimer) {
      window.clearInterval(state.healthTimer);
      state.healthTimer = null;
    }

    closeBanModal();
    el.dashboardShell.classList.add("hidden");
    el.loginGate.classList.remove("hidden");
    el.adminKeyInput.value = "";
    showLoginError(errorMessage || "");
    el.adminKeyInput.focus();
  }

  function unlockPanel(key, config) {
    state.adminKey = key;
    sessionStorage.setItem(SESSION_KEY, key);
    showLoginError("");
    el.loginGate.classList.add("hidden");
    el.dashboardShell.classList.remove("hidden");

    applyLoadedConfig(config);
    refreshHealth();
    if (!state.healthTimer) {
      state.healthTimer = window.setInterval(refreshHealth, 30000);
    }
  }

  function describeAuthError(status, data) {
    if (status === 401) {
      return "Invalid Admin Key (401 Unauthorized). Check LIVEOPS_ADMIN_KEY and try again.";
    }
    if (status === 503) {
      return (data && data.error) || "Admin authentication is unavailable (503 Service Unavailable — LIVEOPS_ADMIN_KEY is not configured in Production).";
    }
    return (data && data.error) || ("Server returned HTTP " + status + ".");
  }

  async function validateAndEnter(key) {
    const trimmed = String(key || "").trim();
    if (!trimmed) {
      showLoginError("Please enter your Admin Key.");
      return;
    }

    el.loginSubmitBtn.disabled = true;
    el.loginSubmitBtn.textContent = "Verifying...";
    showLoginError("");

    try {
      const res = await apiFetch("/api/admin/config", { method: "GET" }, trimmed);
      if (res.ok && res.data) {
        unlockPanel(trimmed, res.data);
        showToast("LiveOps Control Panel unlocked.", "success");
      } else {
        sessionStorage.removeItem(SESSION_KEY);
        showLoginError(describeAuthError(res.status, res.data));
      }
    } catch (err) {
      showLoginError("Unable to reach DominoServer: " + (err && err.message ? err.message : "Network error"));
    } finally {
      el.loginSubmitBtn.disabled = false;
      el.loginSubmitBtn.textContent = "Unlock Control Panel";
    }
  }

  async function refreshHealth() {
    try {
      const resp = await fetch("/health");
      if (!resp.ok) throw new Error("HTTP " + resp.status);
      const data = await resp.json();
      el.healthPill.className = "status-pill online";
      el.healthLabel.textContent =
        "Online · " + data.clients + "/" + data.maxClients + " clients · " + data.openTables + " tables";
    } catch (_) {
      el.healthPill.className = "status-pill offline";
      el.healthLabel.textContent = "Server unreachable";
    }
  }

  function normalizeConfig(cfg) {
    const copy = deepClone(cfg || {});
    copy.maintenance = Object.assign({ isEnabled: false, message: "", allowAdmins: true }, copy.maintenance || {});
    copy.appVersion = Object.assign({ minRequiredVersion: "", latestVersion: "", storeUrl: "", forceUpdateMessage: "" }, copy.appVersion || {});
    copy.features = copy.features || {};
    copy.themes = Array.isArray(copy.themes) ? copy.themes : [];
    copy.menuVisibility = copy.menuVisibility || {};
    copy.gameplayTuning = Object.assign(
      {
        defaultTurnTimerSeconds: 10,
        defaultAutoSkipSeconds: 5,
        padnaPoseTimerSeconds: 25,
        abandonmentEloPenalty: 15
      },
      copy.gameplayTuning || {}
    );
    return copy;
  }

  function applyLoadedConfig(cfg) {
    const normalized = normalizeConfig(cfg);
    state.savedConfig = deepClone(normalized);
    state.draftConfig = deepClone(normalized);
    setDirty(false);
    renderHeaderMeta();
    renderAllConfigTabs();
  }

  function renderHeaderMeta() {
    if (!state.draftConfig) return;
    el.configVersionBadge.textContent = "v" + (state.draftConfig.configVersion || 1);
    const formatted = formatUtcTimestamp(state.draftConfig.updatedAtUtc);
    el.updatedAtBadge.textContent = formatted;
    el.updatedAtPill.title = "Updated UTC: " + (state.draftConfig.updatedAtUtc || "—");
  }

  function renderAllConfigTabs() {
    renderFeaturesTab();
    renderThemesTab();
    renderMenusTab();
    renderSystemTab();
  }

  function createSwitch(checked, onChange, extraClass) {
    const label = document.createElement("label");
    label.className = "switch" + (extraClass ? " " + extraClass : "");
    const input = document.createElement("input");
    input.type = "checkbox";
    input.checked = Boolean(checked);
    input.addEventListener("change", function () {
      onChange(input.checked);
    });
    const slider = document.createElement("span");
    slider.className = "slider";
    label.appendChild(input);
    label.appendChild(slider);
    return label;
  }

  // Tab 1: Features & Premium
  function renderFeaturesTab() {
    const features = state.draftConfig.features || {};
    const keys = Object.keys(features);
    el.featuresTbody.innerHTML = "";

    if (keys.length === 0) {
      const tr = document.createElement("tr");
      const td = document.createElement("td");
      td.colSpan = 5;
      td.className = "empty-cell";
      td.textContent = "No feature flags configured. Add one below.";
      tr.appendChild(td);
      el.featuresTbody.appendChild(tr);
      return;
    }

    keys.forEach(function (key) {
      const flag = features[key];
      const tr = document.createElement("tr");

      // Key cell
      const tdKey = document.createElement("td");
      const code = document.createElement("code");
      code.textContent = key;
      tdKey.appendChild(code);

      // Label input cell
      const tdLabel = document.createElement("td");
      const labelInput = document.createElement("input");
      labelInput.type = "text";
      labelInput.className = "text-input text-input-compact";
      labelInput.value = flag.label || "";
      labelInput.addEventListener("input", function () {
        state.draftConfig.features[key].label = labelInput.value;
        setDirty(true);
      });
      tdLabel.appendChild(labelInput);

      // Enabled toggle
      const tdEnabled = document.createElement("td");
      tdEnabled.className = "col-center";
      tdEnabled.appendChild(createSwitch(flag.enabled, function (val) {
        state.draftConfig.features[key].enabled = val;
        setDirty(true);
      }));

      // RequiresPremium toggle
      const tdPremium = document.createElement("td");
      tdPremium.className = "col-center";
      tdPremium.appendChild(createSwitch(flag.requiresPremium, function (val) {
        state.draftConfig.features[key].requiresPremium = val;
        setDirty(true);
      }));

      // Delete action
      const tdAction = document.createElement("td");
      tdAction.className = "col-right";
      const removeBtn = document.createElement("button");
      removeBtn.type = "button";
      removeBtn.className = "btn btn-ghost btn-sm";
      removeBtn.textContent = "Remove";
      removeBtn.addEventListener("click", function () {
        if (!window.confirm("Remove feature flag '" + key + "' from draft config?")) return;
        delete state.draftConfig.features[key];
        setDirty(true);
        renderFeaturesTab();
      });
      tdAction.appendChild(removeBtn);

      tr.appendChild(tdKey);
      tr.appendChild(tdLabel);
      tr.appendChild(tdEnabled);
      tr.appendChild(tdPremium);
      tr.appendChild(tdAction);
      el.featuresTbody.appendChild(tr);
    });
  }

  // Tab 2: Themes & Catalog
  function renderThemesTab() {
    const themes = state.draftConfig.themes || [];
    el.themesGrid.innerHTML = "";

    themes.forEach(function (theme, index) {
      const card = document.createElement("article");
      card.className = "card theme-card";

      const header = document.createElement("div");
      header.className = "theme-card-header";

      const titleWrap = document.createElement("div");
      titleWrap.className = "theme-title-wrap";

      const swatch = document.createElement("span");
      swatch.className = "theme-swatch";
      swatch.style.background = THEME_SWATCHES[theme.themeId] || "linear-gradient(135deg, #173759, #E8B931)";

      const idBlock = document.createElement("div");
      const nameInput = document.createElement("input");
      nameInput.type = "text";
      nameInput.className = "text-input text-input-compact";
      nameInput.value = theme.displayName || theme.themeId;
      nameInput.setAttribute("aria-label", "Theme display name");
      nameInput.addEventListener("input", function () {
        state.draftConfig.themes[index].displayName = nameInput.value;
        setDirty(true);
      });

      const idCode = document.createElement("code");
      idCode.textContent = theme.themeId;
      idCode.style.display = "inline-block";
      idCode.style.marginTop = "6px";

      idBlock.appendChild(nameInput);
      idBlock.appendChild(idCode);
      titleWrap.appendChild(swatch);
      titleWrap.appendChild(idBlock);
      header.appendChild(titleWrap);
      card.appendChild(header);

      // Toggles
      const toggleList = document.createElement("div");
      toggleList.className = "form-stack";

      toggleList.appendChild(createLabeledToggleRow("Enabled", theme.enabled, function (v) {
        state.draftConfig.themes[index].enabled = v;
        setDirty(true);
      }));

      toggleList.appendChild(createLabeledToggleRow("Requires Premium", theme.requiresPremium, function (v) {
        state.draftConfig.themes[index].requiresPremium = v;
        setDirty(true);
      }));

      toggleList.appendChild(createLabeledToggleRow("Unlocked By Default", theme.unlockedByDefault, function (v) {
        state.draftConfig.themes[index].unlockedByDefault = v;
        setDirty(true);
      }));

      card.appendChild(toggleList);

      // Pricing inputs
      const pricingRow = document.createElement("div");
      pricingRow.className = "theme-pricing-row";

      const coinsGroup = document.createElement("div");
      const coinsLabel = document.createElement("label");
      coinsLabel.className = "field-label";
      coinsLabel.textContent = "Price (Coins)";
      const coinsInput = document.createElement("input");
      coinsInput.type = "number";
      coinsInput.min = "0";
      coinsInput.step = "1";
      coinsInput.className = "text-input text-input-compact mono";
      coinsInput.value = theme.priceCoins != null ? theme.priceCoins : 0;
      coinsInput.addEventListener("input", function () {
        const parsed = parseInt(coinsInput.value, 10);
        state.draftConfig.themes[index].priceCoins = Number.isNaN(parsed) ? 0 : Math.max(0, parsed);
        setDirty(true);
      });
      coinsGroup.appendChild(coinsLabel);
      coinsGroup.appendChild(coinsInput);

      const usdGroup = document.createElement("div");
      const usdLabel = document.createElement("label");
      usdLabel.className = "field-label";
      usdLabel.textContent = "Price (USD)";
      const usdInput = document.createElement("input");
      usdInput.type = "number";
      usdInput.min = "0";
      usdInput.step = "0.01";
      usdInput.className = "text-input text-input-compact mono";
      usdInput.value = theme.priceUsd != null ? Number(theme.priceUsd).toFixed(2) : "0.00";
      usdInput.addEventListener("input", function () {
        const parsed = parseFloat(usdInput.value);
        state.draftConfig.themes[index].priceUsd = Number.isNaN(parsed) ? 0 : Math.max(0, parsed);
        setDirty(true);
      });
      usdGroup.appendChild(usdLabel);
      usdGroup.appendChild(usdInput);

      pricingRow.appendChild(coinsGroup);
      pricingRow.appendChild(usdGroup);
      card.appendChild(pricingRow);

      el.themesGrid.appendChild(card);
    });
  }

  function createLabeledToggleRow(title, checked, onChange) {
    const row = document.createElement("div");
    row.className = "toggle-row";
    const span = document.createElement("span");
    span.textContent = title;
    span.style.fontSize = "13.5px";
    span.style.fontWeight = "600";
    row.appendChild(span);
    row.appendChild(createSwitch(checked, onChange));
    return row;
  }

  // Tab 3: Menus & Settings
  function renderMenusTab() {
    const menuVis = state.draftConfig.menuVisibility || {};
    const keys = Object.keys(menuVis);
    el.menusGrid.innerHTML = "";

    keys.forEach(function (key) {
      const card = document.createElement("div");
      card.className = "card menu-card";

      const info = document.createElement("div");
      const title = document.createElement("div");
      title.className = "menu-card-title";
      title.textContent = humanizeKey(key);
      const code = document.createElement("code");
      code.textContent = key;

      info.appendChild(title);
      info.appendChild(code);

      card.appendChild(info);
      card.appendChild(createSwitch(menuVis[key], function (val) {
        state.draftConfig.menuVisibility[key] = val;
        setDirty(true);
      }));

      el.menusGrid.appendChild(card);
    });
  }

  // Tab 4: System & Tuning
  function renderSystemTab() {
    const m = state.draftConfig.maintenance;
    el.maintEnabled.checked = Boolean(m.isEnabled);
    el.maintMessage.value = m.message || "";
    el.maintAllowAdmins.checked = Boolean(m.allowAdmins);
    updateMaintenanceBadge(Boolean(m.isEnabled));

    const v = state.draftConfig.appVersion;
    el.verMinRequired.value = v.minRequiredVersion || "";
    el.verLatest.value = v.latestVersion || "";
    el.verStoreUrl.value = v.storeUrl || "";
    el.verForceMessage.value = v.forceUpdateMessage || "";

    const t = state.draftConfig.gameplayTuning;
    el.tuningTurnTimer.value = t.defaultTurnTimerSeconds;
    el.tuningAutoSkip.value = t.defaultAutoSkipSeconds;
    el.tuningPadnaPose.value = t.padnaPoseTimerSeconds;
    el.tuningAbandonPenalty.value = t.abandonmentEloPenalty;
  }

  function updateMaintenanceBadge(enabled) {
    if (enabled) {
      el.maintBadge.textContent = "MAINTENANCE ON";
      el.maintBadge.className = "badge badge-danger";
    } else {
      el.maintBadge.textContent = "Inactive";
      el.maintBadge.className = "badge badge-neutral";
    }
  }

  // Tab 5: Players & Moderation
  async function searchPlayers() {
    const query = el.playerSearchInput.value.trim();
    const limit = parseInt(el.playerSearchLimit.value, 10) || 50;
    const params = new URLSearchParams();
    if (query) params.set("query", query);
    params.set("limit", String(limit));

    el.playersTbody.innerHTML = '<tr><td colspan="8" class="empty-cell">Searching players...</td></tr>';

    try {
      const res = await apiFetch("/api/admin/players?" + params.toString(), { method: "GET" });
      if (res.status === 401 || res.status === 503) {
        lockPanel(describeAuthError(res.status, res.data));
        return;
      }
      if (!res.ok) {
        showToast((res.data && res.data.error) || "Failed to search players.", "error");
        el.playersTbody.innerHTML = '<tr><td colspan="8" class="empty-cell">Failed to load players.</td></tr>';
        return;
      }
      state.players = Array.isArray(res.data) ? res.data : [];
      state.playersLoaded = true;
      renderPlayersTable();
    } catch (err) {
      showToast("Network error searching players.", "error");
      el.playersTbody.innerHTML = '<tr><td colspan="8" class="empty-cell">Network error.</td></tr>';
    }
  }

  function renderPlayersTable() {
    el.playersTbody.innerHTML = "";
    if (!state.players || state.players.length === 0) {
      el.playersTbody.innerHTML = '<tr><td colspan="8" class="empty-cell">No matching players found.</td></tr>';
      return;
    }

    const themeCatalog = (state.draftConfig && state.draftConfig.themes) || [];

    state.players.forEach(function (player) {
      const tr = document.createElement("tr");

      // ID
      const tdId = document.createElement("td");
      tdId.className = "mono";
      tdId.textContent = String(player.id);

      // Login + ban badge
      const tdLogin = document.createElement("td");
      const loginWrap = document.createElement("div");
      loginWrap.className = "player-login-cell";
      const loginStrong = document.createElement("strong");
      loginStrong.textContent = player.login || "—";
      loginWrap.appendChild(loginStrong);

      if (player.isBanned) {
        const banBadge = document.createElement("span");
        banBadge.className = "badge badge-danger";
        banBadge.textContent = "BANNED";
        banBadge.title = (player.banReason || "Suspended") +
          (player.banExpiresAtUtc ? " · Expires " + formatUtcTimestamp(player.banExpiresAtUtc) : " · Permanent");
        loginWrap.appendChild(banBadge);
      }
      tdLogin.appendChild(loginWrap);

      // Email
      const tdEmail = document.createElement("td");
      tdEmail.textContent = player.email || "—";

      // Elo
      const tdElo = document.createElement("td");
      tdElo.className = "mono";
      tdElo.textContent = String(player.elo);

      // W/L
      const tdWL = document.createElement("td");
      tdWL.className = "mono";
      tdWL.textContent = player.wins + " / " + player.losses;

      // Premium toggle
      const tdPremium = document.createElement("td");
      tdPremium.className = "col-center";
      tdPremium.appendChild(createSwitch(player.isPremium, function (newVal) {
        player.isPremium = newVal;
        savePlayerEntitlements(player);
      }));

      // Per-theme unlock checkboxes
      const tdThemes = document.createElement("td");
      const chipsWrap = document.createElement("div");
      chipsWrap.className = "player-theme-chips";
      const unlockedSet = new Set((player.unlockedThemes || []).map(function (t) { return t.toLowerCase(); }));

      themeCatalog.forEach(function (theme) {
        const isChecked = unlockedSet.has(theme.themeId.toLowerCase());
        const pill = document.createElement("label");
        pill.className = "theme-checkbox-pill" + (isChecked ? " checked" : "");
        const cb = document.createElement("input");
        cb.type = "checkbox";
        cb.checked = isChecked;
        cb.addEventListener("change", function () {
          const current = new Set(player.unlockedThemes || []);
          // remove any case-variant first
          Array.from(current).forEach(function (item) {
            if (item.toLowerCase() === theme.themeId.toLowerCase()) current.delete(item);
          });
          if (cb.checked) {
            current.add(theme.themeId);
          }
          player.unlockedThemes = Array.from(current);
          pill.className = "theme-checkbox-pill" + (cb.checked ? " checked" : "");
          savePlayerEntitlements(player);
        });
        const text = document.createElement("span");
        text.textContent = theme.themeId;
        pill.appendChild(cb);
        pill.appendChild(text);
        chipsWrap.appendChild(pill);
      });
      tdThemes.appendChild(chipsWrap);

      // Moderation button
      const tdMod = document.createElement("td");
      tdMod.className = "col-right";
      if (player.isBanned) {
        const unbanBtn = document.createElement("button");
        unbanBtn.type = "button";
        unbanBtn.className = "btn btn-outline btn-sm";
        unbanBtn.textContent = "Unban";
        unbanBtn.addEventListener("click", function () {
          unbanPlayer(player);
        });
        tdMod.appendChild(unbanBtn);
      } else {
        const banBtn = document.createElement("button");
        banBtn.type = "button";
        banBtn.className = "btn btn-danger-outline btn-sm";
        banBtn.textContent = "Ban";
        banBtn.addEventListener("click", function () {
          openBanModal(player);
        });
        tdMod.appendChild(banBtn);
      }

      tr.appendChild(tdId);
      tr.appendChild(tdLogin);
      tr.appendChild(tdEmail);
      tr.appendChild(tdElo);
      tr.appendChild(tdWL);
      tr.appendChild(tdPremium);
      tr.appendChild(tdThemes);
      tr.appendChild(tdMod);
      el.playersTbody.appendChild(tr);
    });
  }

  async function savePlayerEntitlements(player) {
    try {
      const res = await apiFetch("/api/admin/players/" + player.id + "/entitlements", {
        method: "PUT",
        body: JSON.stringify({
          isPremium: Boolean(player.isPremium),
          unlockedThemes: player.unlockedThemes || []
        })
      });

      if (res.status === 401 || res.status === 503) {
        lockPanel(describeAuthError(res.status, res.data));
        return;
      }

      if (!res.ok) {
        showToast((res.data && res.data.error) || "Failed to update entitlements.", "error");
        searchPlayers();
        return;
      }

      if (res.data) {
        player.isPremium = Boolean(res.data.isPremium);
        player.unlockedThemes = res.data.unlockedThemes || [];
      }
      showToast("Updated entitlements for " + player.login + ".", "success");
    } catch (_) {
      showToast("Network error updating entitlements.", "error");
      searchPlayers();
    }
  }

  function openBanModal(player) {
    el.banUserId.value = String(player.id);
    el.banModalTarget.textContent = "Target account: " + player.login + " (ID #" + player.id + " · " + player.email + ")";
    el.banReasonInput.value = "";
    el.banDurationInput.value = "";
    el.banModalBackdrop.classList.remove("hidden");
    el.banReasonInput.focus();
  }

  function closeBanModal() {
    el.banModalBackdrop.classList.add("hidden");
  }

  async function submitBan(event) {
    event.preventDefault();
    const userId = parseInt(el.banUserId.value, 10);
    const reason = el.banReasonInput.value.trim();
    const rawHours = el.banDurationInput.value.trim();
    let durationHours = null;
    if (rawHours !== "") {
      durationHours = parseInt(rawHours, 10);
      if (Number.isNaN(durationHours) || durationHours <= 0) {
        showToast("Duration Hours must be a positive integer or blank for permanent.", "error");
        return;
      }
    }

    el.banConfirmBtn.disabled = true;
    try {
      const res = await apiFetch("/api/admin/players/" + userId + "/ban", {
        method: "POST",
        body: JSON.stringify({ reason: reason, durationHours: durationHours })
      });

      if (res.status === 401 || res.status === 503) {
        lockPanel(describeAuthError(res.status, res.data));
        return;
      }

      if (!res.ok) {
        showToast((res.data && res.data.error) || "Failed to ban player.", "error");
        return;
      }

      closeBanModal();
      showToast("Player #" + userId + " banned.", "success");
      await searchPlayers();
    } catch (_) {
      showToast("Network error issuing ban.", "error");
    } finally {
      el.banConfirmBtn.disabled = false;
    }
  }

  async function unbanPlayer(player) {
    if (!window.confirm("Revoke active ban for " + player.login + " (#" + player.id + ")?")) return;

    try {
      const res = await apiFetch("/api/admin/players/" + player.id + "/ban", { method: "DELETE" });
      if (res.status === 401 || res.status === 503) {
        lockPanel(describeAuthError(res.status, res.data));
        return;
      }
      if (!res.ok) {
        showToast((res.data && res.data.error) || "Failed to unban player.", "error");
        return;
      }
      showToast("Unbanned " + player.login + ".", "success");
      await searchPlayers();
    } catch (_) {
      showToast("Network error unbanning player.", "error");
    }
  }

  // Save & Reload Live Config
  async function saveLiveConfig() {
    if (!state.draftConfig) return;
    el.saveConfigBtn.disabled = true;
    el.saveConfigBtn.textContent = "Saving...";

    try {
      const res = await apiFetch("/api/admin/config", {
        method: "PUT",
        body: JSON.stringify(state.draftConfig)
      });

      if (res.status === 401 || res.status === 503) {
        lockPanel(describeAuthError(res.status, res.data));
        return;
      }

      if (!res.ok) {
        showToast((res.data && res.data.error) || "Validation failed saving LiveOps config.", "error");
        return;
      }

      applyLoadedConfig(res.data);
      showToast("Saved LiveOps config v" + res.data.configVersion + ".", "success");
    } catch (_) {
      showToast("Network error saving LiveOps config.", "error");
    } finally {
      el.saveConfigBtn.disabled = false;
      el.saveConfigBtn.textContent = "Save Live Config";
    }
  }

  async function reloadLiveConfig() {
    if (state.dirty && !window.confirm("You have unsaved changes. Discard them and reload live config?")) {
      return;
    }

    el.reloadBtn.disabled = true;
    try {
      const res = await apiFetch("/api/admin/config", { method: "GET" });
      if (res.status === 401 || res.status === 503) {
        lockPanel(describeAuthError(res.status, res.data));
        return;
      }
      if (!res.ok) {
        showToast((res.data && res.data.error) || "Failed to reload config.", "error");
        return;
      }
      applyLoadedConfig(res.data);
      await refreshHealth();
      showToast("Reloaded live config v" + res.data.configVersion + ".", "info");
    } catch (_) {
      showToast("Network error reloading config.", "error");
    } finally {
      el.reloadBtn.disabled = false;
    }
  }

  // Event Wiring
  function wireEvents() {
    el.toggleKeyVisibility.addEventListener("click", function () {
      const isPassword = el.adminKeyInput.type === "password";
      el.adminKeyInput.type = isPassword ? "text" : "password";
      el.toggleKeyVisibility.textContent = isPassword ? "Hide" : "Show";
    });

    el.loginForm.addEventListener("submit", function (event) {
      event.preventDefault();
      validateAndEnter(el.adminKeyInput.value);
    });

    el.lockBtn.addEventListener("click", function () {
      if (state.dirty && !window.confirm("You have unsaved changes. Lock and sign out anyway?")) {
        return;
      }
      lockPanel("");
      showToast("Control panel locked.", "info");
    });

    el.reloadBtn.addEventListener("click", reloadLiveConfig);
    el.saveConfigBtn.addEventListener("click", saveLiveConfig);
    el.discardBtn.addEventListener("click", function () {
      if (!state.savedConfig) return;
      state.draftConfig = deepClone(state.savedConfig);
      setDirty(false);
      renderAllConfigTabs();
      showToast("Unsaved draft changes discarded.", "info");
    });

    // Tabs
    el.tabButtons.forEach(function (btn) {
      btn.addEventListener("click", function () {
        const target = btn.getAttribute("data-tab");
        el.tabButtons.forEach(function (b) {
          const active = b === btn;
          b.classList.toggle("active", active);
          b.setAttribute("aria-selected", active ? "true" : "false");
        });
        el.tabPanels.forEach(function (panel) {
          panel.classList.toggle("active", panel.id === "tab-" + target);
        });
        if (target === "players") {
          if (!state.playersLoaded) {
            searchPlayers();
          } else {
            renderPlayersTable();
          }
        }
      });
    });

    // Add Feature Flag
    el.addFlagForm.addEventListener("submit", function (event) {
      event.preventDefault();
      const rawKey = el.newFlagKey.value.trim().toLowerCase().replace(/[^a-z0-9_]/g, "_");
      const label = el.newFlagLabel.value.trim();
      if (!rawKey) {
        showToast("Enter a valid snake_case feature key.", "error");
        return;
      }
      if (state.draftConfig.features[rawKey]) {
        showToast("Feature key '" + rawKey + "' already exists.", "error");
        return;
      }
      state.draftConfig.features[rawKey] = {
        enabled: el.newFlagEnabled.checked,
        requiresPremium: el.newFlagPremium.checked,
        label: label || humanizeKey(rawKey)
      };
      el.newFlagKey.value = "";
      el.newFlagLabel.value = "";
      el.newFlagEnabled.checked = true;
      el.newFlagPremium.checked = false;
      setDirty(true);
      renderFeaturesTab();
      showToast("Added feature flag '" + rawKey + "' (remember to Save Live Config).", "info");
    });

    // Add Menu Visibility Key
    el.addMenuForm.addEventListener("submit", function (event) {
      event.preventDefault();
      const rawKey = el.newMenuKey.value.trim().toLowerCase().replace(/[^a-z0-9_]/g, "_");
      if (!rawKey) {
        showToast("Enter a valid snake_case menu visibility key.", "error");
        return;
      }
      if (Object.prototype.hasOwnProperty.call(state.draftConfig.menuVisibility, rawKey)) {
        showToast("Menu key '" + rawKey + "' already exists.", "error");
        return;
      }
      state.draftConfig.menuVisibility[rawKey] = el.newMenuVisible.checked;
      el.newMenuKey.value = "";
      el.newMenuVisible.checked = true;
      setDirty(true);
      renderMenusTab();
      showToast("Added menu key '" + rawKey + "' (remember to Save Live Config).", "info");
    });

    // System & Tuning inputs
    el.maintEnabled.addEventListener("change", function () {
      state.draftConfig.maintenance.isEnabled = el.maintEnabled.checked;
      updateMaintenanceBadge(el.maintEnabled.checked);
      setDirty(true);
    });
    el.maintMessage.addEventListener("input", function () {
      state.draftConfig.maintenance.message = el.maintMessage.value;
      setDirty(true);
    });
    el.maintAllowAdmins.addEventListener("change", function () {
      state.draftConfig.maintenance.allowAdmins = el.maintAllowAdmins.checked;
      setDirty(true);
    });

    el.verMinRequired.addEventListener("input", function () {
      state.draftConfig.appVersion.minRequiredVersion = el.verMinRequired.value;
      setDirty(true);
    });
    el.verLatest.addEventListener("input", function () {
      state.draftConfig.appVersion.latestVersion = el.verLatest.value;
      setDirty(true);
    });
    el.verStoreUrl.addEventListener("input", function () {
      state.draftConfig.appVersion.storeUrl = el.verStoreUrl.value;
      setDirty(true);
    });
    el.verForceMessage.addEventListener("input", function () {
      state.draftConfig.appVersion.forceUpdateMessage = el.verForceMessage.value;
      setDirty(true);
    });

    el.tuningTurnTimer.addEventListener("input", function () {
      const val = parseInt(el.tuningTurnTimer.value, 10);
      if (!Number.isNaN(val)) {
        state.draftConfig.gameplayTuning.defaultTurnTimerSeconds = val;
        setDirty(true);
      }
    });
    el.tuningAutoSkip.addEventListener("input", function () {
      const val = parseInt(el.tuningAutoSkip.value, 10);
      if (!Number.isNaN(val)) {
        state.draftConfig.gameplayTuning.defaultAutoSkipSeconds = val;
        setDirty(true);
      }
    });
    el.tuningPadnaPose.addEventListener("input", function () {
      const val = parseInt(el.tuningPadnaPose.value, 10);
      if (!Number.isNaN(val)) {
        state.draftConfig.gameplayTuning.padnaPoseTimerSeconds = val;
        setDirty(true);
      }
    });
    el.tuningAbandonPenalty.addEventListener("input", function () {
      const val = parseInt(el.tuningAbandonPenalty.value, 10);
      if (!Number.isNaN(val)) {
        state.draftConfig.gameplayTuning.abandonmentEloPenalty = val;
        setDirty(true);
      }
    });

    // Players search & ban modal
    el.playerSearchForm.addEventListener("submit", function (event) {
      event.preventDefault();
      searchPlayers();
    });
    el.banForm.addEventListener("submit", submitBan);
    el.banModalClose.addEventListener("click", closeBanModal);
    el.banCancelBtn.addEventListener("click", closeBanModal);
    el.banModalBackdrop.addEventListener("click", function (event) {
      if (event.target === el.banModalBackdrop) {
        closeBanModal();
      }
    });
  }

  function init() {
    wireEvents();
    const existingKey = sessionStorage.getItem(SESSION_KEY);
    if (existingKey) {
      el.adminKeyInput.value = existingKey;
      validateAndEnter(existingKey);
    } else {
      el.adminKeyInput.focus();
    }
  }

  init();
})();
