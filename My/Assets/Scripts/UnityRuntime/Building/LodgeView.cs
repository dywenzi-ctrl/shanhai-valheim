using System.Collections.Generic;
using System.Linq;
using ShanHai.Core.Gameplay;
using ShanHai.Core.Inventory;
using ShanHai.Core.Persistence;
using ShanHai.Core.World;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>按存档装配建木南驿。所有场景交互均使用简化的米制碰撞体。</summary>
    internal sealed class LodgeView : MonoBehaviour
    {
        private readonly Dictionary<string, Transform> _models = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Transform> _templates = new Dictionary<string, Transform>();
        private Material _paint;

        private Transform _pine;
        private Transform _bamboo;
        private Transform _mineral;
        private Transform _bird;
        private Transform _leftWing;
        private Transform _rightWing;
        private Transform _traveller;
        private Transform _leftLeg;
        private Transform _rightLeg;
        private float _stride;
        private Light _light;
        private AudioSource _chime;
        private AudioClip _note;
        public bool Available { get; private set; }
        public Vector3 Door => transform.TransformPoint(0, .6f, -2.3f);
        public Vector3 Spawn => transform.TransformPoint(0, 1.3f, -5.7f);
        public bool Inside(Vector3 point)
        {
            Vector3 p = transform.InverseTransformPoint(point);
            return Mathf.Abs(p.x) < 2.75f && Mathf.Abs(p.z) < 1.95f && p.y > .6f && p.y < 3.3f;
        }

        public bool Protects(Vector3 point, float radius)
        {
            if (!Available) return false;
            Vector3 p = transform.InverseTransformPoint(point);
            return Mathf.Abs(p.x) < 8.2f + radius && p.z > -6.7f - radius && p.z < 4.2f + radius;
        }

        public bool Reserves(Vector3 point)
        {
            if (!Available) return false;
            Vector3 p = transform.InverseTransformPoint(point);
            bool entrance = Mathf.Abs(p.x) < 1.2f && p.z >= -6.6f && p.z <= -3.2f;
            bool hall = Mathf.Abs(p.x) < 3.05f && p.z > -3.2f && p.z < 2.1f;
            return (entrance || hall) && p.y < 4f;
        }

        public void Initialize(WorldSaveState save, EntityData record, WorldGenerator generator,
            Transform player, SurvivalDemo survival, JingweiLodge lodge)
        {
            Available = SelectSite(save, record, generator);
            LoadParts();
            foreach (string name in _models.Keys)
            {
                if (!name.StartsWith("Stock") && !name.StartsWith("Piece_")) continue;
                Transform template = Pivot(name, transform, Vector3.zero);
                template.gameObject.SetActive(false);
                _templates.Add(name, template);
            }
            Transform tree = Pivot("JianMu", null, new Vector3(0,generator.GetHeight(0,0),0));
            tree.localScale = new Vector3(.86f,.63f,.86f);
            Box(tree, new Vector3(0,4.8f,0), new Vector3(2.56f,9.6f,2.56f));
            Transform stele = Pivot("Stele", transform, Vector3.zero);
            stele.gameObject.SetActive(false);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * 45;
                Vector3 position = Quaternion.Euler(0,-angle,0) * Vector3.right * 14;
                position.y = generator.GetHeight(position.x, position.z);
                Transform pillar = Instantiate(stele, position, Quaternion.Euler(0, -angle, 0));
                Box(pillar, Vector3.up * 2.4f, new Vector3(1.1f,5.2f,2.2f));
                pillar.gameObject.SetActive(true);
            }
            _pine = Pivot("Pine", transform, Vector3.zero);
            _bamboo = Pivot("Bamboo", transform, Vector3.zero);
            _mineral = Pivot("Mineral",transform,Vector3.zero);
            _mineral.gameObject.SetActive(false);
            _pine.gameObject.SetActive(false);
            _bamboo.gameObject.SetActive(false);
            _traveller = Pivot("Traveller", player, Vector3.down);
            _leftLeg = Pivot("LeftFoot", player, Vector3.down * .35f, .65f);
            _rightLeg = Pivot("RightFoot", player, Vector3.down * .35f, .65f);
            if (!Available) return;
            foreach (string part in new[] { "Hall", "Grove", "Basin", "Tiles", "Screens", "Lotus", "Lanterns" })
                Pivot(part, transform, Vector3.zero);

            var petals = new GameObject("落英");
            petals.transform.SetParent(transform, false);
            petals.AddComponent<Meadow>().Petals();
            _bird = Pivot("Bird", transform, Vector3.zero);
            _leftWing = Pivot("BirdLeft", _bird, Vector3.left * .09f);
            _rightWing = Pivot("BirdRight", _bird, Vector3.right * .09f);
            _chime = gameObject.AddComponent<AudioSource>();
            _chime.spatialBlend = .45f;
            _chime.minDistance = 5f;
            _note = Bell();
            _light = new GameObject("归巢灯火").AddComponent<Light>();
            _light.transform.SetParent(transform, false);
            _light.transform.localPosition = new Vector3(0, 2.7f, -.85f);
            _light.type = LightType.Point;
            _light.color = new Color(1f, .62f, .27f);
            _light.range = 6.4f;
            _light.intensity = 2.25f;
            var glow = new MaterialPropertyBlock();
            glow.SetFloat("_Glow", 1.65f);
            glow.SetFloat("_Trim", 2);
            _models["Lanterns"].GetComponent<Renderer>().SetPropertyBlock(glow);
            Colliders();
            Apply(lodge.Stage);
            Harvestable(save, survival, "Pine", -5.35f, -3.21f, ItemId.Timber);
            Harvestable(save, survival, "Mineral", 4.75f, -3.5f, ItemId.Stone);
            Harvestable(save, survival, "Bamboo", 6.6f, 1.8f, ItemId.Bamboo);
            Physics.SyncTransforms();
        }

        // 旧档沿祭坛四周寻找未动过的宅地。选址记入原背包实体，重载时不会迁移家园。
        private bool SelectSite(WorldSaveState save, EntityData record, WorldGenerator generator)
        {
            int site = record.GetInt("lodge.site", -1);
            for (int i = 0; i < 4; i++)
            {
                if (site >= 0 && i != site) continue;
                Quaternion rotation = Quaternion.Euler(0, 90 * i, 0);
                transform.SetPositionAndRotation(rotation * new Vector3(0, 16, -18), rotation);
                if (site < 0)
                {
                    if (save.Entities.Values.Any(e => e.GetString("m2.kind") == BuildingSystem.RecordKind &&
                            InPlot(new Vector3(e.PosX, e.PosY, e.PosZ)))) continue;
                    if (!IsFlat(save, generator)) continue;
                    record.SetInt("lodge.site", i);
                }
                return true;
            }
            return false;
        }

        private bool InPlot(Vector3 point)
        {
            Vector3 p = transform.InverseTransformPoint(point);
            return Mathf.Abs(p.x) < 10 && p.z >= -8 && p.z <= 6;
        }

        private bool IsFlat(WorldSaveState save, WorldGenerator generator)
        {
            for (int x = -8; x <= 8; x++)
            for (int z = -6; z <= 4; z++)
            {
                if (z < -4 && Mathf.Abs(x) > 2) continue;
                Vector3 p = transform.TransformPoint(x, 0, z);
                int wx = Mathf.RoundToInt(p.x);
                int wz = Mathf.RoundToInt(p.z);
                ZoneCoord zone = WorldGenerator.WorldToZone(wx, wz);
                float y = generator.GetHeight(wx, wz);
                if (save.TerrainDeltas.TryGetValue(zone, out TerrainDelta delta))
                    y += delta.GetHeightDelta(wx - zone.X * 64, wz - zone.Z * 64);
                if (Mathf.Abs(y - 16f) > .12f) return false;
            }
            return true;
        }

        private void LoadParts()
        {
            // 通过 FBX 里的三个单位轴消除导入器的厘米换算和坐标系差异。
            Transform rig = new GameObject("归巢模型库").transform;
            rig.gameObject.SetActive(false);
            Transform source = Instantiate(Resources.Load<GameObject>("ShanHai/Jingwei"), rig, false).transform;
            Vector3 origin = source.Find("Origin").position;
            Vector3 north = source.Find("North").position - origin;
            Vector3 up = source.Find("Up").position - origin;
            rig.rotation = Quaternion.Inverse(Quaternion.LookRotation(north, up));
            float scale = 1f / north.magnitude;
            rig.localScale = Vector3.one * scale;
            _paint = new Material(Resources.Load<Shader>("ShanHai/LodgePigment"));
            var pattern = Resources.Load<Texture2D>("ShanHai/WoodStoneGlaze");
            pattern.filterMode = FilterMode.Point;
            pattern.wrapMode = TextureWrapMode.Repeat;
            _paint.SetTexture("_DetailTex", pattern);
            foreach (MeshRenderer renderer in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.sharedMaterial = _paint;
                if (renderer.name == "Grove" || renderer.name == "Bamboo" || renderer.name == "Pine" || renderer.name == "JianMu" || renderer.name == "Traveller")
                {
                    var wind = new MaterialPropertyBlock();
                    if (renderer.name == "Traveller") wind.SetFloat("_Trim",1);
                    else wind.SetFloat("_Wind", 1);
                    if (renderer.name == "JianMu") wind.SetFloat("_Sacred",1);
                    renderer.SetPropertyBlock(wind);
                }
                _models.Add(renderer.name, renderer.transform);
            }
            // 保留导入时的旋转。镜像在模型库外层处理，避免与 FBX 的轴转换互换。
            if ((source.Find("East").position - source.Find("Origin").position).x < 0)
            {
                var mirror = new GameObject("横轴校正").transform;
                rig.SetParent(mirror, false);
                mirror.localScale = new Vector3(-1, 1, 1);
                rig = mirror;
            }
            rig.SetParent(transform, true);
        }

        private Transform Pivot(string name, Transform parent, Vector3 offset, float pivotHeight = 0)
        {
            var pivot = new GameObject(name).transform;
            Transform part = _models[name];
            part.SetParent(pivot, true);
            part.localPosition = Vector3.down * pivotHeight;
            pivot.SetParent(parent, false);
            pivot.localPosition = offset;
            return pivot;
        }

        public GameObject Model(string name, Transform parent)
        {
            Transform instance = Instantiate(_templates[name], parent, false);
            instance.localPosition = Vector3.zero;
            instance.localRotation = Quaternion.identity;
            instance.gameObject.SetActive(true);
            return instance.gameObject;
        }

        private void Colliders()
        {
            Box(transform, new Vector3(0,.25f,0), new Vector3(6,.7f,4));
            for (int i = 0; i < 3; i++)
                Box(transform, new Vector3(0, .095f*(i+1), -2.98f+.39f*i), new Vector3(2.32f,.19f*(i+1),.39f));
            Box(transform, new Vector3(0,2,1.8f), new Vector3(5.6f,2.8f,.18f));
            Box(transform, new Vector3(0,3.65f,0), new Vector3(7.35f,.25f,5.72f));
            Box(transform, new Vector3(-1.88f,.98f,1.19f), new Vector3(1.43f,.76f,.72f));
            Transform screen = _models["Screens"].parent;
            foreach (int sign in new[] { -1, 1 })
            {
                Box(screen, new Vector3(sign*2.82f,2,0), new Vector3(.2f,2.8f,3.64f));
                Box(screen, new Vector3(sign*2,.96f,-1.82f), new Vector3(1.65f,.72f,.17f));
                foreach (int side in new[] { -1, 1 })
                    Box(transform, new Vector3(sign*2.82f,2,side*1.82f), new Vector3(.36f,2.8f,.36f));
            }
            foreach (Vector3 trunk in new[] { new Vector3(-5,1,.3f), new Vector3(4.7f,1,2.65f), new Vector3(-7.7f,1,-3.4f) })
                Box(transform, trunk, new Vector3(.5f,2,.5f));
            for (int i=-4; i<=4; i++)
            {
                float width = Mathf.Sqrt(4.41f - i*i*.21f) * 2;
                Box(transform, new Vector3(5.55f,.21f,-.73f+i*.45f), new Vector3(width,.42f,.45f));
            }
        }

        private static void Box(Transform parent, Vector3 center, Vector3 size)
        {
            BoxCollider box = parent.gameObject.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        private void Harvestable(WorldSaveState save, SurvivalDemo survival, string model, float x, float z, ItemId item)
        {
            string key = "lodge.harvest." + model;
            if (save.Meta.GlobalKeys.Contains(key)) return;
            Vector3 point = transform.TransformPoint(x, 0, z);
            void Harvest()
            {
                if (!save.Meta.GlobalKeys.Add(key)) return;
                survival.Drop(new ItemAmount(item, 6), point + Vector3.up * .65f - transform.forward * .87f);
                survival.RefreshGround(point, 4);
            }
            if (item == ItemId.Stone)
            {
                Transform prop = Instantiate(_mineral,transform,false);
                prop.localPosition = new Vector3(x,0,z);
                prop.gameObject.SetActive(true);
                Box(prop, new Vector3(0,.44f,0), new Vector3(1.6f,1,1.6f));
                prop.gameObject.AddComponent<MineableRock>().OnDepleted = Harvest;
                return;
            }

            GameObject tree = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tree.transform.SetParent(transform, false);
            tree.transform.localPosition = new Vector3(x,2.27f,z);
            float width = item == ItemId.Timber ? .48f : .26f;
            tree.transform.localScale = new Vector3(width,2.3f,width);
            DecorateTree(tree, item == ItemId.Bamboo);
            tree.AddComponent<TreeBase>().OnFelled = Harvest;
        }

        // 铜铃的泛音比和衰减由采样函数给出，修缮完成依次奏宫、角、徵。
        private static AudioClip Bell()
        {
            const int rate = 24000;
            var samples = new float[rate * 2];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / rate;
                float phase = 2 * Mathf.PI * 392f * t;
                float wave = Mathf.Sin(phase) + .38f * Mathf.Sin(phase * 2.01f) + .16f * Mathf.Sin(phase * 4.12f);
                samples[i] = .4f * wave * Mathf.Min(1, t * 180) * Mathf.Exp(-3.5f * t);
            }
            AudioClip clip = AudioClip.Create("驿铃", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void Apply(LodgeStage stage, bool ring = false)
        {
            if (ring)
            {
                _chime.pitch = stage == LodgeStage.Pond ? 1 : stage == LodgeStage.Lamps ? 1.25f : 1.5f;
                _chime.PlayOneShot(_note);
            }
            _models["Screens"].parent.gameObject.SetActive(stage != LodgeStage.Screens);
            _models["Lotus"].parent.gameObject.SetActive(stage == LodgeStage.Lamps || stage == LodgeStage.Home);
            _models["Lanterns"].parent.gameObject.SetActive(stage == LodgeStage.Home);
            _light.enabled = stage == LodgeStage.Home;
        }

        public void DecorateRock(GameObject rock)
        {
            Transform model = Instantiate(_mineral,rock.transform,false);
            model.localPosition = Vector3.down * .21f;
            model.localScale = new Vector3(.59f,.79f,.61f);
            model.localRotation = Quaternion.Euler(0, rock.transform.position.x*29, 0);
            rock.GetComponent<Renderer>().enabled = false;
            model.gameObject.SetActive(true);
        }

        public void DecorateTree(GameObject tree, bool bamboo)
        {
            Transform model = Instantiate(bamboo ? _bamboo : _pine, tree.transform, false);
            Vector3 size = tree.transform.localScale;
            float scale = size.y * 2 / (bamboo ? 4.78f : 4.25f);
            model.localPosition = Vector3.down;
            model.localRotation = Quaternion.Euler(0,tree.transform.position.z * 47,0);
            model.localScale = new Vector3(scale / size.x, scale / size.y, scale / size.z);
            tree.GetComponent<Renderer>().enabled = false;
            model.gameObject.SetActive(true);
        }

        public void Animate(float speed, bool home)
        {
            _stride += speed * Time.deltaTime * 2.5f;
            float walk = Mathf.Clamp01(speed / 2);
            float swing = Mathf.Sin(_stride) * 29 * walk;
            _leftLeg.localRotation = Quaternion.Euler(swing,0,0);
            _rightLeg.localRotation = Quaternion.Euler(-swing,0,0);
            _traveller.localPosition = Vector3.down * (1 - .044f*walk*Mathf.Abs(Mathf.Sin(_stride)) - .009f*Mathf.Sin(Time.time*2.4f));
            _traveller.localRotation = Quaternion.Euler(walk * 6, 4 * walk * Mathf.Sin(_stride), swing * .064f);
            if (!Available) return;
            float t = Time.time;
            float phase = t * .65f;
            Vector3 target = home ? new Vector3(0,2.16f,-1.6f) : new Vector3(0,2.23f,-3.25f);
            _bird.localPosition = target + new Vector3(Mathf.Sin(phase)*1.15f, Mathf.Sin(t*2)*.16f, Mathf.Cos(phase)*.52f);
            _bird.localRotation = Quaternion.Euler(5*Mathf.Sin(t*3),-40*Mathf.Cos(phase),12*Mathf.Sin(phase));
            float flap = Mathf.Sin(t*12) * 33;
            _leftWing.localRotation = Quaternion.Euler(0,0,flap);
            _rightWing.localRotation = Quaternion.Euler(0,0,-flap);
        }

        private void OnDestroy()
        {
            if (_note != null) Destroy(_note);
            if (_paint != null) Destroy(_paint);
        }
    }
}
