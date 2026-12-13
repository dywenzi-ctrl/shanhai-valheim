using ShanHai.Core.Building;
using ShanHai.Core.Persistence;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    internal sealed class PlacedBuilding : MonoBehaviour
    {
        public BuildDefinition Definition { get; private set; }
        public EntityData Record { get; private set; }
        public Vector3[] Snaps { get; private set; }
        public StructuralNode Node;
        public int Level => Record.GetInt("level", 1);

        public void Initialize(BuildDefinition definition, EntityData record, StructuralNode node)
        {
            Definition = definition;
            Record = record;
            Node = node;
            ShanHaiLayers.SetRecursively(gameObject, ShanHaiLayers.Piece);
            Snaps = System.Array.ConvertAll(definition.snaps, transform.TransformPoint);
        }
    }
}
