using System;
using System.Linq;
using ShanHai.Core.Building;
using ShanHai.Core.Inventory;
using UnityEngine;

#pragma warning disable 0649 // 构件字段由 JsonUtility 从目录资源读取。

namespace ShanHai.UnityRuntime
{
    [Serializable]
    internal sealed class BuildCatalog
    {
        public BuildDefinition[] pieces;

        public static BuildCatalog Load() => JsonUtility.FromJson<BuildCatalog>(
            Resources.Load<TextAsset>("ShanHai/BuildingCatalog").text);
    }

    [Serializable]
    internal sealed class BuildDefinition
    {
        public string id;
        public string label;
        public BuildingMaterial material;
        public ItemId item;
        public int cost;
        public int level;
        public BuildPart[] parts;
        public Vector3[] snaps;

        public bool IsWorkbench => id == "workbench";
        public ItemAmount Cost => new ItemAmount(item, cost);
        public Vector3 Center => parts.Select(p => p.center).Aggregate(Vector3.zero, (sum, p) => sum + p) / parts.Length;
    }

    [Serializable]
    internal sealed class BuildPart
    {
        public Vector3 center;
        public Vector3 size;
        public int tone;
        public bool cylinder;
        public float pitch;
        public Quaternion Rotation => Quaternion.Euler(pitch, 0f, 0f);
    }
}

#pragma warning restore 0649
