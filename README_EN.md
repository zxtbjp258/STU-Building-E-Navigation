<div align="center">

<img src=".github/assets/banner.png" alt="Navi E" width="880">

<br>

2.5D indoor navigation for Building E (1F–8F), Shantou University East Campus — available via WebGL and offline Android APK.

[Live Demo](https://zxtbjp258.github.io/STU-Building-E-Navigation/) · [Download APK](https://github.com/zxtbjp258/STU-Building-E-Navigation/releases) · [Features](#features) · [Controls](#controls) · [Architecture](#architecture) · [Build](#build)

[简体中文](README.md) · English

[![Release](https://img.shields.io/badge/release-v1.0.0-2563eb?style=flat)](https://github.com/zxtbjp258/STU-Building-E-Navigation/releases)
[![WebGL](https://img.shields.io/badge/web-GitHub%20Pages-0ea5e9?style=flat)](https://zxtbjp258.github.io/STU-Building-E-Navigation/)
[![Unity](https://img.shields.io/badge/Unity-6.3%20LTS-1e293b?style=flat)](https://unity.com/)
[![Platform](https://img.shields.io/badge/platform-WebGL%20%C2%B7%20Android%20ARM64-16a34a?style=flat)](#quick-start)
[![License](https://img.shields.io/badge/license-MIT-3b82f6?style=flat)](LICENSE)

</div>

<br>

**Navi E** is a 2.5D indoor navigation application for Building E (1F–8F) at Shantou University East Campus, built with **Unity 6**, **Unity NavMesh**, and a **C++ native path core**. It provides room lookup and multi-floor routing across the South/North wings, connecting walkways, elevators, and indoor/outdoor staircases.

- **Web access and offline installation.** The Brotli-compressed WebGL build (~7.2 MB) is hosted on GitHub Pages for browser access without installation; the standalone Android ARM64 APK runs fully offline.
- **Full 1F–8F multi-floor routing.** Indoor stairs, outdoor stairs, and elevator shafts are linked via Off-Mesh Links, supporting mutually exclusive "No stairs / No elevators" preferences and direct floor jumping from route step pills.
- **Analytic SDF route rendering and adaptive labels.** Routes are rendered in a single draw call using an analytic SDF shader for sharp edges at any zoom level. Room labels combine 3-tier zoom LOD, projected bounding-box fitting, and destination pin avoidance to prevent overlap.
- **Responsive desktop and mobile layouts.** Built with Unity UI Toolkit, using a side floating panel in landscape and switching automatically to a bottom sheet and horizontal `1F–8F` floor bar in portrait. Mobile two-finger input is restricted to zoom and pan to prevent accidental rotation.

## Quick Start

- **Web (no install, iOS / Android / Desktop)**: [https://zxtbjp258.github.io/STU-Building-E-Navigation/](https://zxtbjp258.github.io/STU-Building-E-Navigation/)
- **Android APK (offline, Android 8.0+ ARM64)**: Download the latest `NaviE-v*.apk` from [Releases](https://github.com/zxtbjp258/STU-Building-E-Navigation/releases)

## Features

| Component | Implementation |
| --- | --- |
| **Geometry & Pathfinding** | All 8 floors calibrated at `1 Unity unit = 1 meter`; Unity NavMesh + Off-Mesh Links for multi-floor routing; native C++ library (`navcore.dll` / `libnavcore.so`) for path simplification with a managed fallback on WebGL |
| **Route & Markers** | Single-draw-call analytic SDF route ribbon (`NavRouteRibbon.shader`) with rounded corners and animated directional chevrons; dual-wave start pulse ring (`NavMarkerPin.shader`) and destination pin with label avoidance |
| **Map Labeling** | 3-tier zoom LOD, area-prioritized room thinning, and projected parallelogram text fitting; low zoom shows key rooms and restroom badges only |
| **UI & Interaction** | Unity UI Toolkit (`UIDocument` + USS) with Chinese/English switching, route preferences (avoid stairs/elevators), one-tap clear, and multi-speed route playback (`1× / 1.5× / 2.5× / 4×`) |

## Controls

### Mobile (Android / Portrait Browser)

- **1-finger drag**: Pan the map
- **2-finger pinch / spread**: Zoom and pan (two-finger rotation disabled to prevent pinch conflicts)
- **Tap map, room label, or search result**: First tap sets the start point; second tap sets the destination and computes the route
- **Top-right compass / gear menu**: Compass toggles between true North (`0°`) and the default 2.5D angle (`-28°`); gear menu holds language switch, eraser (clear endpoints), and controls help

### Desktop (Windows / Landscape Browser)

- **Left click**: Set destination; **Left drag**: Rotate camera in 2.5D
- **Middle drag / Scroll wheel**: Pan and zoom
- **Right click**: Set starting point

## Architecture

```text
.
├── .github/assets/        # README banner asset
├── Assets/
│   ├── Branding/          # App icon (1024×1024) and WebGL favicon
│   ├── Plugins/           # Native C++ libraries (Windows x86_64 / Android arm64-v8a)
│   ├── Resources/         # 1F–8F room tables, custom SDF shaders, UI stylesheets, and font subset
│   ├── Scenes/            # Main scene Floor12345678.unity with baked NavMesh
│   └── Scripts/Nav/       # Navigation controller, UI overlay, SDF visuals, and build scripts
├── Native/                # C++ path core source and CMakeLists.txt
├── Packages/              # Unity package manifest
└── ProjectSettings/       # Unity project settings
```

## Build

1. Open the repository root with **Unity 6.3 LTS (`6000.3.28f1`)**.
2. Open `Assets/Scenes/Floor12345678.unity` and click **Play**.
3. Build entries are available under the top `Nav/` menu:
   - `Nav → Build WebGL Site`: Export Brotli-compressed WebGL build to `Builds/WebGL/`
   - `Nav → Build Android APK`: Export ARM64 APK (with Legacy / Round / Adaptive icons) to `Builds/Navi E.apk`
   - `Nav → Build Windows Preview`: Export Windows standalone preview to `Builds/WinPreview/`

## License

- Source code is licensed under the [MIT License](LICENSE).
- `Assets/Resources/UI/NavWebFont.ttf` is a subset of Google **Noto Sans SC**, licensed under the **SIL Open Font License 1.1**.
