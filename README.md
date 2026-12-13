# 《山海遗梦》（Project ShanHai）

仿《英灵神殿》（Valheim）架构的中国风开放世界单机生存建造工程（**Unity 6 URP + .NET Standard 2.1 双轨可测架构**）。

---

## 一、快速启动：在 Unity 6 中跑进 20km 国风大世界（仅 3 步）

> **磁盘提醒**：当前检测到你本机 `C:` 盘仅剩约 `6.2 GB`，而 `G:\unity\Unity Hub` 已安装且 `G:` / `H:` 盘各有 200+ GB 空间。请在 Unity Hub 安装 Unity 6 编辑器时，**务必将 Editor 安装目录设置到 `G:\unity\Editors` 或 `H:\UnityEditors`，切勿装在 C 盘**。

1. **安装 Unity 6 国际版**：打开 `G:\unity\Unity Hub\Unity Hub.exe`，安装 **Unity 6 (6000.x LTS)**（勾选 Windows Build Support）。
2. **创建/打开 URP 项目**：
   * 方式 A（最省事）：在 Unity Hub 新建一个 **Universal 3D (URP)** 模板项目（位于任意目录），然后将本仓库 `UnityProject/Assets/` 下的 `Scripts/` 和 `Shaders/` 文件夹直接拖进新项目的 `Assets/` 中；
   * 方式 B：在 Unity Hub 点击 `Add project from disk`，直接选中 `h:\game_kaifa\game02\UnityProject`。
3. **一键 Play 跑图**：
   * 在空场景中右键创建一个空物体 `Bootstrap`，把 `Assets/Scripts/UnityRuntime/BootstrapDemoScene.cs` 拖上去；
   * 直接点击 **Play**，即可出生在直径 20km 实时生成的《山海遗梦》建木祭坛高地上！

### 原型测试按键
* `WASD` 移动 / `Shift` 疾跑 / `Space` 跳跃 / 按住 `鼠标右键` 旋转视角
* `鼠标左键`：对准竹木砍树（血量归零触发多米诺刚体倒树）；对准地面用开山镐下挖（`±8m` 增量位移）
* `E` 键（或中键）：锄头垫高地基
* `F` 键：铺设青石板运矿道
* `Ctrl + S`：即时保存 GZip 压缩增量存档（体积仅几 KB）

---

## 二、命令行直接验证核心算法与导出 20km 地图（无需开 Unity）

本项目的核心数学与算法层（`UnityProject/Assets/Scripts/Core/`）严格遵循 `.NET Standard 2.1 / C# 9.0`，零 UnityEngine 依赖，可随时在终端毫秒级回归测试：

```powershell
# 运行全量 10 项核心算法测试与万级承重性能基准
dotnet run --project Tools\ShanHai.Tests\ShanHai.Tests.csproj -c Release

# 一键生成多组 20km 1024×1024 青绿山水世界地图预览 PNG（输出至 docs\previews\）
dotnet run --project Tools\ShanHai.WorldPreview\ShanHai.WorldPreview.csproj -c Release
```

---

## 三、核心目录总览

* `docs/GDD_山海遗梦_立项规格书.md`：完整中国风立项宪法、6+1 生态、中式 32 件套建筑与工程规范
* `docs/Valheim_AI开发参考手册.md` & `docs/Valheim_系统设计与技术架构全景复盘.md`：NotebookLM 深度调研档案
* `docs/previews/`：不同 Seed 生成的 20km 国风世界高清地形生态预览图
* `UnityProject/Assets/Scripts/Core/`：纯 C# 核心引擎（世界生成、65×65 地形增量、WearNTear 图解算、ZDO 压缩存档、膳食/弹反/派系）
* `UnityProject/Assets/Scripts/UnityRuntime/`：Unity 6 3D 流式区块、远景地形、17 射线庇护、探路排烟、多米诺倒树与一键启动器
* `UnityProject/Assets/Shaders/`：Lo-Fi HD 青绿山水三平面+高频噪声法线扰动着色器
