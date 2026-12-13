using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 《山海遗梦》32 层 Unity Physics Layer 统一常量（与 ProjectSettings/TagManager.asset 1:1 严格对齐）。
    /// 解决 3D 生存建造中常见的相机穿墙、烟雾挡人、承重/庇护射线互扰问题。
    /// </summary>
    public static class ShanHaiLayers
    {
        public const int Default = 0;
        public const int IgnoreRaycast = 2;
        public const int Water = 4;
        public const int Terrain = 8;
        public const int Piece = 9;
        public const int PieceNonSolid = 10;
        public const int Character = 11;
        public const int CharacterGhost = 12;
        public const int Item = 14;
        public const int StaticSolid = 15;
        public const int Vehicle = 16;
        public const int Hitbox = 20;
        public const int Smoke = 31;

        /// <summary>实体地表、建筑与静态岩石掩码（用于相机防穿墙、烟雾阻挡与 17 射线庇护）。</summary>
        public const int SolidWorldMask =
            (1 << Default) | (1 << Terrain) | (1 << Piece) | (1 << StaticSolid);

        /// <summary>可被攻击射线命中的实体层（角色 + 野生生物 + 树木 + 岩石）。</summary>
        public const int AttackAndHarvestMask =
            (1 << Default) | (1 << Terrain) | (1 << Piece) | (1 << Character) | (1 << StaticSolid);

        /// <summary>递归为节点及其全部子物体设置物理分层。</summary>
        public static void SetRecursively(GameObject root, int layer)
        {
            if (root == null) return;
            root.layer = layer;
            Transform t = root.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetRecursively(t.GetChild(i).gameObject, layer);
            }
        }
    }
}
