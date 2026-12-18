# KidoRecomp

[English](README.md) | **简体中文**

[![CI & Release](https://github.com/Lorentz114514/KidoRecomp/actions/workflows/ci-release.yml/badge.svg)](https://github.com/Lorentz114514/KidoRecomp/actions/workflows/ci-release.yml)
[![Platform](https://img.shields.io/badge/平台-Windows%2010%2F11%20x64-0078D6)](https://github.com/Lorentz114514/KidoRecomp)
[![Graphics](https://img.shields.io/badge/图形接口-Direct3D%2011%20%2F%20Vulkan%20%28DXVK%29-107C10)](https://github.com/Lorentz114514/KidoRecomp)
[![RecompLauncher](https://img.shields.io/badge/RecompLauncher-Format%201-8A2BE2)](https://recomplauncher.com)
[![License: MIT](https://img.shields.io/badge/开源协议-MIT-yellow.svg)](LICENSE)

<a href="https://recomplauncher.com"><picture><source media="(prefers-color-scheme: dark)" srcset="https://recomplauncher.com/assets/press/launcher/badge-light.svg"><img alt="Get it on RecompLauncher" src="https://recomplauncher.com/assets/press/launcher/badge-dark.svg" height="48"></picture></a>

**`KidoRecomp`** 是专为 PlayStation 4 独占横版动作砍杀游戏 **《KIDO: Ride ON Time》**（港版/亚版多语言整合版 `CUSA05942` V1.01）打造的洁净室（Clean-Room）资产重编译管线与 Windows x64 原生运行移植工程，完整遵循 [RecompLauncher](https://recomplauncher.com) **Format 1** 规范。

> [!IMPORTANT]
> **自备正版游戏（BYOG）与合规声明：**
> 本仓库**不包含任何**受版权保护的游戏代码、剧本、贴图、3D 模型、音频库或闭源 Unity / Sony 运行时二进制文件。运行本工具需自备合法转储的 PS4 游戏包（`CUSA05942` V1.01 `.pkg` 或已解包目录）。本项目为独立技术兼容工程，与 LINE Games Corporation、NextFloor 及 Sony Interactive Entertainment 无任何关联。

---

## 核心特性

- **完整适配 RecompLauncher 规范（`recomplauncher.json` Format 1）**
  - 支持标准 `progress <0..1> <step>` 实时进度输出、Title ID 与 CRC32 镜像校验、标准退出状态码（`0` / `10` / `11` / `12`）、便携式 `{data}/saves` 存档与 `{data}/settings.ini` 配置管理、Big Picture 大屏全屏自动识别，以及基于 Windows Job Object 的子进程生命周期联动管理。
- **内置 PS4 `.pkg` / PFS 直读解密提取**
  - 基于 MIT 协议的 `LibOrbisPkg`（已升级至 `.NET 8` 并修复 PFSC `DeflateStream.ReadExactly` 解压截断问题），无需借助第三方解包软件即可直接从 `CUSA05942` `.pkg` 内存中挂载并提取双层加密 PFS 游戏资产。
- **原生 Direct3D 11 着色器重编译（`D3D11ShaderCompiler`）**
  - 调用 Windows 系统自带的 `d3dcompiler_47.dll`，将原本仅保留 PS4 PSSL 字节码的着色器重编译为原生 **Direct3D 11（`vs_4_0` / `ps_4_0` DXBC）**，并按 Unity `2017.4.17f1`（`201708220`）二进制结构封装 LZ4 `ShaderSubProgram` 数据块，完整修补全部 34 个 `.assets` 与 `level*` 序列化容器——还原主角卡通渲染、边缘光、受击闪白（`_OverlayColor` / `_OverlayDensity`）、场景 RGBM 烘焙光照贴图、UI 模板裁剪、天空盒及粒子特效。
- **AMD 显卡自动兼容（`Display/Renderer` — 内置 DXVK / Vulkan 支持）**
  - 支持在 RecompLauncher 设置或 `{data}/settings.ini` 中随时切换 **Auto（自动：N/I 卡走原生 D3D11，AMD 显卡自动按需拉取经 SHA-256 校验的开源 DXVK 3.2.1 走 Vulkan）**、**Direct3D 11** 与 **Vulkan (DXVK)**，自动绕开 AMD Adrenalin `amdxx64.dll` 驱动在 Unity 2017.4 下的 DX11 崩溃，切换无需重新解包。
- **洁净室 `.NET 3.5` PS4 平台运行垫片与 CIL 字节码补丁**
  - **`SonyPS4SavedGames.dll`**：将 PS4 存档接口映射为本地 `{data}/saves/KidoSaveData.sav` 原子写入（含 `.bak` 自动备份轮转），并消除首次无存档启动时的校验死锁。
  - **`SonyNP.dll`**：本地化接管 PSN 奖杯系统（`0..11`），解锁记录持久化保存至 `{data}/saves/trophies.json`。
  - **`KidoRecomp.Runtime.dll` + `Mono.Cecil`**：支持**键鼠 + 三大主流手柄（Xbox / PlayStation / Nintendo Switch）无缝热切换与实时动态按键提示图标**（自动通过 HID 硬件码识别手柄类型、动态读取 `settings.ini` 自定义改键生成键帽图标，并支持菜单确认/返回键习惯反转）、DualShock 4 双马达震动映射、`720p` 至 `4K`（`3840x2160`）分辨率渲染、`60` / `120` / `无限制` 帧率上限、`F10` 实时切换图标样式、`F11` / `Alt+Enter` 无边框全屏切换、`F12` 无损截图，以及针对 Windows 11 24H2 下旧版 Unity 2017.4 D3D11 退出崩溃的安全落盘退出修复。

---

## 支持的游戏镜像规格

| 版本说明 | Title ID | 补丁版本 | 文件大小（字节） | CRC32 | 游戏内支持语言 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **港版/亚版整合版 6.00 FPKG**（`HP1422-CUSA05942_00-...-A0100-V0101.pkg`） | `CUSA05942` | `V1.01` | `688,586,752` | `91735170` | 繁体中文、简体中文、英语、日语、韩语 |

*（同样支持已解包的包含 `param.sfo` 与 `Media/` 目录的 `CUSA05942` 文件夹。）*

---

## 快速上手

### 方式一：通过 RecompLauncher 启动（推荐）

1. 从 [**Releases**](../../releases) 下载最新版的 `KidoRecomp-win-x64.zip`（或在 **RecompLauncher** 中直接添加本仓库）。
2. 在 **Set Up（安装配置）** 页面选择您的 `CUSA05942` V1.01 `.pkg` 文件（或已解包目录）。
3. 确保勾选 **Unity 2017.4.17f1 Windows Standalone Runtime** 选项（首次构建时将自动从 Unity 官方源拉取并缓存 Windows x64 播放器运行时）。
4. 点击 **Set Up**，等待约 20 秒完成资产重编译与着色器编译，随后点击 **Play** 即可开始游玩！

### 方式二：独立命令行 / 双击运行（无需启动器）

1. 将 `KidoRecomp-win-x64.zip` 解压至任意目录。
2. 打开终端（PowerShell 或 CMD），执行一次性资产提取与重编译：
   ```powershell
   .\KidoRecomp.exe --prepare --game="C:\你的路径\HP1422-CUSA05942_00-0000000000000000-A0100-V0101.pkg" --fetch-unity-runtime --accept-unity-license
   ```
3. 构建完成后，此后随时直接双击 **`KidoRecomp.exe`** 或在终端运行即可直接进入游戏：
   ```powershell
   .\KidoRecomp.exe
   ```

---

## 操作键位说明

支持 **Xbox / XInput 手柄** 与 **键盘 + 鼠标** 同时在线与即时热切换。所有战斗按键、分辨率、帧率上限、垂直同步及手柄震动均可在 `{data}/settings.ini` 或 RecompLauncher 设置面板中自由调整。

| 游戏动作 / 功能 | Xbox / XInput 手柄 | 键盘 / 鼠标默认键位 | `settings.ini` 配置项 |
| :--- | :--- | :--- | :--- |
| **角色移动** | 左摇杆 / 十字键 | `W` `A` `S` `D` 或 `方向键` | — |
| **普通攻击 / 菜单确认** | `A` | `鼠标左键 (Mouse0)` / `J`（菜单内支持 `Enter` / `Space`） | `Key/Attack` |
| **技能 1** | `X` | `1` / `U` | `Key/Skill1` |
| **技能 2** | `Y` | `2` / `I` | `Key/Skill2` |
| **技能 3 / 菜单返回** | `B` | `3` / `O`（菜单返回为 `Esc` / `Backspace`） | `Key/Skill3` |
| **技能 4** | `LB` | `4` / `K` | `Key/Skill4` |
| **闪避冲刺** | `RB` | `Space` / `L` / `Left Shift` | `Key/Dash` |
| **切换重锤 / 战斧** | `LT` | `Q` | `Key/Weapon1` |
| **切换双枪 / 战斧** | `RT` | `E` | `Key/Weapon2` |
| **暂停菜单 / 跳过过场演出** | `Start` | `Esc` / `Tab`（过场出现跳过提示时按 `Enter` / `Space` / `Esc`） | — |
| **菜单附属操作（装备 / 删除存档）** | `Y` | `F` / `Delete` | — |
| **实时切换按键提示图标样式** | — | `F10`（循环 `自动` -> `键鼠` -> `Xbox` -> `PS` -> `Switch`） | `Input/Prompts` |
| **内置悬浮修改器菜单** | — | `F1` 或 `Insert`（支持 `F2`–`F9` 全局热键直接开关无敌/零CD/秒杀/金币等） | `Trainer/Enabled` |
| **窗口 / 无边框全屏切换** | — | `F11` 或 `Alt + Enter` | `Display/Fullscreen` |
| **无损实机截图** | — | `F12`（保存至 `{data}/logs/screenshots/`） | — |

---

## 工程目录结构与源码构建

```text
KidoRecomp/
├── .github/workflows/          # GitHub Actions 自动编译校验与 v* 标签自动发版工作流
├── assets/classdata.tpk        # UABEA 开源 Unity 类型序列化字典 (MIT)
├── external/LibOrbisPkg/       # 升级适配 .NET 8 的 PS4 PKG / PFSC 解包库 (MIT)
├── src/
│   ├── KidoRecomp/             # 主程序 (--prepare 管线、D3D11 编译器、CIL 补丁器、进程托管启动器)
│   └── Shims/
│       ├── UnityEngine.Stubs/  # 仅供编译期引用的 .NET 3.5 接口桩
│       ├── SonyPS4SavedGames/  # PS4 存档接口 -> 本地原子化 .sav 垫片
│       ├── SonyNP/             # PSN 奖杯接口 -> 本地 JSON 垫片
│       └── KidoRecomp.Runtime/ # PS4Input/Utility 垫片、XInput 轮询与震动、键鼠混合输入与显示控制
├── recomplauncher.json         # RecompLauncher Format 1 清单配置
└── KidoRecomp.sln
```

### 编译环境要求
- Windows 10 / 11 x64
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### 从源码发布独立运行包（无需目标机器安装 .NET 运行时）
```powershell
dotnet publish src/KidoRecomp/KidoRecomp.csproj -c Release -r win-x64 --self-contained true -o dist
```

---

## 致谢与开源协议

本项目基于 [**MIT License**](LICENSE) 开源发布。

- [**LibOrbisPkg**](https://github.com/maxton/LibOrbisPkg)（Maxton，MIT 协议）—— PS4 `.pkg` 容器与 PFS 文件系统解析。
- [**AssetsTools.NET**](https://github.com/nesrak1/AssetsTools.NET)（nesrak1，MIT 协议）—— Unity 序列化资产读写与 UABEA `classdata.tpk`。
- [**Mono.Cecil**](https://github.com/jbevain/cecil)（Jb Evain，MIT 协议）—— `.NET` CIL 字节码分析与重写。
- [**DXVK**](https://github.com/doitsujin/dxvk)（zlib/libpng 协议）—— 可选按需拉取的 Direct3D 11 转 Vulkan 兼容层，用于规避 AMD 显卡驱动 DX11 崩溃。
- [**RecompLauncher**](https://recomplauncher.com) —— 面向自备正版游戏（BYOG）重编译与原生移植项目的通用规范与启动器生态。
