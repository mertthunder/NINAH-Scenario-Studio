// Visual Room & Front Door Stage Placer — Powered by Real Extracted 1920x1080 In-Game Stages!
window.StagePlacer = (() => {
  const imgCache = new Map();
  let traceBgImg = null;
  let selectedCharId = null;
  let dragMode = null; // "move" | "resize" | "door_move"
  let startX = 0, startY = 0;
  let origRect = null;
  let origDoor = null;

  function loadImg(url) {
    if (!url) return null;
    let im = imgCache.get(url);
    if (!im) {
      im = new Image();
      im.onload = () => draw();
      im.src = url;
      imgCache.set(url, im);
    }
    return im.complete && im.naturalWidth > 0 ? im : null;
  }

  function currentRoom() { return document.getElementById("stageRoomSelect")?.value || "BigRoom"; }
  function poseMode() { return document.getElementById("stagePoseMode")?.value || "alive"; }

  function updateStageBadge(isReal) {
    const b = document.getElementById("stageSourceBadge");
    if (!b) return;
    if (traceBgImg) {
      b.textContent = "CUSTOM TRACE BG";
      b.style.background = "var(--amber)";
    } else if (isReal) {
      b.textContent = "REAL IN-GAME STAGE (1920×1080)";
      b.style.background = "var(--cyan)";
    } else {
      b.textContent = "SCHEMATIC FALLBACK";
      b.style.background = "#516b6b";
    }
  }

  function drawStageBackground(ctx, W, H, room) {
    ctx.fillStyle = "#040909";
    ctx.fillRect(0, 0, W, H);

    if (traceBgImg) {
      ctx.drawImage(traceBgImg, 0, 0, W, H);
      updateStageBadge(false);
      return true;
    }

    if (room === "Door") {
      // Real Porch texture ("Крыльцо улица 1") tinted to match the game's cyan-teal night lighting!
      const porchIm = Studio.hasStageFile("Door_porch.png") ? loadImg(Studio.stageAssetUrl("Door_porch.png")) : null;
      if (porchIm) {
        // Dark nocturnal cyan sky behind alpha cutout
        const sky = ctx.createLinearGradient(0, 0, 0, H * 0.55);
        sky.addColorStop(0, "#020b0c");
        sky.addColorStop(1, "#072022");
        ctx.fillStyle = sky;
        ctx.fillRect(0, 0, W, H);

        ctx.save();
        ctx.filter = "sepia(1) hue-rotate(128deg) saturate(2.3) brightness(0.62) contrast(1.18)";
        ctx.drawImage(porchIm, 0, 0, W, H);
        ctx.restore();
        updateStageBadge(true);
        return true;
      }

      // Fallback Door schematic
      const g = ctx.createRadialGradient(W * 0.48, H * 0.48, 80, W * 0.5, H * 0.5, W * 0.55);
      g.addColorStop(0, "#103233");
      g.addColorStop(1, "#020505");
      ctx.fillStyle = g;
      ctx.fillRect(0, 0, W, H);
      ctx.fillStyle = "#0b2421";
      ctx.fillRect(0, H * 0.80, W, H * 0.20);
      updateStageBadge(false);
      return false;
    }

    // Real Room texture (BigRoom.png, Office.png, Kitchen.png, Bathroom.png, Pantry.png, Bedroom.png)
    const file = `${room}.png`;
    const roomIm = Studio.hasStageFile(file) ? loadImg(Studio.stageAssetUrl(file)) : null;
    if (roomIm) {
      ctx.drawImage(roomIm, 0, 0, W, H);
      updateStageBadge(true);
      return true;
    }

    // Fallback room schematic if game folder not located yet
    ctx.fillStyle = "#181d19";
    ctx.fillRect(0, 0, W, H * 0.68);
    ctx.fillStyle = "#11160f";
    ctx.fillRect(0, H * 0.68, W, H * 0.32);
    ctx.strokeStyle = "#2b4a4b";
    ctx.strokeRect(W * 0.30, H * 0.40, W * 0.40, H * 0.35);
    ctx.fillStyle = "#7da1a0"; ctx.font = "12px Consolas";
    ctx.fillText(`${room.toUpperCase()} — Click "Set Game Folder" to load real in-game room`, W * 0.22, H * 0.38);
    updateStageBadge(false);
    return false;
  }

  function anchorToPx(a, W, H) {
    return {
      x: a.minX * W,
      y: (1 - a.maxY) * H,
      w: (a.maxX - a.minX) * W,
      h: (a.maxY - a.minY) * H
    };
  }

  function getDoorBox(ds, W, H) {
    const boxW = 310 * (ds.scale / 1.45);
    const boxH = 385 * (ds.scale / 1.45);
    const cx = W * 0.29 + (ds.offsetX * 0.48);
    const cy = H * 0.56 - (ds.offsetY * 0.40);
    return { x: cx - boxW / 2, y: cy - boxH / 2, w: boxW, h: boxH };
  }

  function draw() {
    const canvas = document.getElementById("stageCanvas");
    if (!canvas || !Studio.pack) return;
    const ctx = canvas.getContext("2d");
    const W = canvas.width, H = canvas.height;
    const room = currentRoom();

    drawStageBackground(ctx, W, H, room);

    if (room === "Door") {
      const ds = Studio.pack.manifest.doorStage || { spritePath: "art/door_main.png", scale: 1.45, offsetX: 0, offsetY: -170 };
      const im = loadImg(Studio.packAssetUrl(ds.spritePath));
      const box = getDoorBox(ds, W, H);
      if (im) {
        const aspect = im.naturalWidth / im.naturalHeight;
        let dw = box.w, dh = box.w / aspect;
        if (dh > box.h) { dh = box.h; dw = dh * aspect; }
        ctx.drawImage(im, box.x + (box.w - dw) / 2, box.y + (box.h - dh), dw, dh);
      }

      // Composite REAL in-game Peephole Vignette right over character & porch!
      const peepIm = Studio.hasStageFile("Door_peephole.png") ? loadImg(Studio.stageAssetUrl("Door_peephole.png")) : null;
      if (peepIm && !traceBgImg) {
        ctx.drawImage(peepIm, 0, 0, W, H);
      }

      // Draw placement frame + native dialog text box guide
      ctx.strokeStyle = "rgba(87,252,239,0.75)";
      ctx.lineWidth = 1.8;
      ctx.strokeRect(box.x, box.y, box.w, box.h);

      ctx.strokeStyle = "rgba(87,252,239,0.45)";
      ctx.setLineDash([6, 4]);
      ctx.strokeRect(W * 0.52, H * 0.16, W * 0.42, H * 0.36);
      ctx.fillStyle = "rgba(87,252,239,0.65)";
      ctx.font = "11px Consolas";
      ctx.fillText("NATIVE DIALOG BOX ZONE", W * 0.535, H * 0.195);
      ctx.setLineDash([]);

      renderInspector();
      return;
    }

    const chars = Studio.pack.characters.characters || [];
    const mode = poseMode();
    for (const c of chars) {
      if ((c.placement?.togetherRoom || "BigRoom") !== room && (c.placement?.splitRoom || "BigRoom") !== room) continue;
      const a = mode === "alive" ? c.placement.aliveAnchor : c.placement.deadAnchor;
      const r = anchorToPx(a, W, H);
      const spPath = mode === "alive" ? c.art?.sitSprite : (c.art?.corpseSprite || c.art?.sitSprite);
      const im = loadImg(Studio.packAssetUrl(spPath));
      if (im) {
        const aspect = im.naturalWidth / im.naturalHeight;
        let dw = r.w, dh = r.w / aspect;
        if (dh > r.h) { dh = r.h; dw = dh * aspect; }
        ctx.drawImage(im, r.x + (r.w - dw) / 2, r.y + (r.h - dh), dw, dh);
      }

      const sel = c.id === selectedCharId;
      ctx.strokeStyle = sel ? "#57fcef" : "rgba(245,185,66,0.75)";
      ctx.lineWidth = sel ? 2.2 : 1.4;
      ctx.strokeRect(r.x, r.y, r.w, r.h);

      ctx.fillStyle = sel ? "#57fcef" : "#f5b942";
      ctx.fillRect(r.x, r.y - 18, Math.max(92, c.displayName.length * 8), 18);
      ctx.fillStyle = "#041010";
      ctx.font = "bold 11px Segoe UI";
      ctx.fillText(c.displayName, r.x + 5, r.y - 5);

      ctx.fillStyle = "#57fcef";
      ctx.fillRect(r.x + r.w - 10, r.y + r.h - 10, 10, 10);
    }
    renderInspector();
  }

  function renderInspector() {
    const host = document.getElementById("stageInspector");
    if (!host || !Studio.pack) return;
    const room = currentRoom();

    if (room === "Door") {
      const ds = Studio.pack.manifest.doorStage = Studio.pack.manifest.doorStage || { spritePath: "art/door_main.png", scale: 1.45, offsetX: 0, offsetY: -170 };
      host.innerHTML = `
        <h3>Front Door Cutout (Single Sprite)</h3>
        <p class="muted">Live preview over the game's actual extracted porch &amp; peephole overlay. Drag the cutout directly or adjust sliders below.</p>
        <div class="field-col"><label>Door Sprite Path</label>
          <div class="field-row">
            <input type="text" id="stDoorPath" style="flex:1" value="${escHtml(ds.spritePath)}" />
            <button id="btnPickDoorSprite" class="btn btn-primary">Browse</button>
          </div>
        </div>
        <div class="field-col"><label>Scale: <span class="mono">${ds.scale.toFixed(2)}</span></label><input id="stDoorScale" type="range" min="0.8" max="2.2" step="0.02" value="${ds.scale}" /></div>
        <div class="field-col"><label>Offset X: <span class="mono">${Math.round(ds.offsetX)}</span></label><input id="stDoorOffX" type="range" min="-250" max="250" step="5" value="${ds.offsetX}" /></div>
        <div class="field-col"><label>Offset Y (flush to porch): <span class="mono">${Math.round(ds.offsetY)}</span></label><input id="stDoorOffY" type="range" min="-320" max="120" step="5" value="${ds.offsetY}" /></div>
      `;
      document.getElementById("stDoorScale").addEventListener("input", e => { ds.scale = parseFloat(e.target.value); Studio.markDirty(); draw(); });
      document.getElementById("stDoorOffX").addEventListener("input", e => { ds.offsetX = parseFloat(e.target.value); Studio.markDirty(); draw(); });
      document.getElementById("stDoorOffY").addEventListener("input", e => { ds.offsetY = parseFloat(e.target.value); Studio.markDirty(); draw(); });
      document.getElementById("btnPickDoorSprite").addEventListener("click", async () => {
        const r = await Studio.hostCall("pickImageAsset", { subfolder: "art", targetName: "door_main" });
        if (!r.cancelled) { ds.spritePath = r.relativePath; Studio.cacheBust = r.cacheBust; Studio.markDirty(); draw(); }
      });
      return;
    }

    const chars = Studio.pack.characters.characters || [];
    const c = chars.find(x => x.id === selectedCharId) || chars[0];
    if (!c) { host.innerHTML = ""; return; }
    selectedCharId = c.id;
    const mode = poseMode();
    const a = mode === "alive" ? c.placement.aliveAnchor : c.placement.deadAnchor;

    host.innerHTML = `
      <h3>Seat Placement: ${escHtml(c.displayName)}</h3>
      <p class="muted">Real 1920×1080 room extracted locally from your game install. Drag to seat character directly inside furniture.</p>
      <div class="field-col"><label>Character</label>
        <select id="stCharSel">${chars.map(x => `<option value="${escHtml(x.id)}" ${x.id === c.id ? "selected" : ""}>${escHtml(x.displayName)}</option>`).join("")}</select>
      </div>
      <div class="grid-2">
        <div class="field-col"><label>Together Room</label>
          <select id="stRoomTog">${["BigRoom","Office","Kitchen","Bathroom","Pantry","Bedroom"].map(r => `<option ${c.placement.togetherRoom===r?"selected":""}>${r}</option>`).join("")}</select>
        </div>
        <div class="field-col"><label>Split Room</label>
          <select id="stRoomSpl">${["BigRoom","Office","Kitchen","Bathroom","Pantry","Bedroom"].map(r => `<option ${c.placement.splitRoom===r?"selected":""}>${r}</option>`).join("")}</select>
        </div>
      </div>
      <div class="field-col"><label>Depth Z-Order (higher = foreground)</label><input type="number" id="stZ" value="${c.placement.zOrder}" /></div>
      <hr />
      <label class="mono" style="color:var(--cyan)">${mode.toUpperCase()} ANCHORS (0.0 -> 1.0)</label>
      <div class="grid-2">
        <div class="field-col"><label>Min X</label><input type="number" step="0.01" id="aMinX" value="${a.minX.toFixed(3)}" /></div>
        <div class="field-col"><label>Max X</label><input type="number" step="0.01" id="aMaxX" value="${a.maxX.toFixed(3)}" /></div>
        <div class="field-col"><label>Min Y (Bottom)</label><input type="number" step="0.01" id="aMinY" value="${a.minY.toFixed(3)}" /></div>
        <div class="field-col"><label>Max Y (Top)</label><input type="number" step="0.01" id="aMaxY" value="${a.maxY.toFixed(3)}" /></div>
      </div>
    `;

    document.getElementById("stCharSel").addEventListener("change", e => { selectedCharId = e.target.value; draw(); });
    document.getElementById("stRoomTog").addEventListener("change", e => { c.placement.togetherRoom = e.target.value; Studio.markDirty(); draw(); });
    document.getElementById("stRoomSpl").addEventListener("change", e => { c.placement.splitRoom = e.target.value; Studio.markDirty(); draw(); });
    document.getElementById("stZ").addEventListener("input", e => { c.placement.zOrder = parseInt(e.target.value, 10) || 0; Studio.markDirty(); });
    [["aMinX","minX"],["aMaxX","maxX"],["aMinY","minY"],["aMaxY","maxY"]].forEach(([elId, prop]) => {
      document.getElementById(elId).addEventListener("input", e => { a[prop] = parseFloat(e.target.value) || 0; Studio.markDirty(); draw(); });
    });
  }

  function refreshAll() {
    imgCache.clear();
    selectedCharId = Studio.pack?.characters?.characters?.[0]?.id || null;
    draw();
  }

  window.addEventListener("DOMContentLoaded", () => {
    const canvas = document.getElementById("stageCanvas");
    const getPos = ev => {
      const r = canvas.getBoundingClientRect();
      return { x: (ev.clientX - r.left) * (canvas.width / r.width), y: (ev.clientY - r.top) * (canvas.height / r.height) };
    };

    canvas.addEventListener("mousedown", ev => {
      if (!Studio.pack) return;
      const pt = getPos(ev);
      if (currentRoom() === "Door") {
        const ds = Studio.pack.manifest.doorStage;
        const box = getDoorBox(ds, canvas.width, canvas.height);
        if (pt.x >= box.x && pt.x <= box.x + box.w && pt.y >= box.y && pt.y <= box.y + box.h) {
          dragMode = "door_move"; startX = pt.x; startY = pt.y;
          origDoor = { offsetX: ds.offsetX, offsetY: ds.offsetY };
        }
        return;
      }

      const mode = poseMode();
      for (const c of [...Studio.pack.characters.characters].reverse()) {
        const a = mode === "alive" ? c.placement.aliveAnchor : c.placement.deadAnchor;
        const r = anchorToPx(a, canvas.width, canvas.height);
        if (pt.x >= r.x + r.w - 14 && pt.x <= r.x + r.w + 4 && pt.y >= r.y + r.h - 14 && pt.y <= r.y + r.h + 4) {
          selectedCharId = c.id; dragMode = "resize"; startX = pt.x; startY = pt.y; origRect = { ...a }; draw(); return;
        }
        if (pt.x >= r.x && pt.x <= r.x + r.w && pt.y >= r.y && pt.y <= r.y + r.h) {
          selectedCharId = c.id; dragMode = "move"; startX = pt.x; startY = pt.y; origRect = { ...a }; draw(); return;
        }
      }
    });

    window.addEventListener("mousemove", ev => {
      if (!dragMode || !Studio.pack) return;
      const pt = getPos(ev);

      if (dragMode === "door_move" && origDoor) {
        const ds = Studio.pack.manifest.doorStage;
        ds.offsetX = Math.max(-250, Math.min(250, origDoor.offsetX + (pt.x - startX) / 0.48));
        ds.offsetY = Math.max(-320, Math.min(120, origDoor.offsetY - (pt.y - startY) / 0.40));
        Studio.markDirty(); draw(); return;
      }

      if (!origRect) return;
      const dx = (pt.x - startX) / canvas.width;
      const dy = -(pt.y - startY) / canvas.height;
      const c = Studio.pack.characters.characters.find(x => x.id === selectedCharId);
      if (!c) return;
      const a = poseMode() === "alive" ? c.placement.aliveAnchor : c.placement.deadAnchor;
      if (dragMode === "move") {
        a.minX = Math.max(0, Math.min(0.95, origRect.minX + dx));
        a.maxX = Math.max(a.minX + 0.05, Math.min(1, origRect.maxX + dx));
        a.minY = Math.max(0, Math.min(0.95, origRect.minY + dy));
        a.maxY = Math.max(a.minY + 0.05, Math.min(1, origRect.maxY + dy));
      } else {
        a.maxX = Math.max(a.minX + 0.06, Math.min(1, origRect.maxX + dx));
        a.minY = Math.max(0, Math.min(a.maxY - 0.06, origRect.minY + dy));
      }
      Studio.markDirty();
      draw();
    });

    window.addEventListener("mouseup", () => { dragMode = null; origRect = null; origDoor = null; });
    document.getElementById("stageRoomSelect").addEventListener("change", draw);
    document.getElementById("stagePoseMode").addEventListener("change", draw);

    document.getElementById("btnExtractStages").addEventListener("click", async () => {
      const r = await Studio.hostCall("extractGameStages");
      if (!r.cancelled) {
        Studio.stagesAvailable = r.stagesAvailable || [];
        Studio.cacheBust = r.cacheBust || Date.now();
        imgCache.clear();
        draw();
        Studio.toast(r.message || "Refreshed real game stages!");
      }
    });

    document.getElementById("btnSetGameFolder").addEventListener("click", async () => {
      const r = await Studio.hostCall("selectGameFolder");
      if (!r.cancelled) {
        Studio.gameDir = r.gameDir || "";
        Studio.stagesAvailable = r.stagesAvailable || [];
        Studio.cacheBust = r.cacheBust || Date.now();
        imgCache.clear();
        draw();
        Studio.toast(r.message || "Extracted real game stages!");
      }
    });

    document.getElementById("btnStageTraceBg").addEventListener("click", () => document.getElementById("stageTraceInput").click());
    document.getElementById("stageTraceInput").addEventListener("change", e => {
      const f = e.target.files?.[0]; if (!f) return;
      const url = URL.createObjectURL(f);
      const im = new Image();
      im.onload = () => { traceBgImg = im; draw(); };
      im.src = url;
    });
    document.getElementById("btnStageClearBg").addEventListener("click", () => { traceBgImg = null; draw(); });
  });

  return { refreshAll, draw };
})();
