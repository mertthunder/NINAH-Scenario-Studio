// NINAH Scenario Studio — Core State, Dynamic Languages, WebView2 Bridge & Cast Editor (by mrt)
const OFFICIAL_NINAH_LANGUAGES = [
  { code: "en", name: "English" },
  { code: "tr", name: "Türkçe" },
  { code: "ru", name: "Русский" },
  { code: "de", name: "Deutsch" },
  { code: "es", name: "Español" },
  { code: "es-ar", name: "Español (Argentina)" },
  { code: "fr", name: "Français" },
  { code: "it", name: "Italiano" },
  { code: "ja", name: "日本語" },
  { code: "ko", name: "한국어" },
  { code: "pl", name: "Polski" },
  { code: "pt-br", name: "Português (Brasil)" },
  { code: "pt-pt", name: "Português (Portugal)" },
  { code: "uk", name: "Українська" },
  { code: "vi", name: "Tiếng Việt" },
  { code: "ar", name: "العربية" },
  { code: "zh", name: "中文 (简体)" },
  { code: "zh-hant", name: "中文 (繁體)" }
];

window.Studio = {
  pack: null,
  packDir: "",
  gameDir: "",
  knownPacks: [],
  issues: [],
  stagesAvailable: [],
  cacheBust: Date.now(),
  lang: "en",
  dirty: false,

  _pending: new Map(),
  _reqId: 1,

  hostCall(cmd, payload = {}) {
    return new Promise((resolve, reject) => {
      if (!window.chrome || !window.chrome.webview) {
        reject(new Error("WebView2 host unavailable."));
        return;
      }
      const id = String(this._reqId++);
      this._pending.set(id, { resolve, reject });
      window.chrome.webview.postMessage({ id, cmd, payload });
    });
  },

  toast(msg) {
    const el = document.getElementById("toast");
    el.textContent = msg;
    el.classList.remove("hidden");
    clearTimeout(this._toastTimer);
    this._toastTimer = setTimeout(() => el.classList.add("hidden"), 3400);
  },

  packAssetUrl(relPath) {
    if (!relPath) return "";
    const clean = relPath.replace(/\\/g, "/").replace(/^\/+/, "");
    return `https://pack.local/${clean}?v=${this.cacheBust}`;
  },

  stageAssetUrl(fileName) {
    if (!fileName) return "";
    return `https://stages.local/${fileName}?v=${this.cacheBust}`;
  },

  hasStageFile(fileName) {
    return (this.stagesAvailable || []).some(f => f.toLowerCase() === fileName.toLowerCase());
  },

  getLanguages() {
    const m = this.pack?.manifest;
    if (!m) return ["en"];
    let langs = Array.isArray(m.supportedLanguages) ? m.supportedLanguages.filter(Boolean) : [];
    if (langs.length === 0) {
      langs = [m.defaultLanguage || "en"];
      m.supportedLanguages = langs;
    }
    return langs;
  },

  getLanguageLabel(code) {
    const custom = this.pack?.manifest?.languageNames?.[code];
    if (custom) return `${custom} (${code})`;
    const found = OFFICIAL_NINAH_LANGUAGES.find(x => x.code.toLowerCase() === String(code).toLowerCase());
    return found ? `${found.name} (${code})` : String(code).toUpperCase();
  },

  addLanguage(code, displayName) {
    if (!this.pack) return false;
    const norm = String(code || "").trim().toLowerCase().replace(/[^a-z0-9_-]/g, "");
    if (!norm) return false;
    const m = this.pack.manifest;
    m.supportedLanguages = Array.isArray(m.supportedLanguages) ? m.supportedLanguages : [];
    m.languageNames = m.languageNames || {};
    if (!m.supportedLanguages.some(x => x.toLowerCase() === norm)) {
      m.supportedLanguages.push(norm);
    }
    if (displayName && displayName.trim()) {
      m.languageNames[norm] = displayName.trim();
    } else if (!m.languageNames[norm]) {
      const preset = OFFICIAL_NINAH_LANGUAGES.find(x => x.code === norm);
      m.languageNames[norm] = preset ? preset.name : norm.toUpperCase();
    }
    this.lang = norm;
    this.markDirty();
    refreshLanguageUi();
    return true;
  },

  removeLanguage(code) {
    if (!this.pack) return;
    const m = this.pack.manifest;
    const langs = this.getLanguages();
    if (langs.length <= 1) {
      this.toast("A pack must keep at least 1 language.");
      return;
    }
    m.supportedLanguages = langs.filter(x => x !== code);
    if (m.languageNames) delete m.languageNames[code];
    if (m.defaultLanguage === code) m.defaultLanguage = m.supportedLanguages[0];
    if (this.lang === code) this.lang = m.defaultLanguage;
    this.markDirty();
    refreshLanguageUi();
  },

  setDefaultLanguage(code) {
    if (!this.pack) return;
    this.pack.manifest.defaultLanguage = code;
    this.markDirty();
    refreshLanguageUi();
  },

  loc(dict, fallback = "") {
    if (!dict) return fallback;
    if (dict[this.lang]) return dict[this.lang];
    const def = this.pack?.manifest?.defaultLanguage;
    if (def && dict[def]) return dict[def];
    for (const v of Object.values(dict)) if (v) return v;
    return fallback;
  },

  markDirty() {
    this.dirty = true;
    const btn = document.getElementById("btnSavePack");
    if (btn) btn.textContent = "Save Pack *";
  },

  clearDirty() {
    this.dirty = false;
    const btn = document.getElementById("btnSavePack");
    if (btn) btn.textContent = "Save Pack";
  },

  // Mirrors C# ConditionEvaluator identically
  evalCondition(expr, ctx) {
    if (!expr || !expr.trim()) return true;
    try { return this._evalOr(expr.trim(), ctx); } catch { return false; }
  },
  _splitTop(expr, op) {
    const parts = [];
    let depth = 0, last = 0;
    for (let i = 0; i <= expr.length - op.length; i++) {
      const c = expr[i];
      if (c === "(") depth++;
      else if (c === ")") depth--;
      else if (depth === 0 && expr.slice(i, i + op.length) === op) {
        parts.push(expr.slice(last, i));
        last = i + op.length;
        i += op.length - 1;
      }
    }
    if (parts.length > 0) parts.push(expr.slice(last));
    return parts;
  },
  _evalOr(expr, ctx) {
    const parts = this._splitTop(expr, "||");
    if (parts.length > 1) return parts.some(p => this._evalAnd(p, ctx));
    return this._evalAnd(expr, ctx);
  },
  _evalAnd(expr, ctx) {
    const parts = this._splitTop(expr, "&&");
    if (parts.length > 1) return parts.every(p => this._evalUnary(p, ctx));
    return this._evalUnary(expr, ctx);
  },
  _evalUnary(expr, ctx) {
    expr = expr.trim();
    if (expr.startsWith("(") && expr.endsWith(")")) {
      let d = 0, outer = true;
      for (let i = 0; i < expr.length; i++) {
        if (expr[i] === "(") d++;
        else if (expr[i] === ")") d--;
        if (d === 0 && i < expr.length - 1) { outer = false; break; }
      }
      if (outer) return this._evalOr(expr.slice(1, -1), ctx);
    }
    if (expr.startsWith("!")) return !this._evalUnary(expr.slice(1), ctx);
    return this._evalAtom(expr, ctx);
  },
  _evalAtom(atom, ctx) {
    atom = atom.trim();
    if (/^true$/i.test(atom)) return true;
    if (/^false$/i.test(atom)) return false;

    const cmp = atom.match(/^(tension|combo|energy|visitors)\s*(==|!=|>=|<=|>|<)\s*(-?\d+)$/i);
    if (cmp) {
      const k = cmp[1].toLowerCase();
      const lhs = k === "tension" ? (ctx.tension ?? 0)
        : k === "combo" ? (ctx.combo ?? 0)
        : k === "energy" ? (ctx.energy ?? 2)
        : (ctx.totalVisitors ?? 0);
      const rhs = parseInt(cmp[3], 10);
      switch (cmp[2]) {
        case "==": return lhs === rhs;
        case "!=": return lhs !== rhs;
        case ">=": return lhs >= rhs;
        case "<=": return lhs <= rhs;
        case ">": return lhs > rhs;
        case "<": return lhs < rhs;
      }
    }

    const fn = atom.match(/^([a-zA-Z_][a-zA-Z0-9_]*)\s*\(([^)]*)\)$/);
    if (fn) {
      const name = fn[1].toLowerCase();
      const arg = fn[2].trim().replace(/^["']|["']$/g, "");
      if (name === "isvisitor") return !!ctx.visitors?.has(arg);
      if (name === "ishuman") return !ctx.visitors?.has(arg);
      if (name === "isalive") return ctx.dead ? !ctx.dead.has(arg) : true;
      if (name === "isdead") return ctx.dead ? ctx.dead.has(arg) : false;
      if (name === "isadmitted") return ctx.admitted ? ctx.admitted.has(arg) : true;
      if (name === "wasshot") return ctx.shot ? ctx.shot.has(arg) : false;
      if (name === "flag" || name === "hasflag") return !!ctx.flags?.has(arg);
      if (name === "asked" || name === "hasasked") return !!ctx.asked?.has(arg);
      if (name === "allvisitors") return (ctx.totalCharacters ?? 0) > 0 && (ctx.totalVisitors ?? 0) === ctx.totalCharacters;
      if (name === "allhumans") return (ctx.totalVisitors ?? 0) === 0;
      if (name === "hasenergy") return (ctx.energy ?? 0) > 0;
    }
    return false;
  }
};

if (window.chrome && window.chrome.webview) {
  window.chrome.webview.addEventListener("message", ev => {
    const msg = ev.data;
    if (!msg || !msg.id) return;
    const entry = Studio._pending.get(msg.id);
    if (!entry) return;
    Studio._pending.delete(msg.id);
    if (msg.ok) entry.resolve(msg.data);
    else entry.reject(new Error(msg.data?.error || "Host command failed"));
  });
}

function populateTopbarLangSelect() {
  const sel = document.getElementById("langSelect");
  if (!sel) return;
  const langs = Studio.getLanguages();
  if (!langs.includes(Studio.lang)) Studio.lang = Studio.pack?.manifest?.defaultLanguage || langs[0] || "en";
  sel.innerHTML = "";
  for (const code of langs) {
    const opt = document.createElement("option");
    opt.value = code;
    opt.textContent = Studio.getLanguageLabel(code);
    if (code === Studio.lang) opt.selected = true;
    sel.appendChild(opt);
  }
}

function refreshLanguageUi() {
  populateTopbarLangSelect();
  renderCastTab();
  window.GraphEditor?.render();
  window.GraphEditor?.renderInspector();
  window.Playtester?.renderCurrent();
}

function showLanguageManagerModal() {
  if (!Studio.pack) return;
  const modal = document.getElementById("modalOverlay");
  const body = document.getElementById("modalBody");
  document.getElementById("modalTitle").textContent = "Pack Languages Manager";

  function renderModalContent() {
    const langs = Studio.getLanguages();
    const defLang = Studio.pack.manifest.defaultLanguage || langs[0];
    const presetOpts = OFFICIAL_NINAH_LANGUAGES
      .filter(l => !langs.includes(l.code))
      .map(l => `<option value="${esc(l.code)}">${esc(l.name)} (${esc(l.code)})</option>`).join("");

    body.innerHTML = `
      <p class="muted" style="margin:0;">
        Add any language you want! At runtime, <code>NINAH.ScenarioEngine.dll</code> reads <em>No, I'm not a Human</em>'s active game language automatically and falls back to your Default Language if missing.
      </p>

      <div class="subcard">
        <strong style="color:var(--cyan)">Active Pack Languages (${langs.length})</strong>
        <div id="lmList" style="display:flex;flex-direction:column;gap:6px;margin-top:4px;"></div>
      </div>

      <div class="subcard">
        <strong style="color:var(--cyan)">Add Official Game Language</strong>
        <div class="field-row">
          <select id="lmPresetSel" style="flex:1">
            ${presetOpts || `<option value="">All 18 official languages already added</option>`}
          </select>
          <button id="btnLmAddPreset" class="btn btn-primary" ${presetOpts ? "" : "disabled"}>+ Add Language</button>
        </div>
      </div>

      <div class="subcard">
        <strong style="color:var(--cyan)">Add Any Custom Language</strong>
        <div class="grid-2">
          <div class="field-col"><label>Language Code (e.g. nl, sv, az, custom)</label><input type="text" id="lmCustomCode" placeholder="e.g. nl" /></div>
          <div class="field-col"><label>Display Name (e.g. Nederlands)</label><input type="text" id="lmCustomName" placeholder="e.g. Nederlands" /></div>
        </div>
        <button id="btnLmAddCustom" class="btn btn-accent">+ Add Custom Language</button>
      </div>
    `;

    const listHost = document.getElementById("lmList");
    langs.forEach(code => {
      const isDef = code === defLang;
      const row = document.createElement("div");
      row.className = "field-row";
      row.style.padding = "5px 8px";
      row.style.background = "#060c0c";
      row.style.borderRadius = "5px";
      row.innerHTML = `
        <span><strong>${esc(Studio.getLanguageLabel(code))}</strong> ${isDef ? `<span class="badge-live" style="margin-left:6px">DEFAULT</span>` : ""}</span>
        <span style="display:flex;gap:6px;">
          ${!isDef ? `<button class="btn btn-set-def">Set Default</button>` : ""}
          ${langs.length > 1 ? `<button class="btn btn-danger btn-rm-lang">Remove</button>` : ""}
        </span>
      `;
      row.querySelector(".btn-set-def")?.addEventListener("click", () => {
        Studio.setDefaultLanguage(code);
        renderModalContent();
      });
      row.querySelector(".btn-rm-lang")?.addEventListener("click", () => {
        Studio.removeLanguage(code);
        renderModalContent();
      });
      listHost.appendChild(row);
    });

    document.getElementById("btnLmAddPreset")?.addEventListener("click", () => {
      const code = document.getElementById("lmPresetSel").value;
      if (!code) return;
      const info = OFFICIAL_NINAH_LANGUAGES.find(x => x.code === code);
      Studio.addLanguage(code, info?.name || code);
      Studio.toast(`Added language: ${Studio.getLanguageLabel(code)}`);
      renderModalContent();
    });

    document.getElementById("btnLmAddCustom")?.addEventListener("click", () => {
      const code = document.getElementById("lmCustomCode").value.trim();
      const name = document.getElementById("lmCustomName").value.trim();
      if (!code) { Studio.toast("Enter a language code first (e.g. de, fr, nl)."); return; }
      if (Studio.addLanguage(code, name || code.toUpperCase())) {
        Studio.toast(`Added custom language: ${Studio.getLanguageLabel(code.toLowerCase())}`);
        renderModalContent();
      }
    });
  }

  renderModalContent();
  modal.classList.remove("hidden");
}

function applyLoadedState(res) {
  Studio.pack = res.pack;
  Studio.packDir = res.packDir || "";
  Studio.gameDir = res.gameDir || "";
  Studio.knownPacks = res.knownPacks || [];
  Studio.issues = res.issues || [];
  Studio.stagesAvailable = res.stagesAvailable || Studio.stagesAvailable || [];
  Studio.cacheBust = res.cacheBust || Date.now();
  Studio.clearDirty();

  if (Studio.pack?.manifest) {
    const langs = Studio.getLanguages();
    Studio.lang = Studio.pack.manifest.defaultLanguage || langs[0] || "en";
  }
  populateTopbarLangSelect();

  const sel = document.getElementById("knownPackSelect");
  sel.innerHTML = "";
  const seen = new Set();
  for (const kp of Studio.knownPacks) {
    seen.add(kp.path);
    const opt = document.createElement("option");
    opt.value = kp.path;
    opt.textContent = `[${kp.group}] ${kp.name}`;
    if (kp.path === Studio.packDir) opt.selected = true;
    sel.appendChild(opt);
  }
  if (Studio.packDir && !seen.has(Studio.packDir) && Studio.pack) {
    const opt = document.createElement("option");
    opt.value = Studio.packDir;
    opt.textContent = `[Open] ${Studio.pack.manifest.name}`;
    opt.selected = true;
    sel.appendChild(opt);
  }

  updateValidationPill();
  if (Studio.pack) {
    ensureCombinationsArray();
    window.GraphEditor?.refreshAll();
    window.AudioLab?.syncFromPack();
    window.StagePlacer?.refreshAll();
    renderCastTab();
    window.Playtester?.refreshControls();
  }
}

function ensureCombinationsArray() {
  const chars = Studio.pack.characters.characters || [];
  const count = Math.min(chars.length, 4);
  const total = 1 << count;
  const existing = new Map((Studio.pack.characters.combinations || []).map(c => [c.bitmask, c]));
  const list = [];
  for (let mask = 0; mask < total; mask++) {
    const parts = [];
    for (let i = 0; i < count; i++) parts.push((mask & (1 << i)) ? "V" : "H");
    const code = parts.join("/");
    const prev = existing.get(mask);
    list.push(prev ? { ...prev, code } : {
      bitmask: mask,
      code,
      name: mask === 0 ? "All Human" : (mask === total - 1 ? "All Visitor" : `Variant ${code}`),
      weight: 1,
      notes: ""
    });
  }
  Studio.pack.characters.combinations = list;
}

function updateValidationPill() {
  const pill = document.getElementById("btnValidate");
  const errs = Studio.issues.filter(i => i.severity === "error").length;
  const warns = Studio.issues.filter(i => i.severity === "warning").length;
  pill.className = "pill " + (errs > 0 ? "pill-err" : (warns > 0 ? "pill-warn" : "pill-ok"));
  pill.textContent = errs > 0 ? `${errs} error(s), ${warns} warn` : (warns > 0 ? `${warns} warning(s)` : "Pack Valid ✓");
}

function showValidationModal() {
  const modal = document.getElementById("modalOverlay");
  const body = document.getElementById("modalBody");
  document.getElementById("modalTitle").textContent = `Pack Validation — ${Studio.pack?.manifest?.name || ""}`;
  body.innerHTML = "";
  if (!Studio.issues.length) {
    body.innerHTML = `<div class="issue-item" style="color:var(--green)">All checks passed! Zero broken pathways, missing IDs, or format errors.</div>`;
  } else {
    for (const iss of Studio.issues) {
      const div = document.createElement("div");
      div.className = `issue-item issue-${iss.severity}`;
      div.innerHTML = `<strong>[${iss.severity.toUpperCase()}] ${iss.scope}</strong><br/>${iss.message}`;
      body.appendChild(div);
    }
  }
  modal.classList.remove("hidden");
}

// =========================================================
// TAB 4: CAST, LANGUAGES, COMBINATIONS & VISUAL SIGNS
// =========================================================
function renderCastTab() {
  const host = document.getElementById("castContainer");
  if (!Studio.pack) { host.innerHTML = ""; return; }
  const m = Studio.pack.manifest;
  const chars = Studio.pack.characters.characters;
  const combos = Studio.pack.characters.combinations;
  const langs = Studio.getLanguages();

  host.innerHTML = `
    <div class="card">
      <div class="field-row">
        <h2>Pack Manifest, Languages &amp; Gameplay Rules</h2>
        <button id="btnCastManageLangs" class="btn btn-primary">+ Manage Languages (${langs.length})</button>
      </div>
      <div class="grid-3">
        <div class="field-col"><label>Pack ID (folder safe)</label><input type="text" id="mId" value="${esc(m.id)}" /></div>
        <div class="field-col"><label>Scenario Name</label><input type="text" id="mName" value="${esc(m.name)}" /></div>
        <div class="field-col"><label>Author</label><input type="text" id="mAuthor" value="${esc(m.author)}" /></div>
      </div>
      <div class="field-col"><label>Description</label><input type="text" id="mDesc" value="${esc(m.description || "")}" /></div>
      <div class="field-row" style="background:#081010;padding:8px 10px;border-radius:6px;border:1px solid var(--border);">
        <div>
          <label style="color:var(--cyan);font-size:11px;font-weight:700;">PACK LANGUAGES:</label>
          <span class="mono" style="margin-left:8px;">${langs.map(l => `${esc(Studio.getLanguageLabel(l))}${l === m.defaultLanguage ? " ★" : ""}`).join(" · ")}</span>
        </div>
        <span class="muted" style="font-size:11px;">Engine auto-matches the game's active language!</span>
      </div>
      <div class="grid-3">
        <div class="field-col">
          <label>Trigger Mode</label>
          <select id="mTrigMode">
            <option value="first_guest_night" ${m.trigger?.mode === "first_guest_night" ? "selected" : ""}>First Guest on Night N</option>
            <option value="any_night_first_guest" ${m.trigger?.mode === "any_night_first_guest" ? "selected" : ""}>First Guest Any Night >= N</option>
            <option value="manual_f9" ${m.trigger?.mode === "manual_f9" ? "selected" : ""}>Manual Only (F9)</option>
          </select>
        </div>
        <div class="field-col"><label>Trigger Night</label><input type="number" id="mTrigNight" min="1" max="14" value="${m.trigger?.night ?? 1}" /></div>
        <div class="field-col"><label>Inspection Energy Cost</label><input type="number" id="mEnergyCost" min="0" max="3" value="${m.rules?.inspectionEnergyCost ?? 1}" /></div>
      </div>
      <div class="row-actions">
        <label class="chk"><input type="checkbox" id="mSingleDoor" ${m.rules?.singleDoorSpriteMode !== false ? "checked" : ""} /> Single Front-Door Sprite (Vanilla Style)</label>
        <label class="chk"><input type="checkbox" id="mRealSigns" ${m.rules?.useRealVisualSigns !== false ? "checked" : ""} /> Real Visual Sign Close-Ups (DialogSignsView)</label>
        <label class="chk"><input type="checkbox" id="mRealGun" ${m.rules?.useRealShotgunVisual !== false ? "checked" : ""} /> Real On-Screen Shotgun (Gun.LoadGun)</label>
        <label class="chk"><input type="checkbox" id="mSplitAdmit" ${m.rules?.allowSplitAdmit ? "checked" : ""} /> Allow Split Admission (Multi-Guest)</label>
      </div>
    </div>

    <div class="card">
      <div class="field-row">
        <h2>Characters (${chars.length})</h2>
        <button id="btnAddCharacter" class="btn btn-primary">+ Add Character</button>
      </div>
      <div id="charCardsHost" style="display:flex;flex-direction:column;gap:12px;"></div>
    </div>

    <div class="card">
      <h2>2^N Human / Visitor Combinations (${combos.length})</h2>
      <p class="muted">Configure spawn weights (set weight = 0 to disable a combination) and lore codenames.</p>
      <table class="combo-table">
        <thead><tr><th>Mask</th><th>Code</th><th>Combination Name</th><th>Weight</th><th>Notes</th></tr></thead>
        <tbody id="comboTbody"></tbody>
      </table>
    </div>
  `;

  document.getElementById("btnCastManageLangs").addEventListener("click", showLanguageManagerModal);

  const bindM = (id, fn) => document.getElementById(id).addEventListener("input", e => { fn(e.target); Studio.markDirty(); });
  bindM("mId", el => m.id = el.value.trim());
  bindM("mName", el => m.name = el.value);
  bindM("mAuthor", el => m.author = el.value);
  bindM("mDesc", el => m.description = el.value);
  bindM("mTrigMode", el => { m.trigger = m.trigger || {}; m.trigger.mode = el.value; });
  bindM("mTrigNight", el => { m.trigger = m.trigger || {}; m.trigger.night = parseInt(el.value, 10) || 1; });
  bindM("mEnergyCost", el => { m.rules = m.rules || {}; m.rules.inspectionEnergyCost = parseInt(el.value, 10) || 0; });
  document.getElementById("mSingleDoor").addEventListener("change", e => { m.rules.singleDoorSpriteMode = e.target.checked; Studio.markDirty(); });
  document.getElementById("mRealSigns").addEventListener("change", e => { m.rules.useRealVisualSigns = e.target.checked; Studio.markDirty(); });
  document.getElementById("mRealGun").addEventListener("change", e => { m.rules.useRealShotgunVisual = e.target.checked; Studio.markDirty(); });
  document.getElementById("mSplitAdmit").addEventListener("change", e => { m.rules.allowSplitAdmit = e.target.checked; Studio.markDirty(); });

  document.getElementById("btnAddCharacter").addEventListener("click", () => {
    const idx = chars.length + 1;
    const cid = `guest_${idx}`;
    const graphId = `room_${cid}`;
    const defL = m.defaultLanguage || langs[0] || "en";
    chars.push({
      id: cid, displayName: `Guest ${idx}`, genderPool: "male", bio: "",
      art: { sitSprite: `art/sit_${cid}.png`, talkPortrait: `art/talk_${cid}.png`, corpseSprite: "" },
      placement: { togetherRoom: "BigRoom", splitRoom: "Office", zOrder: idx,
        aliveAnchor: { minX: 0.45, minY: 0.34, maxX: 0.62, maxY: 0.68 },
        deadAnchor: { minX: 0.46, minY: 0.32, maxX: 0.60, maxY: 0.52 } },
      signs: {
        eye: { humanSource: "vanilla_male", visitorSource: "vanilla_male" },
        teeth: { humanSource: "vanilla_male", visitorSource: "vanilla_male" },
        hands: { humanSource: "vanilla_male", visitorSource: "vanilla_male" },
        armpit: { humanSource: "vanilla_male", visitorSource: "vanilla_male" },
        ear: { humanSource: "vanilla_male", visitorSource: "vanilla_male" },
        auraPhoto: { humanSource: "vanilla_male", visitorSource: "vanilla_male" }
      },
      roomGraphId: graphId,
      inspectionReactions: {}
    });
    if (!Studio.pack.pathways.graphs[graphId]) {
      Studio.pack.pathways.graphs[graphId] = {
        id: graphId, title: `Room — Guest ${idx}`, context: "room", characterId: cid, entryNodeId: "greet",
        nodes: [
          { id: "greet", type: "dialogue", x: 80, y: 140, title: "Greeting", speakerId: cid, nextId: "menu", text: { [defL]: "Hey there." } },
          { id: "menu", type: "choice", x: 360, y: 140, title: "Room Choices", options: [
            { id: "o1", label: { [defL]: "Inspect..." }, nextId: "insp" },
            { id: "o2", label: { [defL]: "Raise Shotgun" }, nextId: "gun" },
            { id: "o3", label: { [defL]: "Leave" }, nextId: "end" }
          ]},
          { id: "insp", type: "inspect_menu", x: 660, y: 60, title: "Sign Inspections", targetCharacterId: cid, nextId: "menu" },
          { id: "gun", type: "shotgun", x: 660, y: 170, title: "Shotgun", targetCharacterId: cid, falseNextId: "menu" },
          { id: "end", type: "end", x: 660, y: 270, title: "Leave" }
        ]
      };
    }
    ensureCombinationsArray();
    Studio.markDirty();
    renderCastTab();
    window.GraphEditor?.refreshAll();
    window.StagePlacer?.refreshAll();
    window.Playtester?.refreshControls();
  });

  const charHost = document.getElementById("charCardsHost");
  const signKeys = [
    { key: "teeth", enumKey: "Teeth", label: "Teeth" },
    { key: "eye", enumKey: "Eye", label: "Eyes (Animated)" },
    { key: "hands", enumKey: "Hands", label: "Hands" },
    { key: "armpit", enumKey: "Armpit", label: "Armpits" },
    { key: "ear", enumKey: "Ear", label: "Ears" },
    { key: "auraPhoto", enumKey: "AuraPhoto", label: "Aura Photo" }
  ];

  chars.forEach((c, idx) => {
    const card = document.createElement("div");
    card.className = "subcard";
    card.style.padding = "12px";
    card.innerHTML = `
      <div class="field-row">
        <strong style="color:var(--cyan);font-size:14px;">#${idx + 1} ${esc(c.displayName)} <span class="mono muted">(${esc(c.id)})</span></strong>
        ${chars.length > 1 ? `<button class="btn btn-danger btn-del-char">Remove</button>` : ""}
      </div>
      <div class="grid-3">
        <div class="field-col"><label>Character ID</label><input type="text" class="c-id" value="${esc(c.id)}" /></div>
        <div class="field-col"><label>Display Name</label><input type="text" class="c-name" value="${esc(c.displayName)}" /></div>
        <div class="field-col"><label>Vanilla Sign &amp; Corpse Gender Pool</label>
          <select class="c-gender">
            <option value="male" ${c.genderPool === "male" ? "selected" : ""}>Male Vanilla Pool</option>
            <option value="female" ${c.genderPool === "female" ? "selected" : ""}>Female Vanilla Pool</option>
            <option value="any" ${c.genderPool === "any" ? "selected" : ""}>Any Pool</option>
          </select>
        </div>
      </div>
      <div class="grid-3">
        <div class="field-col">
          <label>Sitting Room Sprite</label>
          <div class="field-row">
            <input type="text" class="c-sit" style="flex:1" value="${esc(c.art?.sitSprite || "")}" />
            <button class="btn btn-pick-sit">Browse</button>
          </div>
        </div>
        <div class="field-col">
          <label>Indoor Talk Portrait</label>
          <div class="field-row">
            <input type="text" class="c-talk" style="flex:1" value="${esc(c.art?.talkPortrait || "")}" />
            <button class="btn btn-pick-talk">Browse</button>
          </div>
        </div>
        <div class="field-col">
          <label>Custom Visitor Corpse PNG (optional)</label>
          <div class="field-row">
            <input type="text" class="c-corpse" style="flex:1" value="${esc(c.art?.corpseSprite || "")}" />
            <button class="btn btn-pick-corpse">Browse</button>
          </div>
        </div>
      </div>
      <div style="margin-top:6px;">
        <label style="color:var(--cyan);font-size:11px;font-weight:700;">VISUAL SIGN SOURCES &amp; NON-SPOILER REACTIONS (Editing Lang: ${esc(Studio.getLanguageLabel(Studio.lang))})</label>
        <div class="grid-3 sign-grid" style="margin-top:6px;"></div>
      </div>
    `;

    card.querySelector(".c-id").addEventListener("input", e => { c.id = e.target.value.trim(); Studio.markDirty(); });
    card.querySelector(".c-name").addEventListener("input", e => { c.displayName = e.target.value; Studio.markDirty(); });
    card.querySelector(".c-gender").addEventListener("change", e => { c.genderPool = e.target.value; Studio.markDirty(); });
    card.querySelector(".c-sit").addEventListener("input", e => { c.art.sitSprite = e.target.value; Studio.markDirty(); });
    card.querySelector(".c-talk").addEventListener("input", e => { c.art.talkPortrait = e.target.value; Studio.markDirty(); });
    card.querySelector(".c-corpse").addEventListener("input", e => { c.art.corpseSprite = e.target.value; Studio.markDirty(); });

    const pickSprite = async (field, targetName, inputCls) => {
      const r = await Studio.hostCall("pickImageAsset", { subfolder: "art", targetName });
      if (!r.cancelled) {
        c.art[field] = r.relativePath;
        Studio.cacheBust = r.cacheBust;
        card.querySelector(inputCls).value = r.relativePath;
        Studio.markDirty();
        window.StagePlacer?.refreshAll();
        Studio.toast(`Updated ${field} -> ${r.relativePath}`);
      }
    };
    card.querySelector(".btn-pick-sit").addEventListener("click", () => pickSprite("sitSprite", `sit_${c.id}`, ".c-sit"));
    card.querySelector(".btn-pick-talk").addEventListener("click", () => pickSprite("talkPortrait", `talk_${c.id}`, ".c-talk"));
    card.querySelector(".btn-pick-corpse").addEventListener("click", () => pickSprite("corpseSprite", `corpse_${c.id}`, ".c-corpse"));

    card.querySelector(".btn-del-char")?.addEventListener("click", () => {
      chars.splice(idx, 1);
      ensureCombinationsArray();
      Studio.markDirty();
      renderCastTab();
      window.GraphEditor?.refreshAll();
      window.StagePlacer?.refreshAll();
    });

    const sg = card.querySelector(".sign-grid");
    c.signs = c.signs || {};
    c.inspectionReactions = c.inspectionReactions || {};
    for (const sk of signKeys) {
      c.signs[sk.key] = c.signs[sk.key] || { humanSource: "vanilla_male", visitorSource: "vanilla_male" };
      c.inspectionReactions[sk.enumKey] = c.inspectionReactions[sk.enumKey] || {};
      const box = document.createElement("div");
      box.className = "subcard";
      box.innerHTML = `
        <strong style="font-size:11px;color:var(--text)">${sk.label}</strong>
        <label style="font-size:10px;color:var(--green)">Human Asset:</label>
        <input type="text" class="s-h" value="${esc(c.signs[sk.key].humanSource)}" />
        <label style="font-size:10px;color:var(--red)">Visitor Asset:</label>
        <input type="text" class="s-v" value="${esc(c.signs[sk.key].visitorSource)}" />
        <label style="font-size:10px;color:var(--cyan)">Reaction (${esc(Studio.lang)}):</label>
        <input type="text" class="s-r" placeholder="Optional line after visual check" value="${esc(c.inspectionReactions[sk.enumKey][Studio.lang] || "")}" />
      `;
      box.querySelector(".s-h").addEventListener("input", e => { c.signs[sk.key].humanSource = e.target.value; Studio.markDirty(); });
      box.querySelector(".s-v").addEventListener("input", e => { c.signs[sk.key].visitorSource = e.target.value; Studio.markDirty(); });
      box.querySelector(".s-r").addEventListener("input", e => { c.inspectionReactions[sk.enumKey][Studio.lang] = e.target.value; Studio.markDirty(); });
      sg.appendChild(box);
    }

    charHost.appendChild(card);
  });

  const tbody = document.getElementById("comboTbody");
  combos.forEach(cb => {
    const tr = document.createElement("tr");
    tr.innerHTML = `
      <td class="mono">${cb.bitmask}</td>
      <td class="mono" style="color:${cb.bitmask === 0 ? "var(--green)" : "var(--amber)"};font-weight:700">${esc(cb.code)}</td>
      <td><input type="text" class="cb-name" style="width:100%" value="${esc(cb.name)}" /></td>
      <td><input type="number" class="cb-weight" min="0" max="100" style="width:68px" value="${cb.weight}" /></td>
      <td><input type="text" class="cb-notes" style="width:100%" value="${esc(cb.notes || "")}" /></td>
    `;
    tr.querySelector(".cb-name").addEventListener("input", e => { cb.name = e.target.value; Studio.markDirty(); });
    tr.querySelector(".cb-weight").addEventListener("input", e => { cb.weight = parseInt(e.target.value, 10) || 0; Studio.markDirty(); });
    tr.querySelector(".cb-notes").addEventListener("input", e => { cb.notes = e.target.value; Studio.markDirty(); });
    tbody.appendChild(tr);
  });
}

function esc(s) {
  return String(s ?? "").replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
}
window.escHtml = esc;

window.addEventListener("DOMContentLoaded", async () => {
  document.querySelectorAll(".tab").forEach(btn => {
    btn.addEventListener("click", () => {
      document.querySelectorAll(".tab").forEach(b => b.classList.remove("active"));
      document.querySelectorAll(".tab-panel").forEach(p => p.classList.remove("active"));
      btn.classList.add("active");
      document.getElementById("tab-" + btn.dataset.tab).classList.add("active");
      if (btn.dataset.tab === "stage") window.StagePlacer?.draw();
      if (btn.dataset.tab === "pathways") window.GraphEditor?.render();
      if (btn.dataset.tab === "playtest") window.Playtester?.refreshControls();
    });
  });

  document.getElementById("langSelect").addEventListener("change", e => {
    Studio.lang = e.target.value;
    renderCastTab();
    window.GraphEditor?.render();
    window.GraphEditor?.renderInspector();
    window.Playtester?.renderCurrent();
  });

  document.getElementById("btnManageLangs").addEventListener("click", showLanguageManagerModal);

  document.getElementById("knownPackSelect").addEventListener("change", async e => {
    if (!e.target.value) return;
    const res = await Studio.hostCall("loadPackPath", { path: e.target.value });
    applyLoadedState(res);
    Studio.toast(`Loaded pack: ${Studio.pack.manifest.name}`);
  });

  document.getElementById("btnOpenPack").addEventListener("click", async () => {
    const res = await Studio.hostCall("openPackFolder");
    if (!res.cancelled) { applyLoadedState(res); Studio.toast("Opened scenario pack."); }
  });

  document.getElementById("btnNewPack").addEventListener("click", async () => {
    const name = prompt("New Scenario Name:", "My Custom Guest");
    if (!name) return;
    const langInput = prompt("Starting Language Code (e.g. en, tr, de, fr, ru, es, ja, or any custom code):", "en");
    if (langInput === null) return;
    const defLang = (langInput.trim() || "en").toLowerCase();
    const preset = OFFICIAL_NINAH_LANGUAGES.find(x => x.code === defLang);
    const id = name.toLowerCase().replace(/[^a-z0-9]+/g, "_").replace(/^_|_$/g, "");
    const res = await Studio.hostCall("newPack", {
      id, name, author: "mrt", defaultLanguage: defLang, languageName: preset ? preset.name : defLang.toUpperCase()
    });
    if (!res.cancelled) { applyLoadedState(res); Studio.toast(`Created starter pack '${name}' (${defLang})!`); }
  });

  document.getElementById("btnSavePack").addEventListener("click", async () => {
    if (!Studio.pack) return;
    const res = await Studio.hostCall("savePack", Studio.pack);
    Studio.issues = res.issues || [];
    Studio.cacheBust = res.cacheBust || Date.now();
    Studio.clearDirty();
    updateValidationPill();
    Studio.toast("Saved pack.json, characters.json & pathways.json!");
  });

  document.getElementById("btnValidate").addEventListener("click", async () => {
    if (Studio.pack) {
      const res = await Studio.hostCall("validatePack", Studio.pack);
      Studio.issues = res.issues || [];
      updateValidationPill();
    }
    showValidationModal();
  });

  document.getElementById("btnModalClose").addEventListener("click", () => {
    document.getElementById("modalOverlay").classList.add("hidden");
  });

  document.getElementById("btnExportZip").addEventListener("click", async () => {
    if (Studio.dirty) await Studio.hostCall("savePack", Studio.pack);
    const res = await Studio.hostCall("exportZip");
    if (!res.cancelled) Studio.toast(`Exported pack -> ${res.path}`);
  });

  document.getElementById("btnInstallGame").addEventListener("click", async () => {
    if (Studio.dirty) await Studio.hostCall("savePack", Studio.pack);
    const installEngine = confirm("Also copy NINAH.ScenarioEngine.dll into the game's Mods/ folder?\n\n(Click Cancel to install ONLY the scenario pack into Mods/ScenarioPacks/.)");
    const res = await Studio.hostCall("installToGame", { installEngineDll: installEngine });
    if (!res.cancelled) {
      Studio.toast(`Installed pack to ${res.destPackDir}`);
      if (res.engineNote) alert(res.engineNote);
    }
  });

  document.getElementById("btnOpenExplorer").addEventListener("click", () => Studio.hostCall("openInExplorer"));

  window.addEventListener("keydown", async e => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "s") {
      e.preventDefault();
      document.getElementById("btnSavePack").click();
    }
  });

  try {
    const init = await Studio.hostCall("getInitialState");
    applyLoadedState(init);
  } catch (err) {
    console.error(err);
    Studio.toast("Running outside WebView2 host: " + err.message);
  }
});
