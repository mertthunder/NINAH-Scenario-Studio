// Live Muffled Wooden-Door Audio Lab + Offline 22050Hz Mono 16-bit PCM WAV Baker
window.AudioLab = (() => {
  let audioCtx = null;
  let sourceBuffer = null;
  let activeSource = null;
  let liveNodes = null;
  let modeWet = true;
  let loadedLabel = "";

  const PRESETS = {
    thick_wooden_door: { lowpass: 330, poles: 3, res: 3.0, echo: 0.24, gain: 0.38 },
    keyhole_whisper:   { lowpass: 480, poles: 2, res: 1.5, echo: 0.18, gain: 0.34 },
    thin_wall:         { lowpass: 620, poles: 2, res: 2.0, echo: 0.14, gain: 0.50 },
    porch_outside:     { lowpass: 420, poles: 2, res: 0.5, echo: 0.10, gain: 0.32 }
  };

  function getCtx() {
    if (!audioCtx) audioCtx = new (window.AudioContext || window.webkitAudioContext)();
    if (audioCtx.state === "suspended") audioCtx.resume();
    return audioCtx;
  }

  function getParams() {
    return {
      lowpass: parseFloat(document.getElementById("slLowpass").value),
      poles: parseInt(document.getElementById("slPoles").value, 10),
      res: parseFloat(document.getElementById("slRes").value),
      echo: parseFloat(document.getElementById("slEcho").value),
      gain: parseFloat(document.getElementById("slGain").value),
      dist: parseFloat(document.getElementById("slDoorDist").value)
    };
  }

  function distanceAtten(distMeters) {
    // Models Unity 3D logarithmic/linear falloff right near the closed door (0m = 1.0, 5.5m = ~0.04)
    return Math.max(0.03, Math.pow(Math.max(0, 1 - distMeters / 6.2), 1.9));
  }

  function updateLabels() {
    const p = getParams();
    document.getElementById("valLowpass").textContent = `${Math.round(p.lowpass)} Hz`;
    document.getElementById("valPoles").textContent = p.poles === 3 ? "6-pole (Thick Wood)" : (p.poles === 2 ? "4-pole (Door)" : "2-pole (Light)");
    document.getElementById("valRes").textContent = `+${p.res.toFixed(1)} dB`;
    document.getElementById("valEcho").textContent = `${Math.round(p.echo * 100)}%`;
    document.getElementById("valGain").textContent = `${Math.round(p.gain * 100)}%`;
    document.getElementById("lblDoorDist").textContent = `${p.dist.toFixed(1)}m`;

    if (liveNodes && audioCtx) {
      const t = audioCtx.currentTime;
      liveNodes.lps.forEach((lp, i) => {
        lp.frequency.setTargetAtTime(modeWet ? p.lowpass * (1 + i * 0.12) : 20000, t, 0.03);
      });
      liveNodes.res.gain.setTargetAtTime(modeWet ? p.res : 0, t, 0.03);
      liveNodes.echoGain.gain.setTargetAtTime(modeWet ? p.echo : 0, t, 0.03);
      liveNodes.outGain.gain.setTargetAtTime(modeWet ? p.gain * distanceAtten(p.dist) : 0.85, t, 0.03);
    }
  }

  function buildFilterChain(ctx, src, p, applyDistance) {
    const hp = ctx.createBiquadFilter();
    hp.type = "highpass";
    hp.frequency.value = 95;

    const lps = [];
    let chain = hp;
    src.connect(hp);

    for (let i = 0; i < 3; i++) {
      const lp = ctx.createBiquadFilter();
      lp.type = "lowpass";
      lp.Q.value = 0.7;
      lp.frequency.value = (i < p.poles) ? p.lowpass * (1 + i * 0.12) : 20000;
      chain.connect(lp);
      chain = lp;
      lps.push(lp);
    }

    const res = ctx.createBiquadFilter();
    res.type = "peaking";
    res.frequency.value = 190;
    res.Q.value = 1.3;
    res.gain.value = p.res;
    chain.connect(res);

    // Subtle interior room echo behind the closed door
    const delay = ctx.createDelay(0.5);
    delay.delayTime.value = 0.042;
    const echoGain = ctx.createGain();
    echoGain.gain.value = p.echo;
    res.connect(delay);
    delay.connect(echoGain);

    const comp = ctx.createDynamicsCompressor();
    comp.threshold.value = -26;
    comp.ratio.value = 4.5;
    comp.attack.value = 0.01;
    comp.release.value = 0.15;

    res.connect(comp);
    echoGain.connect(comp);

    const outGain = ctx.createGain();
    outGain.gain.value = p.gain * (applyDistance ? distanceAtten(p.dist) : 1.0);
    comp.connect(outGain);
    outGain.connect(ctx.destination);

    return { lps, res, echoGain, outGain };
  }

  function drawWaveform(buf) {
    const canvas = document.getElementById("audioWaveform");
    const c = canvas.getContext("2d");
    c.fillStyle = "#050a0a";
    c.fillRect(0, 0, canvas.width, canvas.height);

    c.strokeStyle = "#163031";
    c.beginPath();
    c.moveTo(0, canvas.height / 2);
    c.lineTo(canvas.width, canvas.height / 2);
    c.stroke();

    if (!buf) return;
    const data = buf.getChannelData(0);
    const step = Math.max(1, Math.floor(data.length / canvas.width));
    const mid = canvas.height / 2;
    c.fillStyle = "#57fcef";
    for (let x = 0; x < canvas.width; x++) {
      let min = 1, max = -1;
      for (let j = 0; j < step; j++) {
        const v = data[x * step + j] || 0;
        if (v < min) min = v;
        if (v > max) max = v;
      }
      const h = Math.max(2, (max - min) * mid * 0.92);
      c.fillRect(x, mid - h / 2, 1, h);
    }
  }

  function stopPlayback() {
    try { activeSource?.stop(); } catch {}
    activeSource = null;
    liveNodes = null;
  }

  function playLoop() {
    if (!sourceBuffer) { Studio.toast("Import an audio clip or click Generate Demo Murmur first."); return; }
    stopPlayback();
    const ctx = getCtx();
    const src = ctx.createBufferSource();
    src.buffer = sourceBuffer;
    src.loop = true;
    const p = getParams();
    liveNodes = buildFilterChain(ctx, src, p, true);
    updateLabels();
    src.start(0);
    activeSource = src;
  }

  async function decodeBase64(b64, name) {
    const bin = atob(b64);
    const arr = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) arr[i] = bin.charCodeAt(i);
    const ctx = getCtx();
    sourceBuffer = await ctx.decodeAudioData(arr.buffer.slice(0));
    loadedLabel = name;
    drawWaveform(sourceBuffer);
    document.getElementById("audioStatusLine").textContent =
      `Loaded: ${name} · ${sourceBuffer.duration.toFixed(1)}s · ${sourceBuffer.sampleRate} Hz · ${sourceBuffer.numberOfChannels}ch`;
  }

  function generateDemoMurmur() {
    const ctx = getCtx();
    const sr = 22050, dur = 6.0, len = Math.floor(sr * dur);
    const buf = ctx.createBuffer(1, len, sr);
    const ch = buf.getChannelData(0);
    // Synthesizes rhythmic hushed human voice formants (simulates muffled talking behind a door!)
    for (let i = 0; i < len; i++) {
      const t = i / sr;
      const phrase = Math.sin(t * 2.1) > -0.25 ? 1 : 0.08;
      const syllable = Math.max(0, Math.sin(t * 17.5 + Math.sin(t * 3.7) * 2.1));
      const f0 = 128 + 26 * Math.sin(t * 3.1) + 12 * Math.sin(t * 7.3);
      const voice = (Math.sin(2 * Math.PI * f0 * t) * 0.55
        + Math.sin(2 * Math.PI * f0 * 2.02 * t) * 0.30
        + Math.sin(2 * Math.PI * f0 * 3.1 * t) * 0.15);
      const breath = (Math.random() * 2 - 1) * 0.06;
      ch[i] = (voice * syllable * phrase * 0.45) + breath * phrase;
    }
    sourceBuffer = buf;
    loadedLabel = "demo_room_murmur.wav";
    drawWaveform(buf);
    document.getElementById("audioStatusLine").textContent = "Generated 6.0s demo muffled voice murmur (22050 Hz). Press Play Loop!";
  }

  function encodeWav16Mono(audioBuffer) {
    const samples = audioBuffer.getChannelData(0);
    const sr = audioBuffer.sampleRate;
    const dataLen = samples.length * 2;
    const ab = new ArrayBuffer(44 + dataLen);
    const dv = new DataView(ab);
    const ws = (off, s) => { for (let i = 0; i < s.length; i++) dv.setUint8(off + i, s.charCodeAt(i)); };

    ws(0, "RIFF");
    dv.setUint32(4, 36 + dataLen, true);
    ws(8, "WAVE");
    ws(12, "fmt ");
    dv.setUint32(16, 16, true);
    dv.setUint16(20, 1, true); // PCM
    dv.setUint16(22, 1, true); // Mono
    dv.setUint32(24, sr, true);
    dv.setUint32(28, sr * 2, true);
    dv.setUint16(32, 2, true);
    dv.setUint16(34, 16, true);
    ws(36, "data");
    dv.setUint32(40, dataLen, true);

    let offset = 44;
    for (let i = 0; i < samples.length; i++) {
      const s = Math.max(-1, Math.min(1, samples[i]));
      dv.setInt16(offset, s < 0 ? s * 0x8000 : s * 0x7fff, true);
      offset += 2;
    }
    return new Uint8Array(ab);
  }

  function uint8ToBase64(bytes) {
    let bin = "";
    const chunk = 0x8000;
    for (let i = 0; i < bytes.length; i += chunk)
      bin += String.fromCharCode.apply(null, bytes.subarray(i, i + chunk));
    return btoa(bin);
  }

  async function bakeToPackWav() {
    if (!sourceBuffer || !Studio.pack) {
      Studio.toast("Load an audio clip first!");
      return;
    }
    const msg = document.getElementById("audioBakeMsg");
    msg.textContent = "Baking 22050 Hz Mono 16-bit PCM WAV...";
    const p = getParams();
    const targetSr = 22050;
    const frameCount = Math.ceil(sourceBuffer.duration * targetSr);
    const offCtx = new OfflineAudioContext(1, frameCount, targetSr);
    const src = offCtx.createBufferSource();
    src.buffer = sourceBuffer;
    buildFilterChain(offCtx, src, p, false);
    src.start(0);
    const rendered = await offCtx.startRendering();
    const wavBytes = encodeWav16Mono(rendered);
    const b64 = uint8ToBase64(wavBytes);

    const clipRel = Studio.pack.manifest.nightDoorAudio?.clipPath || "audio/door_muffled.wav";
    const res = await Studio.hostCall("saveBakedWav", { relativePath: clipRel, base64: b64 });

    Studio.pack.manifest.nightDoorAudio = {
      ...(Studio.pack.manifest.nightDoorAudio || {}),
      enabled: document.getElementById("chkAudioEnabled").checked,
      playInsideRoomsAtNight: document.getElementById("chkAudioInside").checked,
      volume: parseFloat(document.getElementById("numAudioVol").value) || 0.42,
      minAliveGuestsInRoom: parseInt(document.getElementById("numAudioMinGuests").value, 10) || 1,
      clipPath: clipRel,
      lowpassHz: p.lowpass,
      echoMix: p.echo
    };
    Studio.markDirty();
    msg.textContent = `Baked ${res.relativePath} (${(res.sizeBytes / 1024).toFixed(1)} KB, 22050 Hz Mono PCM) — ready for Unity ARoomView.StartWhispering!`;
    Studio.toast("Baked muffled door WAV into pack!");
  }

  async function syncFromPack() {
    stopPlayback();
    const cfg = Studio.pack?.manifest?.nightDoorAudio;
    if (!cfg) return;
    document.getElementById("slLowpass").value = cfg.lowpassHz || 330;
    document.getElementById("slEcho").value = cfg.echoMix ?? 0.24;
    document.getElementById("chkAudioEnabled").checked = cfg.enabled !== false;
    document.getElementById("chkAudioInside").checked = cfg.playInsideRoomsAtNight !== false;
    document.getElementById("numAudioVol").value = cfg.volume ?? 0.42;
    document.getElementById("numAudioMinGuests").value = cfg.minAliveGuestsInRoom ?? 1;
    updateLabels();

    if (cfg.clipPath) {
      const r = await Studio.hostCall("readPackAudioBase64", { relativePath: cfg.clipPath });
      if (r.exists) await decodeBase64(r.base64, `${r.fileName} (pack WAV)`);
    }
  }

  window.addEventListener("DOMContentLoaded", () => {
    ["slLowpass", "slPoles", "slRes", "slEcho", "slGain", "slDoorDist"].forEach(id => {
      document.getElementById(id).addEventListener("input", updateLabels);
    });
    document.querySelectorAll(".preset-btn").forEach(btn => {
      btn.addEventListener("click", () => {
        document.querySelectorAll(".preset-btn").forEach(b => b.classList.remove("active"));
        btn.classList.add("active");
        const pr = PRESETS[btn.dataset.preset];
        if (!pr) return;
        document.getElementById("slLowpass").value = pr.lowpass;
        document.getElementById("slPoles").value = pr.poles;
        document.getElementById("slRes").value = pr.res;
        document.getElementById("slEcho").value = pr.echo;
        document.getElementById("slGain").value = pr.gain;
        updateLabels();
      });
    });

    document.getElementById("btnAudioLoadFile").addEventListener("click", async () => {
      const r = await Studio.hostCall("pickAudioSource");
      if (!r.cancelled) {
        await decodeBase64(r.base64, r.fileName);
        Studio.toast(`Loaded ${r.fileName} into Muffled Audio Lab!`);
      }
    });
    document.getElementById("btnAudioLoadPack").addEventListener("click", syncFromPack);
    document.getElementById("btnAudioGenDemo").addEventListener("click", generateDemoMurmur);
    document.getElementById("btnAudioPlay").addEventListener("click", playLoop);
    document.getElementById("btnAudioStop").addEventListener("click", stopPlayback);
    document.getElementById("btnAudioModeWet").addEventListener("click", () => {
      modeWet = true;
      document.getElementById("btnAudioModeWet").classList.add("btn-primary");
      document.getElementById("btnAudioModeDry").classList.remove("btn-primary");
      updateLabels();
    });
    document.getElementById("btnAudioModeDry").addEventListener("click", () => {
      modeWet = false;
      document.getElementById("btnAudioModeDry").classList.add("btn-primary");
      document.getElementById("btnAudioModeWet").classList.remove("btn-primary");
      updateLabels();
    });
    document.getElementById("btnAudioBake").addEventListener("click", bakeToPackWav);
    updateLabels();
  });

  return { syncFromPack };
})();
