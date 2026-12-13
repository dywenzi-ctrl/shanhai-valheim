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
| **`docs/`** | 完整立项规格书（[GDD_山海遗梦_立项规格书.md](docs/GDD_山海遗梦_立项规格书.md)）、Valheim 深度技术复盘与 20km 地图预览。 |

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

* **M2（下一步核心协同目标 🚧）**：建议按模块并行拆分，避免修改同一文件产生合并冲突：
  1. **建造操作与吸附模块**（`My/Assets/Scripts/UnityRuntime/Building/`）：建造锤模式、32 件中式古建构件定义、Snap Point 精准吸附预览、实时接入 `WearNTearSolver` 蓝/绿/黄/橙/红着色与崩塌掉落。
  2. **采集与背包库存模块**（`My/Assets/Scripts/Core/Inventory/` + `UnityRuntime/UI/`）：砍树/挖矿掉落拾取、物品栏与负重、首次拾取解锁配方提示、工作台制作与升级。
  3. **低模资产与程序化建模脚本**（`Tools/BlenderScripts/`）：Blender `bpy` Python 脚本按精确 `2.0m` 模数批量生成中式竹柱、木地台、墙体、格栅窗、微曲青瓦坡顶、独立飞檐翘角、青砖台基与石阶 `.fbx/.glb`。

* **M3（后续 ⬜）**：T1 桃源翠野完整循环（三槽中式膳食 UI、安居度静养 Buff、0.25s 弹反战斗控制器、多派系 AI 与赤角山君 Boss 战）。

---

## 四、代码与分支约定

1. **分支规范**：功能开发请从 `main` 切出独立分支（如 `feat/m2-building-snap`、`feat/m2-inventory`、`art/cn-modular-meshes`），测试通过后再合并回 `main`。
2. **注释语言**：函数文档注释与关键逻辑注释统一使用简体中文；C# 标识符与语法保持标准英文。
3. **Meta 文件规范**：在 Unity 外新增 `.cs` / `.shader` 文件若无需场景直接引用可交由 Unity 自动生成 `.meta`；若被 `.unity` 场景引用，务必同步提交对应 `.meta` 文件防止 Missing Script。
