using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShanHai.UnityRuntime
{
    // 只合并表现网格。单件的碰撞、吸附、实体和承重节点一直保留，巡检时直接切换可见性。
    internal sealed class BuildingBatches
    {
        private const int Minimum = 6;
        private const float CellSize = 24f;
        private readonly Transform _root;
        private readonly Dictionary<(int,int,Material),Cell> _cells = new Dictionary<(int,int,Material),Cell>();
        private readonly Dictionary<PlacedBuilding,Cell> _owners = new Dictionary<PlacedBuilding,Cell>();
        private readonly HashSet<Cell> _pending = new HashSet<Cell>();
        private Cell _inspecting;

        private sealed class Cell
        {
            public (int,int,Material) Key;
            public readonly List<MeshFilter> Parts = new List<MeshFilter>();
            public MeshRenderer Combined;
            public Mesh Mesh;
            public float ReadyAt;

            public void ShowCombined(bool show)
            {
                if (Combined == null || Combined.enabled == show) return;
                Combined.enabled = show;
                foreach (MeshFilter part in Parts)
                    if (part != null) part.GetComponent<MeshRenderer>().enabled = !show;
            }

            public void Release()
            {
                ShowCombined(false);
                if (Combined != null) Object.Destroy(Combined.gameObject);
                if (Mesh != null) Object.Destroy(Mesh);
                Combined = null;
                Mesh = null;
            }
        }

        public BuildingBatches(Transform root) => _root = root;

        public void Add(PlacedBuilding piece)
        {
            var part = piece.GetComponentInChildren<MeshFilter>();
            if (part == null || part.sharedMesh == null || !part.sharedMesh.isReadable ||
                part.sharedMesh.subMeshCount != 1) return;
            Vector3 p = piece.transform.position;
            var key = (Mathf.FloorToInt(p.x/CellSize),Mathf.FloorToInt(p.z/CellSize),
                part.GetComponent<MeshRenderer>().sharedMaterial);
            if (!_cells.TryGetValue(key,out Cell cell))
                _cells.Add(key,cell = new Cell { Key = key });
            Invalidate(cell);
            cell.Parts.Add(part);
            _owners.Add(piece,cell);
        }

        public void Remove(PlacedBuilding piece)
        {
            if (!_owners.TryGetValue(piece,out Cell cell)) return;
            Invalidate(cell);
            cell.Parts.Remove(piece.GetComponentInChildren<MeshFilter>());
            _owners.Remove(piece);
            if (cell.Parts.Count > 0) return;
            _pending.Remove(cell);
            _cells.Remove(cell.Key);
        }

        private void Invalidate(Cell cell)
        {
            cell.Release();
            cell.ReadyAt = Time.unscaledTime+.45f;
            _pending.Add(cell);
        }

        public void Inspect(PlacedBuilding piece)
        {
            Cell next = null;
            if (piece != null) _owners.TryGetValue(piece,out next);
            if (_inspecting == next) return;
            _inspecting?.ShowCombined(true);
            _inspecting = next;
            next?.ShowCombined(false);
        }

        // 放置一组构件或发生连锁坍塌后，每帧最多重建一个受影响分区。
        public void FlushOne()
        {
            Cell ready = null;
            foreach (Cell cell in _pending)
                if (Time.unscaledTime >= cell.ReadyAt && cell != _inspecting) { ready = cell; break; }
            if (ready == null) return;
            _pending.Remove(ready);
            if (ready.Parts.Count < Minimum) return;

            var inputs = new CombineInstance[ready.Parts.Count];
            int vertices = 0;
            Matrix4x4 toRoot = _root.worldToLocalMatrix;
            for (int i=0; i<inputs.Length; i++)
            {
                MeshFilter part = ready.Parts[i];
                inputs[i] = new CombineInstance
                {
                    mesh = part.sharedMesh,
                    transform = toRoot * part.transform.localToWorldMatrix
                };
                vertices += part.sharedMesh.vertexCount;
            }
            if (vertices > 65535 && !SystemInfo.supports32bitsIndexBuffer) return;
            ready.Mesh = new Mesh
            {
                name = "庭院构件",
                indexFormat = vertices > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            ready.Mesh.CombineMeshes(inputs,true,true,false);
            if (ready.Mesh.vertexCount == 0) { ready.Release(); return; }
            ready.Mesh.UploadMeshData(true);
            var go = new GameObject("庭院合批");
            go.transform.SetParent(_root,false);
            go.AddComponent<MeshFilter>().sharedMesh = ready.Mesh;
            ready.Combined = go.AddComponent<MeshRenderer>();
            ready.Combined.enabled = false;
            ready.Combined.sharedMaterial = ready.Parts[0].GetComponent<MeshRenderer>().sharedMaterial;
            ready.ShowCombined(true);
        }

        public void Dispose()
        {
            foreach (var cell in _cells.Values) cell.Release();
        }
    }
}
