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
    internal sealed class SurvivalDemo : MonoBehaviour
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
        private bool _bagOpen;
        private bool _catalogOpen;
        private Vector2 _scroll;
        private Material _dropMaterial;
        private string _notice;
        private float _noticeUntil;
        private Vector2 _bagScroll;
        private JingweiLodge _lodge;
        private LodgeView _view;
        private System.Action _saveGame;
        private GUIStyle _title;
        private GUIStyle _body;
        private GUIStyle _hint;
        private GUIStyle _button;
        private Font _font;
        private string _biome;
        private bool _hasBench;
        private EntityData _nearest;
        private int _benchLevel;

        private Renderer[] _avatar;
        public void ShowPlayer(bool visible)
        {
            foreach (Renderer part in _avatar) part.enabled = visible;
        }

        public bool MenuOpen => _bagOpen || _catalogOpen;
        public bool Rested => _lodge.RestSeconds > 0;
        public float Stamina { get; private set; } = FoodStatusManager.BaseMaxStamina;
        public bool Exhausted { get; private set; }
        public void DecorateTree(GameObject tree, bool bamboo) => _view.DecorateTree(tree, bamboo);
        public bool Protects(Vector3 point, float radius) => _view.Protects(point, radius);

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
                foreach (ItemId item in Backpack.Items)
                {
                    _bag.AddUpTo(new ItemAmount(item, _playerData.GetInt($"count.{(int)item}")));
                    if (_playerData.GetInt($"known.{(int)item}") != 0) _known.Add(item);
                }
            }

            _dropMaterial = new Material(Shader.Find("ShanHai/ChinaLoFiProp"));
            _dropMaterial.SetColor("_BaseColor", new Color(1f,.72f,.18f));
            foreach (EntityData record in save.Entities.Values)
                if (record.GetString("m2.kind") == "drop") ShowDrop(record);

            _lodge = new JingweiLodge(_playerData);
            _view = new GameObject("归巢驿").AddComponent<LodgeView>();
            _view.transform.SetParent(transform, false);
            _view.Initialize(save, _playerData, generator, player, this, _lodge);
            _avatar = player.GetComponentsInChildren<Renderer>();
            _build = new BuildingSystem(save, transform, _view, Drop);
            if (_view.Available)
            {
                var controller = player.GetComponent<CharacterController>();
                controller.enabled = false;
                player.SetPositionAndRotation(_view.Spawn, _view.transform.rotation);
                controller.enabled = true;
            }
            if (!_view.Available) Notify("祭坛四周的宅地已有改造，已保留原有家园。");
            _font = Font.CreateDynamicFontFromOSFont(new[] { "PingFang SC", "Microsoft YaHei", "Noto Sans CJK SC", "SimHei", "Arial" }, 16);
        }

        public void Move(float speed, bool running, string biome)
        {
            _biome = biome;
            float dt = Time.deltaTime;
            _lodge.Tick(dt);
            float change = running && speed > .1f ? -12f : Rested ? 20f : 10f;
            Stamina = Mathf.Clamp(Stamina + dt * change, 0f, FoodStatusManager.BaseMaxStamina);
            if (Stamina <= 0) Exhausted = true;
            if (Stamina > 15) Exhausted = false;
            _view.Animate(speed, _lodge.Complete);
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
            if (Input.GetKeyDown(KeyCode.B))
            {
                _hammer = !_hammer;
                if (_hammer && !_hasBench && !_lodge.Complete && _view.Available)
                    _build.Selected = System.Array.FindIndex(_build.Definitions, piece => piece.IsWorkbench);
                _catalogOpen = false;
                _bagOpen = false;
            }
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                _bagOpen = !_bagOpen;
                _catalogOpen = false;
            }
            if (_hammer && Input.GetKeyDown(KeyCode.Q))
            {
                _catalogOpen = !_catalogOpen;
                _bagOpen = false;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_bagOpen || _catalogOpen) _bagOpen = _catalogOpen = false;
                else _hammer = false;
            }

            if (_bagOpen || _catalogOpen)
            {
                _build.Hide();
                return true;
            }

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
            GameObject model = GameObject.CreatePrimitive(PrimitiveType.Cube);
            model.name = Backpack.Name((ItemId)record.GetInt("item"));
            model.transform.SetParent(transform, false);
            model.transform.position = new Vector3(record.PosX, record.PosY, record.PosZ);
            model.transform.localScale = new Vector3(.34f, .25f, .31f);
            model.GetComponent<Renderer>().sharedMaterial = _dropMaterial;
            Collider collider = model.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            _drops.Add(record, model);
        }

        private EntityData NearestDrop()
        {
            EntityData nearest = null;
            float distance = 3f * 3f;
            foreach (var pair in _drops)
            {
                Vector3 offset = pair.Value.transform.position - _player.position;
                if (offset.sqrMagnitude > distance ||
                    Physics.Linecast(_player.position, pair.Value.transform.position, Physics.DefaultRaycastLayers,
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
            _lodge?.WriteTime();
            foreach (ItemId item in Backpack.Items)
            {
                _playerData.SetInt($"count.{(int)item}", _bag.Count(item));
                _playerData.SetInt($"known.{(int)item}", _known.Contains(item) ? 1 : 0);
            }
        }

        private void OnDestroy()
        {
            _build?.Dispose();
            if (_font != null) Destroy(_font);
            if (_dropMaterial != null) Destroy(_dropMaterial);
        }

        private static readonly Color Ink = new Color(.045f,.115f,.125f,.91f);
        private static readonly Color Gold = new Color(1f,.81f,.48f);
        private static readonly Color Ivory = new Color(.98f,.95f,.85f);
        private static readonly Color Jade = new Color(.57f,.89f,.76f);

        private void Styles()
        {
            _body = new GUIStyle(GUI.skin.label) { font = _font, fontSize = 16, wordWrap = true };
            _body.normal.textColor = Ivory;
            _title = new GUIStyle(_body) { fontSize = 20, fontStyle = FontStyle.Bold };
            _title.normal.textColor = Gold;
            _hint = new GUIStyle(_body) { fontSize = 14 };
            _hint.normal.textColor = Jade;
            _button = new GUIStyle(GUI.skin.button)
            {
                font = _font, fontSize = 15, fixedHeight = 33, alignment = TextAnchor.MiddleCenter
            };
        }

        private static void Fill(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static void Panel(Rect rect)
        {
            Fill(rect, Ink);
            Fill(new Rect(rect.x, rect.y, rect.width, 2), Gold);
        }

        private void OnGUI()
        {
            if (_build == null) return;
            if (_title == null) Styles();
            Matrix4x4 previous = GUI.matrix;
            float scale = Mathf.Min(Screen.width / 960f, Screen.height / 600f, Mathf.Max(1, Screen.height / 900f));
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale;
            float h = Screen.height / scale;
            if (MenuOpen)
            {
                Fill(new Rect(0,0,w,h), new Color(.02f,.065f,.06f,.46f));
                float height = Mathf.Min(h - 52, 670);
                var frame = new Rect((w-550)/2, (h-height)/2, 550, height);
                Panel(frame);
                GUILayout.BeginArea(new Rect(frame.x+18,frame.y+14,514,height-28));
                if (_bagOpen) DrawBag();
                else DrawCatalog();
                GUILayout.EndArea();
            }
            else
            {
                DrawQuest();
                Panel(new Rect(w-268,20,248,82));
                GUI.Label(new Rect(w-252,30,226,28), $"{_biome}   ·   负重 {_bag.Weight}/{_bag.WeightLimit}", _body);
                string rest = Rested ? $"静养 {Mathf.CeilToInt(_lodge.RestSeconds / 60f)} 分钟" : "体力";
                GUI.Label(new Rect(w-252,57,215,24), rest, _hint);
                Fill(new Rect(w-252,84,215,5), new Color(.22f,.34f,.32f));
                Fill(new Rect(w-252,84,215*Stamina/FoodStatusManager.BaseMaxStamina,5), Jade);
                DrawActions(w, h);
            }
            GUI.matrix = previous;
        }

        private void DrawQuest()
        {
            if (!_view.Available) return;
            float distance = Vector3.Distance(_player.position, _view.Door);
            bool home = _lodge.Complete;
            string title = _lodge.Stage switch
            {
                LodgeStage.Screens => "精卫归巢  ·  补窗",
                LodgeStage.Pond => "精卫归巢  ·  蓄水",
                LodgeStage.Lamps => "精卫归巢  ·  引灯",
                _ => "归巢驿  ·  灯火长明"
            };
            Panel(new Rect(20,20,362,home ? 102 : 150));
            GUI.Label(new Rect(36,30,330,32),title,_title);
            string direction = "石阶旁";
            if (!AtDoor)
            {
                Vector3 local = _player.InverseTransformPoint(_view.Door);
                direction = Mathf.Abs(local.x) > Mathf.Abs(local.z) ?
                    (local.x < 0 ? "左侧" : "右侧") : (local.z > 0 ? "前方" : "身后");
            }
            string location = $"驿门在{direction}   {distance:F0} 米";
            if (home)
            {
                GUI.Label(new Rect(36,64,329,55), CanStore ? "H 静养十分钟   ·   Tab 打开家仓" : location + "，入亭可静养、存取物资。", _body);
                return;
            }
            GUI.Label(new Rect(36,64,332,52), Objective(), _body);
            string cost = string.Join("   ", _lodge.Cost.Select(c => $"{Backpack.Name(c.Item)} {_bag.Count(c.Item)}/{c.Count}"));
            GUI.Label(new Rect(36,113,332,25), cost, _hint);
            GUI.Label(new Rect(36,136,332,25), location, _hint);
        }

        private string Objective()
        {
            if (_hammer && !_hasBench) return "在石径两侧找一块空地，预览变蓝后左键放置工作台。";
            if (_hammer && _hasBench) return "工作台已就位。按 B 收锤，继续修缮。";
            if (!_hasBench)
                return _bag.Count(ItemId.Timber) < 4 ? "砍下桃树旁的松木，按 G 收集木料。" :
                    "按 B 取出工作台，在石径旁的空地左键放置，再按 B 收锤。";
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

        private void DrawActions(float w, float h)
        {
            float top = h - (_hammer ? 130 : 89);
            Panel(new Rect(w/2-365,top,730,h-top-16));
            if (_hammer)
            {
                BuildDefinition piece = _build.Definitions[_build.Selected];
                GUI.Label(new Rect(w/2-346,top+9,705,30),
                    $"{piece.label}   ·   {Backpack.Name(piece.item)} {_bag.Count(piece.item)}/{piece.cost}    {_build.Status}", _title);
                GUI.Label(new Rect(w/2-346,top+43,704,28),
                    "Q 选构件    R 旋转    Alt 自由放置    左键建造    中键拆除    B 收锤", _body);
                if (_build.Inspected != null)
                {
                    StructuralNode node = _build.Inspected.Node;
                    string state = new[] { "接地", "稳固", "良好", "吃紧", "坍塌" }[(int)WearNTearSolver.EvaluateColor(node)];
                    GUI.Label(new Rect(w/2-346,top+75,700,27),
                        $"{_build.Inspected.Definition.label}    支撑 {node.Support:F1}    {state}", _hint);
                }
            }
            else
            {
                GUI.Label(new Rect(w/2-346,top+9,705,28),
                    "WASD 移动    右键转向    左键采集或挖地    G 拾取    B 营造    Tab 背包", _body);
                GUI.Label(new Rect(w/2-346,top+39,705,28),
                    "Shift 疾跑    空格跳跃    E 垫高    F 铺路    Ctrl / ⌘ + S 存档", _hint);
            }
            if (Time.unscaledTime < _noticeUntil)
            {
                Fill(new Rect(w/2-314,top-55,628,43),Ink);
                GUI.Label(new Rect(w/2-300,top-46,608,28),_notice,_body);
            }
            if (_nearest != null)
            {
                string item = Backpack.Name((ItemId)_nearest.GetInt("item"));
                Fill(new Rect(w/2-99,top-100,198,35),Ink);
                GUI.Label(new Rect(w/2-84,top-96,182,28), $"G  拾取{item} ×{_nearest.GetInt("count")}", _body);
            }
        }

        private void DrawBag()
        {
            GUILayout.Label($"行囊   {_bag.UsedSlots}/{_bag.SlotLimit} 槽     负重 {_bag.Weight}/{_bag.WeightLimit}", _title);
            if (CanStore) GUILayout.Label("归巢驿家仓   ·   每次存取一叠", _hint);
            _bagScroll = GUILayout.BeginScrollView(_bagScroll);
            foreach (ItemId item in Backpack.Items)
            {
                int count = _bag.Count(item);
                int stored = CanStore ? _lodge.Stored(item) : 0;
                if (count == 0 && stored == 0) continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{Backpack.Name(item)} ×{count}", _body, GUILayout.Width(116));
                if (CanStore)
                {
                    GUILayout.Label($"仓内 {stored}", _hint, GUILayout.Width(88));
                    if (count > 0 && GUILayout.Button("存入", _button, GUILayout.Width(64)))
                    {
                        _lodge.Deposit(_bag, item);
                        _saveGame();
                    }
                    if (stored > 0 && GUILayout.Button("取出", _button, GUILayout.Width(64)))
                    {
                        if (_lodge.Withdraw(_bag, item) == 0) Notify("背包空间或负重不足");
                        else _saveGame();
                    }
                }
                GUILayout.FlexibleSpace();
                var stack = new ItemAmount(item, Mathf.Min(count, Backpack.StackLimit(item)));
                if (count > 0 && GUILayout.Button($"丢下 {stack.Count}", _button, GUILayout.Width(85)) &&
                    _bag.TryExchange(new[] { stack }))
                {
                    Drop(stack, _player.position + _player.forward * 1.1f);
                    Notify($"丢下 {Backpack.Name(item)} ×{stack.Count}");
                    WritePack();
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(12);
            GUILayout.Label(_benchLevel > 0 ? $"工作台  ·  {_benchLevel} 级" : "靠近工作台制作", _title);
            foreach (WorkshopRecipe recipe in Workshop.Recipes)
            {
                if (!_known.Contains(recipe.Discovery))
                {
                    GUILayout.Label($"拾取{Backpack.Name(recipe.Discovery)}解锁{Backpack.Name(recipe.Output.Item)}配方", _hint);
                    continue;
                }
                string costs = string.Join("、", recipe.Costs.Select(c => $"{Backpack.Name(c.Item)} ×{c.Count}"));
                GUI.enabled = _benchLevel >= recipe.Level;
                if (GUILayout.Button($"制作 {Backpack.Name(recipe.Output.Item)} ×{recipe.Output.Count}　消耗 {costs}　{recipe.Level} 级", _button))
                {
                    Notify(recipe.TryCraft(_bag, _benchLevel, true) ? "制作完成" : "材料不足，或背包已满");
                    WritePack();
                }
                GUI.enabled = true;
            }
            if (_benchLevel == 1 && GUILayout.Button("升级工作台　木板 ×4、青石 ×3", _button))
            {
                Notify(_build.Upgrade(_player.position, _bag));
                WritePack();
            }
            if (_view.Available)
            {
                GUILayout.Space(16);
                GUILayout.Label("山海拾遗   ·   精卫", _title);
                GUILayout.Label("炎帝的小女儿女娃游于东海，溺而化鸟。她在发鸠山与东海间往返，衔去一枝一石，誓要填平大海。", _body);
                GUILayout.Label(_lodge.Complete ?
                    "今夜，归巢驿的灯第一次亮了。精卫把湿漉漉的翅膀搭在窗棂上，留下三颗带着海盐的白石。" :
                    "旧驿的主人在门柱上刻下了一行字——若有过路人，请为衔石的鸟留一扇窗、一池水、一盏灯。", _body);
            }
            GUILayout.EndScrollView();
            GUILayout.Label(Time.unscaledTime < _noticeUntil ? _notice : "", _hint);
            if (GUILayout.Button("收起行囊   Tab", _button)) _bagOpen = false;
        }

        private void DrawCatalog()
        {
            GUILayout.Label("营造谱    ·    选择构件", _title);
            _scroll = GUILayout.BeginScrollView(_scroll);
            for (int i = 0; i < _build.Definitions.Length; i++)
            {
                BuildDefinition def = _build.Definitions[i];
                string bench = def.level == 0 ? "" : $"    {def.level} 级工作台";
                if (GUILayout.Button($"{def.label}    {Backpack.Name(def.item)} {_bag.Count(def.item)}/{def.cost}{bench}", _button))
                {
                    _build.Selected = i;
                    _catalogOpen = false;
                }
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("合上营造谱   Q", _button)) _catalogOpen = false;
        }
    }
}
