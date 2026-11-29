# AGENTS.md — KidoRecomp Engineering & Compliance Rules

This repository implements **KidoRecomp**, a clean-room native Windows x64 port and asset-preparation pipeline for **KIDO: Ride ON Time** (`CUSA05942`, V1.01) built to the [RecompLauncher Developer Specification](https://github.com/elripalda/RecompLauncher/blob/main/docs/DEVELOPERS.md).

## 1. Non-Negotiable Legal & BYOG Rules (Ground Truth & Copyright)

1. **Zero Copyrighted Game Assets in Source or Releases:**
   - NEVER commit, copy, or bundle files from the player's PS4 `.pkg` or extracted `CUSA05942` dump into this repository or release archives (`.assets`, `.resS`, `.resource`, `level*`, `eboot.bin`, `.prx`, `.sprx`, original `Assembly-CSharp.dll`, icons, or textures).
   - NEVER commit proprietary Unity runtime binaries (`UnityPlayer.dll`, `WindowsPlayer.exe`, `mono.dll`, `unity default resources`, `unity_builtin_extra`) into git. They are fetched from Unity's official CDN (`05307cddbb71` / `2017.4.17f1`) into `{data}/cache` during `--prepare` after explicit license acceptance.
2. **Ground Truth Authority:**
   - The unmodified `HP1422-CUSA05942_00-0000000000000000-A0100-V0101.pkg` (`size = 688586752`, `crc32 = 91735170`) is the sole ground truth for data layouts, serialized `MonoBehaviour` field order (`ScriptLayoutHashes.txt`), and save format (`MyGameData` BinaryFormatter v3 stream).
   - Never alter serialized field layouts of game `MonoBehaviour` classes in `Assembly-CSharp.dll`. Use targeted `Mono.Cecil` IL patching during `--prepare` plus clean-room drop-in replacement assemblies (`SonyNP.dll`, `SonyPS4SavedGames.dll`, `KidoRecomp.Runtime.dll`).

## 2. RecompLauncher Integration Rules

1. **Single Shipped Entry Point (`KidoRecomp.exe`):**
   - Both `start.program` and `prepare.program` in `recomplauncher.json` invoke `KidoRecomp.exe`.
   - `KidoRecomp.exe --prepare` unpacks and converts the player's `.pkg` (or dumped `CUSA05942` directory), emits `progress <0..1> <message>` lines to stdout, and writes `{data}/build/build-stamp.json` only after all build artifacts succeed.
   - `KidoRecomp.exe` (without `--prepare`) launches the prepared build from `{data}/build`, attaches a Job Object, forwards display/controller settings, and waits for process exit so RecompLauncher accurately tracks playtime and backs up saves.
2. **Portable Data Containment (`{data}` / `RECOMPLAUNCHER_DATA`):**
   - All generated game files, saves, settings, caches, and logs MUST live inside `{data}` (`RECOMPLAUNCHER_DATA`, defaulting to `{install}/recompdata` when run standalone):
     - `{data}/build/` — assembled Windows x64 game directory
     - `{data}/saves/` — `KidoSaveData.sav` and `trophies.json`
     - `{data}/cache/` — cached official Unity `2017.4.17f1` runtime packages
     - `{data}/logs/` — `prepare.log`, `launcher.log`, and `unity_player.log`
     - `{data}/settings.ini` — human-readable INI settings file managed jointly by RecompLauncher and `KidoRecomp`
   - Never write saves or settings to the Windows Registry or outside `{data}` when `RECOMPLAUNCHER_DATA` or `--data` is provided.
3. **Controller-First & Big Picture Support:**
   - Honor `RECOMPLAUNCHER_MODE=bigpicture` (start fullscreen) and `RECOMPLAUNCHER_PAD` (`xbox` / `playstation`).
   - Both gamepad (XInput + Unity Joystick) and keyboard/mouse must work simultaneously from the title screen through gameplay and menus without requiring manual mode switches.
