# 多 AI / 团队协同开发指南（COLLABORATION.md）

欢迎协同开发 **《山海遗梦》（Project ShanHai）**——一款仿《英灵神殿》（Valheim）核心架构与设计哲学的中国风单机开放世界生存建造游戏。

为防止不同 AI / 开发者误改目录或破坏跨平台编译，请在开始任何修改前阅读本契约。

---

## 一、唯一权威目录规范（重要！）

| 路径 | 职责与说明 |
| :--- | :--- |
| **`My/`** | **唯一正式 Unity 6 工程**（Unity `6000.6.12f1`，Built-in 内置渲染管线，经典 Input 系统）。所有新脚本、Shader、Prefab 与场景必须落在 `My/Assets/` 下。 |
| **`My/Assets/Scripts/Core/`** | **纯 C# 核心引擎层（严禁引入 `UnityEngine` 命名空间！）**。严格遵循 **`.NET Standard 2.1` + `C# 9.0`** 语法规范，确保既可在 Unity 6 零报错编译，也能通过 `Tools/` 毫秒级回归测试。 |
| **`My/Assets/Scripts/UnityRuntime/`** | Unity 6 3D 运行时、流式区块池、物理交互与表现层。 |
| **`My/Assets/Shaders/`** | 原生 **Built-in 管线** CG/HLSL 着色器（Lo-Fi HD 青绿山水、古建/植被风场、东海波光水面）。注意不要误写依赖 URP 包的 `#include`。 |
| **`Tools/`** | 独立 `.NET 9` 自动化测试套件与 20km 世界地图可视化生成器（直接通过源码链接编译 `My/Assets/Scripts/Core/`）。 |
| **`docs/`** | 完整立项规格书（[GDD_山海遗梦_立项规格书.md](docs/GDD_山海遗梦_立项规格书.md)）、[Valheim_核心工程蓝图与山海复刻总规范.md](docs/Valheim_核心工程蓝图与山海复刻总规范.md)、[Valheim_实机打包架构对标升级方案.md](docs/Valheim_实机打包架构对标升级方案.md)、Valheim 深度技术复盘与 20km 地图预览。 |

> 注意：本地历史遗留的 `My project/` 与 `UnityProject/` 已被 `.gitignore` 忽略，请勿使用或重新提交。

---

## 二、每次提交前的强制验收标准

凡是修改了 `My/Assets/Scripts/Core/` 下的代码，提交前**必须**运行全量单元测试与地图生成验证（10/10 全绿）：

```powershell
# 1. 运行全量核心引擎单元测试与万级建筑承重性能基准
dotnet run --project Tools\ShanHai.Tests\ShanHai.Tests.csproj -c Release

# 2. 若修改了 WorldGenerator.cs，重新生成 20km 地图视觉校验
dotnet run --project Tools\ShanHai.WorldPreview\ShanHai.WorldPreview.csproj -c Release
```

---

## 三、当前进度与协同分工建议

* **M1（已完成 ✅）**：
  * 20km 确定性世界生成（`WorldGenerator`）、64m `65×65` 无缝区块流式加载（`ZoneManager` + `HeightmapChunk`）、20km 远景大地形（`DistantTerrainMesh`）；
  * `±8m` 地形增量位移与涂色（`TerrainDelta`）、万级构件 6ms 力学图解算（`WearNTearSolver`）、6.4KB 压缩增量存档（`EntityData` / `WorldSaveState`）；
  * 修复贴墙 Bug 的 17 射线庇护（`CoverSystem`）、轻量物理排烟（`SmokePuff`）、多米诺倒树（`TreeBase`/`TreeLog`）；
  * Built-in Lo-Fi HD 三平面地形/古建/水面 Shader 与一键试玩启动器（`BootstrapDemoScene`）。

* **M2（已完成核心实现与 Unity 6 实机编译验收 ✅，位于 `feat/m2-survival-building`）**：
  * 核心测试 **14/14 全部通过**，Unity 6 (`6000.6.12f1`) 无头全量编译 **0 Error / 0 Warning**，全部资产标准 `.meta` 已提交锁定 GUID；
  * 已交付：精卫归巢驿低模 `Jingwei.fbx` 与修缮剧情/家仓/静养、中式模块化建造（`BuildingSystem` + 接入 `WearNTearSolver` 承重着色与坍塌）、背包负重与工作台制作。

* **下一阶段协同目标（氛围质变 + M3 🚧）**：请优先阅读 [docs/Valheim_实机打包架构对标升级方案.md](docs/Valheim_实机打包架构对标升级方案.md)，建议按模块并行推进：
  1. **Lo-Fi HD 氛围四件套与引擎调优**：开启 Incremental GC (3ms) + Graphics Jobs；原创后处理（SSAO 消漂浮感 + Bloom 灯火晕光 + 按 6 大生态平滑切换 ACES 色调）+ 丁达尔晨光柱（SunShafts）+ 江南烟雨 `_RainWetness` 湿润表面高光 + 建筑静态合批。
  2. **M3 桃源完整闭环**：三槽中式膳食 UI、体力/0.25s 弹反战斗与受击失衡、多派系野生/山精 AI、T1 妖王（赤角山君）Boss 战。

---

## 四、代码与分支约定

1. **分支规范**：功能开发请从 `main` 切出独立分支（如 `feat/m2-building-snap`、`feat/m2-inventory`、`art/cn-modular-meshes`），测试通过后再合并回 `main`。
2. **注释语言**：函数文档注释与关键逻辑注释统一使用简体中文；C# 标识符与语法保持标准英文。
3. **Meta 文件规范**：在 Unity 外新增 `.cs` / `.shader` 文件若无需场景直接引用可交由 Unity 自动生成 `.meta`；若被 `.unity` 场景引用，务必同步提交对应 `.meta` 文件防止 Missing Script。
