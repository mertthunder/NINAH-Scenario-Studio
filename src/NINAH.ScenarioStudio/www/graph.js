// Interactive Visual Pathway Graph Editor + Live Combination Highlighter
window.GraphEditor = (() => {
  let activeGraphId = "door";
  let selectedNodeId = null;
  let panX = 40, panY = 30, scale = 0.92;
  let draggingNode = null, dragOffX = 0, dragOffY = 0;
  let panning = false, panStartX = 0, panStartY = 0;

  function getGraph() {
    return Studio.pack?.pathways?.graphs?.[activeGraphId] || null;
  }

  function buildSimContext() {
    const combo = parseInt(document.getElementById("simComboSelect")?.value || "0", 10) || 0;
    const tension = parseInt(document.getElementById("simTensionRange")?.value || "0", 10) || 0;
    const chars = Studio.pack?.characters?.characters || [];
    const visitors = new Set();
    chars.forEach((c, i) => { if ((combo & (1 << i)) !== 0) visitors.add(c.id); });
    return {
      combo, tension, energy: 2,
      visitors, dead: new Set(), admitted: new Set(chars.map(c => c.id)),
      shot: new Set(), flags: new Set(), asked: new Set(),
      totalCharacters: chars.length, totalVisitors: visitors.size
    };
  }

  function computeActiveReachable(graph, ctx) {
    const activeNodes = new Set();
    const activeEdges = new Set();
    if (!graph) return { activeNodes, activeEdges };
    const byId = new Map(graph.nodes.map(n => [n.id, n]));
    const queue = [];
    if (byId.has(graph.entryNodeId)) queue.push(graph.entryNodeId);

    while (queue.length > 0) {
      const id = queue.shift();
      if (activeNodes.has(id)) continue;
      activeNodes.add(id);
      const n = byId.get(id);
      if (!n) continue;

      if (n.type === "condition") {
        const pass = Studio.evalCondition(n.condition, ctx);
        const target = pass ? n.trueNextId : n.falseNextId;
        if (target && byId.has(target)) {
          activeEdges.add(`${id}->${target}:${pass ? "T" : "F"}`);
          queue.push(target);
        }
      } else if (n.type === "choice") {
        for (const opt of (n.options || [])) {
          if (opt.condition && !Studio.evalCondition(opt.condition, ctx)) continue;
          if (opt.nextId && byId.has(opt.nextId)) {
            activeEdges.add(`${id}->${opt.nextId}:${opt.id}`);
            queue.push(opt.nextId);
          }
        }
      } else {
        if (n.nextId && byId.has(n.nextId)) {
          activeEdges.add(`${id}->${n.nextId}:next`);
          queue.push(n.nextId);
        }
        if (n.falseNextId && byId.has(n.falseNextId)) {
          activeEdges.add(`${id}->${n.falseNextId}:cancel`);
          queue.push(n.falseNextId);
        }
      }
    }
    return { activeNodes, activeEdges };
  }

  function applyWorldTransform() {
    const world = document.getElementById("graphWorld");
    if (world) world.style.transform = `translate(${panX}px, ${panY}px) scale(${scale})`;
  }

  function refreshAll() {
    const gSel = document.getElementById("graphSelect");
    const cSel = document.getElementById("simComboSelect");
    if (!Studio.pack || !gSel || !cSel) return;

    const graphs = Studio.pack.pathways.graphs || {};
    const keys = Object.keys(graphs);
    if (!graphs[activeGraphId]) activeGraphId = keys[0] || "door";

    gSel.innerHTML = "";
    for (const k of keys) {
      const opt = document.createElement("option");
      opt.value = k;
      opt.textContent = `${graphs[k].title || k} (${k})`;
      if (k === activeGraphId) opt.selected = true;
      gSel.appendChild(opt);
    }

    cSel.innerHTML = "";
    for (const cb of (Studio.pack.characters.combinations || [])) {
      const opt = document.createElement("option");
      opt.value = String(cb.bitmask);
      opt.textContent = `[${cb.code}] ${cb.name}`;
      cSel.appendChild(opt);
    }

    selectedNodeId = getGraph()?.entryNodeId || null;
    render();
    renderInspector();
  }

  function render() {
    const graph = getGraph();
    const nodesHost = document.getElementById("graphNodes");
    const svg = document.getElementById("graphEdges");
    if (!graph || !nodesHost || !svg) return;

    const ctx = buildSimContext();
    const { activeNodes, activeEdges } = computeActiveReachable(graph, ctx);

    nodesHost.innerHTML = "";
    const nodeMap = new Map();

    for (const n of graph.nodes) {
      nodeMap.set(n.id, n);
      const card = document.createElement("div");
      const isAct = activeNodes.has(n.id);
      card.className = `g-node type-${n.type} ${isAct ? "active-path" : "dimmed"} ${n.id === selectedNodeId ? "selected" : ""}`;
      card.style.left = `${n.x || 0}px`;
      card.style.top = `${n.y || 0}px`;
      card.dataset.id = n.id;

      let preview = "";
      if (n.type === "dialogue") {
        const sp = n.speakerName || n.speakerId || "";
        const txt = Studio.loc(n.text, "(empty line)");
        preview = `${sp ? `<strong>${escHtml(sp)}:</strong> ` : ""}${escHtml(txt.slice(0, 74))}${txt.length > 74 ? "…" : ""}`;
      } else if (n.type === "choice") {
        preview = (n.options || []).map(o => `• ${escHtml(Studio.loc(o.label, o.id))}`).join("<br/>") || "<em>No choices</em>";
      } else if (n.type === "condition") {
        const res = Studio.evalCondition(n.condition, ctx);
        preview = `<span class="mono" style="color:var(--purple)">${escHtml(n.condition || "true")}</span><div class="g-node-meta">Active sim -> <strong style="color:${res ? "var(--green)" : "var(--red)"}">${res ? "TRUE" : "FALSE"}</strong></div>`;
      } else if (n.type === "inspect_menu") {
        preview = `Opens real <code>DialogSignsView</code> menu for <strong>${escHtml(n.targetCharacterId || "guest")}</strong>`;
      } else if (n.type === "inspect_sign") {
        preview = `Visual Sign: <strong>${escHtml(n.inspectSign || "Teeth")}</strong>`;
      } else if (n.type === "shotgun") {
        preview = `Real <code>Gun.LoadGun()</code> -> Shoot or Lower`;
      } else if (n.type === "admit") {
        const a = (n.admitCharacterIds || []);
        preview = a.includes("*") ? "Admit ALL Guests" : (a.includes("split") ? "Split Admit Picker" : (a.length ? `Admit: ${a.join(", ")}` : "Refuse All Guests"));
      } else {
        preview = "End dialogue cleanly";
      }

      const fx = (n.effects || []).map(e => `${e.type}(${e.value})`).join(", ");
      card.innerHTML = `
        <div class="g-node-head">
          <span>${n.id === graph.entryNodeId ? "▶ " : ""}${escHtml(n.title || n.id)}</span>
          <span style="opacity:0.75">${escHtml(n.type.toUpperCase())}</span>
        </div>
        <div class="g-node-body">
          ${preview}
          ${fx ? `<div class="g-node-meta">FX: ${escHtml(fx)}</div>` : ""}
        </div>
      `;

      card.addEventListener("mousedown", ev => {
        if (ev.button !== 0) return;
        ev.stopPropagation();
        selectedNodeId = n.id;
        draggingNode = n;
        const rect = card.getBoundingClientRect();
        dragOffX = (ev.clientX - rect.left) / scale;
        dragOffY = (ev.clientY - rect.top) / scale;
        renderInspector();
        document.querySelectorAll(".g-node").forEach(el => el.classList.toggle("selected", el.dataset.id === selectedNodeId));
      });

      nodesHost.appendChild(card);
    }

    // Draw curved Bezier edges
    let svgHtml = `
      <defs>
        <marker id="arr-dim" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto"><path d="M0,1 L7,4 L0,7 Z" fill="#2c4f52"/></marker>
        <marker id="arr-act" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto"><path d="M0,1 L7,4 L0,7 Z" fill="#57fcef"/></marker>
        <marker id="arr-true" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto"><path d="M0,1 L7,4 L0,7 Z" fill="#45e08b"/></marker>
        <marker id="arr-false" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto"><path d="M0,1 L7,4 L0,7 Z" fill="#ff5d6c"/></marker>
      </defs>
    `;

    function drawEdge(fromN, toId, label, key, kind = "normal", outOffsetY = 52) {
      const toN = nodeMap.get(toId);
      if (!toN) return;
      const x1 = (fromN.x || 0) + 230;
      const y1 = (fromN.y || 0) + outOffsetY;
      const x2 = (toN.x || 0);
      const y2 = (toN.y || 0) + 42;
      const dx = Math.max(60, Math.abs(x2 - x1) * 0.45);
      const isAct = activeEdges.has(key);
      let stroke = isAct ? "#57fcef" : "#28484a";
      let marker = isAct ? "url(#arr-act)" : "url(#arr-dim)";
      if (kind === "true") { stroke = isAct ? "#45e08b" : "#1f4d35"; marker = isAct ? "url(#arr-true)" : "url(#arr-dim)"; }
      if (kind === "false") { stroke = isAct ? "#ff5d6c" : "#542228"; marker = isAct ? "url(#arr-false)" : "url(#arr-dim)"; }

      const path = `M ${x1} ${y1} C ${x1 + dx} ${y1}, ${x2 - dx} ${y2}, ${x2} ${y2}`;
      svgHtml += `<path d="${path}" fill="none" stroke="${stroke}" stroke-width="${isAct ? 2.5 : 1.5}" opacity="${isAct ? 1 : 0.45}" marker-end="${marker}" />`;

      if (label) {
        const mx = (x1 + x2) / 2;
        const my = (y1 + y2) / 2 - 6;
        svgHtml += `<text x="${mx}" y="${my}" fill="${stroke}" font-size="10.5" font-family="Consolas,monospace" text-anchor="middle">${escHtml(label.slice(0, 26))}</text>`;
      }
    }

    for (const n of graph.nodes) {
      if (n.type === "condition") {
        drawEdge(n, n.trueNextId, "TRUE", `${n.id}->${n.trueNextId}:T`, "true", 40);
        drawEdge(n, n.falseNextId, "FALSE", `${n.id}->${n.falseNextId}:F`, "false", 72);
      } else if (n.type === "choice") {
        (n.options || []).forEach((opt, idx) => {
          drawEdge(n, opt.nextId, Studio.loc(opt.label, opt.id), `${n.id}->${opt.nextId}:${opt.id}`, "normal", 42 + idx * 18);
        });
      } else {
        if (n.nextId) drawEdge(n, n.nextId, "", `${n.id}->${n.nextId}:next`, "normal", 48);
        if (n.falseNextId) drawEdge(n, n.falseNextId, "cancel", `${n.id}->${n.falseNextId}:cancel`, "false", 72);
      }
    }
    svg.innerHTML = svgHtml;
    applyWorldTransform();
  }

  function renderInspector() {
    const host = document.getElementById("nodeInspector");
    const graph = getGraph();
    const n = graph?.nodes?.find(x => x.id === selectedNodeId);
    if (!n) {
      host.innerHTML = `<div class="inspector-empty">Select any node on the pathway canvas to edit it.</div>`;
      return;
    }

    const nodeOptionsHtml = (selected) => {
      let s = `<option value="">(None / End)</option>`;
      for (const other of graph.nodes) {
        s += `<option value="${escHtml(other.id)}" ${other.id === selected ? "selected" : ""}>${escHtml(other.title || other.id)} (${escHtml(other.id)})</option>`;
      }
      return s;
    };

    const chars = Studio.pack.characters.characters || [];
    const charOpts = (sel) => `<option value="">(Narrator / None)</option>` + chars.map(c => `<option value="${escHtml(c.id)}" ${c.id === sel ? "selected" : ""}>${escHtml(c.displayName)}</option>`).join("");

    host.innerHTML = `
      <div class="field-row">
        <h3>Node: ${escHtml(n.id)}</h3>
        ${n.id !== graph.entryNodeId ? `<button id="btnDelNode" class="btn btn-danger">Delete</button>` : `<span class="mono" style="color:var(--green)">ENTRY</span>`}
      </div>
      <div class="grid-2">
        <div class="field-col"><label>Node ID</label><input type="text" id="niId" value="${escHtml(n.id)}" /></div>
        <div class="field-col"><label>Type</label>
          <select id="niType">
            ${["dialogue", "choice", "condition", "inspect_menu", "inspect_sign", "shotgun", "admit", "end"]
              .map(t => `<option value="${t}" ${n.type === t ? "selected" : ""}>${t}</option>`).join("")}
          </select>
        </div>
      </div>
      <div class="field-col"><label>Card Title</label><input type="text" id="niTitle" value="${escHtml(n.title || "")}" /></div>
      <div id="niDynamic"></div>
    `;

    const dyn = document.getElementById("niDynamic");
    const langs = Studio.getLanguages();
    const defLang = Studio.pack.manifest.defaultLanguage || langs[0];

    if (n.type === "dialogue") {
      n.text = n.text || {};
      const langBoxes = langs.map(code => `
        <div class="field-col">
          <label>Line Text — ${escHtml(Studio.getLanguageLabel(code))}${code === defLang ? " ★" : ""}</label>
          <textarea class="ni-lang-text" data-lang="${escHtml(code)}">${escHtml(n.text[code] || "")}</textarea>
        </div>
      `).join("");
      dyn.innerHTML = `
        <div class="field-col"><label>Speaker</label><select id="niSpeaker">${charOpts(n.speakerId)}</select></div>
        ${langBoxes}
        <div class="field-col"><label>Next Node</label><select id="niNext">${nodeOptionsHtml(n.nextId)}</select></div>
        <div class="field-col"><label>Effects (e.g. addTension:1, markAsked:topic, setFlag:x)</label>
          <input type="text" id="niEffects" value="${escHtml((n.effects || []).map(e => `${e.type}:${e.value}`).join(", "))}" />
        </div>
      `;
      document.getElementById("niSpeaker").addEventListener("change", e => { n.speakerId = e.target.value; Studio.markDirty(); render(); });
      dyn.querySelectorAll(".ni-lang-text").forEach(ta => {
        ta.addEventListener("input", e => { n.text[ta.dataset.lang] = e.target.value; Studio.markDirty(); render(); });
      });
      document.getElementById("niNext").addEventListener("change", e => { n.nextId = e.target.value; Studio.markDirty(); render(); });
      document.getElementById("niEffects").addEventListener("input", e => {
        n.effects = e.target.value.split(",").map(s => s.trim()).filter(Boolean).map(p => {
          const [type, ...rest] = p.split(":");
          return { type: type.trim(), value: rest.join(":").trim() };
        });
        Studio.markDirty(); render();
      });
    } else if (n.type === "condition") {
      const firstId = chars[0]?.id || "guest1";
      dyn.innerHTML = `
        <div class="field-col"><label>Condition Expression</label><input type="text" id="niCond" class="mono" value="${escHtml(n.condition || "")}" /></div>
        <div class="chips">
          <span class="chip" data-c='isVisitor("${firstId}")'>isVisitor("${firstId}")</span>
          <span class="chip" data-c='tension >= 2'>tension >= 2</span>
          <span class="chip" data-c='asked("topic")'>asked("topic")</span>
          <span class="chip" data-c='allVisitors()'>allVisitors()</span>
        </div>
        <div class="field-col"><label style="color:var(--green)">If TRUE -> Node</label><select id="niTrue">${nodeOptionsHtml(n.trueNextId)}</select></div>
        <div class="field-col"><label style="color:var(--red)">If FALSE -> Node</label><select id="niFalse">${nodeOptionsHtml(n.falseNextId)}</select></div>
      `;
      document.getElementById("niCond").addEventListener("input", e => { n.condition = e.target.value; Studio.markDirty(); render(); });
      dyn.querySelectorAll(".chip").forEach(ch => ch.addEventListener("click", () => {
        n.condition = ch.dataset.c;
        document.getElementById("niCond").value = n.condition;
        Studio.markDirty(); render();
      }));
      document.getElementById("niTrue").addEventListener("change", e => { n.trueNextId = e.target.value; Studio.markDirty(); render(); });
      document.getElementById("niFalse").addEventListener("change", e => { n.falseNextId = e.target.value; Studio.markDirty(); render(); });
    } else if (n.type === "choice") {
      n.options = n.options || [];
      dyn.innerHTML = `<div class="field-row"><label>Player Choice Buttons</label><button id="btnAddOpt" class="btn btn-primary">+ Option</button></div><div id="niOpts" style="display:flex;flex-direction:column;gap:8px;margin-top:6px;"></div>`;
      const optHost = document.getElementById("niOpts");
      n.options.forEach((o, i) => {
        o.label = o.label || {};
        const optLangInputs = langs.map(code => `
          <input type="text" class="o-lang-in" data-lang="${escHtml(code)}" placeholder="Label (${escHtml(code)})" value="${escHtml(o.label[code] || "")}" />
        `).join("");
        const box = document.createElement("div");
        box.className = "subcard";
        box.innerHTML = `
          <div class="field-row"><strong class="mono">Option ${i + 1}</strong><button class="btn btn-danger btn-rm-opt">×</button></div>
          ${optLangInputs}
          <div class="field-col"><label>Target Node</label><select class="o-next">${nodeOptionsHtml(o.nextId)}</select></div>
          <input type="text" class="o-hide" placeholder="Hide if topic asked (optional)" value="${escHtml(o.hideIfAsked || "")}" />
        `;
        box.querySelectorAll(".o-lang-in").forEach(inp => {
          inp.addEventListener("input", e => { o.label[inp.dataset.lang] = e.target.value; Studio.markDirty(); render(); });
        });
        box.querySelector(".o-next").addEventListener("change", e => { o.nextId = e.target.value; Studio.markDirty(); render(); });
        box.querySelector(".o-hide").addEventListener("input", e => { o.hideIfAsked = e.target.value.trim(); Studio.markDirty(); });
        box.querySelector(".btn-rm-opt").addEventListener("click", () => { n.options.splice(i, 1); Studio.markDirty(); render(); renderInspector(); });
        optHost.appendChild(box);
      });
      document.getElementById("btnAddOpt").addEventListener("click", () => {
        const lbl = {};
        for (const code of langs) lbl[code] = "New choice";
        n.options.push({ id: `opt_${Date.now() % 10000}`, label: lbl, nextId: "" });
        Studio.markDirty(); render(); renderInspector();
      });
    } else if (n.type === "inspect_menu" || n.type === "inspect_sign" || n.type === "shotgun") {
      dyn.innerHTML = `
        <div class="field-col"><label>Target Character</label><select id="niTarget">${charOpts(n.targetCharacterId)}</select></div>
        ${n.type === "inspect_sign" ? `<div class="field-col"><label>Sign</label><select id="niSign">${["Teeth","Eye","Hands","Armpit","Ear","AuraPhoto"].map(s => `<option ${n.inspectSign===s?"selected":""}>${s}</option>`).join("")}</select></div>` : ""}
        <div class="field-col"><label>${n.type === "shotgun" ? "If Cancelled -> Node" : "Return Node"}</label><select id="niRet">${nodeOptionsHtml(n.type === "shotgun" ? n.falseNextId : n.nextId)}</select></div>
      `;
      document.getElementById("niTarget").addEventListener("change", e => { n.targetCharacterId = e.target.value; Studio.markDirty(); render(); });
      document.getElementById("niSign")?.addEventListener("change", e => { n.inspectSign = e.target.value; Studio.markDirty(); render(); });
      document.getElementById("niRet").addEventListener("change", e => {
        if (n.type === "shotgun") n.falseNextId = e.target.value; else n.nextId = e.target.value;
        Studio.markDirty(); render();
      });
    } else if (n.type === "admit") {
      const mode = (n.admitCharacterIds || []).includes("*") ? "all" : ((n.admitCharacterIds || []).includes("split") ? "split" : "none");
      dyn.innerHTML = `
        <div class="field-col"><label>Admission Action</label>
          <select id="niAdmitMode">
            <option value="all" ${mode === "all" ? "selected" : ""}>Admit All Guests</option>
            <option value="none" ${mode === "none" ? "selected" : ""}>Refuse All Guests</option>
            <option value="split" ${mode === "split" ? "selected" : ""}>Interactive Split Admit Picker</option>
          </select>
        </div>
        <div class="field-col"><label>Next Node</label><select id="niNext">${nodeOptionsHtml(n.nextId)}</select></div>
      `;
      document.getElementById("niAdmitMode").addEventListener("change", e => {
        n.admitCharacterIds = e.target.value === "all" ? ["*"] : (e.target.value === "split" ? ["split"] : []);
        Studio.markDirty(); render();
      });
      document.getElementById("niNext").addEventListener("change", e => { n.nextId = e.target.value; Studio.markDirty(); render(); });
    }

    document.getElementById("niId").addEventListener("change", e => {
      const oldId = n.id, newId = e.target.value.trim();
      if (!newId || oldId === newId) return;
      n.id = newId;
      if (graph.entryNodeId === oldId) graph.entryNodeId = newId;
      for (const x of graph.nodes) {
        if (x.nextId === oldId) x.nextId = newId;
        if (x.trueNextId === oldId) x.trueNextId = newId;
        if (x.falseNextId === oldId) x.falseNextId = newId;
        for (const o of (x.options || [])) if (o.nextId === oldId) o.nextId = newId;
      }
      selectedNodeId = newId;
      Studio.markDirty(); render(); renderInspector();
    });
    document.getElementById("niType").addEventListener("change", e => { n.type = e.target.value; Studio.markDirty(); render(); renderInspector(); });
    document.getElementById("niTitle").addEventListener("input", e => { n.title = e.target.value; Studio.markDirty(); render(); });
    document.getElementById("btnDelNode")?.addEventListener("click", () => {
      graph.nodes = graph.nodes.filter(x => x.id !== n.id);
      selectedNodeId = graph.entryNodeId;
      Studio.markDirty(); render(); renderInspector();
    });
  }

  function autoLayout() {
    const graph = getGraph();
    if (!graph) return;
    const byId = new Map(graph.nodes.map(n => [n.id, n]));
    const depth = new Map();
    const q = [[graph.entryNodeId, 0]];
    while (q.length) {
      const [id, d] = q.shift();
      if (depth.has(id) || !byId.has(id)) continue;
      depth.set(id, d);
      const n = byId.get(id);
      const nexts = [n.nextId, n.trueNextId, n.falseNextId, ...(n.options || []).map(o => o.nextId)].filter(Boolean);
      for (const nx of nexts) if (!depth.has(nx)) q.push([nx, d + 1]);
    }
    const cols = new Map();
    for (const n of graph.nodes) {
      const d = depth.has(n.id) ? depth.get(n.id) : 0;
      if (!cols.has(d)) cols.set(d, []);
      cols.get(d).push(n);
    }
    for (const [col, list] of cols.entries()) {
      list.forEach((n, row) => {
        n.x = 60 + col * 290;
        n.y = 50 + row * 175;
      });
    }
    Studio.markDirty();
    render();
  }

  window.addEventListener("DOMContentLoaded", () => {
    const vp = document.getElementById("graphViewport");
    vp.addEventListener("mousedown", e => {
      if (e.button === 0 || e.button === 1) {
        panning = true;
        panStartX = e.clientX - panX;
        panStartY = e.clientY - panY;
      }
    });
    window.addEventListener("mousemove", e => {
      if (draggingNode) {
        const vpRect = vp.getBoundingClientRect();
        draggingNode.x = Math.round((e.clientX - vpRect.left - panX) / scale - dragOffX);
        draggingNode.y = Math.round((e.clientY - vpRect.top - panY) / scale - dragOffY);
        Studio.markDirty();
        render();
      } else if (panning) {
        panX = e.clientX - panStartX;
        panY = e.clientY - panStartY;
        applyWorldTransform();
      }
    });
    window.addEventListener("mouseup", () => { draggingNode = null; panning = false; });
    vp.addEventListener("wheel", e => {
      e.preventDefault();
      scale = Math.min(1.8, Math.max(0.35, scale * (e.deltaY < 0 ? 1.09 : 0.92)));
      applyWorldTransform();
    }, { passive: false });

    document.getElementById("graphSelect").addEventListener("change", e => {
      activeGraphId = e.target.value;
      selectedNodeId = getGraph()?.entryNodeId || null;
      render(); renderInspector();
    });
    document.getElementById("simComboSelect").addEventListener("change", render);
    document.getElementById("simTensionRange").addEventListener("input", e => {
      document.getElementById("simTensionVal").textContent = e.target.value;
      render();
    });
    document.getElementById("btnAddNode").addEventListener("click", () => {
      const g = getGraph(); if (!g) return;
      const nid = `node_${g.nodes.length + 1}`;
      const txt = {};
      for (const code of Studio.getLanguages()) txt[code] = "New dialogue line.";
      g.nodes.push({ id: nid, type: "dialogue", x: 180, y: 120, title: "New Line", speakerId: Studio.pack.characters.characters[0]?.id || "", text: txt, nextId: "" });
      selectedNodeId = nid;
      Studio.markDirty(); render(); renderInspector();
    });
    document.getElementById("btnAutoLayout").addEventListener("click", autoLayout);
    document.getElementById("btnCenterGraph").addEventListener("click", () => { panX = 40; panY = 30; scale = 0.92; applyWorldTransform(); });
  });

  return { refreshAll, render, renderInspector };
})();
