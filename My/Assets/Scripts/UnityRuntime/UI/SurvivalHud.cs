using System.Collections.Generic;
using System.Linq;
using ShanHai.Core.Building;
using ShanHai.Core.Gameplay;
using ShanHai.Core.Inventory;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    internal sealed partial class SurvivalDemo
    {
        private enum ScreenMode { World, Bag, Catalog, Guide, Journey }
        private ScreenMode _menu;
        private ScreenMode _returnTo;
        private static readonly string[] Tabs = { "台基与工坊", "梁柱", "门窗与围墙", "屋面" };
        private int[][] _groups;
        private int _tab;
        private int _piece;
        private int _slot;
        private int _action;
        private float _repeatAt;
        private Font _serif;
        private Texture2D _atlas;
        private Texture2D _wash;
        private Texture2D _silk;
        private GUIStyle _letter;
        private readonly List<ItemId> _visible = new List<ItemId>();
        private static readonly Color Ink = new Color32(17,37,40,250);
        private static readonly Color Gold = new Color32(243,204,136,255);
        private static readonly Color Paper = new Color32(252,242,216,255);
        private static readonly Color Jade = new Color32(151,226,201,255);
        private static readonly Color Muted = new Color32(178,197,189,255);
        private static readonly Color Copper = new Color32(181,74,47,255);
        private static readonly Color Divider = new Color32(192,175,125,99);
        private static readonly Color Cell = new Color32(47,70,68,225);
        private static readonly Color Hover = new Color32(66,104,94,255);
        private static readonly string[] Support = { "接地", "稳固", "良好", "吃紧", "坍塌" };

        private bool MenuInput()
        {
            bool close = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton1);
            if (Input.GetKeyDown(KeyCode.J) || _menu==ScreenMode.Journey && close)
            {
                if (_menu==ScreenMode.Journey) CloseJournal();
                else OpenJournal();
                return true;
            }
            if (_menu==ScreenMode.Journey) return true;
            if (Sailing && _menu==ScreenMode.World) return true;
            if (Input.GetKeyDown(KeyCode.F1) || Input.GetKeyDown(KeyCode.JoystickButton7))
            {
                if (_menu == ScreenMode.Guide) _menu = _returnTo;
                else
                {
                    _returnTo = _menu;
                    _menu = ScreenMode.Guide;
                }
                return true;
            }
            if (close)
            {
                if (_menu == ScreenMode.Guide) _menu = _returnTo;
                else if (MenuOpen) _menu = ScreenMode.World;
                else _hammer = false;
                return true;
            }
            if (_menu == ScreenMode.Guide) return true;
            if (_menu == ScreenMode.World || _menu == ScreenMode.Bag)
            {
                int meal = Input.GetKeyDown(KeyCode.Alpha1) ? 0 : Input.GetKeyDown(KeyCode.Alpha2) ? 1 :
                    Input.GetKeyDown(KeyCode.Alpha3) ? 2 : -1;
                if (meal >= 0)
                {
                    Dine(meal);
                    return true;
                }
            }
            if (Input.GetKeyDown(KeyCode.B))
            {
                _hammer = !_hammer;
                if (_hammer && !_hasBench && !_lodge.Complete && _view.Available)
                    _build.Selected = System.Array.FindIndex(_build.Definitions, piece => piece.IsWorkbench);
                _menu = ScreenMode.World;
            }
            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.JoystickButton3))
            {
                _menu = _menu == ScreenMode.Bag ? ScreenMode.World : ScreenMode.Bag;
                _action = InventoryActions;
                return true;
            }
            if ((_hammer && _menu != ScreenMode.Bag && Input.GetKeyDown(KeyCode.Q)) || Input.GetKeyDown(KeyCode.JoystickButton2))
            {
                _menu = _menu == ScreenMode.Catalog ? ScreenMode.World : ScreenMode.Catalog;
                _piece = _build.Selected;
                _tab = Category(_build.Definitions[_piece].id);
                return true;
            }
            if (!MenuOpen) return false;
            int step = NavigationStep(4);
            bool select = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.JoystickButton0);
            if (_menu == ScreenMode.Catalog)
            {
                if (Input.GetKeyDown(KeyCode.PageDown) || Input.GetKeyDown(KeyCode.JoystickButton5)) SelectTab(_tab+1);
                if (Input.GetKeyDown(KeyCode.PageUp) || Input.GetKeyDown(KeyCode.JoystickButton4)) SelectTab(_tab-1);
                int[] group = _groups[_tab];
                int cursor = System.Array.IndexOf(group,_piece);
                _piece = group[Mathf.Clamp(cursor+step,0,group.Length-1)];
                if (select) ChoosePiece();
            }
            else
            {
                RefreshSlots();
                _slot = Mathf.Clamp(_slot+step, 0, Mathf.Max(0,_visible.Count-1));
                if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.JoystickButton5)) _action++;
                if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.JoystickButton4)) _action--;
                int count = ActionsCount;
                _action = (_action + count) % count;
                if (select) RunAction(_action);
            }
            return true;
        }

        private int NavigationStep(int columns)
        {
            float x = Input.GetAxisRaw("Horizontal");
            float y = Input.GetAxisRaw("Vertical");
            if (Mathf.Abs(x) < .5f && Mathf.Abs(y) < .5f)
            {
                _repeatAt = 0;
                return 0;
            }
            if (Time.unscaledTime < _repeatAt) return 0;
            _repeatAt = Time.unscaledTime + (_repeatAt == 0 ? .32f : .15f);
            return Mathf.Abs(x) >= Mathf.Abs(y) ? (x > 0 ? 1 : -1) : (y > 0 ? -columns : columns);
        }

        // 分组只改变显示顺序。存档、吸附点与图集始终按原构件编号索引。
        private static int Category(string id) => id switch
        {
            "workbench" or "wood_deck" or "wood_half_deck" or "wood_steps" or "stone_stairs"
                or "stone_plinth" or "brick_base" => 0,
            "wood_wall" or "wood_half_wall" or "wood_door_frame" or "lattice_window" or "wood_rail"
                or "stone_wall" or "horse_head_wall" or "moon_gate" or "stone_rail" => 2,
            "tile_roof" or "tile_shallow" or "tile_ridge" or "eave_corner" or "eave_straight"
                or "thatch_roof" or "thatch_shallow" => 3,
            _ => 1
        };

        private void GroupCatalog()
        {
            _groups = Enumerable.Range(0,Tabs.Length).Select(tab => Enumerable.Range(0,_build.Definitions.Length)
                .Where(i => Category(_build.Definitions[i].id)==tab)
                .OrderByDescending(i => _build.Definitions[i].IsWorkbench).ToArray()).ToArray();
        }

        private void SelectTab(int index)
        {
            _tab = (index+Tabs.Length)%Tabs.Length;
            _piece = _groups[_tab][0];
        }

        private void ChoosePiece()
        {
            _build.Selected = _piece;
            _hammer = true;
            _menu = ScreenMode.World;
        }

        private void RefreshSlots()
        {
            _visible.Clear();
            foreach (ItemId item in Backpack.Items)
                if (_bag.Count(item) > 0 || (CanStore && _lodge.Stored(item) > 0)) _visible.Add(item);
            _slot = Mathf.Clamp(_slot,0,Mathf.Max(0,_visible.Count-1));
        }

        private int InventoryActions => CanStore ? 3 : 1;
        private int ActionsCount => InventoryActions + Workshop.Recipes.Count + (_benchLevel == 1 ? 1 : 0);

        private void RunAction(int index)
        {
            if (index < InventoryActions)
            {
                if (_visible.Count == 0) return;
                ItemId item = _visible[_slot];
                if (index == 0)
                {
                    int count = Mathf.Min(_bag.Count(item), Backpack.StackLimit(item));
                    var stack = new ItemAmount(item, count);
                    if (count <= 0 || !_bag.TryExchange(new[] { stack })) return;
                    Drop(stack, _player.position + _player.forward * 1.1f);
                    Notify($"丢下 {Backpack.Name(item)} ×{count}");
                }
                else
                {
                    int moved = index == 1 ? _lodge.Deposit(_bag,item) : _lodge.Withdraw(_bag,item);
                    if (moved == 0) Notify("没有可转移的材料，或行囊已满");
                    else _saveGame();
                }
            }
            else
            {
                int recipeIndex = index - InventoryActions;
                if (recipeIndex < Workshop.Recipes.Count)
                {
                    WorkshopRecipe recipe = Workshop.Recipes[recipeIndex];
                    if (!_known.Contains(recipe.Discovery) || _benchLevel < recipe.Level) return;
                    Notify(recipe.TryCraft(_bag,_benchLevel,true) ? "制作完成" : "材料不足，或行囊已满");
                }
                else if (_benchLevel == 1) Notify(_build.Upgrade(_player.position,_bag));
            }
            WritePack();
            RefreshSlots();
        }

        // 横向渐隐的墨痕用于贴边提示，长卷底纹仅在打开菜单时显示。
        private static Texture2D PaperTexture(bool fade)
        {
            const int width = 512;
            const int height = 256;
            var texture = new Texture2D(width,height,TextureFormat.RGBA32,false);
            var pixels = new Color32[width*height];
            var random = new System.Random(718);
            for (int x=0; x<width; x++)
            {
                float u = x/(float)width;
                float far = .11f + Mathf.PerlinNoise(u*7.6f,4.2f)*.21f + Mathf.PerlinNoise(u*42,2.6f)*.06f;
                float near = .015f + Mathf.PerlinNoise(u*9,8.14f)*.2f;
                for (int y=0; y<height; y++)
                {
                    float v = y/(float)height;
                    float grain = (float)random.NextDouble()*.036f;
                    if (fade)
                    {
                        float edge = u + grain + Mathf.PerlinNoise(v*44,3f)*.045f;
                        float alpha = (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.57f,1,edge))) *
                            Mathf.Clamp01(24*Mathf.Min(v,1-v) - grain*5);
                        pixels[y*width+x] = new Color(.039f+grain,.104f+grain,.116f+grain,.85f*alpha);
                    }
                    else
                    {
                        float hills = v<near ? .045f : v<far ? .083f : 0;
                        float light = grain + .035f*v + hills;
                        pixels[y*width+x] = new Color(.035f+light,.101f+light,.118f+light,.988f);
                    }
                }
            }
            texture.SetPixels32(pixels);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.Apply(false,true);
            return texture;
        }

        private static void Paint(Rect r, Color tint, Texture2D texture = null)
        {
            Color before = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(r,texture != null ? texture : Texture2D.whiteTexture);
            GUI.color = before;
        }

        private void Text(Rect r, string label, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool title = false)
        {
            _letter.font = title ? _serif : _font;
            _letter.fontSize = size;
            _letter.alignment = anchor;
            _letter.normal.textColor = color;
            _letter.hover.textColor = color;
            GUI.Label(r,label,_letter);
        }

        private void Icon(Rect rect, int index)
        {
            GUI.DrawTextureWithTexCoords(rect,_atlas,new Rect((index%8)/8f,1-(index/8+1)/5f,1/8f,1/5f));
        }

        private static void Border(Rect r, Color tint, int size=1)
        {
            Paint(new Rect(r.x,r.y,r.width,size),tint);
            Paint(new Rect(r.x,r.yMax-size,r.width,size),tint);
            Paint(new Rect(r.x,r.y,size,r.height),tint);
            Paint(new Rect(r.xMax-size,r.y,size,r.height),tint);
        }

        private void Seal(float x, float y, string mark)
        {
            Paint(new Rect(x,y,32,34),Copper);
            Border(new Rect(x+2,y+2,28,30),Paper);
            Text(new Rect(x,y,32,34),mark,21,Paper,TextAnchor.MiddleCenter,true);
        }

        private bool Button(Rect r, string label, bool focused = false, bool enabled = true)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            Paint(r, hover ? Hover : Cell);
            Border(r, hover || focused ? Gold : Divider);
            Text(r,label,16,enabled ? Paper : new Color(.58f,.65f,.62f),TextAnchor.MiddleCenter);
            return enabled && GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        private void OnGUI()
        {
            if (_build == null) return;
            if (_letter == null)
            {
                _letter = new GUIStyle { wordWrap = true };
                _serif = Font.CreateDynamicFontFromOSFont(new[] { "STKaiti","KaiTi","Songti SC","SimSun","Microsoft YaHei","PingFang SC" },25);
                _atlas = Resources.Load<Texture2D>("ShanHai/Catalog");
                _silk = PaperTexture(false);
                _wash = PaperTexture(true);
            }

            Rect safe = Screen.safeArea;
            float scale = Mathf.Min(safe.width/1120f, safe.height/680f, Mathf.Max(1,safe.height/860));
            if (scale <= 0) return;
            float w = safe.width/scale;
            float h = safe.height/scale;
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x,Screen.height-safe.yMax,0),Quaternion.identity,
                new Vector3(scale,scale,1));
            if (MenuOpen)
            {
                Paint(new Rect(0,0,w,h),new Color(.018f,.042f,.047f,.61f));
                GUI.BeginGroup(new Rect((w-986)/2,(h-620)/2,986,620));
                Paint(new Rect(0,0,986,620),Color.white,_silk);
                Border(new Rect(7,7,972,606),Divider);
                Border(new Rect(11,11,964,598),Divider);
                string title = _menu==ScreenMode.Journey ? "荒 墟  ·  巡 荒 志" : _menu == ScreenMode.Guide ? "行 旅 指 南" : _menu == ScreenMode.Bag ? "行 囊" : "营 造 谱";
                Seal(37,30,_menu==ScreenMode.Journey ? "禹" : _menu == ScreenMode.Guide ? "问" : _menu == ScreenMode.Bag ? "藏" : "造");
                Text(new Rect(85,22,265,50),title,33,Paper,TextAnchor.MiddleLeft,true);
                Paint(new Rect(36,83,914,1),Divider);
                foreach (float x in new[] { 17f, 969f })
                foreach (float y in new[] { 17f, 603f })
                {
                    Border(new Rect(x-6,y-6,12,12),Gold);
                    Paint(new Rect(x-2,y-2,4,4),Gold);
                }
                if (_menu == ScreenMode.Bag) DrawBag();
                else if (_menu == ScreenMode.Catalog) DrawCatalog();
                else if (_menu==ScreenMode.Journey) DrawJournal();
                else DrawGuide();
                if (_menu!=ScreenMode.Journey && Button(new Rect(837,30,112,36),"返回   Esc"))
                    _menu = _menu == ScreenMode.Guide ? _returnTo : ScreenMode.World;
                GUI.EndGroup();
            }
            else DrawWorld(w,h);
            GUI.matrix = previous;
        }

        private void DrawWorld(float w,float h)
        {
            if (!_view.Available || !_lodgeTrack || Fighting || Sailing) DrawMission(w);
            else
            {
                bool home = _lodge.Complete;
                Paint(new Rect(0,21,445,home ? 103 : 146),Color.white,_wash);
                Seal(29,37,home ? "归" : "传");
                string stage = _lodge.Stage switch
                {
                    LodgeStage.Screens => "补窗",
                    LodgeStage.Pond => "蓄水",
                    LodgeStage.Lamps => "引灯",
                    _ => "归巢驿"
                };
                Text(new Rect(74,32,310,42),home ? "归 巢 驿" : $"精卫归巢  ·  {stage}",26,Gold,TextAnchor.MiddleLeft,true);
                if (home)
                {
                    Text(new Rect(31,77,325,33),CanStore ? "H 静养   ·   Tab 家仓与驿膳" : "入亭静养，或在家仓存取物资",16,Paper);
                }
                else
                {
                    Text(new Rect(31,73,315,43),Objective(),16,Paper);
                    float x = 30;
                    foreach (ItemAmount cost in _lodge.Cost)
                    {
                        Icon(new Rect(x,119,32,32),(int)cost.Item-1);
                        Text(new Rect(x+38,119,110,32),$"{Backpack.Name(cost.Item)}  {_bag.Count(cost.Item)}/{cost.Count}",15,
                            _bag.CanAfford(cost) ? Jade : Gold);
                        x += 148;
                    }
                }
                if (!AtDoor && !CanStore)
                {
                    Vector3 offset = _player.InverseTransformPoint(_view.Door);
                    string way = Mathf.Abs(offset.x)>Mathf.Abs(offset.z) ?
                        (offset.x<0 ? "左" : "右") : (offset.z>0 ? "前" : "后");
                    Paint(new Rect(w-215,23,188,42),Ink);
                    Text(new Rect(w-208,27,167,32),$"驿门  ·  {way}方  {offset.magnitude:F0} 米",16,Paper,TextAnchor.MiddleRight);
                }
            }

            if ((_lodge.Complete && _view.Available) || _meals.MaxStamina > FoodStatusManager.BaseMaxStamina)
            {
                Paint(new Rect(0,h-184,370,78),Color.white,_wash);
                for (int i=0; i<LodgeMeals.Menu.Count; i++)
                {
                    FoodRecipe recipe = LodgeMeals.Menu[i];
                    float remaining = _meals.Remaining(i);
                    float x = 26+i*92;
                    Color accent = i==0 ? new Color32(255,155,123,255) : i==1 ? Gold : Jade;
                    Text(new Rect(x,h-178,90,25),$"{i+1} {recipe.Name}",14,remaining>0 ? accent : Muted);
                    Paint(new Rect(x,h-151,79,3),Cell);
                    Paint(new Rect(x,h-151,79*remaining/recipe.DurationSeconds,3),accent);
                    string hint = remaining>0 ? $"{Mathf.CeilToInt(remaining/60)} 分钟" : CanStore ? "可用膳" : "空";
                    Text(new Rect(x,h-146,86,26),hint,13,Muted);
                }
            }
            Paint(new Rect(0,h-110,366,92),Color.white,_wash);
            Text(new Rect(30,h-103,200,39),_biome,24,Paper,TextAnchor.MiddleLeft,true);
            Text(new Rect(182,h-100,123,33),$"负重  {_bag.Weight} / {_bag.WeightLimit}",14,Muted);
            Paint(new Rect(31,h-60,222,5),Cell);
            Paint(new Rect(31,h-60,222*Stamina/_meals.MaxStamina,5),Exhausted ? Gold : Jade);
            string rest = Rested ? $"   静养 {Mathf.CeilToInt(_lodge.RestSeconds/60f)} 分" : "";
            Text(new Rect(31,h-53,320,26),$"体力 {Stamina:F0}/{_meals.MaxStamina:F0}   气血 {_hp:F0}/{_meals.MaxHealth:F0}{rest}",14,Jade);
            if (_hammer)
            {
                BuildDefinition def = _build.Definitions[_build.Selected];
                float left = w-614;
                Paint(new Rect(left,h-121,586,96),Ink);
                Icon(new Rect(left+10,h-114,81,81),7+_build.Selected);
                Text(new Rect(left+104,h-114,228,33),def.label,22,Gold,TextAnchor.MiddleLeft,true);
                Text(new Rect(left+312,h-112,246,30),$"{Backpack.Name(def.item)}  {_bag.Count(def.item)}/{def.cost}",16,Jade,TextAnchor.MiddleRight);
                string status = _build.Status;
                if (_build.Inspected != null)
                {
                    StructuralNode node = _build.Inspected.Node;
                    status += $"    ·    {_build.Inspected.Definition.label}   {Support[(int)WearNTearSolver.EvaluateColor(node)]} {node.Support:F0}";
                }
                Text(new Rect(left+104,h-81,470,25),status,15,Paper);
                Text(new Rect(left+104,h-57,475,26),"Q 选构件    R 转向    Alt 自由    左键放置    中键拆除    B 收锤",14,Muted);
            }
            else
            {
                Key(w-493,h-72,"J","巡荒志");
                Key(w-359,h-72,"B","营造");
                Key(w-252,h-72,"Tab","行囊");
                Key(w-138,h-72,"F1","操作");
            }
            float toast = h-185;
            if (_nearest != null)
            {
                ItemId item = (ItemId)_nearest.GetInt("item");
                Paint(new Rect(w/2-116,toast,232,47),Ink);
                Icon(new Rect(w/2-109,toast+2,42,42),(int)item-1);
                Text(new Rect(w/2-57,toast,170,47),$"G  拾取{Backpack.Name(item)} ×{_nearest.GetInt("count")}",17,Gold);
                toast -= 53;
            }
            if (Time.unscaledTime < _noticeUntil)
            {
                float width = Mathf.Min(670, _notice.Length*17+54);
                Paint(new Rect((w-width)/2,toast,width,43),Ink);
                Text(new Rect((w-width)/2,toast,width,43),_notice,16,Paper,TextAnchor.MiddleCenter);
            }
        }

        private void Key(float x,float y,string key,string action)
        {
            Paint(new Rect(x,y,104,41),Ink);
            Border(new Rect(x+7,y+7,39,27),Divider);
            Text(new Rect(x+7,y+7,39,27),key,15,Gold,TextAnchor.MiddleCenter);
            Text(new Rect(x+53,y,49,41),action,16,Paper);
        }

        private void DrawBag()
        {
            RefreshSlots();
            Text(new Rect(347,26,455,42),$"已用 {_bag.UsedSlots} / {_bag.SlotLimit} 格     负重 {_bag.Weight} / {_bag.WeightLimit}",16,Muted,TextAnchor.MiddleRight);
            Text(new Rect(38,95,424,37),CanStore ? "随身物品与家仓" : "随身物品",21,Gold,TextAnchor.MiddleLeft,true);
            for (int i=0;i<12;i++)
            {
                Rect cell = new Rect(38+i%4*111,140+i/4*100,103,92);
                bool populated = i < _visible.Count;
                bool selected = populated && i == _slot;
                Paint(cell,selected || (populated && cell.Contains(Event.current.mousePosition)) ? Hover : Cell);
                Border(cell, selected ? Gold : Divider,selected ? 2 : 1);
                if (!populated) continue;
                ItemId item = _visible[i];
                Icon(new Rect(cell.x+18,cell.y+1,66,66),(int)item-1);
                Text(new Rect(cell.x+4,cell.y+62,95,26),$"{Backpack.Name(item)}  {_bag.Count(item)}",14,Paper,TextAnchor.MiddleCenter);
                if (GUI.Button(cell,GUIContent.none,GUIStyle.none)) _slot = i;
            }
            if (_visible.Count > 0)
            {
                ItemId item = _visible[_slot];
                int amount = Mathf.Min(Backpack.StackLimit(item),_bag.Count(item));
                string stock = CanStore ? $"    家仓 {_lodge.Stored(item)}" : "";
                Text(new Rect(38,444,444,32),$"{Backpack.Name(item)}    每件负重 {Backpack.UnitWeight(item)}{stock}",16,Paper);
                if (Button(new Rect(38,486,129,38),$"丢下 ×{amount}",_action==0,amount>0)) RunAction(0);
                if (CanStore)
                {
                    if (Button(new Rect(181,486,139,38),"存入一叠",_action==1,amount>0)) RunAction(1);
                    if (Button(new Rect(334,486,139,38),"取出一叠",_action==2,_lodge.Stored(item)>0)) RunAction(2);
                }
            }
            else Text(new Rect(38,444,440,32),"靠近掉落物按 G 拾取",16,Muted);

            Paint(new Rect(499,109,1,433),Divider);
            Text(new Rect(524,95,410,37),_benchLevel==0 ? "工作台  ·  移至六米内可制作" : $"工作台  ·  {_benchLevel} 级",21,Gold,TextAnchor.MiddleLeft,true);
            for (int i=0;i<Workshop.Recipes.Count;i++)
            {
                WorkshopRecipe recipe = Workshop.Recipes[i];
                bool known = _known.Contains(recipe.Discovery);
                int action = InventoryActions+i;
                float y = 140+i*86;
                Paint(new Rect(523,y,425,77),Cell);
                Icon(new Rect(530,y+8,60,60),(int)recipe.Output.Item-1);
                Text(new Rect(601,y+9,241,26),$"{Backpack.Name(recipe.Output.Item)} ×{recipe.Output.Count}",18,Paper);
                string cost = known ? string.Join("  ",recipe.Costs.Select(c=>$"{Backpack.Name(c.Item)} ×{c.Count}")) :
                    $"拾取{Backpack.Name(recipe.Discovery)}后解锁";
                Text(new Rect(601,y+38,228,28),cost,14,Muted);
                bool usable = known && _benchLevel>=recipe.Level;
                if (Button(new Rect(844,y+20,88,37),usable ? "制作" : $"{recipe.Level} 级", _action==action,usable))
                    RunAction(action);
            }
            if (_benchLevel == 1 && Button(new Rect(523,318,425,38),"升级工作台     木板 ×4    青石 ×3",_action==ActionsCount-1))
                RunAction(ActionsCount-1);
            if (CanStore)
            {
                Text(new Rect(524,366,423,32),"归巢驿膳   ·   余时不足一半可补吃",17,Gold);
                for (int i=0; i<LodgeMeals.Menu.Count; i++)
                {
                    FoodRecipe food = LodgeMeals.Menu[i];
                    float y = 403+45*i;
                    float remaining = _meals.Remaining(i);
                    bool ready = remaining < food.DurationSeconds*.5f;
                    Text(new Rect(524,y,308,36),$"{i+1}  {food.Name}   气血 +{food.MaxHealthBonus}   体力 +{food.MaxStaminaBonus}",15,Paper);
                    if (Button(new Rect(844,y,88,35),ready ? "用膳" : $"{Mathf.CeilToInt(remaining/60)} 分钟",false,ready)) Dine(i);
                }
            }
            else if (_view.Available)
            {
                Text(new Rect(524,368,408,37),"山海拾遗   ·   精卫",21,Gold,TextAnchor.MiddleLeft,true);
                Text(new Rect(524,409,412,110),"炎帝之女游于东海，溺而化鸟。她在发鸠山与东海之间往返，衔去一枝一石，誓要填平大海。\n\n"+
                    (_lodge.Complete ? "今夜驿灯初亮，精卫把湿漉漉的翅膀搭在窗棂上，留下三颗带着海盐的白石。" :
                    "门柱上刻着一行字：若有过路人，请为衔石的鸟留一扇窗、一池水、一盏灯。"),16,Paper);
            }
            Footer(Time.unscaledTime < _noticeUntil ? _notice : "方向键选物    Q / E 切换操作    回车确认");
        }

        private void DrawCatalog()
        {
            for (int tab = 0; tab < Tabs.Length; tab++)
            {
                Rect r = new Rect(277+tab*133,30,124,36);
                if (Button(r,Tabs[tab],tab==_tab)) SelectTab(tab);
                if (tab==_tab) Paint(new Rect(r.x+13,r.yMax-3,r.width-26,3),Gold);
            }

            int focus = _piece;
            int[] group = _groups[_tab];
            for (int i=0; i<group.Length; i++)
            {
                int index = group[i];
                BuildDefinition def = _build.Definitions[index];
                Rect r = new Rect(38+i%4*148,104+i/4*146,139,137);
                bool hover = r.Contains(Event.current.mousePosition);
                if (hover) focus = index;
                bool selected = index==_piece;
                Paint(r,selected || hover ? Hover : Cell);
                Border(r,selected ? Gold : Divider,selected ? 2 : 1);
                Icon(new Rect(r.x+24,r.y+5,91,91),7+index);
                Text(new Rect(r.x,r.y+96,r.width,32),def.label,16,Paper,TextAnchor.MiddleCenter);
                if (!_bag.CanAfford(def.Cost))
                {
                    Paint(new Rect(r.x+5,r.y+5,27,25),Copper);
                    Text(new Rect(r.x+5,r.y+5,27,25),"缺",14,Paper,TextAnchor.MiddleCenter);
                }
                if (GUI.Button(r,GUIContent.none,GUIStyle.none))
                {
                    _piece = index;
                    ChoosePiece();
                }
            }

            BuildDefinition part = _build.Definitions[focus];
            Paint(new Rect(646,105,1,427),Divider);
            Text(new Rect(666,106,281,42),part.label,25,Gold,TextAnchor.MiddleCenter,true);
            Icon(new Rect(715,151,182,182),7+focus);
            Paint(new Rect(680,339,253,1),Divider);
            Icon(new Rect(676,352,47,47),(int)part.item-1);
            Text(new Rect(733,354,196,40),$"{Backpack.Name(part.item)}   {_bag.Count(part.item)} / {part.cost}",18,Paper);
            int remaining = part.cost-_bag.Count(part.item);
            Text(new Rect(680,405,263,29),remaining>0 ? $"还缺 {remaining} 份{Backpack.Name(part.item)}" :
                $"材料够造 {_bag.Count(part.item)/part.cost} 件",16,remaining>0 ? Gold : Jade);
            Text(new Rect(680,439,270,29),part.level>0 ? $"落点六米内需 {part.level} 级工作台" : "无需工作台",16,Muted);
            if (Button(new Rect(680,487,251,41),"选用构件    回车",true)) ChoosePiece();
            Footer("悬停查看用料    点击选用    方向键移动    回车确认    PgUp / PgDn 切换类别");
        }

        private void Footer(string message)
        {
            Paint(new Rect(37,551,912,1),Divider);
            Text(new Rect(38,559,910,38),message,15,Paper,TextAnchor.MiddleCenter);
        }

        private void DrawGuide()
        {
            string[] controls =
            {
                "WASD  行走    Shift  疾跑    空格  跳跃", "按住鼠标右键转向    滚轮拉近或拉远",
                "左键  伐木、采石或挖地    G  拾取", "E 或中键  垫高地面    F  铺路",
                "B  取出或收起建造锤    Q  营造谱", "R  旋转    按住 Alt  自由放置",
                "左键  放置构件    中键  拆除并返还材料", "Tab  行囊、工作台与家仓",
                "H  门前修缮，完工后入亭静养", "Ctrl / Command + S  保存世界"
            };
            for (int i=0;i<controls.Length;i++)
            {
                float x = 43 + i%2*459;
                float y = 123 + i/2*79;
                Paint(new Rect(x,y,426,66),Cell);
                Text(new Rect(x+21,y,392,66),controls[i],17,Paper);
            }
            Footer("1 / 2 / 3  驿内用膳    J  巡荒志    L  追踪归巢驿    F2 光影    F3 天气    F1  收起指南    Esc  返回");
        }
    }
}
