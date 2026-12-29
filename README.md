<div align="center">

<img src=".github/assets/banner.png" alt="Navi E" width="880">

<br>

汕头大学东海岸校区 E 栋（1F–8F）2.5D 室内导航应用，支持 WebGL 网页端与 Android 离线运行。

[在线体验](https://zxtbjp258.github.io/STU-Building-E-Navigation/) · [下载 APK](https://github.com/zxtbjp258/STU-Building-E-Navigation/releases) · [核心特性](#核心特性) · [操作指南](#操作指南) · [技术架构](#技术架构) · [本地构建](#本地构建)

简体中文 · [English](README_EN.md)

[![Release](https://img.shields.io/badge/release-v1.0.0-2563eb?style=flat)](https://github.com/zxtbjp258/STU-Building-E-Navigation/releases)
[![WebGL](https://img.shields.io/badge/web-GitHub%20Pages-0ea5e9?style=flat)](https://zxtbjp258.github.io/STU-Building-E-Navigation/)
[![Unity](https://img.shields.io/badge/Unity-6.3%20LTS-1e293b?style=flat)](https://unity.com/)
[![Platform](https://img.shields.io/badge/platform-WebGL%20%C2%B7%20Android%20ARM64-16a34a?style=flat)](#快速体验)
[![License](https://img.shields.io/badge/license-MIT-3b82f6?style=flat)](LICENSE)

</div>

<br>

**Navi E** 是针对汕头大学东海岸校区 E 栋教学楼（1F–8F）开发的 2.5D 室内导航应用，基于 **Unity 6**、**Unity NavMesh** 与 **C++ 路径核心** 构建，用于解决南北楼栋、连廊与室内外楼梯交错环境下的教室定位及跨层路线规划。

- **网页直达与离线安装并行。** WebGL 版本经 Brotli 压缩后约 7.2 MB，部署于 GitHub Pages，支持移动端与桌面端浏览器免安装访问；Android 版本为独立 ARM64 APK，全程离线寻路。
- **1F–8F 全楼层跨层寻路。** 通过 Off-Mesh Link 连接各层室内外楼梯与电梯井道，支持“不走楼梯 / 不走电梯”互斥偏好，并可点击路线节点直接跳转至对应楼层。
- **解析式 SDF 路线与分层标注。** 路线由单 Draw Call 解析式 SDF 着色器渲染，任意缩放下边缘保持锐利；房号结合 3 级缩放 LOD、房间边界投影与终点图钉避让，防止溢出与叠字。
- **桌面与移动端双布局适配。** 基于 Unity UI Toolkit 实现，横屏为侧边卡片布局，竖屏自动切换为底部抽屉（Bottom Sheet）与横向 `1F–8F` 楼层栏；移动端双指手势限定为纯缩放与平移，避免视角误转。

## 快速体验

- **网页版（免安装，iOS / Android / 桌面浏览器通用）**：[https://zxtbjp258.github.io/STU-Building-E-Navigation/](https://zxtbjp258.github.io/STU-Building-E-Navigation/)
- **Android 安装包（离线运行，Android 8.0+ ARM64）**：前往 [Releases](https://github.com/zxtbjp258/STU-Building-E-Navigation/releases) 下载最新 `NaviE-v*.apk`

## 核心特性

| 模块 | 实现说明 |
| --- | --- |
| **建模与寻路** | `1F–8F` 全楼层按 `1 Unity 单位 = 1 米` 标定，Unity NavMesh + Off-Mesh Link 负责跨层寻路，C++ 原生库（`navcore.dll` / `libnavcore.so`）负责路径简化，WebGL 端自动启用托管回退 |
| **路线与标记** | 单 Draw Call 解析式 SDF 路径带（`NavRouteRibbon.shader`），含拐角圆角与流动方向箭头；起点双层水波脉冲环（`NavMarkerPin.shader`）与终点图钉避让 |
| **地图标注** | 3 级缩放 LOD、按房间面积优先筛选与平行四边形投影边界缩字，低缩放层级仅保留关键房间与卫生间图标 |
| **界面与交互** | Unity UI Toolkit（`UIDocument` + USS），支持中英文切换、路线偏好（不走楼梯/不走电梯）、一键清除起终点与多倍速路径演示（`1× / 1.5× / 2.5× / 4×`） |

## 操作指南

### 移动端（Android / 竖屏浏览器）

- **单指拖动**：平移地图
- **双指捏合 / 展开**：纯缩放与中心平移（已禁用双指旋转，避免与缩放冲突）
- **轻点地图、房号或搜索结果**：首次点击设为起点，再次点击设为终点并规划路线
- **右上角指南针 / 齿轮菜单**：指南针在正北（`0°`）与 2.5D 默认偏移角（`-28°`）之间切换；齿轮内含中英文切换、橡皮擦（清除起终点）与操作指南

### 桌面端（Windows / 横屏浏览器）

- **左键单击**：选择目的地；**左键拖动**：2.5D 旋转视角
- **中键拖动 / 滚轮**：平移与缩放地图
- **右键单击**：设置出发地

## 技术架构

```text
.
├── .github/assets/        # README 头图素材
├── Assets/
│   ├── Branding/          # 应用图标（1024×1024）与 WebGL Favicon
│   ├── Plugins/           # C++ 原生库（Windows x86_64 / Android arm64-v8a）
│   ├── Resources/         # 1F–8F 房间元数据表、自定义 SDF Shader、UI 样式与内置字体子集
│   ├── Scenes/            # 主场景 Floor12345678.unity 及烘焙 NavMesh
│   └── Scripts/Nav/       # 导航控制器、UI 覆盖层、SDF 路径渲染与打包工具
├── Native/                # C++ 路径核心源码与 CMakeLists.txt
├── Packages/              # Unity 包依赖配置
└── ProjectSettings/       # Unity 工程配置
```

## 本地构建

1. 使用 **Unity 6.3 LTS (`6000.3.28f1`)** 打开项目根目录。
2. 打开主场景 `Assets/Scenes/Floor12345678.unity` 并点击 **Play** 即可运行。
3. 顶部菜单栏 `Nav/` 提供构建入口：
   - `Nav → Build WebGL Site`：导出 Brotli 压缩 WebGL 站点至 `Builds/WebGL/`
   - `Nav → Build Android APK`：导出 ARM64 APK（含 Legacy / Round / Adaptive 全规格图标）至 `Builds/Navi E.apk`
   - `Nav → Build Windows Preview`：导出 Windows 桌面预览版至 `Builds/WinPreview/`

## 许可证

- 项目源码采用 [MIT License](LICENSE) 协议开源。
- `Assets/Resources/UI/NavWebFont.ttf` 提取自 Google **Noto Sans SC**（思源黑体），遵循 **SIL Open Font License 1.1** 协议。
