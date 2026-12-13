using System.Collections.Generic;
using System.Linq;
using ShanHai.Core.Building;
using ShanHai.Core.Inventory;
using ShanHai.Core.Gameplay;
using ShanHai.Core.World;
using ShanHai.Core.Persistence;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    internal sealed partial class SurvivalDemo : MonoBehaviour
    {
        private readonly Backpack _bag = new Backpack();
        private readonly HashSet<ItemId> _known = new HashSet<ItemId>();
        private readonly Dictionary<EntityData, GameObject> _drops = new Dictionary<EntityData, GameObject>();
        private WorldSaveState _save;
        private EntityData _playerData;
        private BuildingSystem _build;
        private Transform _player;
        private Camera _camera;
        private bool _hammer;
        private string _notice;
        private float _noticeUntil;
        private JingweiLodge _lodge;
        private LodgeMeals _meals;
        private LodgeView _view;
        private System.Action _saveGame;
        private Font _font;
        private string _biome;
        private bool _hasBench;
        private EntityData _nearest;
        private int _benchLevel;

        public void ShowPlayer(bool visible)
        {
            _hero.Root.gameObject.SetActive(visible);
        }

        public bool MenuOpen => _menu != ScreenMode.World;
        public bool Rested => _lodge.RestSeconds > 0;
        public float MaxHealth => _meals != null ? _meals.MaxHealth : FoodStatusManager.BaseMaxHealth;
        public float Stamina { get; private set; } = FoodStatusManager.BaseMaxStamina;
        public bool Exhausted { get; private set; }
        public void DecorateRock(GameObject rock) => _view.DecorateRock(rock);
        public void DecorateTree(GameObject tree, bool bamboo) => _view.DecorateTree(tree, bamboo);
        public bool Protects(Vector3 point, float radius) => _view.Protects(point, radius) || Flat(point-_altar)<radius+3;
        public bool KeepClearOfGrass(Vector3 point) => _view.Reserves(point) || Flat(point-_altar)<3;

        private bool AtDoor => (_view.Door - _player.position).sqrMagnitude <= 16;
        private bool CanStore => _view.Available && _lodge.Complete && _view.Inside(_player.position);

        public void Notify(string message)
        {
            _notice = message;
            _noticeUntil = Time.unscaledTime + 4;
        }

        public void Initialize(WorldSaveState save, Transform player, Camera camera,
            WorldGenerator generator, System.Action saveGame)
        {
            _saveGame = saveGame;
            _save = save;
            _player = player;
            _camera = camera;
            _playerData = save.Entities.Values.FirstOrDefault(record => record.GetString("m2.kind") == "pack");
            if (_playerData == null)
            {
                _playerData = _save.CreateEntity("m2.pack", 0f, 0f, 0f);
                _playerData.SetString("m2.kind", "pack");
                Notify("精卫衔来一颗白石，落在荒驿的石阶上。");
                _bag.AddUpTo(new ItemAmount(ItemId.Bamboo, 12));
                _bag.AddUpTo(new ItemAmount(ItemId.Timber, 6));
                _bag.AddUpTo(new ItemAmount(ItemId.Stone, 5));
                WritePack();
            }
            else
            {
                _route = new Pilgrimage(_playerData);
                if (_route.Has(0)) _bag.UnlockCarryingBonus();
                foreach (ItemId item in Backpack.Items)
                {
                    _bag.AddUpTo(new ItemAmount(item, _playerData.GetInt($"count.{(int)item}")));
                    if (_playerData.GetInt($"known.{(int)item}") != 0) _known.Add(item);
                }
            }

            _lodge = new JingweiLodge(_playerData);
            _meals = new LodgeMeals(_playerData);
            _view = new GameObject("归巢驿").AddComponent<LodgeView>();
            _view.transform.SetParent(transform, false);
            _view.Initialize(save, _playerData, generator, player, this, _lodge);
            foreach (EntityData record in save.Entities.Values)
                if (record.GetString("m2.kind") == "drop") ShowDrop(record);
            _route ??= new Pilgrimage(_playerData);
            _build = new BuildingSystem(save, transform, _view, Drop);
            GroupCatalog();
            if (_view.Available)
            {
                var controller = player.GetComponent<CharacterController>();
                controller.enabled = false;
                player.SetPositionAndRotation(_view.Spawn, _view.transform.rotation);
                controller.enabled = true;
            }
            if (!_view.Available) Notify("祭坛四周的宅地已有改造，已保留原有家园。");
            InitializeRoute(generator);
            _font = Font.CreateDynamicFontFromOSFont(new[] { "PingFang SC", "Microsoft YaHei", "Noto Sans CJK SC", "SimHei", "Arial" }, 16);
        }

        public void Move(float speed, bool running, string biome)
        {
            _build.FlushBatch();
            _biome = biome;
            float dt = Time.deltaTime;
            if (MenuOpen) dt=0;
            _lodge.Tick(dt);
            _meals.Tick(dt);
            float change = running && speed > .1f ? -12f : Rested ? 20f : 10f;
            Stamina = Mathf.Clamp(Stamina + dt * change, 0f, _meals.MaxStamina);
            if (Stamina <= 0) Exhausted = true;
            if (Stamina > 15) Exhausted = false;
            _view.Animate(speed, _lodge.Complete);
            AdvanceRoute(speed,dt);
        }

        private void Dine(int index)
        {
            if (!_meals.TryServe(index,CanStore))
            {
                Notify(CanStore ? "余味尚浓，剩余时间不足一半时可补吃" : "修好归巢驿，入亭后可用膳");
                return;
            }
            Notify($"用过{LodgeMeals.Menu[index].Name}，气血与体力上限提高");
            _saveGame();
        }

        private void Repair()
        {
            if (_lodge.Complete)
            {
                if (!CanStore)
                {
                    Notify("走进归巢驿，再按 H 静养");
                    return;
                }
                _lodge.Rest();
                Notify("灯火可亲。静养期间体力恢复速度翻倍");
            }
            else
            {
                if (!_lodge.TryRepair(_bag, AtDoor, _hasBench))
                {
                    Notify(!AtDoor ? "靠近驿亭正门的石阶" : !_hasBench ? "先在门前空地放置工作台" : "修缮材料还没备齐");
                    return;
                }
                _view.Apply(_lodge.Stage, true);
                Notify(_lodge.Stage switch
                {
                    LodgeStage.Pond => "风止窗前，精卫将白石投进干涸的莲池。",
                    LodgeStage.Lamps => "一泓清水涌出石缝，莲花又开了。",
                    _ => "精卫循灯归来。从今往后，渡海的鸟也有了歇脚处。"
                });
            }
            _saveGame();
        }

        /// <summary>返回是否占用 M1 的鼠标与地形操作。</summary>
        public bool HandleInput()
        {
            _benchLevel = _build.NearbyLevel(_player.position);
            _hasBench = _view.Available && _build.NearbyLevel(_view.Door, 10f) > 0;
            if (MenuInput())
            {
                _build.Hide();
                return true;
            }

            if (JourneyInput()) { _build.Hide(); return true; }
            _nearest = NearestDrop();
            if (Input.GetKeyDown(KeyCode.G))
            {
                PickUp(_nearest);
                _nearest = NearestDrop();
            }
            if (_view.Available && Input.GetKeyDown(KeyCode.H))
            {
                Repair();
                return true;
            }
            if (!_hammer)
            {
                _build.Hide();
                return false;
            }

            if (Input.GetKeyDown(KeyCode.R)) _build.Yaw = (_build.Yaw + 90) % 360;
            Ray ray = _camera.ScreenPointToRay(Input.mousePosition);
            _build.Tick(ray, _player.position, _bag, Input.GetMouseButtonDown(0),
                Input.GetMouseButtonDown(2), Input.GetKey(KeyCode.LeftAlt));
            return true;
        }

        public void RefreshGround(Vector3 point, float radius) => _build?.RefreshGround(point, radius);

        public void Drop(ItemAmount amount, Vector3 origin)
        {
            if (Physics.Raycast(origin + Vector3.up * .18f, Vector3.down, out RaycastHit ground, 100f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                origin = ground.point + Vector3.up * .24f;
            EntityData record = _save.CreateEntity("m2.drop", origin.x, origin.y, origin.z, true);
            record.SetString("m2.kind", "drop");
            record.SetInt("item", (int)amount.Item);
            record.SetInt("count", amount.Count);
            ShowDrop(record);
        }

        private void ShowDrop(EntityData record)
        {
            if (!Backpack.Items.Contains((ItemId)record.GetInt("item")) || record.GetInt("count") < 1) return;
            ItemId item = (ItemId)record.GetInt("item");
            GameObject model = _view.Model("Stock" + item, transform);
            model.name = Backpack.Name(item);
            model.transform.position = new Vector3(record.PosX, record.PosY - .21f, record.PosZ);
            model.transform.localScale = Vector3.one * .42f;
            model.transform.rotation = Quaternion.Euler(0, (record.EntityId % 17) * 17, 0);
            var tint = new MaterialPropertyBlock();
            tint.SetFloat("_Glow", .36f);
            model.GetComponentInChildren<Renderer>().SetPropertyBlock(tint);
            _drops.Add(record, model);
        }

        private EntityData NearestDrop()
        {
            EntityData nearest = null;
            float distance = 3f * 3f;
            foreach (var pair in _drops)
            {
                Vector3 point = pair.Value.transform.position + Vector3.up * .2f;
                Vector3 offset = point - _player.position;
                if (offset.sqrMagnitude > distance ||
                    Physics.Linecast(_player.position, point, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore)) continue;
                nearest = pair.Key;
                distance = offset.sqrMagnitude;
            }

            return nearest;
        }

        private void PickUp(EntityData nearest)
        {
            if (nearest == null)
            {
                Notify("附近没有可拾取的物品");
                return;
            }

            ItemId item = (ItemId)nearest.GetInt("item");
            int count = nearest.GetInt("count");
            int picked = _bag.AddUpTo(new ItemAmount(item, count));
            if (picked == 0)
            {
                Notify("背包空间或负重不足");
                return;
            }

            Notify($"拾取 {Backpack.Name(item)} ×{picked}");
            if (_known.Add(item))
            {
                string[] labels = Workshop.Recipes.Where(recipe => recipe.Discovery == item)
                    .Select(recipe => Backpack.Name(recipe.Output.Item)).ToArray();
                if (labels.Length != 0) _notice += "　解锁配方 " + string.Join("、", labels);
            }

            if (picked == count)
            {
                Destroy(_drops[nearest]);
                _drops.Remove(nearest);
                _save.Entities.Remove(nearest.EntityId);
            }
            else
                nearest.SetInt("count", count - picked);
            WritePack();
        }

        public void WritePack()
        {
            if (_route!=null)
            {
                _route.Write(_playerData);
                _playerData.SetFloat("hx.health",_hp);
            }
            _lodge?.WriteTime();
            _meals?.Write(_playerData);
            foreach (ItemId item in Backpack.Items)
            {
                _playerData.SetInt($"count.{(int)item}", _bag.Count(item));
                _playerData.SetInt($"known.{(int)item}", _known.Contains(item) ? 1 : 0);
            }
        }

        private void OnDestroy()
        {
            _models?.Dispose();
            if (_islandMesh!=null) Destroy(_islandMesh);
            if (_tone!=null) Destroy(_tone);
            _build?.Dispose();
            if (_font != null) Destroy(_font);
            if (_serif != null) Destroy(_serif);
            if (_wash != null) Destroy(_wash);
            if (_silk != null) Destroy(_silk);
        }

        private string Objective()
        {
            if (_hammer && !_hasBench) return "在石径两侧找一块空地，预览变蓝后左键放置工作台。";
            if (_hammer && _hasBench) return "工作台已就位。按 B 收锤，继续修缮。";
            if (!_hasBench)
                return _bag.Count(ItemId.Timber) < 4 ? "左键砍松树，按 G 拾取木料。" :
                    "按 B 取出工作台，安放在石径旁。";
            foreach (ItemAmount cost in _lodge.Cost)
            {
                if (_bag.CanAfford(cost)) continue;
                if (cost.Item == ItemId.Plank && _known.Contains(ItemId.Timber) && _bag.Count(ItemId.Timber) >= 2)
                    return "靠近工作台，按 Tab 将松木制成木板。";
                if (cost.Item == ItemId.Stone) return "左键敲开池边山石，靠近后按 G 拾取青石。";
                if (cost.Item == ItemId.Bamboo) return "左键砍竹，靠近后按 G 拾取楠竹。";
                return "左键砍松树，靠近后按 G 拾取松木，领悟制板手艺。";
            }
            return "材料备齐。走到驿亭正门石阶旁按 H 修缮。";
        }

    }
}
