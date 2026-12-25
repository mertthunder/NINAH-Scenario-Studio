// Built-In Interactive Playtest Simulator (Mimics No, I'm not a Human DialogView)
window.Playtester = (() => {
  let sim = null;
  let currentGraph = null;
  let currentNode = null;
  let pendingNext = null;

  function refreshControls() {
    if (!Studio.pack) return;
    const gSel = document.getElementById("ptGraphSelect");
    const cSel = document.getElementById("ptComboSelect");
    gSel.innerHTML = "";
    for (const [k, g] of Object.entries(Studio.pack.pathways.graphs || {})) {
      const opt = document.createElement("option");
      opt.value = k; opt.textContent = `${g.title || k} (${k})`;
      gSel.appendChild(opt);
    }
    cSel.innerHTML = "";
    for (const cb of (Studio.pack.characters.combinations || [])) {
      const opt = document.createElement("option");
      opt.value = String(cb.bitmask); opt.textContent = `[${cb.code}] ${cb.name}`;
      cSel.appendChild(opt);
    }
    restart();
  }

  function restart() {
    if (!Studio.pack) return;
    const gId = document.getElementById("ptGraphSelect").value || "door";
    const combo = parseInt(document.getElementById("ptComboSelect").value || "0", 10) || 0;
    const energy = parseInt(document.getElementById("ptEnergyInput").value || "2", 10) || 2;
    const chars = Studio.pack.characters.characters || [];
    const visitors = new Set();
    chars.forEach((c, i) => { if ((combo & (1 << i)) !== 0) visitors.add(c.id); });

    currentGraph = Studio.pack.pathways.graphs[gId];
    sim = {
      combo, tension: 0, energy,
      visitors, dead: new Set(), admitted: new Set(chars.map(c => c.id)),
      shot: new Set(), flags: new Set(), asked: new Set(),
      totalCharacters: chars.length, totalVisitors: visitors.size
    };

    document.getElementById("ptLog").innerHTML = "";
    document.getElementById("ptSignOverlay").classList.add("hidden");
    document.getElementById("ptGunBadge").classList.add("hidden");

    // Set real in-game stage background + portrait!
    const portrait = document.getElementById("ptPortrait");
    const stageBg = document.getElementById("ptStageBg");
    const stageOv = document.getElementById("ptStageOverlay");
    stageBg.className = "pt-stage-bg hidden";
    stageOv.className = "pt-stage-overlay hidden";

    if (currentGraph?.context === "room") {
      const ch = chars.find(c => c.id === currentGraph.characterId) || chars[0];
      portrait.src = Studio.packAssetUrl(ch?.art?.talkPortrait || ch?.art?.sitSprite || Studio.pack.manifest.doorStage?.spritePath);
      const roomFile = `${ch?.placement?.togetherRoom || "BigRoom"}.png`;
      if (Studio.hasStageFile(roomFile)) {
        stageBg.src = Studio.stageAssetUrl(roomFile);
        stageBg.classList.remove("hidden");
      }
    } else {
      portrait.src = Studio.packAssetUrl(Studio.pack.manifest.doorStage?.spritePath);
      if (Studio.hasStageFile("Door_porch.png")) {
        stageBg.src = Studio.stageAssetUrl("Door_porch.png");
        stageBg.className = "pt-stage-bg night-porch";
      }
      if (Studio.hasStageFile("Door_peephole.png")) {
        stageOv.src = Studio.stageAssetUrl("Door_peephole.png");
        stageOv.classList.remove("hidden");
      }
    }

    runNode(currentGraph?.entryNodeId);
  }

  function log(line) {
    const host = document.getElementById("ptLog");
    const d = document.createElement("div");
    d.textContent = line;
    host.appendChild(d);
    host.scrollTop = host.scrollHeight;
  }

  function updateDebug() {
    if (!sim) return;
    document.getElementById("ptDebugState").textContent =
      `Node:    ${currentNode?.id || "(end)"}\n` +
      `Combo:   mask=${sim.combo} | Visitors=[${[...sim.visitors].join(", ") || "none"}]\n` +
      `Tension: ${sim.tension} | Energy: ${sim.energy}\n` +
      `Flags:   [${[...sim.flags].join(", ")}]\n` +
      `Asked:   [${[...sim.asked].join(", ")}]`;
  }

  function runNode(nodeId, hops = 0) {
    if (!currentGraph || !nodeId || hops > 24) {
      currentNode = null;
      document.getElementById("ptTextBox").textContent = "[Encounter Complete — click Restart Playtest to run another branch.]";
      document.getElementById("ptChoices").innerHTML = "";
      updateDebug();
      return;
    }
    const n = currentGraph.nodes.find(x => x.id === nodeId);
    if (!n) { runNode(null); return; }
    currentNode = n;

    // Apply effects
    for (const ef of (n.effects || [])) {
      const t = (ef.type || "").toLowerCase();
      if (t === "addtension") sim.tension = Math.max(0, Math.min(5, sim.tension + (parseInt(ef.value, 10) || 1)));
      if (t === "settension") sim.tension = parseInt(ef.value, 10) || 0;
      if (t === "setflag") sim.flags.add(ef.value);
      if (t === "markasked") sim.asked.add(ef.value);
    }

    if (n.type === "condition") {
      const pass = Studio.evalCondition(n.condition, sim);
      log(`[COND] ${n.condition} => ${pass}`);
      runNode(pass ? n.trueNextId : n.falseNextId, hops + 1);
      return;
    }

    if (n.type === "admit") {
      const a = n.admitCharacterIds || [];
      log(`[ADMIT] ${a.includes("*") ? "Admitted ALL" : (a.length ? a.join(",") : "Refused ALL")}`);
      runNode(n.nextId, hops + 1);
      return;
    }

    renderCurrent();
  }

  function renderCurrent() {
    if (!currentNode || !sim) return;
    updateDebug();
    const tb = document.getElementById("ptTextBox");
    const chHost = document.getElementById("ptChoices");
    const gunBadge = document.getElementById("ptGunBadge");
    gunBadge.classList.add("hidden");
    chHost.innerHTML = "";
    pendingNext = null;

    if (currentNode.type === "dialogue") {
      const ch = Studio.pack.characters.characters.find(x => x.id === currentNode.speakerId);
      const sp = currentNode.speakerName || ch?.displayName || "";
      const txt = Studio.loc(currentNode.text, "");
      tb.textContent = sp ? `${sp}:\n${txt}` : txt;
      log(`${sp ? sp + ": " : ""}${txt}`);
      const nextN = currentGraph.nodes.find(x => x.id === currentNode.nextId);
      if (nextN && nextN.type === "choice") {
        showChoices(nextN);
      } else {
        pendingNext = currentNode.nextId;
        const btn = document.createElement("button");
        btn.className = "pt-choice-btn";
        btn.textContent = "Continue →";
        btn.addEventListener("click", () => runNode(pendingNext));
        chHost.appendChild(btn);
      }
    } else if (currentNode.type === "choice") {
      showChoices(currentNode);
    } else if (currentNode.type === "inspect_menu") {
      const cid = currentNode.targetCharacterId || currentGraph.characterId || Studio.pack.characters.characters[0]?.id;
      const returnId = currentNode.nextId;
      tb.textContent = "Select a visual sign to inspect (costs 1 real Energy via DayNightController.Act):";
      ["Teeth", "Eye", "Hands", "Armpit", "Ear", "AuraPhoto"].forEach(sign => {
        const b = document.createElement("button");
        b.className = "pt-choice-btn";
        b.textContent = `Inspect ${sign} (-1 Energy)`;
        b.addEventListener("click", () => openSignPreview(cid, sign, returnId));
        chHost.appendChild(b);
      });
      const back = document.createElement("button");
      back.className = "pt-choice-btn";
      back.textContent = "Back";
      back.addEventListener("click", () => runNode(returnId));
      chHost.appendChild(back);
    } else if (currentNode.type === "shotgun") {
      const cid = currentNode.targetCharacterId || currentGraph.characterId;
      const ch = Studio.pack.characters.characters.find(x => x.id === cid);
      gunBadge.classList.remove("hidden");
      tb.textContent = `[On-screen animated Shotgun raised via Gun.LoadGun() toward ${ch?.displayName || cid}]`;
      const fire = document.createElement("button");
      fire.className = "pt-choice-btn";
      fire.style.borderColor = "var(--red)";
      fire.textContent = `Pull Trigger! (Gun.Shot)`;
      fire.addEventListener("click", () => {
        const isV = sim.visitors.has(cid);
        sim.dead.add(cid); sim.shot.add(cid);
        log(`[SHOTGUN] Fired at ${ch?.displayName}! Outcome: ${isV ? "VISITOR -> Male/Custom Corpse" : "HUMAN -> Native Black Trash Bag"}`);
        gunBadge.classList.add("hidden");
        tb.textContent = isV
          ? `[BANG — Zero narration in-game! ${ch?.displayName} was a VISITOR -> room visual swaps to Corpse.]`
          : `[BANG — Zero narration in-game! ${ch?.displayName} was HUMAN -> room visual swaps to native Black Trash Bag.]`;
        chHost.innerHTML = "";
        updateDebug();
      });
      const cancel = document.createElement("button");
      cancel.className = "pt-choice-btn";
      cancel.textContent = "Lower Shotgun (Gun.HideGun)";
      cancel.addEventListener("click", () => { gunBadge.classList.add("hidden"); runNode(currentNode.falseNextId || currentNode.nextId); });
      chHost.appendChild(fire);
      chHost.appendChild(cancel);
    } else if (currentNode.type === "end") {
      runNode(null);
    }
  }

  function showChoices(choiceNode) {
    const chHost = document.getElementById("ptChoices");
    chHost.innerHTML = "";
    for (const opt of (choiceNode.options || [])) {
      if (opt.hideIfAsked && sim.asked.has(opt.hideIfAsked)) continue;
      if (opt.condition && !Studio.evalCondition(opt.condition, sim)) continue;
      const b = document.createElement("button");
      b.className = "pt-choice-btn";
      b.textContent = Studio.loc(opt.label, opt.id);
      b.addEventListener("click", () => {
        log(`> ${b.textContent}`);
        runNode(opt.nextId);
      });
      chHost.appendChild(b);
    }
  }

  function openSignPreview(cid, sign, returnId) {
    if (sim.energy <= 0) {
      document.getElementById("ptTextBox").textContent = "You're out of energy for today.";
      return;
    }
    sim.energy--;
    updateDebug();
    const isV = sim.visitors.has(cid);
    const ch = Studio.pack.characters.characters.find(x => x.id === cid);
    const key = sign.charAt(0).toLowerCase() + sign.slice(1);
    const cfg = ch?.signs?.[key] || { humanSource: "vanilla_male", visitorSource: "vanilla_male" };
    const src = isV ? cfg.visitorSource : cfg.humanSource;

    document.getElementById("ptSignTitle").textContent = `DialogView.ShowSign(${ch?.displayName}, ${sign})`;
    document.getElementById("ptSignBody").innerHTML =
      `In-game this opens the <strong>REAL full-screen visual ${sign} close-up + SFX</strong> (zero spoiler text!).<br/><br/>` +
      `Active Role: <strong style="color:${isV ? "var(--red)" : "var(--green)"}">${isV ? "VISITOR" : "HUMAN"}</strong><br/>` +
      `Asset Source: <code>${escHtml(src)}</code>`;
    const ov = document.getElementById("ptSignOverlay");
    ov.classList.remove("hidden");
    document.getElementById("btnPtCloseSign").onclick = () => {
      ov.classList.add("hidden");
      const react = Studio.loc(ch?.inspectionReactions?.[sign], "");
      log(`[INSPECT ${sign}] (${isV ? "Visitor" : "Human"}) -> Reaction: ${react || "(silent)"}`);
      if (react) {
        document.getElementById("ptTextBox").textContent = `${ch.displayName}:\n${react}`;
        const chHost = document.getElementById("ptChoices");
        chHost.innerHTML = "";
        const btn = document.createElement("button");
        btn.className = "pt-choice-btn";
        btn.textContent = "Continue →";
        btn.addEventListener("click", () => runNode(returnId));
        chHost.appendChild(btn);
      } else {
        runNode(returnId);
      }
    };
  }

  window.addEventListener("DOMContentLoaded", () => {
    document.getElementById("btnPtRestart").addEventListener("click", restart);
    document.getElementById("ptGraphSelect").addEventListener("change", restart);
    document.getElementById("ptComboSelect").addEventListener("change", restart);
    document.getElementById("ptTextBox").addEventListener("click", () => { if (pendingNext) runNode(pendingNext); });
  });

  return { refreshControls, renderCurrent };
})();
