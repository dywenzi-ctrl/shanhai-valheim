using ShanHai.Core.Gameplay;
using ShanHai.Core.World;
using UnityEngine;
using Figure = ShanHai.UnityRuntime.TravellerModels.Figure;

namespace ShanHai.UnityRuntime
{
    internal sealed partial class SurvivalDemo
    {
        private Pilgrimage _route;
        private WorldGenerator _world;
        private TravellerModels _models;
        private Figure _hero, _spirit, _boat, _buoy, _glyph, _marker;
        private readonly Figure[] _cache = new Figure[5];
        private readonly Figure[] _fauna = new Figure[4];
        private Transform _field;
        private CharacterController _walker;
        private Vector3 _altar, _home, _impact;
        private MountainDuel _duel;
        private LineRenderer _ring;
        private AudioSource _sound;
        private AudioClip _tone;
        private Mesh _islandMesh;
        private bool _guard, _lodgeTrack, _wasFlashing;
        private CombatActor _actor;
        private float _hp { get => _actor.Health; set => _actor.Health=value; }
        public bool Guarding => _guard;
        public float GearBonus => _route.Gear*2;
        public bool PauseWildlife => MenuOpen || Fighting || Sailing;
        public Vector3 ShrinePosition => _altar;
        public void Swing() => _hero.Play("Strike");
        public void Wound() { _hero.Play("Hit"); _restTime=0; _stagger=.25f; }
        public void Retreat() => Travel(true);
        public Figure Wildlife(bool hostile,Transform parent)
        {
            var animal=_models.Spawn(hostile?"Beast9":"Beast7",parent);
            animal.Root.localPosition=Vector3.down*.75f;
            return animal;
        }

        private float _guardTime, _recovery, _restTime, _stagger, _dodge, _strikeDelay, _threat;
        private float _boarLife, _alarm, _pursuit, _flee;
        private bool WildThreat => _fauna[3]!=null && InField && _route.Step==JourneyStep.Offer && _route.Index<6;
        private int _gate => _route.Buoys;
        public System.Action<Vector3,float> Warp;
        public bool Fleet => _route.Has(0);
        public bool Woodsman => _route.Has(1);
        public bool Swimmer => _route.Has(2);
        public bool Farsight => _route.Has(5);
        public bool Sailing => _boat!=null;
        public float BoatSpeed => 8+_route.Ship*2;
        private bool InField => !Sailing && Range(_altar)<32;
        private bool Fighting => _duel!=null && InField;
        private bool Hazard => InField && (_route.Index==2 || _route.Index==3) &&
            !_route.Has(_route.Index) && _route.Gear<=_route.Index;
        private static float Flat(Vector3 delta) => new Vector2(delta.x,delta.z).magnitude;
        private float Range(Vector3 point) => Flat(point-_player.position);
        private Vector3 Ground(Vector3 point)
        {
            if (_route.Index==6 && Flat(point-_altar)<29) return new Vector3(point.x,1,point.z);
            point.y=_world.GetHeight(point.x,point.z);
            int x=Mathf.RoundToInt(point.x), z=Mathf.RoundToInt(point.z);
            var zone=WorldGenerator.WorldToZone(x,z);
            if (_save.TerrainDeltas.TryGetValue(zone,out var delta))
                point.y+=delta.GetHeightDelta(x-zone.X*64,z-zone.Z*64);
            return point;
        }

        private void InitializeRoute(WorldGenerator world)
        {
            _world=world;
            _walker=_player.GetComponent<CharacterController>();
            _home=_player.position;
            _actor=_player.gameObject.AddComponent<CombatActor>();
            _hp=_playerData.GetFloat("hx.health");
            if (_hp<=0 || _hp>_meals.MaxHealth) _hp=_meals.MaxHealth;
            _models=new TravellerModels();
            _sound=gameObject.AddComponent<AudioSource>();
            _sound.playOnAwake=false;
            _tone=AudioClip.Create("磬",11025,1,22050,false);
            var data=new float[11025];
            for (int i=0;i<data.Length;i++)
            {
                float t=i/22050f;
                data[i]=Mathf.Sin(1382*t)*Mathf.Exp(-11*t)*Mathf.Min(t*120,1)
                    +.24f*Mathf.Sin(3302*t)*Mathf.Exp(-24*t);
            }
            _tone.SetData(data,0);
            EquipModel();
            for (int i=0;i<_route.Seals;i++) SetStone(i,false);
            CreateField();
            if (!_route.Created || _route.Step==JourneyStep.Fate) OpenJournal();
        }

        private void Chime(float pitch)
        {
            _sound.pitch=pitch;
            _sound.PlayOneShot(_tone,.42f);
        }

        private void EquipModel()
        {
            _hero?.Release();
            _hero=_models.Spawn((_route.Female?"F":"M")+_route.Outfit,_player);
            _hero.Root.localPosition=Vector3.down;
        }

        private Figure Place(string id,Vector3 at,Transform parent=null,float glow=0)
        {
            var figure=_models.Spawn(id,parent==null ? transform : parent);
            figure.Root.position=at;
            if (glow>0) figure.Flash(glow);
            return figure;
        }

        private void SetStone(int i,bool active)
        {
            Vector3 position=Quaternion.Euler(0,-45*i,0)*Vector3.right*12.35f;
            var mark=Place("Seal",Ground(position),transform,active ? 2.7f : .55f);
            mark.Root.forward=-position;
            if (active) _marker=mark;
        }

        private void CreateField()
        {
            if (_field!=null)
            {
                _field.gameObject.SetActive(false);
                Destroy(_field.gameObject);
            }
            _field=new GameObject(_route.Land.Name).transform;
            _field.SetParent(transform,false);
            var site=SurveyRoute.Find(_world,_route.Index);
            _altar=new Vector3(site.X,0,site.Z);
            _altar=Ground(_altar);
            var shrine=Place("Shrine",_altar,_field);
            if (_route.Index==6)
            {
                var island=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                island.name="归墟石盘";
                island.transform.SetParent(_field,false);
                island.transform.position=_altar-Vector3.up*2;
                island.transform.localScale=new Vector3(58,2,58);
                island.GetComponent<Collider>().enabled=false;
                var filter=island.GetComponent<MeshFilter>();
                var rock=Instantiate(filter.sharedMesh);
                var colors=new Color32[rock.vertexCount];
                var uv=rock.uv;
                for(int k=0;k<colors.Length;k++)
                {
                    colors[k]=new Color32(76,89,89,80);
                    uv[k]*=32;
                }
                rock.colors32=colors;
                rock.uv=uv;
                filter.sharedMesh=rock;
                _islandMesh=rock;
                island.AddComponent<MeshCollider>().sharedMesh=rock;
                island.GetComponent<Renderer>().sharedMaterial=shrine.Root.GetComponentInChildren<Renderer>().sharedMaterial;
                for(int i=0;i<12;i++)
                {
                    Vector3 point=_altar+Quaternion.Euler(0,30*i,0)*Vector3.forward*25;
                    Place("Seal",point,_field,1).Root.localScale=Vector3.one*2;
                }
            }
            _glyph=Place("Seal",Ground(_altar-Vector3.forward*14),_field,1.45f);
            _glyph.Root.gameObject.SetActive(_route.Step==JourneyStep.Seek);
            for(int i=0;i<_cache.Length;i++)
            {
                _cache[i]=null;
                if (_route.Index==6 || i>=_route.Land.Required || _route.Collected(i)) continue;
                Vector3 spot=Ground(_altar+Quaternion.Euler(0,58+360*i/_route.Land.Required,0)*Vector3.forward*(12+3*(i%2)));
                _cache[i]=Place("Offering"+_route.Index,spot+Vector3.up*.45f,_field,1.4f);
                _cache[i].Root.gameObject.SetActive(_route.Step==JourneyStep.Offer);
            }
            _boarLife=18+_route.Index*4;
            _alarm=_pursuit=_flee=0;
            for(int i=0;i<_fauna.Length;i++)
            {
                _fauna[i]=null;
                if (_route.Index==6) continue;
                int kind=i==3 ? 8+_route.Index%3 : _route.Index==0 ? 7 : 7+(_route.Index+i)%4;
                _fauna[i]=Place("Beast"+kind,Ground(_altar+Vector3.right*(12+i*2)),_field);
            }
            if (_route.Step==JourneyStep.Token) SetStone(_route.Index,true);
            if (_route.Step==JourneyStep.Duel) BeginDuel();
        }

        private void BeginDuel()
        {
            _duel=new MountainDuel(_route.Index);
            _spirit=Place("Beast"+_route.Index,Ground(_altar-Vector3.forward*4),_field);
            _spirit.Root.localScale=Vector3.one*1.35f;
            _ring=_spirit.Root.gameObject.AddComponent<LineRenderer>();
            _ring.sharedMaterial=_spirit.Root.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            _ring.loop=true;
            _ring.positionCount=64;
            _ring.widthMultiplier=.17f;
            _ring.useWorldSpace=true;
            _ring.enabled=false;
            _threat=0;
        }

        private void FinishDuel(bool peace)
        {
            if (!_route.Resolve(peace,_duel.Parries,_duel.Life<=0)) return;
            // 生态门槛按山神遭遇完成计，和解的决议单独保存。
            _save.Meta.GlobalKeys.Add($"defeated_t{_route.Index+1}_boss");
            if (peace) _save.Meta.GlobalKeys.Add($"peace_t{_route.Index+1}_boss");
            _spirit.Release();
            _spirit=null;
            _duel=null;
            _strikeDelay=0;
            Chime(2.4f);
            _hero.Play("Salute");
            if (_route.Step==JourneyStep.Fate) OpenJournal();
            else
            {
                SetStone(_route.Index,true);
                Notify((peace?"山神回应了你的礼敬":"山神归伏")+"，带信物回奠山台。按 J 归驿");
            }
            _saveGame();
        }

        private void Depart()
        {
            if (Sailing || (!_route.AtSea && !_route.SetSail())) return;
            _menu=ScreenMode.World;
            _hammer=false;
            _lodgeTrack=false;
            Warp(new Vector3(-224+54*_gate,1.33f,_gate==2?9961:9945),_gate==2?110:_gate==1?70:90);
            _boat=_models.Spawn("Ship"+_route.Ship,_player);
            _boat.Root.localPosition=Vector3.down*1.26f;
            NextBuoy();
            _saveGame();
        }

        private void NextBuoy()
        {
            _buoy?.Release();
            _buoy=Place("Seal",new Vector3(-170+54*_gate,.12f,9945+(_gate==1?16:-4)),transform,2.8f);
            _buoy.Root.localScale=Vector3.one*2.6f;
            _buoy.Root.forward=Vector3.left;
        }

        private void LeaveBoat()
        {
            _boat?.Release();
            _buoy?.Release();
            _boat=_buoy=null;
        }

        private void Travel(bool home)
        {
            if (Sailing && home)
            {
                _route.TurnBack();
                _saveGame();
            }
            LeaveBoat();
            _hammer=false;
            _menu=ScreenMode.World;
            _lodgeTrack=false;
            Warp(home?_home:Ground(_altar-Vector3.forward*19)+Vector3.up*1.5f,home?_view.transform.eulerAngles.y:0);
        }

        private int NextOffering()
        {
            float best=float.MaxValue;
            int pick=-1;
            for(int i=0;i<_cache.Length;i++)
            {
                if (_cache[i]==null) continue;
                float d=Range(_cache[i].Root.position);
                if (d<best) { pick=i; best=d; }
            }
            return pick;
        }
        public void Gather() => _hero.Play("Gather");
        private bool JourneyInput()
        {
            if (Sailing) return true;
            if (Input.GetKeyDown(KeyCode.L) && _view.Available)
            {
                _lodgeTrack=!_lodgeTrack;
                Notify(_lodgeTrack ? "追踪归巢驿，再按 L 切回巡荒" : "继续巡荒");
            }
            if (Input.GetKeyDown(KeyCode.Y) && _hp<_meals.MaxHealth && _route.UseHerb())
            {
                _hp=Mathf.Min(_meals.MaxHealth,_hp+18);
                Chime(1.32f);
                _saveGame();
            }
            if ((Fighting || WildThreat) && !_hammer && _recovery<=0)
            {
                if (Input.GetKeyDown(KeyCode.LeftControl) && Stamina>=10)
                {
                    Stamina-=10;
                    _dodge=.33f;
                    _recovery=.61f;
                    _hero.Play("Gather");
                }
                if (Input.GetKeyDown(KeyCode.X) && Stamina>=6 && !_guard)
                {
                    Stamina-=6;
                    if (Fighting) _strikeDelay=.21f;
                    else if (Range(_fauna[3].Root.position)<3.6f)
                    {
                        _boarLife-=10+_route.Gear*3;
                        _flee=.9f;
                        _alarm=0;
                        Chime(.62f);
                        if (_boarLife<=0)
                        {
                            _fauna[3].Release();
                            _fauna[3]=null;
                            _hp=Mathf.Min(_hp+8,_meals.MaxHealth);
                            Notify("驱散野兽，调息恢复 8 点气血");
                        }
                    }
                    _recovery=.5f;
                    _hero.Play("Strike");
                }
            }
            if (!Input.GetKeyDown(KeyCode.T) || _hammer) return Fighting;
            var land=_route.Land;
            switch(_route.Step)
            {
                case JourneyStep.Seek:
                    if (Range(_glyph.Root.position)>3 || !_route.ReadGlyph()) break;
                    _glyph.Root.gameObject.SetActive(false);
                    foreach(var cache in _cache) cache?.Root.gameObject.SetActive(true);
                    Notify(land.Inscription);
                    break;
                case JourneyStep.Offer:
                    int pick=NextOffering();
                    if (pick>=0)
                    {
                        if (Range(_cache[pick].Root.position)>3 || !_route.Collect(pick)) break;
                        _cache[pick].Release();
                        _cache[pick]=null;
                        Gather();
                        Notify($"拾得{land.Offering}、{land.Local}与灵草"+(_route.CanCraft?"，按 J 锻造":""));
                    }
                    else if (Range(_altar)<=4 && _route.Summon())
                    {
                        BeginDuel();
                        _hero.Play("Salute");
                        Notify("X 出招   C 格挡   左 Ctrl 闪避   化解三次后按 T 和解");
                    }
                    break;
                case JourneyStep.Duel:
                    if (Fighting && _duel.Parries>=3) FinishDuel(true);
                    return true;
                case JourneyStep.Token:
                    if (Range(_marker.Root.position)>3 || !_route.Inlay(_route.Index)) break;
                    _marker.Flash(.55f);
                    _marker=null;
                    _hero.Play("Salute");
                    if (Fleet) _bag.UnlockCarryingBonus();
                    Notify(land.Gift);
                    break;
                case JourneyStep.Cross:
                    if (_route.CanSail) Depart();
                    else OpenJournal();
                    return true;
                case JourneyStep.Fate:
                    OpenJournal();
                    return true;
            }
            _lodgeTrack=false;
            Chime(1.86f);
            _saveGame();
            return true;
        }

        private void AdvanceRoute(float speed,float dt)
        {
            if (_route.AtSea && !Sailing) { Depart(); return; }
            bool active=!Sailing && !_hammer && !MenuOpen;
            _guard=active && _recovery<=0 && (Input.GetKey(KeyCode.C) || Input.GetKey(KeyCode.V));
            _guardTime=_guard ? _guardTime+dt : 0;
            _hero.Animate(speed,!_walker.isGrounded && _player.position.y>.55f,_guard,Sailing);
            if (dt<=0) return;
            _stagger=Mathf.Max(_stagger-dt,0);
            if (_stagger>0) _hero.Flash(_stagger*3);
            else if (_wasFlashing) _hero.Flash(0);
            _wasFlashing=_stagger>0;
            _recovery-=dt;
            _dodge-=dt;
            if (Sailing)
            {
                _boat.Root.localRotation=Quaternion.Euler(Mathf.Sin(Time.time*2)*2,0,Mathf.Cos(Time.time)*3);
                if (Range(_buoy.Root.position)<6)
                {
                    Chime(1.3f+_gate*.34f);
                    if (!_route.PassBuoy(_gate)) return;
                    if (_route.AtSea)
                    {
                        NextBuoy();
                        _saveGame();
                    }
                    else
                    {
                        CreateField();
                        Travel(false);
                        Notify($"泊舟 · {_route.Land.Name}，循玉光寻找禹符");
                        _saveGame();
                    }
                }
                return;
            }
            _restTime+=dt;
            if (!Fighting && !Hazard && _restTime>4) _hp+=dt*(Rested?4:1);
            if (Hazard) _hp-=dt*.43f;
            _hp=Mathf.Min(_hp,_meals.MaxHealth);
            if (Range(_altar)<64)
            {
                float t=Time.time;
                foreach (var cache in _cache)
                    if (cache!=null) cache.Root.Rotate(0,dt*53,0);
                for(int i=0;i<_fauna.Length;i++)
                {
                    var animal=_fauna[i];
                    if (animal==null) continue;
                    float a=t*.134f+1.62f*i;
                    Vector3 offset=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
                    if (i==3 && WildThreat && Pursue(animal,dt)) continue;
                    animal.Flash(0);
                    Vector3 trail=Ground(_altar+offset*(i==3?14:12+i*2));
                    if (i!=3 && Range(animal.Root.position)<4)
                    {
                        Vector3 escape=animal.Root.position-_player.position;
                        escape.y=0;
                        Vector3 dest=animal.Root.position+escape.normalized*dt*4.8f;
                        if (Flat(dest-_altar)<20 && escape.sqrMagnitude>.001f)
                        {
                            animal.Root.position=Ground(dest);
                            animal.Root.forward=escape;
                            animal.Roam(t+i,1);
                            continue;
                        }
                    }
                    animal.Root.position=Ground(Vector3.MoveTowards(animal.Root.position,trail,dt*3.1f));
                    animal.Root.forward=new Vector3(offset.z,0,-offset.x);
                    animal.Roam(t+i,.86f);
                }
            }
            if (Fighting) AdvanceDuel(dt);
            else if (_duel!=null) _strikeDelay=0;
            if (_hp>0) return;
            if (_duel!=null)
            {
                _spirit.Release();
                BeginDuel();
            }
            _flee=3;
            _alarm=0;
            _actor.ReviveFull();
            Stamina=_meals.MaxStamina;
            _strikeDelay=0;
            Travel(false);
            Notify("山灵将你送回营地，祭品已奉，无需重采");
        }

        private bool Pursue(Figure beast,float dt)
        {
            Vector3 toward=_player.position-beast.Root.position;
            toward.y=0;
            float distance=toward.magnitude;
            _pursuit=distance<7 ? 2.5f : _pursuit-dt;
            _flee-=dt;
            if (_pursuit<=0 || Flat(_player.position-_altar)>22)
            {
                _alarm=0;
                return false;
            }
            if (_alarm>0)
            {
                _alarm-=dt;
                beast.Flash(1.9f);
                beast.Roam(Time.time,0,.76f);
                if (_alarm<=0)
                {
                    if (distance<2.4f && _dodge<=0 && !_guard)
                    {
                        _hp-=4+_route.Index;
                        _restTime=0;
                        _stagger=.22f;
                        _hero.Play("Hit");
                        Chime(.37f);
                    }
                    _flee=1.68f;
                }
                return true;
            }
            if (_flee<=0 && distance<1.8f)
            {
                _alarm=.82f;
                Chime(.85f);
                return true;
            }
            beast.Flash(0);
            Vector3 step=toward.normalized*(_flee>0?-1:1);
            if (distance>.01f) beast.Root.forward=step;
            Vector3 next=beast.Root.position+step*dt*3.28f;
            if (Flat(next-_altar)<21) beast.Root.position=Ground(next);
            beast.Roam(Time.time,1);
            return true;
        }

        private void AdvanceDuel(float dt)
        {
            Transform boss=_spirit.Root;
            Vector3 delta=_player.position-boss.position;
            delta.y=0;
            if (!_duel.Charged && _duel.Stunned<=0 && delta.sqrMagnitude>.01f)
            {
                boss.forward=delta.normalized;
                if (delta.magnitude>2.5f)
                {
                    Vector3 target=Vector3.MoveTowards(boss.position,_player.position,dt*(1.46f+.18f*_route.Index));
                    if (Flat(target-_altar)<21) boss.position=Ground(target);
                }
            }
            if (_strikeDelay>0)
            {
                _strikeDelay-=dt;
                if (_strikeDelay<=0 && Range(boss.position)<4)
                {
                    float hit=_duel.Strike(_route.Gear);
                    Notify($"镇灵  ·  {hit:F0}");
                    _threat=.18f;
                    Chime(.68f);
                    if (_duel.Life<=0) { FinishDuel(false); return; }
                }
            }
            _threat=Mathf.Max(0,_threat-dt);
            bool resolve=_duel.Tick(dt);
            if (_duel.Charged && !_ring.enabled)
            {
                _impact=_duel.Tracks ? _player.position : boss.position;
                _ring.enabled=true;
                _ring.startColor=_ring.endColor=_duel.InsideSafe ? Jade : new Color(1,.22f,.09f);
                var props=new MaterialPropertyBlock();
                props.SetFloat("_Glow",2.15f);
                _ring.SetPropertyBlock(props);
                for(int i=0;i<64;i++)
                {
                    float angle=i*Mathf.PI/32;
                    Vector3 offset=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*_duel.Radius;
                    _ring.SetPosition(i,Ground(_impact+offset)+Vector3.up*.195f);
                }
                Chime(.42f);
            }
            float windup=Mathf.Clamp01(1-_duel.Remaining/_duel.Windup);
            _spirit.Roam(Time.time,_duel.Stunned>0?0:.72f,windup);
            _spirit.Flash(windup*1.86f+_threat*12);
            if (!resolve) return;
            _ring.enabled=false;
            float stamina=Stamina, hp=_hp;
            Impact result=_duel.Resolve(Range(_impact),_guard,_guardTime,_dodge>0,_route.Has(4),ref hp,ref stamina);
            _hp=hp;
            Stamina=stamina;
            switch(result)
            {
                case Impact.Parried:
                    Chime(2.32f);
                    Notify(_duel.Parries>=3?"按 T 行礼，与山神和解":"化解成功，趁势出招伤害加倍");
                    break;
                case Impact.Wounded:
                case Impact.Fallen:
                    Chime(.25f);
                    _restTime=0;
                    _stagger=.25f;
                    _hero.Play("Hit");
                    break;
                case Impact.Guarded:
                    Chime(.98f);
                    Notify("格挡成功");
                    break;
            }
        }
    }
}
