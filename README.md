<p align="center">
  <img src="docs/images/banner.png" alt="NINAH Scenario Studio & Runtime Engine Banner" width="100%" />
</p>

# NINAH Scenario Studio & Engine

<p align="center">
  <strong>Open-source, data-driven Scenario Engine (MelonLoader) + Standalone Visual Creator Studio (<code>.exe</code>) for <em>No, I'm not a Human</em></strong>
</p>

<p align="center">
  <img alt="License: MIT" src="https://img.shields.io/badge/License-MIT-57fcef.svg" />
  <img alt="Platform: Windows x64" src="https://img.shields.io/badge/Platform-Windows%20x64-1e3536.svg" />
  <img alt="Runtime: .NET 6 / Unity 6 IL2CPP" src="https://img.shields.io/badge/Mod%20Loader-MelonLoader%200.7%2B%20IL2CPP-2b8a85.svg" />
  <img alt="Author: mrt" src="https://img.shields.io/badge/Author-mrt-0d1617.svg" />
  <a href="https://buymeacoffee.com/mertthunder"><img alt="Buy Me a Coffee" src="https://img.shields.io/badge/Buy%20Me%20a%20Coffee-mertthunder-FFDD00?logo=buy-me-a-coffee&logoColor=000000" /></a>
</p>

Create single-guest or multi-guest ($2^N$ Human/Visitor combination) custom scenarios for ***No, I'm not a Human*** **without writing C#**—and run them using **100% native in-game systems** (zero custom HUD overlays).

Repository: [github.com/mertthunder/NINAH-Scenario-Studio](https://github.com/mertthunder/NINAH-Scenario-Studio)

---

## Studio Screenshots

### 1. Visual Pathway Graph & Live Combination Highlighter
Dim inactive paths and illuminate active branches in real time across any Human/Visitor combination and tension level:

<p align="center">
  <img src="docs/images/studio-pathways.png" alt="Pathways Graph Editor with Visitor Combo Highlighter" width="100%" />
</p>

### 2. Live Muffled Night Door Audio Lab
Preview any `.mp3`/`.wav`/`.ogg` behind a thick wooden door with real-time low-pass, room echo, and walking distance falloff, then bake directly to a Unity-ready `22050 Hz` Mono 16-bit PCM `.wav`:

<p align="center">
  <img src="docs/images/studio-audio-lab.png" alt="Muffled Night Door Audio Lab" width="100%" />
</p>

### 3. Live Playtest Simulator & Dynamic Pack Languages
Step through branching door/room encounters inside the Studio, and add any of the 18 official game locales—or any custom language code—on demand:

| Live Playtest Simulator | Dynamic Pack Languages Manager |
| :---: | :---: |
| <img src="docs/images/studio-playtest.png" alt="Live Playtest Simulator" width="100%" /> | <img src="docs/images/studio-languages.png" alt="Pack Languages Manager" width="100%" /> |

---

## Features

### Visual Desktop Creator (`NINAH-Scenario-Studio.exe`)
- **Interactive Pathway Graph Editor** — Build branching front-door & per-character room dialogues (`dialogue`, `choice`, `condition`, `inspect_menu`, `inspect_sign`, `shotgun`, `admit`, `end`) with drag-and-drop cards, auto-layout, and a live **Combination & Tension Highlighter** that lights up active branches for any Human/Visitor permutation.
- **Muffled Night Door Audio Lab** — Import any `.mp3`, `.wav`, or `.ogg`, audition live **Raw vs. Behind Thick Wooden Door** DSP presets (*Thick Wooden Door*, *Whispering Behind Door*, *Thin Hallway Wall*, *Outside Porch*) with a **Walk Distance to Door (0–6 m)** spatial slider, and bake directly to a Unity-ready `22050 Hz` Mono 16-bit PCM `.wav` (no external `ffmpeg` required).
- **Real 1920×1080 In-Game Stage Placer** — Extracts the real room & front-door peephole backgrounds (`BigRoom`, `Office`, `Kitchen`, `Bathroom`, `Pantry`, `Bedroom`, `Door_porch`, `Door_peephole`) **directly from your own local `NoImNotAHuman_Data` install** at runtime into `%LocalAppData%\NINAHScenarioStudio\GameStages\` so you can drag and scale seated sprites right onto the actual furniture—with zero copyrighted game textures ever stored in this repository.
- **Dynamic User-Chosen Languages** — Creators decide which language(s) to include: pick from all **18 official game locales** (`en`, `tr`, `ru`, `de`, `es`, `es-ar`, `fr`, `it`, `ja`, `ko`, `pl`, `pt-br`, `pt-pt`, `uk`, `vi`, `ar`, `zh`, `zh-hant`) or add **any custom language code & name**.
- **Cast, $2^N$ Combinations & Visual Signs** — Configure 1–4 characters, custom spawn weights per Human/Visitor bitmask, vanilla male/female sign pools or custom sign close-up PNGs, and custom Visitor corpses.
- **Built-In Live Playtest Simulator & Validator** — Playtest front-door and room graphs over the real extracted stages, check broken links/missing assets with one click, export shareable `.ninahpack` archives, or install directly into your game's `Mods/ScenarioPacks/` folder.

### Generic Runtime Mod (`NINAH.ScenarioEngine.dll`)
- **Pure Native UI & Mechanics** — Drives the game's own `DialogView` (`LineView` + `OptionsListView`), `DialogSignsView` (real full-screen Teeth, animated Eyes, Hands, Armpits, Ears, and Aura Photo close-ups + SFX), `DayNightController.Act()` daily energy deduction, animated on-screen `Gun` (`LoadGun()`, `Shot()`, `HideGun()`), native `ARoomView` hover/click `UIButton`s, and native death rules (Human → Black Trash Bag, Visitor → gender-filtered or custom Corpse).
- **3D Spatial Night Door Whispers** — Feeds each pack's baked muffled `.wav` directly into `ARoomView.StartWhispering(...)` (`WhispersAudioSource`) so players hear muffled voices when approaching closed doors at night.
- **Auto-Matched Localization** — Reads Unity's `LocalizationSettings.SelectedLocale` and automatically selects the closest matching pack language (falling back cleanly to `defaultLanguage`).
- **Save / Load Persistence** — Persists active scenario states cleanly alongside game saves (`UserData/NINAH_ScenarioEngine_Save.json`).

---

## Architecture

```mermaid
flowchart LR
    subgraph Studio["NINAH-Scenario-Studio.exe"]
        S1["Pathway Graph + Combo Highlighter"]
        S2["Muffled Door Audio Lab (Web Audio DSP)"]
        S3["Real Stage Placer (Local Game Extractor)"]
        S4["Dynamic Languages + Cast & Signs"]
        S5["Validator / .ninahpack Exporter"]
        S1 & S2 & S3 & S4 --> S5
    end

    subgraph Pack["Portable Scenario Pack (JSON + Art + WAV)"]
        P1["pack.json"]
        P2["characters.json"]
        P3["pathways.json"]
        P4["art/ & audio/"]
    end

    subgraph Runtime["NINAH.ScenarioEngine.dll (MelonLoader)"]
        R1["PackRegistry (Mods/ScenarioPacks/*)"]
        R2["NativeDialogBridge + SignDataFactory"]
        R3["NativeRoomBridge + DoorWhisperBridge"]
        R4["EngineSaveStore"]
    end

    S5 --> Pack --> R1 --> R2 & R3 & R4
```

---

## Quick Start

### For Scenario Creators (No Coding Required)
1. Download or build `NINAH-Scenario-Studio.exe` (requires Windows x64 + WebView2 Runtime, preinstalled on Windows 10/11, and [.NET 6/8 Desktop Runtime](https://dotnet.microsoft.com/download)).
2. Launch **`NINAH-Scenario-Studio.exe`** — it automatically opens the included **Michael Scott (Regional Manager)** example pack (`examples/michael_scott_example/`).
3. If your game wasn't auto-detected, open **3. Room & Door Stage Placer** → click **Set Game Folder** to extract real 1920×1080 stages from your own *No, I'm not a Human* installation.
4. Click **+ Languages** in the top bar to add your preferred language(s), design pathways, bake muffled door audio, playtest, then click **Install to Game** or **Export `.ninahpack`**.

### For Players
1. Install **[MelonLoader v0.7+](https://github.com/LavaGang/MelonLoader)** into your *No, I'm not a Human* directory.
2. Place `NINAH.ScenarioEngine.dll` into `<GameDir>\Mods\`.
3. Drop any scenario pack folder into `<GameDir>\Mods\ScenarioPacks\<pack-id>\`.
4. Launch the game!

**Developer Hotkeys (In-Game):**
| Key | Action |
| :--- | :--- |
| `F9` | Re-arm default scenario pack for the very next front-door guest |
| `F10` | Cycle forced Human/Visitor bitmask combination (or weighted random) |
| `F7` | Toggle `Together` vs. `Split` room seating layout |
| `F8` | Hot-reload pack JSON, sprites, and muffled audio without restarting |

---

## Scenario Pack Format

Every scenario pack is a self-contained folder under `Mods/ScenarioPacks/<pack-id>/`:

```text
my_scenario_pack/
├── pack.json              # Metadata, languages, night trigger, rules, door framing, muffled audio config
├── characters.json        # 1–4 characters, 2^N combo weights, seat anchors, sign pools, reactions
├── pathways.json          # Visual node graphs ("door" + per-character room graphs)
├── art/
│   ├── door_main.png      # Single front-door peephole cutout (transparent PNG)
│   ├── sit_<id>.png       # Full-body seated indoor room sprite
│   ├── talk_<id>.png      # Warm indoor chest-up dialog portrait
│   ├── corpse_<id>.png    # Optional custom Visitor corpse sprite
│   └── signs/             # Optional custom sign close-up PNG overrides
└── audio/
    └── door_muffled.wav   # 22050 Hz Mono 16-bit PCM WAV baked in Muffled Audio Lab
```

JSON Schemas for autocomplete & validation live in [`schema/`](schema/).

### Supported Condition Expressions (`pathways.json`)
Shared identically between the C# runtime engine and Studio's live pathway highlighter:
- `isVisitor("id")`, `isHuman("id")`, `isAlive("id")`, `isDead("id")`, `isAdmitted("id")`, `wasShot("id")`
- `flag("name")`, `asked("topic")`, `allVisitors()`, `allHumans()`, `hasEnergy()`
- `tension >= 2`, `combo == 1`, `energy > 0`, `visitors >= 2`
- Boolean operators: `&&`, `||`, `!`, and parentheses `( ... )`

---

## Repository Structure

```text
NINAH-Scenario-Studio/
├── src/
│   ├── NINAH.ScenarioKit.Shared/   # Shared C# pack models, condition evaluator & pack validator
│   ├── NINAH.ScenarioEngine/       # Generic MelonLoader IL2CPP runtime mod (NINAH.ScenarioEngine.dll)
│   └── NINAH.ScenarioStudio/       # Windows desktop Studio app (NINAH-Scenario-Studio.exe)
├── schema/                         # JSON Schemas (pack, characters, pathways)
├── examples/
│   └── michael_scott_example/      # Complete single-character example pack (door, seated, portrait, corpse, audio)
├── GameDir.local.props.example     # Template for local game directory path (gitignored when copied)
├── LICENSE                         # MIT License
└── README.md
```

---

## Building From Source

### Prerequisites
- Windows 10/11 (x64)
- [.NET 6.0 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/6.0)
- A legally owned copy of ***No, I'm not a Human*** with MelonLoader `Il2CppAssemblies` generated (only required to build `NINAH.ScenarioEngine`; `NINAH.ScenarioStudio` builds standalone without game files!)

### Build Commands
```powershell
# 1. Configure your local game directory (never committed — gitignored)
Copy-Item GameDir.local.props.example GameDir.local.props
# Edit GameDir.local.props to point <GameDir> to your game install folder

# 2. Build the generic MelonLoader runtime mod (-> dist/NINAH.ScenarioEngine.dll)
dotnet build src\NINAH.ScenarioEngine\NINAH.ScenarioEngine.csproj -c Release

# 3. Publish the standalone desktop Studio (-> dist/NINAH-Scenario-Studio/NINAH-Scenario-Studio.exe)
dotnet publish src\NINAH.ScenarioStudio\NINAH.ScenarioStudio.csproj -c Release -r win-x64 --no-self-contained
```

---

## Support the Project

If **NINAH Scenario Studio** helped you build or play custom scenarios, consider buying me a coffee to support future updates and tools:

<p align="left">
  <a href="https://buymeacoffee.com/mertthunder">
    <img src="https://img.shields.io/badge/Buy%20Me%20a%20Coffee-Support%20mrt-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=000000" alt="Buy Me a Coffee — mertthunder" />
  </a>
</p>

---

## Disclaimer & License

- **No Game Assets Included:** This repository contains **zero** proprietary *No, I'm not a Human* assemblies, sprites, room textures, or audio files. The Studio extracts room backgrounds locally from the user's own installed copy solely for previewing placement.
- **Unofficial Community Tool:** *No, I'm not a Human* is created and owned by **Trioskaz**. This open-source modding kit is an independent fan project and is not affiliated with or endorsed by Trioskaz.
- Released under the **[MIT License](LICENSE)** — Copyright (c) 2026 **mrt**.
