# 《山海遗梦》（Project ShanHai）

以中国神话为背景的单机开放世界生存建造游戏。当前试玩内容是精卫归巢、采集制作与 2 米模数古建营造。

## 一、启动试玩

1. 在 Unity Hub 中添加仓库的 `My/` 目录，使用 Unity `6000.6.12f1` 和工程自带的 Built-in 渲染管线。
2. 打开 `Assets/Scenes/SampleScene.unity`，等待首次资源导入完成。场景中的 `Bootstrap` 已绑定启动脚本。
3. 点击 Play。新存档从归巢驿前出发，按提示在石径旁安放工作台。已有存档会保留修缮进度。

![归巢驿修缮完成后的 Blender 模型预览](docs/previews/JingweiLodge.png)

上图由 Blender 渲染。Unity 中的天空、草甸、日照与镜头由运行时生成。[美术设计说明与界面排版预览](docs/M2_归巢驿美术.md)

### 试玩按键

* `WASD` 移动，`Shift` 疾跑，`Space` 跳跃，按住鼠标右键旋转视角。
* 左键砍树、采矿或挖地，`G` 拾取，`E` 或中键垫高地基，`F` 铺路。
* `B` 取出或收起建造锤，持锤按 `Q` 打开营造谱。点击图标选用构件，`R` 转向，按住 `Alt` 自由放置，左键建造，中键拆除。
* `Tab` 打开行囊。在工作台旁制作或升级。在修好的驿亭内存取家仓。
* `H` 在门前修缮或进亭静养，`F1` 查看操作指引，`Ctrl / Command + S` 保存。
* `F2` 对比屏幕后处理，`F3` 依次切换烟雨、晴天、自然天气。修好归巢驿后在亭内按 `1 / 2 / 3` 用膳，也可打开行囊选择。
* [光影、合批与三槽驿膳的实机检查](docs/M3_光影与驿膳.md)

---

## 二、命令行直接验证核心算法与导出 20km 地图（无需开 Unity）

本项目的核心数学与算法层（`My/Assets/Scripts/Core/`）严格遵循 `.NET Standard 2.1 / C# 9.0`，零 UnityEngine 依赖，可随时在终端毫秒级回归测试：

```powershell
# 运行全量核心算法测试与万级承重性能基准
dotnet run --project Tools\ShanHai.Tests\ShanHai.Tests.csproj -c Release

# 一键生成多组 20km 1024×1024 青绿山水世界地图预览 PNG（输出至 docs\previews\）
dotnet run --project Tools\ShanHai.WorldPreview\ShanHai.WorldPreview.csproj -c Release
```

---

## 三、核心目录总览

* `docs/GDD_山海遗梦_立项规格书.md`：完整中国风立项宪法、6+1 生态、中式 32 件套建筑与工程规范
* `docs/Valheim_AI开发参考手册.md` & `docs/Valheim_系统设计与技术架构全景复盘.md`：NotebookLM 深度调研档案
* `docs/previews/`：不同 Seed 生成的 20km 国风世界高清地形生态预览图
* `My/Assets/Scripts/Core/`：纯 C# 核心引擎（世界生成、65×65 地形增量、WearNTear 图解算、ZDO 压缩存档、膳食/弹反/派系）
* `My/Assets/Scripts/UnityRuntime/`：Unity 6 3D 流式区块、远景地形、17 射线庇护、探路排烟、多米诺倒树与一键启动器
* `My/Assets/Shaders/`：Lo-Fi HD 青绿山水三平面+高频噪声法线扰动着色器
