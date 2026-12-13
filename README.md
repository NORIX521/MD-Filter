<div align="center">

<img src="assets/logo_dark.jpg" width="112" height="112" style="border-radius: 24px;" alt="MD Filter Logo" />

# MD Filter（毛豆滤镜小助手）

**零帧损硬件直通 Windows 游戏画质滤镜与屏幕准星工具**

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0078D6?style=flat-square&logo=windows)](#)
[![Version](https://img.shields.io/badge/Version-5.6-22C55E?style=flat-square)](https://github.com/NORIX521/MD-Filter/releases/latest)
[![Download](https://img.shields.io/badge/Download-MD%20Filter.exe-2E7CF6?style=flat-square)](https://github.com/NORIX521/MD-Filter/releases/latest)
[![Zero FPS Loss](https://img.shields.io/badge/FPS%20Loss-0%25%20Hardware%20LUT-111113?style=flat-square)](#)
[![Anti-Cheat Safe](https://img.shields.io/badge/Anti--Cheat-Zero%20Injection-111113?style=flat-square)](#)
[![License](https://img.shields.io/badge/License-MIT-71717A?style=flat-square)](LICENSE)

</div>

---

## 项目简介

**MD Filter** 是一款专为 FPS / 3A 游戏玩家打造的轻量级原生 Windows 桌面画质增强工具。

不同于传统依赖 Hook 游戏渲染管线、DLL 注入或全屏滤镜叠层的软件，MD Filter 直接通过显卡驱动硬件通道（**NVIDIA NVAPI Digital Vibrance** / **AMD ADL**）与显示输出端 **3×256 硬件 Gamma LUT** 实时工作：

- **真正 0 FPS 帧数损耗**：不破坏 Windows DirectFlip / MPO 硬件合成通道，高帧率竞技游戏中完全不掉帧。
- **反作弊安全**：零进程注入、零内存读写、零 Hook，兼容主流竞技游戏反作弊系统。
- **相机 RAW 级分区调色曲线**：独立解耦的高光滚降（防雪地/天空过曝）、Toe 保护电影对比度、暗部提亮、S 曲线去灰、色温/色调与 RGB 三通道独立增益，彻底告别普通滤镜“提亮就发灰、加对比就死黑”的问题。

---

## 滤镜效果前后对比

以下案例均由 **MD Filter 真实硬件 LUT + 色彩矩阵引擎** 直接渲染（左侧为游戏原画，右侧为开启滤镜后的实时画面，**0 FPS 帧数损耗**）：

### 1. 推荐默认（作者精选 · 冷冽通透 / 控高光提暗部）
<p align="center">
  <img src="docs/compare-default.jpg" alt="原画 vs 推荐默认" width="96%" />
</p>

### 2. 极清通透（雪地 / 强光去雾 · 暗部不死黑）
<p align="center">
  <img src="docs/compare-ultraclear.jpg" alt="原画 vs 极清通透" width="96%" />
</p>

### 3. 鲜艳（高辨识度色彩增强 · 竞技索敌更直观）
<p align="center">
  <img src="docs/compare-vivid.jpg" alt="原画 vs 鲜艳" width="96%" />
</p>

---

## 界面预览

<p align="center">
  <img src="docs/preview-showcase.png" alt="MD Filter 深色碳黑效果演示界面" width="96%" />
</p>

<p align="center">
  <img src="docs/preview-light.png" alt="MD Filter 浅色极简设置界面" width="96%" />
</p>

---

## 核心特性

### 1. 硬件直通色彩引擎（零帧损）
- **独立显卡硬件数字振动**：自动识别 NVIDIA（`nvapi64.dll`）与 AMD（`atiadlxx.dll`）驱动接口调节硬件鲜艳度。
- **分区非破坏性 3×256 Gamma LUT**：支持亮度、对比度、鲜艳度、伽马、阴影、高光、通透度、黑点、色温、色调及 R/G/B 独立通道调节。
- **异步合并更新线程**：高刷拖动滑块零卡顿；退出程序自动还原线性 1.0 Gamma 与默认数字振动，不残留偏色。

### 2. 实时分屏效果演示 & 精细调参
- **交互式「原画 vs 滤镜」分屏对比**：实时运行真实滤镜算法渲染对比画面，支持 240Hz 弹簧阻尼拖动中轴分屏条，支持 4 套光影演示场景以及**一键截取当前游戏/桌面画面**实时调色。
- **中轴归零专业滑块**：所有双向参数默认归零点统一居中对齐在 `50%` 垂直中轴线上（带中点磁吸与双击重置）。
- **14 套内置精选方案 + 自动保存自定义预设**：默认内置作者精选「推荐默认」及「极清通透 / AI均衡 / 鲜艳 / 柔和 / 高亮 / 电影 / 明晰 / 防眩光 / 高饱和度 / 鲜明 / 白天 / 夜晚 / 默认还原」；自定义预设支持自动防抖保存、右键重命名、删除以及 **`MD4-` 分享码一键导入导出**，还支持导出 ReShade `.ini` 与 3D LUT `.cube`。

### 3. 游戏自动联动 & 零注入屏幕准星
- **自动进程联动**：切入绑定游戏自动切换对应滤镜，退出游戏自动还原默认色彩；支持双屏防闪「后台运行保持生效」模式。
- **自定义屏幕准星**：零注入透明置顶点击穿透，支持十字 / 圆点 / 十字加点 / T 形 / 圆环 5 种样式，自由调节颜色、大小、粗细、间距与不透明度。

### 4. 现代极简桌面体验
- **浅色 / 深色双主题 + 跟随 Windows 系统自动切换**，支持八方向自由缩放与最大化。
- **自适应高刷 VSync 按需驱动**：自动适配 60Hz / 144Hz / 240Hz / 300Hz 显示器刷新率，静止与最小化时自动休眠零占用。
- 支持开机静默自启、关闭最小化至右下角系统托盘、OSD 顶部轻量提示条，以及**「关于」页一键检查 GitHub 更新并应用内热替换重启**。

---

## 全局快捷键

| 快捷键 | 功能 |
| :--- | :--- |
| `Ctrl + F5` / `Ctrl + Alt + F` | 开启或暂停滤镜 |
| `Ctrl + Alt + R` | 一键还原默认色彩 |
| `Ctrl + Alt + X` | 开启或隐藏屏幕准星 |
| `Ctrl + Alt + 1 ~ 4` | 快速切换前 4 个常用预设 |

---

## 从源码构建

项目采用纯原生 C#（.NET Framework 4.x WinForms）编写，**无需安装 Visual Studio 或任何第三方 NuGet 包**，Windows 10 / 11 自带 `csc.exe` 即可一键编译为独立单文件可执行程序：

```powershell
git clone https://github.com/NORIX521/MD-Filter.git
cd MD-Filter
.\build.ps1
```

构建脚本会自动：
1. 从 `assets/` 生成多分辨率应用图标（`app.ico`）、透明抠图侧边栏图标及演示素材；
2. 内嵌图标、素材与本地阿里巴巴普惠体 3.0 字体（若已安装）并编译为 `MD Filter.exe`；
3. 自动部署至 `%LOCALAPPDATA%\MDFilter\MD Filter.exe` 并在桌面创建快捷方式。

---

## 目录结构

```text
MD-Filter/
├── assets/                 # 图标、头像与实机演示源图
├── docs/                   # README 预览截图
├── AssemblyInfo.cs         # 程序集元数据与版本号
├── DarkSlider.cs           # 中轴居中自绘防闪烁滑块
├── FilterEngine.cs         # NVAPI / ADL + 3x256 硬件 Gamma LUT 引擎
├── FilterPreset.cs         # 预设管理、配置持久化、MD4 分享码与 LUT 导出
├── FilterPreviewPanel.cs   # 硬件配置检测与实时分屏对比画布
├── LiquidControls.cs       # 极简双主题 UI 控件库与按需 VSync 驱动
├── MainForm.cs             # 主窗体与侧边栏响应式布局
├── OverlayWindows.cs       # 点击穿透屏幕准星、OSD 提示与游戏进程监听
├── UpdateManager.cs        # GitHub Releases 自动检查更新、进度下载与热替换引擎
├── Program.cs              # 程序入口与单实例保护
├── GenerateAssets.ps1      # 图标与抠图资源生成脚本
├── build.ps1               # 一键原生编译与部署脚本
└── LICENSE                 # MIT 开源协议
```

---

## 更新日志

查看完整版本变更记录：[CHANGELOG.md](CHANGELOG.md)

---

## 作者与联系

- **Author**：Maodu
- **QQ**：`554330073`

如果这个项目对你的游戏体验有帮助，欢迎点一个 ⭐ **Star** 支持！
