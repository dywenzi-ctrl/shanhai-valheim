# 《山海遗梦》Google Colab 国风 3D 角色与异兽生成指南

本管线将 **Google Colab 云端免费/Pro GPU 算力** 与 **Unity 6 热插拔高清模型槽** 无缝打通，彻底解决两件事：
1. 不占本地 `C:` 盘、不用本地配 CUDA/PyTorch 巨型环境；
2. 保留《英灵神殿》级别的**极小包体（单模型 300KB~800KB）**与统一国风 Lo-Fi HD 美术质感。

---

## 一、快速上手（5 分钟替换主角与白鹿）

1. 打开 [Google Colab](https://colab.research.google.com/)，点击 **文件 → 上传笔记本**，上传本目录下的：
   - `Tools/Colab/ShanHai_3D_Factory_Colab.ipynb`
2. 顶部菜单选择 **代码执行程序 → 更改运行时类型 → T4 GPU**（若有 Colab Pro，选 **L4** 或 **A100** 速度更快且自动启用全血 `Hunyuan3D-2`）。
3. 依次点击运行 **Cell 1 ~ Cell 5**：
   - **Cell 2** 可直接下拉选择 `M0`（青衫男侠）、`F0`（素衣女侠）、`Beast7`（桃源白鹿）、`Beast9`（幽林山精）或 `Beast0~Beast3`（山海神兽 Boss）；
   - **Cell 3** 会先预览白底去背立绘，**如果不满意造型，直接改个 `SEED` 重跑 Cell 3 即可**，直到挑到最满意的国风立绘再跑 Cell 4 生成 3D；
   - **Cell 5** 会自动完成保 UV 减面（~3,400 面）、压缩 `256×256` 贴图、脚底贴齐 `y=0` 并校准现实身高，最后自动下载 `ShanHai_<ID>_Pack.zip`。
4. 解压下载的 ZIP，把 `Unity_CustomModels_OBJ/` 里面的 `.obj`、`.mtl`、`.png` 全部复制到：
   - `H:\game_kaifa\game02\My\Assets\Resources\ShanHai\CustomModels\`
5. 切回 Unity 6 编辑器，等几秒导入完成后点击 **Play** —— `TravellerModels.cs` 会自动检测并用你的高清国风模型替换掉原方块木偶！

---

## 二、进阶升级：从静态动感升级为蒙皮骨骼动画（SkinnedMeshRenderer）

* **人形角色（`M0` / `F0` / 进阶甲胄）**：
  - 将 ZIP 里的 `Rigging_GLB/M0.glb`（或 `.obj`）上传至免费的 [Mixamo](https://www.mixamo.com)，30 秒自动蒙皮绑骨并下载 `.fbx` + 刀剑/奔跑/格挡动画，放入 `CustomModels/M0.fbx` 即可自动切换到 `Animator` 蒙皮骨骼驱动；
  - `TravellerModels.cs` 已预留标准 Animator 参数名：`Speed`（Float）、`Airborne`（Bool）、`Guard`（Bool）、`Attack`（Trigger）、`Hit`（Trigger）。
* **四足动物与山海异兽（`Beast7` 白鹿、`Beast9` 山精、`Beast0~6` 神兽）**：
  - 刚生成的静态 `.obj` 拖入 Unity 已自带奔跑弹跳、攻击前摇抬升与受击闪光反馈；
  - 若需真骨骼四足奔跑，可在 Colab Pro（L4/A100）勾选 **Cell 7** 运行开源 **`VAST-AI-Research/UniRig`** 自动绑骨。

---

## 三、槽位 ID 对照表（与 `TravellerModels.cs` 严格对应）

| 槽位文件名 | 游戏内实体 | 自动校准身高 | 建议面数 |
| :--- | :--- | :---: | :---: |
| `M0` ~ `M3` | 巡荒者主角（男·四套衣装） | 1.78 m | 3,400 |
| `F0` ~ `F3` | 巡荒者主角（女·四套衣装） | 1.72 m | 3,400 |
| `Beast7` | 桃源白鹿（野生动物） | 1.45 m | 2,800 |
| `Beast9` | 幽林山精（敌对怪物） | 1.90 m | 3,200 |
| `Beast0` ~ `Beast6` | 七域山海神兽 Boss | 3.20 m | 4,500 |
| `Ship0` ~ `Ship2` | 东海舟船 | 2.40 m | 3,000 |
