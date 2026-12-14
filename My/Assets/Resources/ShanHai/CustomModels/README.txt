《山海遗梦》高清国风 3D 模型热插拔目录
========================================

将 Google Colab（Tools/Colab/ShanHai_3D_Factory_Colab.ipynb）生成的模型文件
（支持 Unity 原生直读的 .fbx / .obj+.mtl+.png，或安装了 glTFast 后的 .glb / .prefab）
直接复制到本目录，并按下方槽位 ID 命名，重启 Play 即可自动替换原方块木偶模型：

  M0.fbx / M0.obj       -> 巡荒者主角（男·初境青衫，标准身高 1.78m）
  F0.fbx / F0.obj       -> 巡荒者主角（女·初境素衣，标准身高 1.78m）
  M1..M3 / F1..F3       -> 进阶甲胄/道袍衣装
  Beast7.fbx / .obj     -> 桃源白鹿（标准身高 1.45m）
  Beast9.fbx / .obj     -> 幽林山精（标准身高 1.90m）
  Beast0..Beast6        -> 七域山海神兽 Boss（标准身高 3.20m）
  Ship0..Ship2          -> 东海舟船

注意：
1. 未放入模型的槽位会自动无缝回退到原有 Travellers.bytes，互不干扰；
2. 刚从 Colab 生成、尚未绑骨的静态模型会自动获得呼吸/奔跑/挥砍/蓄力动感；
3. 经过 Mixamo（人形）或 UniRig（四足/异兽）绑骨并挂载 Animator 后，会自动切换为蒙皮骨骼动画。
