# GitHub 开源 3D 模型、贴图生成工具与 CC0 资产精选清单

本清单专门针对《山海遗梦》**“Low-Poly 低模 + `128×128` 复古点采样贴图 + 现代光影法线（Lo-Fi HD）”**路线筛选，全部为高星开源项目或 CC0 商用安全资源。

---

## 一、开源免费 AI 3D 模型生成（GitHub，本地 GPU 零额度费）

| 项目 | 许可 | 核心优势与本项目适用场景 |
| :--- | :---: | :--- |
| **`Tencent/Hunyuan3D-2`**（混元 3D 2.0/2.1） | 开源权重（商用前核对社区条款） | **对中式青铜器、古建摆件、东方妖兽理解最强**，自带 PBR 贴图烘焙 |
| **`microsoft/TRELLIS`**（含 `TRELLIS.2`） | **MIT 开源** | 单图转 3D 几何精度极高，直接输出干净 PBR `.glb`，商用最省心 |
| **`VAST-AI-Research/TripoSG`** | 开源 | 8GB 显存友好，草图/概念图秒出 3D 白模 |
| **`felippeomgt/mymeshy`** | 开源 | 本地优先 AI 3D 资产管线封装，内置 PBR 烘焙且原生支持 MCP 协议 |

> **接入红线**：AI 直接输出的网格往往 5~20 万面，必须经 Blender 自动减面至 `< 2,500` 面 + 贴图降采样至 `128×128`，才能与当前 `Jingwei.fbx` / `Travellers.bytes` 风格统一且守住 `< 500 MB` 包体。

---

## 二、开源无缝 PBR 贴图与法线贴图生成（GitHub）

| 项目 | 特点与用途 |
| :--- | :--- |
| **`TahriT/TotallyNormal`** | 纯本地浏览器运行，将手绘/AI 贴图一键转为 Albedo + Normal（支持 Sobel/Scharr 算子）+ Height + Roughness + AO，带无缝平铺与 3D 预览 |
| **`amtarr/ComfyUI-TextureAlchemy`** | ComfyUI 全套 PBR 材质工作流（Marigold/Lotus 深度提取法线、三平面、做旧磨损、无缝拼接） |
| **`qornflex/ComfyUI-QFX-PBRGenerator`** | 单步将风格化 2D 原画转为无缝游戏 PBR 贴图组（支持 OpenGL/DirectX 法线翻转） |
| **`Whappens/Procedural-PBR`** | 极轻量 Python CLI 程序化无缝贴图工具 |
| **本项目内置 `Tools/bake_lofi_textures.ps1`** | 借鉴上述开源 Sobel 法线 + 菱形边缘无缝融合算法，零外部依赖直接把原画一键烘焙为 `128×128` 点采样 Albedo + 切线法线图 |

---

## 三、现成可商用 CC0 Low-Poly 模型与复古贴图库

| 来源 / GitHub 仓库 | 许可 | 可直接复用的内容 |
| :--- | :---: | :--- |
| **`Miziziziz/Retro3DGraphicsCollection`** | CC0 / 免版税索引 | 专为 PS1 / Lo-Fi 复古 3D 游戏整理的低模环境、植被与低清纹理合集 |
| **`SkywolfGameStudios/CC0Tree`** | **CC0（公有领域）** | 持续更新的低模自然树木与环境 FBX 资产，可直接借形改色作为不同生态树种变体 |
| **`ToxSam/open-source-3D-assets`** | CC0 索引 | 结构化 `.glb` 开源环境与中世纪/古代道具索引 |
| **Kenney.nl / Quaternius / Poly Haven** | **CC0** | 行业公认免署名商用低模自然/岩石/道具库（下载后统一降采样贴图到 `128×128` 点采样即可无缝融入 Lo-Fi HD 风格） |

---

## 四、AI 直控建模与引擎自动化 MCP（GitHub）

* **Blender MCP**：`ahujasid/mcp-for-blender`、`carlosh7/blender-mcp`（适合按精确 2m/6m 模数批量程序化建中式古建与高空青铜古冢地宫房间）
* **Unity MCP**：`CoplayDev/unity-mcp`（AI 直接读取/修改打开中的 Unity 编辑器场景与 Console）
* **3D Agent Skills 集合**：`zhuyansen/awesome-3d-skills`、`arjun988/blender-skills`（含专门针对 Low-Poly / PSX 风格化的 Skills）
