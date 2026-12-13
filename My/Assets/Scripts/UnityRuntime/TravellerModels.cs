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
            private string _action;
            private float _elapsed;
            private float _phase;
            private readonly MaterialPropertyBlock _color = new MaterialPropertyBlock();
            private readonly List<MeshRenderer> _renderers=new List<MeshRenderer>();

            internal Figure(Transform root, Dictionary<string,Motion> clips)
            {
                Root=root;
                _clips=clips;
            }

            public void Add(MeshRenderer renderer) => _renderers.Add(renderer);
            public void Flash(float power)
            {
                _color.SetFloat("_Glow",power);
                foreach(var renderer in _renderers) renderer.SetPropertyBlock(_color);
            }
            public void Play(string action) { _action=action; _elapsed=0; }
            public void Animate(float speed,bool air,bool parry,bool sailing)
            {
                float dt=Time.deltaTime;
                _elapsed+=dt;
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

            public void Roam(float time,float pace,float windup=0)
            {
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
        public void Dispose()
        {
            foreach (var model in _library.Values)
            foreach (var part in model)
                if(part.Geometry!=null) Object.Destroy(part.Geometry);
            Object.Destroy(_pigment);
        }
    }
}
