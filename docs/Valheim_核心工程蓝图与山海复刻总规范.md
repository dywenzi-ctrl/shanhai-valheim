# 《英灵神殿》核心工程蓝图与《山海遗梦》复刻总规范

> 本文基于公开技术文档（[Jötunn Valheim Data](https://valheim-modding.github.io/Jotunn/data/intro.html)、开发者公开技术解析及开源世界解析生态）进行洁净室架构归纳，作为《山海遗梦》M3 ~ M4 阶段**1:1 对标复刻核心工程架构**的权威设计蓝图。

---

## 一、全局系统架构与数据流全景

```mermaid
flowchart TB
    GK["GlobalKeys (全局进度旗标集合)<br/>如 defeated_t1_boss / defeated_t2_boss"]

    subgraph WorldLayer["世界与空间层"]
        WG["WorldGenerator<br/>无状态纯数学 GetHeight / GetBiome"]
        ZS["ZoneSystem (64m×64m 网格)<br/>流式区块 / 每区至多1个Location / Vegetation入档 vs Clutter本地"]
        DG["DungeonGenerator (y=5000m高空)<br/>模块化房间 Socket 递归拼接 + 包围盒防重叠 + 死胡同回滚"]
    end

    subgraph StateLayer["持久化与事件中枢"]
        ZDO["EntityData / WorldSaveState (轻量化ZDO)<br/>唯一ID + PrefabHash + Transform + KV属性 + TerrainDelta"]
        ENV["EnvMan (环境状态机)<br/>30分钟昼夜(21白/9夜) + 生态气候平滑插值"]
        SPN["SpawnSystem (动态刷怪)<br/>环形区域刷怪 + 20m建筑基础设施抑怪圈"]
        EVT["RandEventSystem (袭击事件)<br/>定时概率触发 + GlobalKeys门槛控制"]
    end

    subgraph GameplayLayer["角色、战斗与交互层"]
        CHR["Character / Humanoid / Player<br/>物理移动 / 耐力 / 失衡 / StatusEffect"]
        AI["BaseAI → AnimalAI / MonsterAI<br/>视听感知 / 绕圈游走 / 派系内斗 / 无耐力纯CD"]
        HIT["统一伤害管线 HitData<br/>物理+Chop砍树+Pickaxe挖矿+元素 → 抗性 → 格挡弹反 → 非线性护甲"]
        BLD["Piece + WearNTear + BuildingBatches<br/>Snap吸附 / 连通图承重 / 24m分区静态合批 / 17射线庇护 / Smoke排烟"]
    end

    WG --> ZS
    ZS --> DG
    ZS <--> ZDO
    GK --> SPN
    GK --> EVT
    GK --> ENV
    ENV --> SPN
    SPN --> AI
    EVT --> AI
    AI --> CHR
    CHR --> HIT
    BLD <--> ZDO
    BLD --> SPN
```

---

## 二、Unity Physics Layer 32 层严格分层规范（防射线打架红线）

在 3D 生存建造游戏中，Layer 规划一旦混乱会导致相机穿墙、烟雾挡人、承重误判和船体碰撞错乱。在 `My/ProjectSettings/TagManager.asset` 中建议按以下职责对齐规划（保留 0~7 Unity 内置层）：

| Layer 编号建议 | 名称 | 核心职责与碰撞规则 |
| :---: | :--- | :--- |
| `0` | `Default` | 常规静态环境物体 |
| `2` | `Ignore Raycast` | 自身碰撞屏蔽（如当前行脚匠自身射线屏蔽） |
| `4` | `Water` | 东海沧溟与河流触发检测（浮力采样用数学波高，不靠 MeshCollider） |
| `8` | `terrain` | 64m `HeightmapChunk` 地形网格（挖填、接地检测、寻路基底） |
| `9` | `piece` | 实体建筑构件（阻挡角色、阻挡相机、阻挡烟雾、参与 17 射线庇护与承重） |
| `10` | `piece_nonsolid` | 装饰/交互触发件（窗纱、灯笼穗子、火盆触发区——**不阻挡相机与角色移动**） |
| `11` | `character` | 玩家与怪物实体碰撞体（参与攻击命中、推挤） |
| `12` | `character_ghost` | 无碰撞/穿行态或翻滚无敌帧特殊判定 |
| `14` | `item` | 地面掉落物（仅与地形/建筑碰撞，不阻挡角色行走） |
| `15` | `static_solid` | 不可破坏巨石、祭坛石碑、古墓高空墙体（视为无限稳固接地锚点） |
| `16` | `vehicle` | 独轮车、竹筏、乌篷船、福船（独立物理层，支持角色站立相对移动） |
| `20` | `hitbox` | 武器/怪物攻击判定专用触发层 |
| `31` | `smoke` | 灶台排烟探路球体专用层（**仅与 `terrain`/`piece`/`static_solid` 碰撞，绝不阻挡角色与武器射线**） |

---

## 三、统一战斗与采集伤害管线（`HitData` 架构）

Valheim 最优雅的工程设计之一，是将**打怪、砍树、挖矿、拆建筑、元素异常**全部统一进同一个 `HitData` 数据包，彻底避免多套割裂的交互逻辑：

### 1. 统一伤害类型（`DamageTypes`）
* **物理三系**：`Blunt`（钝击，克骷髅/石傀）、`Slash`（挥砍）、`Pierce`（穿刺，克野兽/弓枪）
* **采集两系**：`Chop`（伐木，仅树木与木建筑结算）、`Pickaxe`（采矿，仅矿脉与青砖结算）
* **元素/法术五系**：`Fire`（灼烧）、`Frost`（寒霜减速）、`Lightning`（雷击）、`Poison`（瘴毒）、`Spirit`（正气/破邪，专克古冢尸傀与水煞）

### 2. 四步精确结算公式（写入 `Core/Gameplay/` 供单元测试验证）
1. **抗性倍率修正**：极弱 `2.0×` | 弱 `1.5×` | 普通 `1.0×` | 抗 `0.5×` | 免疫 `0×`。
2. **格挡 / 0.25s 精准弹反**：
   * 有效弹反力 = `基础格挡力 × 弹反倍率`；命中 `0.25s` 窗口且伤害 ≤ 有效弹反力 → **免伤、0 耗耐、攻击者立刻失衡（承受 `2.0×` 易伤）**；
   * 否则走普通格挡，溢出伤害继续进入护甲阶段。
3. **Valheim 经典非线性护甲公式**（保证低甲线性直观、高甲永不 100% 免疫）：
   * 若 $\text{Armor} < \frac{D_{\text{raw}}}{2}$：
     $$\text{FinalDamage} = D_{\text{raw}} - \text{Armor}$$
   * 若 $\text{Armor} \ge \frac{D_{\text{raw}}}{2}$：
     $$\text{FinalDamage} = \left(\frac{D_{\text{raw}}}{\text{Armor} \times 4}\right) \times D_{\text{raw}}$$
4. **韧性失衡检测**：短时间累计未减免伤害达到角色当前最大气血的 **`40%`**（随三槽膳食动态拉高）→ 触发受击失衡硬直。

---

## 四、AI 与角色组件解耦设计（`BaseAI` → `MonsterAI`）

### 1. 组件继承与分工
* **`Character`**（底盘）：负责气血、刚体/移动控制、地面坡度检测、失衡槽、状态效果（`StatusEffect`：静养、中毒、冻伤、潮湿、呛烟）与 `Damage(HitData)` 入口。
* **`Humanoid : Character`**（人形装配体）：支持装备 `ItemData` 武器/盾牌/火把，执行统一 `Attack`（前摇 → 动画帧 `OverlapSphereNonAlloc` 扫掠 → 构造 `HitData` → 后摇）。**玩家与人形敌人（山匪/剑傀/山精）共用这套攻击管道！**
* **`BaseAI`**（感知与日常基类）：视锥 `sightRange` + 听觉 `hearRange`（砍树/挖矿发出声波半径吸引周围巡逻怪！）、巡逻/待机/受惊逃跑状态机、以及派系关系矩阵 `FactionMatrix`。
* **`AnimalAI : BaseAI`**：温顺野兽（野鹿/山鸡/玄鹤），受惊立刻逃离。
* **`MonsterAI : BaseAI`**：敌对生物与妖王。**核心工程铁律：AI 实体不消耗耐力池**，完全通过攻击冷却（`attackInterval`）、战术绕圈（`circulateWhileCharging`）与距离门槛驱动，确保战斗节奏可读、可弹反。

---

## 五、世界活起来的核心四中枢

| 中枢系统 | 精确工程规格 | 《山海遗梦》对应落地 |
| :--- | :--- | :--- |
| **`EnvMan` 环境状态机** | 标准 30 分钟昼夜（21 分白昼 + 9 分黑夜）；维护 `EnvSetup` 表按生态与时间平滑 `Lerp` 雾效、光照、风向与雨雪。 | 已在 `ShanHaiAtmosphere.cs` 跑通基础生态色温与烟雨，M3 接入完整 30 分钟昼夜太阳轨迹与全局风向矢量（供后续航海使用）。 |
| **`SpawnSystem` 刷怪与抑怪** | 按生态/昼夜/天气/海拔/`GlobalKey` 在玩家外环（避开贴脸视距）定时刷怪；**玩家建造的工作台、篝火、床铺、归巢驿注册 20m 抑怪圈**，圈内严禁刷怪。 | 保证修好的归巢驿与自建院落绝对安全，夜间外出才遭遇幽林巡逻山精。 |
| **`RandEventSystem` 袭击事件** | 平均每 46 分钟 20% 概率触发；**严格受 `GlobalKeys` 进度控制**（未斩 T1 赤角山君前绝不触发高阶山匪/尸傀袭击）。 | 例如“林深起妖风（山精来袭）”、“古冢阴气动（尸傀围院）”，赋予修建马头墙与护院木栅的实战价值！ |
| **`GlobalKeys` 进度中枢** | 持久化在世界元数据的字符串集合（如 `defeated_t1_boss`），解耦驱动刷怪升级、袭击解锁、货郎进货与配方。 | 我们 `WorldMeta.GlobalKeys` 已原生支持，M3 直接接入！ |

---

## 六、高空地宫生成器规格（`DungeonGenerator` · M4 预留）

1. **空间隔离**：地表入口仅放置青铜古冢石门/沉没古刹牌坊；进入门洞瞬间传送至该坐标正上方 **`y = 5000m`** 的独立封闭地宫空间，零体素开销、不破坏地表高度图。
2. **房间 Socket 拼图**：
   * 每个模块化地宫房间（入口厅、长廊、耳室、转角、祭室、死胡同封堵墙）在门洞处挂 `RoomSocket` 方向标记与标签；
   * 使用区块确定性子种子从入口递归向外拼接，每次尝试新房间前执行 **OBB/AABB 包围盒碰撞检测** 防穿模；
   * 强制约束：`MinRooms ≤ 房间数 ≤ MaxRooms` 且至少生成 1 间核心秘宝/妖丹房；若提早卡死则整体回滚，种子 `+1` 重试直至满足约束。

---

## 七、与当前代码库的差距对照与 M3 执行顺序

| 核心模块 | 当前代码状态 | 下一步补齐任务（M3 ~ M4） |
| :--- | :---: | :--- |
| 20km 纯数学地形 + 64m 流式区块 + 增量挖填 | ✅ M1 完成 | M4 接入 Addressables 生态懒加载 |
| 建筑吸附 + `WearNTear` + 24m 静态合批 + 归巢驿 | ✅ M2 完成 | 接入 `CoverSystem`（17 射线庇护）与 `SmokePuff`（灶台排烟）到实机建造件 |
| Lo-Fi HD 光影后处理 + 烟雨湿润 + 三槽驿膳 | ✅ M3-1 完成 | 接入完整 30 分钟昼夜太阳轨迹与全局风向矢量 |
| **统一 `HitData` + 非线性护甲 + `0.25s` 弹反战斗** | 🚧 **M3-2 下一优先** | 扩充 `Core/Gameplay/CombatDamage.cs`（含单元测试）+ `Character`/`Humanoid` 3D 战斗控制器 |
| **`BaseAI`/`MonsterAI` + `SpawnSystem`（20m 抑怪圈）** | 🚧 **M3-3** | T1 桃源野猪/野鹿/山精 + 多派系内斗 + 赤角山君 Boss 战（写入 `defeated_t1_boss`） |
| **东海浮力航海 + `y=5000m` 高空地宫拼图** | ⬜ **M4** | Gerstner 波 + 多点浮力竹筏/乌篷船 + 青铜古冢 Socket 拼图生成器 |
