using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShanHai.UnityRuntime
{
    // 读取 huangxu.py 导出的米制刚性关节网格。所有实例共享几何，换装仅重建关节树。
    internal sealed class TravellerModels
    {
        private sealed class Part
        {
            public string Id, Parent;
            public Vector3 Pivot;
            public Mesh Geometry;
        }
        internal sealed class Motion
        {
            public float Duration;
            public string[] Joints;
            public float[] Heights;
            public Quaternion[,] Keys;
        }
        private readonly Dictionary<string,Part[]> _library = new Dictionary<string,Part[]>();
        private readonly Dictionary<string,Motion> _motions = new Dictionary<string,Motion>();
        private readonly Material _pigment;

        public TravellerModels()
        {
            _pigment=new Material(Resources.Load<Shader>("ShanHai/LodgePigment"));
            _pigment.SetTexture("_DetailTex",Resources.Load<Texture2D>("ShanHai/Roughspun"));
            using var input=new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("ShanHai/Travellers").bytes));
            Vector3 Point()=>new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            if(input.ReadInt32()!=0x485831) throw new InvalidDataException("行者模型版本不匹配");
            int models=input.ReadInt32();
            for(int m=0;m<models;m++)
            {
                string name=input.ReadString();
                var parts=new Part[input.ReadInt32()];
                _library.Add(name,parts);
                for(int j=0;j<parts.Length;j++)
                {
                    var part=parts[j]=new Part{ Id=input.ReadString(),Parent=input.ReadString(),Pivot=Point() };
                    int count=3*input.ReadInt32();
                    if(count==0) continue;
                    var vertices=new Vector3[count];
                    var uv=new Vector2[count];
                    var indices=new int[count];
                    var colors=new Color32[count];
                    for(int i=0;i<count;i+=3)
                    {
                        Color32 c=new Color32(input.ReadByte(),input.ReadByte(),input.ReadByte(),80);
                        for(int k=i;k<i+3;k++)
                        {
                            colors[k]=c;
                            vertices[k]=Point();
                            indices[k]=k;
                        }
                        Vector3 n=Vector3.Cross(vertices[i+1]-vertices[i],vertices[i+2]-vertices[i]);
                        float x=Mathf.Abs(n.x), y=Mathf.Abs(n.y), z=Mathf.Abs(n.z);
                        for(int k=i;k<i+3;k++)
                        {
                            var v=vertices[k];
                            uv[k]=new Vector2(x>=y && x>=z?v.z:v.x, y>x && y>=z?v.z:v.y)*1.13f;
                        }
                    }
                    var mesh=new Mesh{name=name+"."+part.Id,vertices=vertices,uv=uv,colors32=colors,triangles=indices};
                    mesh.RecalculateNormals();
                    mesh.UploadMeshData(true);
                    part.Geometry=mesh;
                }
            }
            int clips=input.ReadInt32();
            for(int c=0;c<clips;c++)
            {
                string name=input.ReadString();
                float duration=input.ReadSingle();
                int joints=input.ReadInt32(), frames=input.ReadInt32();
                var clip=new Motion {Duration=duration,Joints=new string[joints],Heights=new float[frames],
                    Keys=new Quaternion[frames,joints]};
                for(int j=0;j<joints;j++) clip.Joints[j]=input.ReadString();
                for(int f=0;f<frames;f++)
                {
                    clip.Heights[f]=input.ReadSingle();
                    for(int j=0;j<joints;j++) clip.Keys[f,j]=Quaternion.Euler(Point());
                }
                _motions.Add(name,clip);
            }
        }

        public sealed class Figure
        {
            public readonly Transform Root;
            public readonly Dictionary<string,Transform> Bones = new Dictionary<string,Transform>();
            private readonly Dictionary<string,Motion> _clips;
            private readonly bool _isCustomModel;
            private readonly Transform _customVisual;
            private readonly Animator _customAnimator;
            private string _action;
            private float _elapsed;
            private float _phase;
            private readonly MaterialPropertyBlock _color = new MaterialPropertyBlock();
            private readonly List<Renderer> _renderers=new List<Renderer>();

            internal Figure(Transform root, Dictionary<string,Motion> clips, bool isCustomModel = false, Transform customVisual = null, Animator customAnimator = null)
            {
                Root=root;
                _clips=clips;
                _isCustomModel=isCustomModel;
                _customVisual=customVisual;
                _customAnimator=customAnimator;
            }

            public void Add(Renderer renderer) => _renderers.Add(renderer);
            public void Flash(float power)
            {
                _color.SetFloat("_Glow",power);
                foreach(var renderer in _renderers) renderer.SetPropertyBlock(_color);
            }
            public void Play(string action)
            {
                _action=action;
                _elapsed=0;
                if (_isCustomModel && _customAnimator != null && _customAnimator.runtimeAnimatorController != null)
                {
                    if (action == "Strike" || action == "Swing" || action == "Gather") _customAnimator.SetTrigger("Attack");
                    else if (action == "Hit") _customAnimator.SetTrigger("Hit");
                }
            }
            public void Animate(float speed,bool air,bool parry,bool sailing)
            {
                float dt=Time.deltaTime;
                _elapsed+=dt;
                if (_isCustomModel)
                {
                    AnimateCustomModel(dt, speed, air, parry, sailing);
                    return;
                }
                if (_action!=null && _elapsed>=_clips[_action].Duration) _action=null;
                string loop=parry ? "Guard" : air && !sailing ? "Jump" :
                    sailing || speed<.15f ? "Idle" : speed>5.5f ? "Run" : "Walk";
                Motion cycle=_clips[loop];
                _phase=(_phase+dt/cycle.Duration)%1;
                Motion clip=_action==null ? cycle : _clips[_action];
                float frame=(_action==null?_phase:_elapsed/clip.Duration)*(clip.Heights.Length-1);
                int i=Mathf.Clamp((int)frame,0,clip.Heights.Length-2);
                float blend=1-Mathf.Exp(-dt*25);
                Transform hips=Bones["root"];
                hips.localPosition=Vector3.Lerp(hips.localPosition,Vector3.up*(.888f+Mathf.Lerp(clip.Heights[i],clip.Heights[i+1],frame-i)),blend);
                for(int j=0;j<clip.Joints.Length;j++)
                {
                    Transform bone=Bones[clip.Joints[j]];
                    Quaternion target=Quaternion.Slerp(clip.Keys[i,j],clip.Keys[i+1,j],frame-i);
                    bone.localRotation=Quaternion.Slerp(bone.localRotation,target,blend);
                }
            }

            private void AnimateCustomModel(float dt, float speed, bool air, bool parry, bool sailing)
            {
                if (_action != null && _elapsed >= 0.36f) _action = null;
                if (_customAnimator != null && _customAnimator.runtimeAnimatorController != null)
                {
                    _customAnimator.SetFloat("Speed", speed);
                    _customAnimator.SetBool("Airborne", air && !sailing);
                    _customAnimator.SetBool("Guard", parry);
                    return;
                }
                if (_customVisual == null) return;
                // 未绑骨高清模型兜底动感：呼吸起伏、奔跑踏步颠簸、挥砍突刺与举盾微蹲
                _phase += dt * (speed > 0.2f ? Mathf.Clamp(speed * 1.9f, 4f, 11f) : 2.1f);
                float bob = speed > 0.2f && !air && !sailing
                    ? Mathf.Abs(Mathf.Sin(_phase)) * 0.09f
                    : Mathf.Sin(_phase) * 0.018f;
                float lungeZ = _action != null ? Mathf.Sin((_elapsed / 0.36f) * Mathf.PI) * 0.24f : 0f;
                float pitch = parry ? -6f : (_action != null ? Mathf.Sin((_elapsed / 0.36f) * Mathf.PI) * 14f : Mathf.Clamp(speed * 1.4f, 0f, 10f));
                float roll = speed > 0.2f && !air && !sailing ? Mathf.Sin(_phase) * 4.5f : 0f;

                float blend = 1f - Mathf.Exp(-dt * 16f);
                _customVisual.localPosition = Vector3.Lerp(_customVisual.localPosition, new Vector3(0f, bob, lungeZ), blend);
                _customVisual.localRotation = Quaternion.Slerp(_customVisual.localRotation, Quaternion.Euler(pitch, 0f, roll), blend);
            }

            public void Roam(float time,float pace,float windup=0)
            {
                if (_isCustomModel)
                {
                    if (_customAnimator != null && _customAnimator.runtimeAnimatorController != null)
                    {
                        _customAnimator.SetFloat("Speed", pace * 4f);
                        _customAnimator.SetFloat("Windup", windup);
                        return;
                    }
                    if (_customVisual != null)
                    {
                        float hop = Mathf.Abs(Mathf.Sin(time * 7.2f)) * pace * 0.11f;
                        float pitch = -windup * 16f + Mathf.Sin(time * 7.2f) * pace * 5f;
                        float sway = Mathf.Sin(time * 3.6f) * pace * 5f;
                        _customVisual.localPosition = new Vector3(0f, hop + windup * 0.12f, 0f);
                        _customVisual.localRotation = Quaternion.Euler(pitch, 0f, sway);
                    }
                    return;
                }
                float beat=Mathf.Sin(time*6.7f)*pace;
                if(Bones.TryGetValue("head",out Transform head))
                    head.localRotation=Quaternion.Euler(Mathf.Sin(time*3)*6-windup*31,Mathf.Sin(time)*11,0);
                if(!Bones.TryGetValue("armL",out Transform left)) return;
                left.localRotation=Quaternion.Euler(beat*28-windup*82,0,-beat*10);
                Bones["armR"].localRotation=Quaternion.Euler(-beat*28-windup*82,0,beat*10);
                Bones["hipR"].localRotation=Quaternion.Euler(beat*32,0,0);
                Bones["hipL"].localRotation=Quaternion.Euler(-beat*32,0,0);
            }
            public void Release()
            {
                if (Root==null) return;
                Root.gameObject.SetActive(false);
                Object.Destroy(Root.gameObject);
            }
        }

        public Figure Spawn(string name, Transform parent)
        {
            Transform root=new GameObject(name).transform;
            root.SetParent(parent,false);

            // 优先热插拔检测：若存在 Resources/ShanHai/CustomModels/{name}（.fbx / .obj / .glb / .prefab），自动替代方块木偶模型
            GameObject customPrefab = Resources.Load<GameObject>($"ShanHai/CustomModels/{name}");
            if (customPrefab != null)
            {
                return SpawnCustomModel(name, root, customPrefab);
            }

            var actor=new Figure(root,_motions);
            foreach(var part in _library[name])
            {
                Transform bone=new GameObject(part.Id).transform;
                bone.SetParent(part.Parent.Length==0 ? root : actor.Bones[part.Parent],false);
                bone.localPosition=part.Pivot;
                actor.Bones.Add(part.Id,bone);
                if(part.Geometry==null)continue;
                bone.gameObject.AddComponent<MeshFilter>().sharedMesh=part.Geometry;
                MeshRenderer renderer=bone.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=_pigment;
                actor.Add(renderer);
            }
            return actor;
        }

        private Figure SpawnCustomModel(string name, Transform root, GameObject prefab)
        {
            var holder = new GameObject("CustomVisual").transform;
            holder.SetParent(root, false);

            GameObject instance = Object.Instantiate(prefab, holder, false);
            instance.name = name + "_HD";

            // 自动清理导入模型可能附带的冗余物理碰撞体，避免干扰 CharacterController 与 CapsuleCollider
            foreach (var col in instance.GetComponentsInChildren<Collider>(true))
                Object.Destroy(col);

            // 自动测量包围盒，按角色类别标准化现实身高并将脚底对齐 y = 0
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                float h = b.size.y;
                float targetHeight = GetExpectedModelHeight(name);
                if (h > 0.05f && targetHeight > 0f)
                {
                    Vector3 centerLocal = root.InverseTransformPoint(b.center);
                    float bottomLocal = root.InverseTransformPoint(b.min).y;
                    float scale = targetHeight / h;
                    instance.transform.localScale *= scale;
                    instance.transform.localPosition = new Vector3(
                        -centerLocal.x * scale,
                        -bottomLocal * scale,
                        -centerLocal.z * scale);
                }
            }

            var animator = instance.GetComponentInChildren<Animator>();
            var actor = new Figure(root, _motions, isCustomModel: true, customVisual: holder, customAnimator: animator);
            actor.Bones["root"] = holder;

            // 自动确保漫反射贴图正确绑定（防止 .obj 导入材质丢贴图或塑料反光），并保留复古像素清晰感
            Texture2D fallbackAlbedo = Resources.Load<Texture2D>($"ShanHai/CustomModels/{name}_albedo");
            if (fallbackAlbedo != null) fallbackAlbedo.filterMode = FilterMode.Point;
            foreach (var r in renderers)
            {
                foreach (var mat in r.materials)
                {
                    if (mat == null) continue;
                    if (fallbackAlbedo != null && mat.mainTexture == null)
                        mat.mainTexture = fallbackAlbedo;
                    else if (mat.mainTexture != null)
                        mat.mainTexture.filterMode = FilterMode.Point;
                    if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.16f);
                    if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
                    if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
                }
                actor.Add(r);
            }
            return actor;
        }

        private static float GetExpectedModelHeight(string name)
        {
            if (string.IsNullOrEmpty(name)) return 1.75f;
            if (name.StartsWith("M") || name.StartsWith("F")) return 1.78f; // 巡荒者主角
            if (name == "Beast7") return 1.45f;                             // 桃源白鹿
            if (name == "Beast9") return 1.90f;                             // 幽林山精
            if (name.StartsWith("Beast")) return 3.20f;                     // 七域山海神兽 Boss
            if (name.StartsWith("Ship")) return 2.40f;                      // 东海舟船
            return 0f;
        }
        public void Dispose()
        {
            foreach (var model in _library.Values)
            foreach (var part in model)
                if(part.Geometry!=null) Object.Destroy(part.Geometry);
            Object.Destroy(_pigment);
        }
    }
}
