using UnityEngine;
using ShanHai.Core.Inventory;
using ShanHai.Core.Gameplay;

namespace ShanHai.UnityRuntime
{
    internal sealed partial class SurvivalDemo
    {
        private Texture2D _dress;
        private bool _showFemale;
        private int _style;
        private static readonly string[] Apparel={"初行","鹿皮","铜纹","迷岚"};
        private static readonly string[] Directions={"正前","右前","右侧","右后","身后","左后","左侧","左前"};

        private void OpenJournal()
        {
            _showFemale=_route.Female;
            _style=_route.Outfit;
            _menu=ScreenMode.Journey;
        }

        private void CloseJournal()
        {
            if (!_route.Created || _route.Female!=_showFemale || _route.Outfit!=_style)
            {
                _route.Dress(_showFemale,_style);
                EquipModel();
                _saveGame();
            }
            _menu=ScreenMode.World;
        }

        private string Bearing(Vector3 point)
        {
            var v=_player.InverseTransformPoint(point);
            int i=Mathf.RoundToInt(Mathf.Atan2(v.x,v.z)/(.25f*Mathf.PI));
            return Directions[(i+8)%8]+$"   {Flat(v):F0} 米";
        }

        private string Toward(string verb,Vector3 point,float distance=3) =>
            Range(point)<=distance ? "T   "+verb : verb+"   ·   "+Bearing(point);

        private string Mission()
        {
            if (Sailing) return $"海标  {_gate+1} / 3    ·    "+Bearing(_buoy.Root.position);
            switch (_route.Step)
            {
                case JourneyStep.Seek: return Toward("辨认禹符",_glyph.Root.position);
                case JourneyStep.Offer:
                    int i=NextOffering();
                    return i<0 ? Toward("祭告"+_route.Land.Spirit,_altar,4) :
                        Toward($"拾取{_route.Land.Offering}  {_route.Found}/{_route.Land.Required}",_cache[i].Root.position);
                case JourneyStep.Duel:
                    if (!Fighting) return "返回祭坛   ·   "+Bearing(_altar);
                    return _duel.Parries>=3 ? "T  行礼和解   或   X  继续镇伏" : $"X  出招    C  格挡    化解 {_duel.Parries}/3";
                case JourneyStep.Token: return Toward("石碣嵌印",_marker.Root.position);
                case JourneyStep.Cross: return _route.CanSail ? "T  启航   ·   "+Pilgrimage.Lands[_route.Index+1].Name :
                    "靠近工作台，按 J 造"+Pilgrimage.Ships[_route.Ship+1];
                case JourneyStep.Fate: return "J  定大荒归宿";
                default: return _route.Ending==1 ? "烛阴已封，山河复明" : "承昼夜之权，守大荒之境";
            }
        }

        private string Hint()
        {
            if (Sailing) return "W / S 行舟    A / D 掌舵    J 归驿";
            if (Fighting) return "左 Ctrl 闪避    Y 灵草 ×"+_route.Herbs;
            if (WildThreat && _pursuit>0) return _alarm>0 ? "野兽扑击   ·   C 格挡或左 Ctrl 闪避" : "野兽逼近   ·   X 驱赶    C 格挡";
            if (Hazard) return (_route.Index==2?"瘴气":"严寒")+"侵身    J 锻造护具    Y 用灵草";
            if (_route.Step==JourneyStep.Token) return "按 J 归驿，循印记前往奠山台";
            if (_route.CanCraft) return "J   用"+_route.Land.Local+"锻造   ·   Y 灵草 ×"+_route.Herbs;
            if (!InField && _route.Index>0 && _route.Step!=JourneyStep.Cross) return "J   返回山营";
            return _view.Available ? "L   切换归巢驿指引    ·    J   巡荒志" : "J  巡荒志    ·    T  交互";
        }

        private void DrawMission(float w)
        {
            Paint(new Rect(0,21,440,125),Color.white,_wash);
            Seal(29,37,Sailing?"渡":"巡");
            Text(new Rect(78,30,310,43),Sailing?Pilgrimage.Ships[_route.Ship]:_route.Land.Name,26,Gold,TextAnchor.MiddleLeft,true);
            Text(new Rect(31,75,335,29),Mission(),17,Paper);
            Text(new Rect(31,105,335,25),Hint(),14,Hazard?Gold:Muted);
            if (!Fighting) return;
            float x=w-397;
            Paint(new Rect(x,24,368,127),Ink);
            Text(new Rect(x+20,31,190,34),_route.Land.Spirit,26,Gold,TextAnchor.MiddleLeft,true);
            Text(new Rect(x+220,34,125,31),$"{_duel.Life:F0} / {_duel.Maximum:F0}",16,Paper,TextAnchor.MiddleRight);
            Paint(new Rect(x+20,71,328,6),Cell);
            Paint(new Rect(x+20,71,328*_duel.Life/_duel.Maximum,6),Copper);
            string warning=_duel.Tier==6?(_duel.InsideSafe?"入青圈":"退至朱圈外"):_route.Land.Warning;
            string line=_duel.Stunned>0 ? "失衡  ·  伤害加倍" : warning+$"   {_duel.Remaining:F1} 秒";
            Text(new Rect(x+20,83,335,30),line,17,_duel.Charged?Gold:Paper);
            Text(new Rect(x+20,112,335,26),"落势前 0.25 秒按 C 化解，三次可和解",14,Jade);
        }

        private void DrawJournal()
        {
            if (_dress==null) _dress=Resources.Load<Texture2D>("ShanHai/Dress");
            Text(new Rect(375,30,430,39),$"山印  {_route.Seals} / 6        护具  {_route.Gear} 阶        {Pilgrimage.Ships[_route.Ship]}",17,Gold);
            Paint(new Rect(313,102,1,425),Divider);
            Paint(new Rect(588,102,1,425),Divider);
            GUI.DrawTextureWithTexCoords(new Rect(74,88,198,347),_dress,new Rect((_style*2+(_showFemale?1:0))/8f,0,.125f,1));
            if (Button(new Rect(53,431,112,37),"男行者",!_showFemale)) _showFemale=false;
            if (Button(new Rect(174,431,112,37),"女行者",_showFemale)) _showFemale=true;
            for (int i=0;i<4;i++)
            {
                bool unlocked=i<=_route.Unlocked;
                if (Button(new Rect(53+i*60,481,54,39),unlocked?Apparel[i]:i==2?"二印":"五印",_style==i,unlocked)) _style=i;
            }
            for(int i=0;i<7;i++)
            {
                float y=101+i*61;
                bool focus=i==_route.Index;
                if (focus) Paint(new Rect(331,y,239,53),Cell);
                Text(new Rect(343,y,120,52),Pilgrimage.Lands[i].Name,20,focus?Gold:Muted,TextAnchor.MiddleLeft,true);
                string mark=_route.Has(i) || (i==6 && _route.Ending!=0) ?
                    (_route.Forgiven(i)?"和解":"镇伏") : focus?Pilgrimage.Lands[i].Spirit:"未访";
                Text(new Rect(447,y,107,52),mark,16,focus?Paper:Jade,TextAnchor.MiddleRight);
            }
            var land=_route.Land;
            Text(new Rect(615,96,329,48),land.Spirit,29,Gold,TextAnchor.MiddleLeft,true);
            Text(new Rect(615,146,321,59),_route.Step==JourneyStep.Seek?"巡狩旧路上散落着禹符，循光读符，寻山神之祭坛。":land.Inscription,17,Paper);
            Text(new Rect(615,210,326,39),land.Gift,16,Jade);
            Paint(new Rect(613,258,332,1),Divider);
            Text(new Rect(615,263,331,53),Mission(),17,Gold);
            if (_route.Step==JourneyStep.Fate)
            {
                Text(new Rect(615,320,330,55),"闭目为夜，开目为昼。石碣待刻，何人守荒？",17,Paper);
                if (Button(new Rect(615,388,322,43),"镇封烛阴，成为荒守")) Ending(1);
                else if (Button(new Rect(615,443,322,43),"承接权柄，成为荒山之主")) Ending(2);
            }
            else if (_route.Step==JourneyStep.Cross && !Sailing)
            {
                if (!_route.CanSail)
                {
                    string costs="";
                    foreach (var cost in Pilgrimage.BoatCost(_route.Ship+1))
                        costs+=$"{Backpack.Name(cost.Item)} {_bag.Count(cost.Item)}/{cost.Count}    ";
                    Text(new Rect(615,322,327,43),costs,16,Paper);
                    if (Button(new Rect(615,380,322,42),_benchLevel>0?"造"+Pilgrimage.Ships[_route.Ship+1]:"先靠近工作台",true,_benchLevel>0))
                    {
                        bool built=_route.BuildBoat(_bag,true);
                        Notify(built?"舟已备好，按 T 启航":"备齐造舟材料再来");
                        CloseJournal();
                        if (built) _saveGame();
                    }
                }
                else if (Button(new Rect(615,380,322,42),"启航前往"+Pilgrimage.Lands[_route.Index+1].Name,true))
                {
                    CloseJournal();
                    Depart();
                }
            }
            else
            {
                Text(new Rect(615,319,330,39),$"{land.Offering} {_route.Found}/{land.Required}     {land.Local} {_route.Supply}     灵草 {_route.Herbs}",16,Paper);
                if (Button(new Rect(615,379,322,43),_route.Gear>_route.Index?"本域护具已成":"锻造护具与灵印   ·   "+land.Local+" ×2",false,_route.CanCraft)
                    && _route.Craft())
                {
                    Chime(1.48f);
                    _saveGame();
                }
            }
            if (_route.Step!=JourneyStep.Fate)
            {
                if (Button(new Rect(615,478,151,42),"归驿")) { CloseJournal(); Travel(true); }
                if (Button(new Rect(777,478,160,42),"返回山营",false,!Sailing && _route.Step!=JourneyStep.Cross && (_route.Index>0 || _route.Step!=JourneyStep.Seek)))
                { CloseJournal(); Travel(false); }
            }
            Footer("右键转向    T 交互    L 归巢驿指引    X 出招    C 化解    左 Ctrl 闪避    Y 用药    J 保存衣装并返回");
            if (Button(new Rect(811,28,138,40),_route.Created?"返回   Esc":"启程   J",true)) CloseJournal();
        }

        private void Ending(int choice)
        {
            if (!_route.Decide(choice)) return;
            CloseJournal();
            _saveGame();
            Chime(1.92f);
            Notify(Mission());
        }
    }
}
