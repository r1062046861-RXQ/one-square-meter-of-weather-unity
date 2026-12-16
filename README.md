# 一平方米的天气 · One Square Meter of Weather（Unity 6 开源源码与 Shader 套件）

> **【PICO Space Program 2026 参赛开源作品 · 沉浸内容创作赛道】**  
> 本仓库为高校学生团队（任玄奇、王熠）参赛作品《一平方米的天气》（`v1.0.3`）的**开源核心代码与 Mobile-VR 手绘纸艺 Shader 套件**（MIT License），配合 VibeLab 云打包发布仓一同开放，供 XR 开发者直接学习、复用与二次开发。

![主视觉海报](docs/media/02_poster_landscape_2560x1440.jpg)

---

## 🔗 关联仓库

- **VibeLab 云打包主发布仓（含预编译 Android Gradle 工程）**：https://github.com/r1062046861-RXQ/one-square-meter-of-weather-vibelab
- **本仓库（Unity 6 开源核心脚本 & 定制 URP Shader 仓）**：https://github.com/r1062046861-RXQ/one-square-meter-of-weather-unity

---

## 🧩 面向 XR 开发者的 5 大可复用开源模块

```text
Assets/WeatherTown/
├── Scripts/
│   ├── TonightLetterStoryController.cs     # 序幕 + 8 幕逐层展演叙事状态机与防逃跑可抓拖 VR 字幕板
│   ├── StageProgressiveRevealController.cs # 微缩建筑与街区分层弹跳展演动画控制器
│   ├── StageFrontConsoleController.cs      # 坐姿前缘古铜手摇轮（棘轮震动）+ 弹簧阻尼重锤三彩绳
│   ├── VRStandaloneController.cs           # 双尺度切换、防晕黑边移动、一键高度校准与 B/Y 独立调音悬浮菜单
│   ├── VRIntroSplashController.cs          # 双阶段近距大视野海报与纯图形符号手柄引导面板
│   ├── VRHandGestureRig.cs / VRPhysicsHand.cs # 5指16关节解耦曲率 + 按需单食指金线射线 + OpenXR 裸手仲裁
│   ├── VoiceOverController.cs / PuppetSpeechBubble.cs # AudioSource 起播回调级毫秒同步气泡与队列演播
│   ├── A01ShutterAndClockDialController.cs # 廊下麻绳百叶窗与 1:1 嵌装钟楼可抓取旋转机械表盘
│   ├── LivingTownEcosystemController.cs    # 绘本动物生态、橡皮筋胡克弹簧天顶悬丝挂件与防穿墙彩旗
│   ├── TownMiniGamesController.cs          # 5 项可插拔微缩纸艺沙盒小游戏框架
│   ├── WallZFightSanitizer.cs              # 零资产污染的运行时共面微退让 Z-fighting 根治器
│   └── ProceduralAudioSynth.cs             # 8 声道 3D 空间程序化拟音合成器
└── VR_URP/
    ├── Shaders/                            # 10 组 Mobile-VR 定制手绘纸艺 / 剧场舒适度 URP Shader
    └── Editor/
        ├── PicoVibeLabConfigurator.cs      # 一键配置 PICO Unity SDK 6.3.2 OpenXR 模式 + Target SDK 35
        └── V42VrUrpMigrator.cs             # 自动化 URP 管线迁移与跨端构建编排
```

### 快速二次开发切入点
1. **直接复用 10 组 Mobile-VR URP 纸艺与舒适度 Shader**（`Assets/WeatherTown/VR_URP/Shaders/`）：
   - `URP_DoubleSidedVelvet.shader`：移动端低开销双面红丝绒布料高光
   - `URP_WashiUmbrellaCanopy.shader` / `URP_PaperTranslucentDoubleSided.shader`：和纸背光透射与手绘油纸伞质感
   - `URP_PaperCutEdge.shader`：分层剪纸立体书边缘轮廓光
   - `URP_VRComfortVignette.shader`：中空圆环零中心过绘立体防晕黑边
   - `URP_TheatreGradientSky.shader`：3 层 `half` FBM 流动水彩夜空与星月
   - `URP_WorldUiOverlay.shader` / `URP_WorldUiTextOverlay.shader`：VR 空间内零深度穿透、超清晰直通 UI 叠加
2. **复用坐姿八音盒物理控制台**：将 `StageFrontConsoleController.cs` 挂到任意微缩沙盘底座，即刻获得高阻力手摇转盘与重锤拉绳交互。
3. **扩展新剧目或替换多语种配音**：基于 `VoiceOverController.TrySpeakSynced()` 起播回调接口与 `TonightAct` 状态机，可零侵入新增对话章节与气泡同步。
4. **一键接入 PICO Unity SDK 6.3.2 OpenXR**：参考 `PicoVibeLabConfigurator.cs` 与 `Packages/manifest.json`（已集成 `com.bytedance.pico.xr` 6.3.2），一键完成 `ENABLE_PICO_OPENXR_SDK`、全系 PICO 手柄 Profile、Target SDK 35 与 VibeLab Method B 导出前检查。
5. **扩展微缩沙盒小游戏**：参照 `TownMiniGamesController.cs` 的注册结构，可快速接入新的手势微互动玩法。

---

## 🛠️ 环境要求与运行方式

- **Unity**：`6000.3.6f1`（含 Android Build Support: SDK 35/36, NDK, OpenJDK）
- **核心依赖**（见 `Packages/manifest.json`）：
  - `com.bytedance.pico.xr` (`https://github.com/Pico-Developer/PICO-Unity-SDK.git?path=/XR#main`, v6.3.2)
  - `com.unity.render-pipelines.universal` (`17.3.0`)
  - `com.unity.xr.hands` (`1.10.0`) & Unity OpenXR + XR Interaction Toolkit
- **说明**：为遵循轻量开源原则与版权规范，本仓完整公开所有 C# 源代码、定制 URP Shader、包依赖清单与工程设置；完整可构建成品包工程请直接访问 [VibeLab 主发布仓](https://github.com/r1062046861-RXQ/one-square-meter-of-weather-vibelab)。

---

## 👥 团队与 AI 工具链说明

- **创作者**：任玄奇、王熠（高校学生团队）｜**联系邮箱**：`1062046861@qq.com`
- **AI 协同**：Antigravity / AI Coding Agent + Tripo 3D + Qwen3-TTS + Google Flow + `@picoxr/pico-cli`
- **开源与版权声明**：本仓仅公开 **C# 源代码、Editor 工具与定制 URP Shader** 并采用 [MIT License](LICENSE) 开源，**不包含**任何 `.unity` 场景、`.blend`/`.fbx` 3D 模型、`.mat` 材质、原始贴图或音频资产；作品全部**原创空间布局、打光设计、角色与建筑美术、材质贴图、配音配乐、剧情文本及 `docs/media/` 展示图标与海报均保留所有权利（All Rights Reserved）**，不适用 MIT 协议，未经作者书面许可严禁复用、二次分发或用于任何商业/非商业衍生用途。详见 [LICENSE](LICENSE)。
