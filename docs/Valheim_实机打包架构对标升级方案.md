# 《英灵神殿》实机打包架构洁净室剖析与《山海遗梦》对标升级方案

> **合规声明**：本文仅基于公开的磁盘文件结构、`boot.config` 引擎参数与程序集模块划分进行**洁净室（Clean-room）工程架构学习**，严禁提取、反编译或复用《英灵神殿》任何受版权保护的模型、贴图、音频或源码。以下全部升级方案均针对《山海遗梦》原创实现。

---

## 一、实机目录剖析挖出的 6 大一手工程真相

对最新版《英灵神殿》（总计 995 文件 / 4.23 GB）打包结构做架构级观察后，揭示了 5 人团队做到顶级体验的真实秘密：

| 观察维度 | 实测数据与模块 | 背后蕴含的架构哲学 |
| :--- | :--- | :--- |
| **1. 极致空场景** | 内置场景仅 **`level0`（1.4 KB）** | 几乎 0 静态预摆场景，全靠运行时程序化生成 + 动态按需加载，这正是小包体与高扩展性的根本。 |
| **2. 极致精炼的代码体量** | 核心代码 `assembly_valheim.dll` 仅 **2.5 MB**，`assembly_utils.dll` **237 KB** | 拒绝过度工程化与重型第三方框架堆砌，把全部精力集中在核心玩法手感与系统耦合上。 |
| **3. Lo-Fi HD 氛围“四件套”** | `assembly_sunshafts`（80 KB）、`assembly_lux`（10.5 KB）、`assembly_postprocessing`（93 KB）、`assembly_simplemeshcombine`（8.5 KB） | **视觉质感 = 丁达尔光束（SunShafts） + 水体与湿润表面（Lux） + 后处理（SSAO/Bloom/ACES 色调） + 静态合批（MeshCombine）**。 |
| **4. 动态服饰细节** | `MagicaClothV2.dll`（444 KB） | 用极轻量的布料物理让角色披风、旗帜随风飘动，极大放大 Low-Poly 角色的生命力。 |
| **5. 零卡顿的 `boot.config` 参数** | `gfx-enable-gfx-jobs=1`、`gfx-threading-mode=6`、`gc-max-time-slice=3` | 开启多线程图形作业（Graphics Jobs）+ **增量 GC 每帧硬限 3ms**，根治大世界沙盒跑图偶发卡顿（GC Spike）。 |
| **6. 资产按需流式演进** | 核心 `resources.assets` 仅 **76 MB**；其余 **3.9+ GB** 拆分进 `StreamingAssets/SoftRef/Bundles/`（`SoftReferenceableAssets.dll` 仅 42.5 KB） | 随着版本从 1GB 涨到 4.2GB（7 大生态），用软引用 AssetBundle 实现“走到哪个生态才加载哪个生态资产”，严守内存红线。 |

---

## 二、《山海遗梦》立刻可落地的 4 项对标升级（原创实现）

结合我们当前已完成 M1 + M2（`feat/m2-survival-building`）的现状，下面 4 项升级投入极小、画面和流畅度提升立竿见影：

### 升级 1：引擎底层零卡顿参数对齐（10 分钟落地）
* 在 `My/ProjectSettings/ProjectSettings.asset` 启用 **Incremental GC（每帧时间片 3ms）** 与 **Graphics Jobs**；
* 保持当前 `SampleScene.unity` 极致轻量空壳架构（仅挂 `Bootstrap`），绝不在场景里手摆大世界资产。

### 升级 2：原创“国风 Lo-Fi HD 氛围光影四件套”（质变级视觉飞跃）
1. **后处理管线（Post-Processing）**：为 Built-in 管线接入 Unity 官方 `com.unity.postprocessing`（或自研轻量屏幕后处理 Pass），开启 **SSAO（消除低模建筑与树干的漂浮感）+ Bloom（让归巢驿红灯笼与建木光柱泛出温润晕光）+ ACES 电影级色调映射**，并随 6 大国风生态动态平滑过渡色温（桃源暖青绿 / 幽篁冷翠 / 云梦灰瘴 / 昆仑苍白 / 丹霞赤金）。
2. **丁达尔光束（Sun Shafts）**：在 `Main Camera` 实现轻量屏幕空间径向散射光束（穿行竹林、树冠与飞檐屋角时投下金色晨光斜柱）。
3. **天气湿润响应**：在 `ChinaLoFiTerrain.shader` 与 `ChinaLoFiProp.shader` 引入全局 `_RainWetness` 参数——下雨时地面、青砖与青瓦自动压暗色值并提高镜面高光，呈现江南烟雨湿漉漉的惊艳质感。

### 升级 3：建筑区静态合批与动态风场细节
* **建筑静态合批**：玩家建好大型中式院落后，对同材质且稳定静止的 `PlacedBuilding` 组块自动执行轻量网格合批（仅在拆除/承重变动时拆回），效仿 `simplemeshcombine` 把千件建筑 DrawCall 压到个位数。
* **国风轻风摆动**：在 `LodgePigment.shader` 与 `ChinaLoFiProp.shader` 对灯笼穗子、行脚匠斗笠丝带/衣摆、翠竹枝叶加入轻量顶点风场动画，低成本做出类似 `MagicaCloth` 的灵动感。

### 升级 4：M4 阶段引入生态按需懒加载（对标 `SoftRef`）
* M1~M3 保持当前 `Resources/ShanHai/` 极速开发迭代；
* 进入 M4 扩展幽篁古林/云梦瘴泽/昆仑雪岭多生态资产时，引入 **Unity Addressables** 按生态群落分包懒加载，确保全游戏长期维持低内存与极速启动。
