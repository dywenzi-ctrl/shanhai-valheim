using System.Collections.Generic;
using System.Linq;
using ShanHai.Core.Building;
using ShanHai.Core.Inventory;
using ShanHai.Core.Persistence;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShanHai.UnityRuntime
{
    internal sealed class BuildingSystem
    {
        public const string RecordKind = "building";
        private const float JointTolerance = .045f;
        private const float Reach = 9f;
        private static readonly Vector3 Clearance = Vector3.one * .045f;
        private static readonly Color[] Palette =
        {
            new Color(.52f,.34f,.19f), new Color(.58f,.19f,.13f), new Color(.21f,.32f,.36f),
            new Color(.44f,.50f,.49f), new Color(.41f,.53f,.25f), new Color(.65f,.53f,.27f),
            new Color(.23f,.22f,.27f)
        };
        private static readonly Color[] Stability =
        {
            new Color(.28f,.62f,1f), new Color(.35f,.82f,.40f), new Color(1f,.85f,.29f),
            new Color(1f,.52f,.20f), new Color(.93f,.28f,.24f)
        };

        private readonly List<PlacedBuilding> _placed = new List<PlacedBuilding>();
        private readonly List<StructuralEdge> _edges = new List<StructuralEdge>();
        private readonly WorldSaveState _save;
        private readonly Transform _root;
        private readonly LodgeView _lodge;
        private readonly Material[] _materials;
        private readonly Material _previewMaterial;
        private readonly System.Action<ItemAmount, Vector3> _drop;
        private BuildDefinition _ghostDefinition;
        private GameObject _ghost;
        private Vector3 _lastPosition;
        private Quaternion _lastRotation;
        private StructuralNode _candidate;
        private bool _hasSolution;
        private bool _grounded;
        private readonly MaterialPropertyBlock _inspection = new MaterialPropertyBlock();

        public BuildDefinition[] Definitions { get; }
        public int Selected { get; set; }
        public int Yaw { get; set; }
        public PlacedBuilding Inspected { get; private set; }
        public string Status { get; private set; }

        public BuildingSystem(WorldSaveState save, Transform root, LodgeView lodge, System.Action<ItemAmount, Vector3> drop)
        {
            Definitions = BuildCatalog.Load().pieces;
            _save = save;
            _root = root;
            _lodge = lodge;
            _drop = drop;
            Shader propShader = Shader.Find("ShanHai/ChinaLoFiProp");
            _materials = Palette.Select(color =>
            {
                var material = new Material(propShader);
                material.SetColor("_BaseColor", color);
                return material;
            }).ToArray();
            _previewMaterial = new Material(propShader);
            foreach (EntityData record in save.Entities.Values)
            {
                if (record.GetString("m2.kind") != RecordKind) continue;
                BuildDefinition definition = System.Array.Find(Definitions, piece => piece.id == record.GetString("piece"));
                if (definition == null) continue;
                var position = new Vector3(record.PosX, record.PosY, record.PosZ);
                var rotation = new Quaternion(record.RotX, record.RotY, record.RotZ, record.RotW);
                Spawn(definition, record, position, rotation, Node(definition, position, rotation, record.GetInt("ground") == 1));
            }
            Physics.SyncTransforms();
            Solve(false);
        }

        public int NearbyLevel(Vector3 player, float radius = 6f)
        {
            int best = 0;
            foreach (PlacedBuilding piece in _placed)
            {
                if (!piece.Definition.IsWorkbench) continue;
                if ((piece.transform.position - player).sqrMagnitude <= radius * radius)
                    best = Mathf.Max(best, piece.Level);
            }
            return best;
        }

        public string Upgrade(Vector3 player, Backpack bag)
        {
            PlacedBuilding bench = _placed.Where(piece => piece.Definition.IsWorkbench && piece.Level == 1 &&
                (piece.transform.position - player).sqrMagnitude <= 36f)
                .OrderBy(piece => (piece.transform.position - player).sqrMagnitude).FirstOrDefault();
            if (bench == null) return "附近没有可升级的工作台";
            if (!bag.TryExchange(Workshop.UpgradeCost)) return "升级需要 4 木板、3 青石";
            bench.Record.SetInt("level", 2);
            return "工作台升至 2 级";
        }

        public void Hide()
        {
            Inspect(null);
            HidePreview();
        }

        private void HidePreview()
        {
            if (_ghost != null) _ghost.SetActive(false);
        }

        public void Dispose()
        {
            foreach (Material material in _materials) Object.Destroy(material);
            Object.Destroy(_previewMaterial);
        }

        public void Tick(Ray ray, Vector3 player, Backpack bag, bool place, bool remove, bool freePlacement)
        {
            Status = "对准地面或已建构件";
            if (!Physics.Raycast(ray, out RaycastHit hit, 25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                (hit.point - player).sqrMagnitude > Reach * Reach)
            {
                Hide();
                return;
            }

            Inspect(hit.collider.GetComponentInParent<PlacedBuilding>());
            if (remove && Inspected != null)
            {
                Dismantle(Inspected);
                Solve(true);
                Hide();
                Status = "已拆除，材料落在原处";
                return;
            }

            BuildDefinition definition = Definitions[Selected];
            if (_ghostDefinition != definition)
            {
                if (_ghost != null) Object.Destroy(_ghost);
                _ghost = CreateGeometry(definition, true);
                _ghostDefinition = definition;
                _hasSolution = false;
            }

            Quaternion rotation = Quaternion.Euler(0f, Yaw, 0f);
            Vector3 position = hit.point;
            if (Inspected != null && !freePlacement)
                position = SnapPosition(definition, rotation, hit, Inspected);
            else if (IsNaturalAnchor(hit.collider))
                position = position + Vector3.up * .015f;

            _ghost.transform.SetPositionAndRotation(position, rotation);
            _ghost.SetActive(true);
            bool inReach = (position - player).sqrMagnitude <= Reach * Reach;
            bool firstCheck = !_hasSolution || position != _lastPosition || rotation != _lastRotation;
            bool grounded = IsGrounded(definition, position, rotation);
            if (firstCheck || _grounded != grounded || place)
            {
                _candidate = Preview(definition, position, rotation, grounded);
                _lastPosition = position;
                _lastRotation = rotation;
                _grounded = grounded;
                _hasSolution = true;
            }

            bool reserved = _lodge.Reserves(position);
            if (!reserved)
            {
                foreach (Vector3 snap in definition.snaps)
                {
                    if (!_lodge.Reserves(position + rotation * snap)) continue;
                    reserved = true;
                    break;
                }
            }
            bool blocked = !inReach || reserved || Overlaps(definition, position, rotation);
            int level = definition.level > 0 ? NearbyLevel(position) : 0;
            bool permitted = !blocked && !_candidate.ShouldCollapse && level >= definition.level && bag.CanAfford(definition.Cost);
            _previewMaterial.SetColor("_BaseColor", permitted ? Stability[(int)WearNTearSolver.EvaluateColor(_candidate)] : Stability[4]);
            Status = reserved ? "请在驿亭外的空地建造" : blocked ? "空间被占用或超出建造距离" :
                _candidate.ShouldCollapse ? "缺少结构支撑" :
                level < definition.level ? $"需要附近 {definition.level} 级工作台" :
                !bag.CanAfford(definition.Cost) ? "材料不足" : "可放置";
            if (!place || !permitted || !bag.TryExchange(new[] { definition.Cost })) return;

            EntityData record = _save.CreateEntity("m2." + definition.id, position.x, position.y, position.z);
            record.SetString("m2.kind", RecordKind);
            record.SetString("piece", definition.id);
            record.SetInt("ground", grounded ? 1 : 0);
            record.RotX = rotation.x;
            record.RotY = rotation.y;
            record.RotZ = rotation.z;
            record.RotW = rotation.w;
            Spawn(definition, record, position, rotation, _candidate);
            Physics.SyncTransforms();
            Solve(true);
            Status = $"已放置{definition.label}";
        }

        public void RefreshGround(Vector3 center, float radius)
        {
            foreach (PlacedBuilding piece in _placed)
            {
                Vector3 offset = piece.transform.position - center;
                if (new Vector2(offset.x, offset.z).sqrMagnitude > radius * radius) continue;
                bool grounded = IsGrounded(piece.Definition, piece.transform.position, piece.transform.rotation);
                piece.Node.IsGrounded = grounded;
                piece.Record.SetInt("ground", grounded ? 1 : 0);
            }
            Solve(true);
        }

        private static Vector3 SnapPosition(BuildDefinition definition, Quaternion rotation, RaycastHit hit, PlacedBuilding target)
        {
            Vector3 position = hit.point;
            float bestDistance = 1.35f * 1.35f;
            float bestOffset = float.PositiveInfinity;
            foreach (Vector3 point in target.Snaps)
            {
                float distance = (point - hit.point).sqrMagnitude;
                if (distance > bestDistance + .0001f) continue;
                foreach (Vector3 own in definition.snaps)
                {
                    Vector3 candidate = point - rotation * own;
                    float offset = (candidate - hit.point).sqrMagnitude;
                    if (distance >= bestDistance - .0001f && offset >= bestOffset) continue;
                    if (Overlaps(definition, candidate, rotation)) continue;
                    bestDistance = distance;
                    bestOffset = offset;
                    position = candidate;
                }
            }
            return position;
        }

        private StructuralNode Preview(BuildDefinition definition, Vector3 position, Quaternion rotation, bool grounded)
        {
            StructuralNode candidate = Node(definition, position, rotation, grounded);
            if (grounded)
            {
                candidate.Support = WearNTearSolver.GetMechanics(candidate.Material).MaxSupport;
                return candidate;
            }
            Vector3[] snaps = System.Array.ConvertAll(definition.snaps, point => position + rotation * point);
            var links = new List<StructuralEdge>();
            AppendEdges(links, snaps, _placed.Count);
            if (links.Count == 0)
            {
                candidate.ShouldCollapse = true;
                return candidate;
            }
            var nodes = _placed.Select(piece => piece.Node).Append(candidate).ToArray();
            var edges = new List<StructuralEdge>(_edges);
            edges.AddRange(links);
            WearNTearSolver.Solve(nodes, edges);
            return nodes[nodes.Length - 1];
        }

        private static StructuralNode Node(BuildDefinition def, Vector3 position, Quaternion rotation, bool grounded)
        {
            Vector3 center = position + rotation * def.Center;
            return new StructuralNode { X = center.x, Y = center.y, Z = center.z, Material = def.material, IsGrounded = grounded };
        }

        private void AppendEdges(List<StructuralEdge> edges, Vector3[] snaps, int index)
        {
            for (int i = 0; i < index; i++)
            {
                if ((snaps[0] - _placed[i].Snaps[0]).sqrMagnitude > 100f) continue;
                if (HasJoint(snaps, _placed[i].Snaps)) edges.Add(new StructuralEdge(i, index));
            }
        }

        private static bool HasJoint(Vector3[] a, Vector3[] b)
        {
            foreach (Vector3 pointA in a)
            foreach (Vector3 pointB in b)
                if ((pointA - pointB).sqrMagnitude <= JointTolerance * JointTolerance) return true;
            return false;
        }

        private void Solve(bool collapse)
        {
            _hasSolution = false;
            bool removed;
            do
            {
                removed = false;
                StructuralNode[] nodes = _placed.Select(piece => piece.Node).ToArray();
                WearNTearSolver.Solve(nodes, _edges);
                for (int i = nodes.Length - 1; i >= 0; i--)
                {
                    _placed[i].Node = nodes[i];
                    if (!collapse || !nodes[i].ShouldCollapse) continue;
                    Dismantle(_placed[i]);
                    removed = true;
                }
            } while (removed);
            TintInspected();
        }

        private void Inspect(PlacedBuilding piece)
        {
            if (piece == Inspected) return;
            if (Inspected != null)
                foreach (Renderer renderer in Inspected.GetComponentsInChildren<Renderer>())
                    renderer.SetPropertyBlock(null);
            Inspected = piece;
            TintInspected();
        }

        private void TintInspected()
        {
            if (Inspected == null) return;
            _inspection.SetColor("_BaseColor", Stability[(int)WearNTearSolver.EvaluateColor(Inspected.Node)]);
            foreach (Renderer renderer in Inspected.GetComponentsInChildren<Renderer>())
                renderer.SetPropertyBlock(_inspection);
        }

        private void Dismantle(PlacedBuilding piece)
        {
            if (Inspected == piece) Inspect(null);
            int index = _placed.IndexOf(piece);
            _placed.RemoveAt(index);
            for (int i = _edges.Count - 1; i >= 0; i--)
            {
                StructuralEdge edge = _edges[i];
                if (edge.IndexA == index || edge.IndexB == index)
                {
                    _edges.RemoveAt(i);
                    continue;
                }
                _edges[i] = new StructuralEdge(edge.IndexA > index ? edge.IndexA - 1 : edge.IndexA,
                    edge.IndexB > index ? edge.IndexB - 1 : edge.IndexB);
            }
            _save.Entities.Remove(piece.Record.EntityId);
            piece.gameObject.SetActive(false);
            _drop(piece.Definition.Cost, piece.transform.position + Vector3.up * .25f);
            if (piece.Definition.IsWorkbench && piece.Level > 1)
            {
                foreach (ItemAmount amount in Workshop.UpgradeCost)
                    _drop(amount, piece.transform.position + Vector3.up * .25f);
            }
            Object.Destroy(piece.gameObject);
        }

        private static bool Overlaps(BuildDefinition definition, Vector3 position, Quaternion rotation)
        {
            foreach (BuildPart part in definition.parts)
            {
                Vector3 half = (part.size - Clearance) * .5f;
                foreach (Collider collider in Physics.OverlapBox(position + rotation * part.center, half,
                    rotation * part.Rotation, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                {
                    if (collider.GetComponent<HeightmapChunk>() != null) continue;
                    return true;
                }
            }
            return false;
        }

        private static bool IsNaturalAnchor(Collider collider) =>
            collider.GetComponent<HeightmapChunk>() != null || collider.GetComponent<TreeBase>() != null ||
            collider.GetComponent<MineableRock>() != null;

        private static bool IsGrounded(BuildDefinition definition, Vector3 position, Quaternion rotation)
        {
            foreach (Vector3 point in definition.snaps)
            {
                Vector3 contact = position + rotation * point;
                foreach (RaycastHit hit in Physics.RaycastAll(contact + Vector3.up * .14f, Vector3.down, .29f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    if (IsNaturalAnchor(hit.collider)) return true;
            }
            return false;
        }

        private void Spawn(BuildDefinition definition, EntityData record, Vector3 position, Quaternion rotation, StructuralNode node)
        {
            GameObject obj = CreateGeometry(definition, false);
            obj.transform.SetPositionAndRotation(position, rotation);
            var piece = obj.AddComponent<PlacedBuilding>();
            piece.Initialize(definition, record, node);
            AppendEdges(_edges, piece.Snaps, _placed.Count);
            _placed.Add(piece);
        }

        private GameObject CreateGeometry(BuildDefinition definition, bool ghost)
        {
            var obj = new GameObject(definition.label);
            obj.transform.SetParent(_root, false);
            foreach (BuildPart part in definition.parts)
            {
                GameObject shape = GameObject.CreatePrimitive(part.cylinder ? PrimitiveType.Cylinder : PrimitiveType.Cube);
                if (ghost || part.cylinder)
                {
                    // 圆柱使用与放置查询一致的保守盒体，预览对象没有碰撞。
                    Collider collider = shape.GetComponent<Collider>();
                    collider.enabled = false;
                    Object.Destroy(collider);
                    if (!ghost) shape.AddComponent<BoxCollider>().size = new Vector3(1f, 2f, 1f);
                }
                shape.transform.SetParent(obj.transform, false);
                shape.transform.localPosition = part.center;
                shape.transform.localRotation = part.Rotation;
                shape.transform.localScale = part.cylinder ? new Vector3(part.size.x, part.size.y * .5f, part.size.z) : part.size;
                shape.GetComponent<Renderer>().sharedMaterial = ghost ? _previewMaterial : _materials[part.tone];
            }
            return obj;
        }
    }
}
