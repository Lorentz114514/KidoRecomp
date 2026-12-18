# KidoRecomp

**English** | [简体中文](README.zh-CN.md)

[![CI & Release](https://github.com/Lorentz114514/KidoRecomp/actions/workflows/ci-release.yml/badge.svg)](https://github.com/Lorentz114514/KidoRecomp/actions/workflows/ci-release.yml)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6)](https://github.com/Lorentz114514/KidoRecomp)
[![Graphics](https://img.shields.io/badge/Graphics-Direct3D%2011%20%2F%20Vulkan%20%28DXVK%29-107C10)](https://github.com/Lorentz114514/KidoRecomp)
[![RecompLauncher](https://img.shields.io/badge/RecompLauncher-Format%201-8A2BE2)](https://recomplauncher.com)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

<a href="https://recomplauncher.com"><picture><source media="(prefers-color-scheme: dark)" srcset="https://recomplauncher.com/assets/press/launcher/badge-light.svg"><img alt="Get it on RecompLauncher" src="https://recomplauncher.com/assets/press/launcher/badge-dark.svg" height="48"></picture></a>

**`KidoRecomp`** is a clean-room, [RecompLauncher](https://recomplauncher.com)-compliant asset-recompilation pipeline and native Windows x64 runtime port for the PlayStation 4 exclusive side-scrolling hack-and-slash action game **《KIDO: Ride ON Time》** (*CUSA05942*, V1.01 Asia Multi-Language Edition).

> [!IMPORTANT]
> **Bring Your Own Game (BYOG) & Legal Notice:**
> This repository contains **zero** copyrighted game assets, scripts, textures, models, audio banks, or proprietary Unity/Sony binaries. To build and play, you must provide your own legally dumped PlayStation 4 package (`CUSA05942` V1.01) or extracted `CUSA05942` directory. This project is not affiliated with or endorsed by LINE Games Corporation, NextFloor, or Sony Interactive Entertainment.

---

## Highlights

- **1-Click RecompLauncher Integration (`recomplauncher.json`, Format 1)**
  - Implements structured `progress <0..1> <step>` reporting, Title ID & CRC32 dump verification, standardized exit codes (`0`, `10`, `11`, `12`), portable `{data}/saves` & `{data}/settings.ini` management, Big Picture fullscreen detection, and Win32 Job Object child-process lifecycle management.
- **Direct PS4 `.pkg` / PFS Decryption & Extraction**
  - Mounts outer and inner compressed PFSC images directly from your `CUSA05942` `.pkg` in memory via MIT-licensed `LibOrbisPkg` (patched for `.NET 8` `DeflateStream.ReadExactly` semantics) — no external unpacking tools required.
- **Native Direct3D 11 Shader Recompilation (`D3D11ShaderCompiler`)**
  - Automatically compiles PS4 PSSL-stripped shaders into native Windows **Direct3D 11 (`vs_4_0` / `ps_4_0` DXBC)** via system `d3dcompiler_47.dll` and packs Unity `2017.4.17f1` (`201708220`) LZ4 `ShaderSubProgram` blobs across all 34 serialized `.assets` and `level*` containers — preserving character cel-shading + rim light + combat hit-flash (`_OverlayColor` / `_OverlayDensity`), RGBM baked stage lightmaps, UI stencil/rect clipping, skyboxes, and particle effects.
- **AMD GPU Compatibility (`Display/Renderer` — DXVK / Vulkan)**
  - Supports switching between **Auto** (native D3D11 on NVIDIA/Intel, on-demand SHA-256-verified **DXVK 3.2.1** Vulkan translation on AMD GPUs), **Direct3D 11**, and **Vulkan (DXVK)** directly in RecompLauncher settings or `{data}/settings.ini` — automatically bypassing the AMD Adrenalin `amdxx64.dll` DX11 driver crash without re-running Set Up.
- **Clean-Room `.NET 3.5` PS4 Runtime Shims & CIL Patching**
  - **`SonyPS4SavedGames.dll`**: Atomic local save persistence in `{data}/saves/KidoSaveData.sav` with `.bak` backup rotation and first-boot `TrophyValidate` deadlock prevention.
  - **`SonyNP.dll`**: Local PSN trophy unlocking (`0..11`) persisted to `{data}/saves/trophies.json`.
  - **`KidoRecomp.Runtime.dll` + `Mono.Cecil`**: Seamless hot-switching between **Keyboard + Mouse** and **Xbox / PlayStation / Nintendo Switch Controllers** with real-time dynamic UI button prompt icons (reflecting custom `settings.ini` keybindings and optional Confirm/Cancel layout swap), DualShock 4 heavy/light motor rumble translation to XInput vibration, `720p` to `4K` (`3840x2160`) rendering, `60` / `120` / `Unlimited` FPS caps, `F10` live prompt-style toggle, `F11` / `Alt+Enter` borderless fullscreen toggle, `F12` lossless screenshot capture, and a clean Win32 teardown bypass for the legacy Unity 2017.4 D3D11 exit crash on Windows 11 24H2.

---

## Supported Game Dump

| Edition | Title ID | Version | File Size (Bytes) | CRC32 | In-Game Languages |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Asia Merged FPKG** (`HP1422-CUSA05942_00-...-A0100-V0101.pkg`) | `CUSA05942` | `V1.01` | `688,586,752` | `91735170` | Traditional Chinese, Simplified Chinese, English, Japanese, Korean |

*(Unpacked `CUSA05942` folders containing `param.sfo` and `Media/` are also supported.)*

---

## Quick Start

### Option A: With RecompLauncher (Recommended)

1. Download `KidoRecomp-win-x64.zip` from [**Releases**](../../releases) (or add this repository in **RecompLauncher**).
2. On the **Set Up** screen, select your `CUSA05942` V1.01 `.pkg` file (or extracted directory).
3. Ensure the **Unity 2017.4.17f1 Windows Standalone Runtime** option is enabled (automatically downloads and caches the official Unity `2017.4.17f1` Windows x64 player runtime on first setup).
4. Click **Set Up**, wait ~20 seconds for asset recompilation to finish, and click **Play**!

### Option B: Standalone CLI (Without RecompLauncher)

1. Extract `KidoRecomp-win-x64.zip` to any folder.
2. Run one-time asset preparation in PowerShell or Command Prompt:
   ```powershell
   .\KidoRecomp.exe --prepare --game="C:\path\to\HP1422-CUSA05942_00-0000000000000000-A0100-V0101.pkg" --fetch-unity-runtime --accept-unity-license
   ```
3. Launch the game anytime by double-clicking **`KidoRecomp.exe`** or running:
   ```powershell
   .\KidoRecomp.exe
   ```

---

## Controls & Keybindings

Both **XInput Controllers** and **Keyboard + Mouse** work simultaneously with instant hot-switching. Custom keybindings, display resolution, FPS limit, V-Sync, and vibration can be edited in `{data}/settings.ini` (or directly in RecompLauncher's Settings UI).

| Action | Xbox / XInput Controller | Keyboard & Mouse (Default) | `settings.ini` Key |
| :--- | :--- | :--- | :--- |
| **Move** | Left Stick / D-Pad | `W` `A` `S` `D` or `Arrow Keys` | — |
| **Normal Attack / Menu Confirm** | `A` | `Left Click (Mouse0)` / `J` (`Enter` / `Space` in menus) | `Key/Attack` |
| **Skill 1** | `X` | `1` / `U` | `Key/Skill1` |
| **Skill 2** | `Y` | `2` / `I` | `Key/Skill2` |
| **Skill 3 / Menu Back** | `B` | `3` / `O` (`Esc` / `Backspace` in menus) | `Key/Skill3` |
| **Skill 4** | `LB` | `4` / `K` | `Key/Skill4` |
| **Dash / Evade** | `RB` | `Space` / `L` / `Left Shift` | `Key/Dash` |
| **Switch Hammer / Axe** | `LT` | `Q` | `Key/Weapon1` |
| **Switch Gun / Axe** | `RT` | `E` | `Key/Weapon2` |
| **Pause Menu / Skip Cutscene** | `Start` | `Esc` / `Tab` (`Enter` / `Space` / `Esc` during cutscenes) | — |
| **Menu Sub-Action (Equip / Delete Save)** | `Y` | `F` / `Delete` | — |
| **Cycle Button Prompt Style** | — | `F10` (`Auto` -> `KBM` -> `Xbox` -> `PS` -> `Switch`) | `Input/Prompts` |
| **In-Game Trainer Overlay** | — | `F1` or `Insert` (`F2`–`F9` direct cheat hotkeys) | `Trainer/Enabled` |
| **Toggle Borderless Fullscreen** | — | `F11` or `Alt + Enter` | `Display/Fullscreen` |
| **Lossless Screenshot** | — | `F12` (saved to `{data}/logs/screenshots/`) | — |

---

## Repository Layout & Building from Source

```text
KidoRecomp/
├── .github/workflows/          # CI build & automated v* tag Release packaging
├── assets/classdata.tpk        # Open-source UABEA Unity type database (MIT)
├── external/LibOrbisPkg/       # PS4 PKG / PFSC reader library upgraded for .NET 8 (MIT)
├── src/
│   ├── KidoRecomp/             # Main CLI (--prepare pipeline, D3D11 compiler, CIL patcher, launcher)
│   └── Shims/
│       ├── UnityEngine.Stubs/  # Compile-only .NET 3.5 API surface stubs
│       ├── SonyPS4SavedGames/  # Clean-room PS4 SaveData -> local atomic .sav shim
│       ├── SonyNP/             # Clean-room PSN Trophy -> local JSON shim
│       └── KidoRecomp.Runtime/ # PS4Input/Utility shim, XInput P/Invoke, hybrid KBM + display runtime
├── recomplauncher.json         # RecompLauncher Format 1 manifest
└── KidoRecomp.sln
```

### Prerequisites
- Windows 10 / 11 x64
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Build Self-Contained Release
```powershell
dotnet publish src/KidoRecomp/KidoRecomp.csproj -c Release -r win-x64 --self-contained true -o dist
```

---

## Credits & License

Licensed under the [**MIT License**](LICENSE).

- [**LibOrbisPkg**](https://github.com/maxton/LibOrbisPkg) by Maxton (MIT) — PS4 `.pkg` and PFS filesystem parsing.
- [**AssetsTools.NET**](https://github.com/nesrak1/AssetsTools.NET) by nesrak1 (MIT) — Unity serialized asset manipulation and UABEA `classdata.tpk`.
- [**Mono.Cecil**](https://github.com/jbevain/cecil) by Jb Evain (MIT) — `.NET` CIL assembly inspection and instrumentation.
- [**DXVK**](https://github.com/doitsujin/dxvk) (zlib/libpng) — Optional on-demand Direct3D 11 to Vulkan translation layer used for AMD GPU compatibility.
- [**RecompLauncher**](https://recomplauncher.com) — Universal specification and launcher ecosystem for BYOG game recompilations and ports.
