<div align="center">

<img src=".github/assets/banner.png" alt="Navi E" width="880">

<br>

**汕头大学东海岸校区 E 栋（1F–8F）2.5D 室内导航应用，支持网页即开即用与 Android 离线运行**

[在线体验](https://navi-e.stu-nav.workers.dev/) · [下载 APK](https://github.com/zxtbjp258/STU-Building-E-Navigation/releases) · [核心特性](#核心特性) · [操作指南](#操作指南) · [技术架构](#技术架构) · [本地构建](#本地构建)

[![Release](https://img.shields.io/badge/release-v1.0.0-2563eb?style=flat)](https://github.com/zxtbjp258/STU-Building-E-Navigation/releases)
[![WebGL](https://img.shields.io/badge/web-Cloudflare%20Workers-0ea5e9?style=flat)](https://navi-e.stu-nav.workers.dev/)
[![Engine](https://img.shields.io/badge/Unity-6.3%20LTS-1e293b?style=flat)](https://unity.com/)
[![Core](https://img.shields.io/badge/core-C%2B%2B%20%C2%B7%20NavMesh-0d9488?style=flat)](#技术架构)
[![Platform](https://img.shields.io/badge/platform-WebGL%20%C2%B7%20Android%20ARM64-16a34a?style=flat)](#快速体验)
[![License](https://img.shields.io/badge/license-GPL--3.0-f97316?style=flat)](LICENSE)

</div>

<br>

**Navi E** 面向大学教学楼复杂多层结构，基于 **Unity 6**、**Unity NavMesh** 与 **C++ 路径核心** 构建，将东海岸校区 E 栋 1F–8F 全楼层 2.5D 建模、跨层楼梯/电梯联动与移动端/桌面端自适应交互整合在一个轻量应用内。

- **打开网页即用，也可纯离线安装。** WebGL 端采用 Brotli 压缩（总计约 7.8 MB）部署于 Cloudflare Workers，手机与电脑浏览器免安装直达；Android 端导出独立 ARM64 APK，全程离线寻路。
- **跨 1F–8F 全楼层联动寻路。** 通过 Off-Mesh Link 联通室内外楼梯与电梯井道，支持“不走楼梯 / 不走电梯”互斥无障碍偏好与逐段楼层跳转。
- **解析式 SDF 高清路径与智能标注。** 路线由单 Draw Call 解析式 SDF 着色器绘制（抗锯齿蓝带、流动箭头、起点水波脉冲环与高分终点图钉）；3 级缩放 LOD 按房间面积动态适配字号，防止溢出与叠字。
- **原生级桌面与移动端双套界面。** 基于 Unity UI Toolkit，横屏桌面端使用极简悬浮卡片，竖屏移动端自动切换为底部抽屉（Bottom Sheet）、横向 `1F–8F` 楼层条与防误触纯缩放双指手势。

> 提示：Android 端 APK 与最新 WebGL 构建均由同一套 Unity 工程一键导出，详见 [Releases](https://github.com/zxtbjp258/STU-Building-E-Navigation/releases) 或直接访问 [在线网页版](https://navi-e.stu-nav.workers.dev/)。

## 快速体验

- **网页版（免安装，iOS / Android / PC 通用）**：直接打开 [https://navi-e.stu-nav.workers.dev/](https://navi-e.stu-nav.workers.dev/)
- **Android 安装包（纯离线，Android 8.0+ ARM64）**：前往 [GitHub Releases](https://github.com/zxtbjp258/STU-Building-E-Navigation/releases) 下载最新 `NaviE-v*.apk`

## 核心特性

| 模块 | 实现细节 |
| --- | --- |
| **楼层建模与寻路** | `1F–8F` 全楼层统一 `1 Unity 单位 = 1 米` 标定，Unity NavMesh + Off-Mesh Link 跨层联通，C++ 原生插件（`navcore.dll` / `libnavcore.so`）负责路径简化，WebGL 端自动启用托管回退 |
| **导航视觉系统** | 单 Draw Call 解析式 SDF 路径带（`NavRouteRibbon.shader`）、拐角圆角与流动方向箭头、起点双层水波脉冲环（`NavMarkerPin.shader`）、终点高分图钉及房号避让 |
| **标注密度控制** | 3 级缩放 LOD + 按房间几何面积优先筛选 + 平行四边形投影边界动态缩字，低缩放仅展示关键房间与卫生间图标 |
| **跨平台 UI** | Unity UI Toolkit（`UIDocument` + USS），支持中英文一键切换、2.5D / 2D 视角切换、路径动态行进演示（`1× / 1.5× / 2×`） |

## 操作指南

### 移动端（Android / 竖屏浏览器）

- **单指拖动**：平移地图
- **双指捏合 / 展开**：纯缩放与中心平移（已禁用双指旋转，避免缩放误触）
- **轻点地图或房号**：设为目的地并规划路线
- **长按地面（0.45 秒）**：设为出发地（起点）
- **右上角指南针**：在正北（`0°`）与 2.5D 初始偏移角（`-28°`）之间一键切换

### 桌面端（Windows / 横屏浏览器）

- **左键单击**：选择目的地；**左键拖动**：2.5D 旋转视角
- **中键拖动 / 滚轮**：平移与缩放地图
- **右键单击**：设置出发地（起点）

## 技术架构

```text
.
├── .github/assets/        # README 展示素材
├── Assets/
│   ├── Branding/          # 应用图标（1024×1024）与 WebGL Favicon
│   ├── Plugins/           # C++ 原生库（Windows x86_64 / Android arm64-v8a）
│   ├── Resources/         # 1F–8F 房间元数据表、自定义 SDF Shader、UI 样式与内置字体子集
│   ├── Scenes/            # 主场景 Floor12345678.unity 及烘焙 NavMesh
│   └── Scripts/Nav/       # 导航控制器、UI 覆盖层、SDF 路径渲染与跨平台打包工具
├── Native/                # C++ 路径核心源码与 CMakeLists.txt
├── Packages/              # Unity 包依赖配置
└── ProjectSettings/       # Unity 工程配置
```

## 本地构建

1. 使用 **Unity 6.3 LTS (`6000.3.28f1`)** 打开项目根目录。
2. 打开主场景 `Assets/Scenes/Floor12345678.unity` 并点击 **Play** 即可运行。
3. 顶部菜单栏 `Nav/` 提供一键构建入口：
   - `Nav → Build WebGL Site`：导出 Brotli 压缩 WebGL 站点至 `Builds/WebGL/`
   - `Nav → Build Android APK`：导出 ARM64 APK（含全规格 Legacy / Round / Adaptive 图标）至 `Builds/Navi E.apk`
   - `Nav → Build Windows Preview`：导出 Windows 桌面预览版至 `Builds/WinPreview/`

## 许可证

- 本项目源码采用 [GNU General Public License v3.0](LICENSE) 协议开源。
- 内置字体子集 `Assets/Resources/UI/NavWebFont.ttf` 提取自 Google **Noto Sans SC**（思源黑体），遵循 **SIL Open Font License 1.1** 协议。
