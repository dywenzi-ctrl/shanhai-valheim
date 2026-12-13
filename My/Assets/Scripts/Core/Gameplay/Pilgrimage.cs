using System;
using System.Collections.Generic;
using ShanHai.Core.Inventory;
using ShanHai.Core.Persistence;
using ShanHai.Core.World;

namespace ShanHai.Core.Gameplay
{
    public enum JourneyStep { Seek, Offer, Duel, Token, Cross, Fate, Finished }
    public enum Omen { Shock, Circle, Swarm, Frost, Lunge, Eclipse, Dawn }

    /// <summary>各地的供物、刻辞与山灵权能。每次远征均使用同一套存档状态转换。</summary>
    public sealed class Mountain
    {
        public readonly string Name, Spirit, Offering, Gift, Inscription, Local, Warning;
        public readonly int Required;
        public readonly BiomeType Biome;
        public readonly Omen Attack;

        internal Mountain(BiomeType biome,string name,string spirit,string offering,int count,
            string local,string gift,string inscription,Omen attack,string warning)
        {
            Biome=biome; Name=name; Spirit=spirit; Offering=offering; Required=count;
            Local=local; Gift=gift; Inscription=inscription; Attack=attack; Warning=warning;
        }
    }

    public sealed class Pilgrimage
    {
        public static IReadOnlyList<Mountain> Lands { get; } = Array.AsReadOnly(new[]
        {
            new Mountain(BiomeType.TaoYuan,"青丘浅麓","猾褢","鹿骨",3,"鹿皮","山行 · 疾跑加快，负重上限 +30",
                "我止斧，林中声未止。循声得一山，山亦望我。",Omen.Shock,"撼地 · 退出朱圈"),
            new Mountain(BiomeType.YouHuang,"玄幽林","蛊雕","青玉碎片",2,"铜砂","伐山 · 伐木采石加快",
                "林深有婴啼。旧巡者以青铜封穴，自此再无归人。",Omen.Circle,"掠影 · 离开落点"),
            new Mountain(BiomeType.YunMeng,"郁土泽","骄虫","蜂灵蜜膏",5,"锈铁","避瘴 · 免疫瘴气，游泳省力",
                "泽水之下，旧城犹存。蜂群年年衔泥，替人补墙。",Omen.Swarm,"蜂鸣 · 靠近山神"),
            new Mountain(BiomeType.KunLun,"层冰岑","胜遇","冰灵羽",3,"寒玉","御寒 · 免疫严寒",
                "雪中一羽赤如火。王母命我记下，水从何处来。",Omen.Frost,"凝霜 · 脱离冰圈"),
            new Mountain(BiomeType.DaMo,"赤壤原","窫窳","荒夷祭骨",4,"黑铁","镇岳 · 格挡消耗减半",
                "荒夷以石为界。我问界外何人，老者指向我的脚印。",Omen.Lunge,"扑袭 · 向侧面走"),
            new Mountain(BiomeType.XianZhang,"迷岚谷","帝台之神","山灵碎片",5,"灵木","明察 · 驱散迷雾，感知遗迹",
                "六山皆有主，独无守山之人。穆王所求，或是归路。",Omen.Eclipse,"山岚 · 走入内圈"),
            new Mountain(BiomeType.Ocean,"归墟极海","烛阴","山神信物",6,"蜃珠","昼夜 · 决定大荒归宿",
                "舟至水尽处，日月同在一眸。留名于此者，皆曾有归乡。",Omen.Dawn,"开眼 · 留意内外圈")
        });

        public static readonly string[] Ships = { "未造舟","木筏","桐舟","越山巨舸" };
        private static readonly ItemAmount[][] Costs =
        {
            new[] { new ItemAmount(ItemId.Bamboo,4), new ItemAmount(ItemId.Timber,3) },
            new[] { new ItemAmount(ItemId.Plank,4), new ItemAmount(ItemId.Bamboo,3) },
            new[] { new ItemAmount(ItemId.Plank,8), new ItemAmount(ItemId.Timber,6) }
        };
        public int Index { get; private set; }
        public Mountain Land => Lands[Index];
        public JourneyStep Step { get; private set; }
        public int Seals { get; private set; }
        public int Peace { get; private set; }
        public int Ship { get; private set; }
        public int Ending { get; private set; }
        public int Supply { get; private set; }
        public int Buoys { get; private set; }
        public bool AtSea { get; private set; }
        public int Gear { get; private set; }
        public int Taken { get; private set; }
        public int Herbs { get; private set; }
        public int Found => Index==6 ? Seals : Count(Taken);
        public int NeededShip => Index>=5 ? 3 : Index>=3 ? 2 : 1;
        public bool CanSail => Step==JourneyStep.Cross && Ship>=NeededShip;
        public bool CanCraft => Supply>=2 && Gear<=Index;
        public bool Has(int i) => i>=0 && i<Seals;
        public bool Forgiven(int i) => i>=0 && i<7 && (Peace & 1<<i)!=0;
        public bool Collected(int i) => i>=0 && i<Land.Required && (Taken & 1<<i)!=0;
        public bool Female { get; private set; }
        public int Outfit { get; private set; }
        public bool Created { get; private set; }
        public int Unlocked => Seals>=5 ? 3 : Seals>=2 ? 2 : 1;
        public int BonusWeight => Has(0) ? 30 : 0;
        public static IReadOnlyList<ItemAmount> BoatCost(int level) => Costs[level-1];
        private static int Count(int mask)
        {
            int n=0;
            for (;mask!=0;mask&=mask-1) n++;
            return n;
        }
        public Pilgrimage(EntityData record)
        {
            int Read(string name,int max) => System.Math.Min(max,System.Math.Max(0,record.GetInt("hx."+name)));
            Index=Read("land",6);
            Step=(JourneyStep)Read("step",6);
            Seals=Read("seals",6);
            Peace=Read("peace",127);
            Taken=Read("taken",63);
            Gear=Read("gear",7);
            Ship=Read("boat",3);
            Ending=Read("ending",2);
            AtSea=CanSail && Read("atSea",1)==1;
            Buoys=AtSea ? Read("buoys",2) : 0;
            Supply=Read("stock",99);
            Herbs=Read("herbs",9);
            Female=Read("female",1)==1;
            Created=Read("created",1)==1;
            Outfit=Created ? Read("outfit",Unlocked) : 1;
        }
        public void Write(EntityData record)
        {
            void Set(string key,int value) => record.SetInt("hx."+key,value);
            Set("land",Index); Set("step",(int)Step); Set("seals",Seals);
            Set("atSea",AtSea?1:0); Set("buoys",Buoys);
            Set("peace",Peace); Set("taken",Taken); Set("gear",Gear);
            Set("boat",Ship); Set("ending",Ending); Set("stock",Supply); Set("herbs",Herbs);
            Set("female",Female?1:0); Set("created",Created?1:0); Set("outfit",Outfit);
        }

        public bool Dress(bool female,int style)
        {
            if (style<0 || style>Unlocked) return false;
            Created=true;
            Female=female;
            Outfit=style;
            return true;
        }
        public bool ReadGlyph()
        {
            if (Step!=JourneyStep.Seek) return false;
            Step=JourneyStep.Offer;
            if (Index==6) Supply+=2;
            return true;
        }
        public bool Collect(int spot)
        {
            if (Step!=JourneyStep.Offer || Index==6 || spot<0 || spot>=Land.Required || Collected(spot)) return false;
            Taken|=1<<spot;
            Supply++;
            Herbs=System.Math.Min(9,Herbs+1);
            return true;
        }
        public bool Craft()
        {
            if (!CanCraft) return false;
            Gear=Index+1;
            Supply-=2;
            return true;
        }
        public bool UseHerb()
        {
            if (Herbs<=0) return false;
            Herbs--;
            return true;
        }
        public bool Summon()
        {
            if (Step!=JourneyStep.Offer || Found<Land.Required) return false;
            Step=JourneyStep.Duel;
            return true;
        }
        public bool Resolve(bool harmony,int parries,bool defeated)
        {
            if (Step!=JourneyStep.Duel || (harmony ? parries<3 : !defeated)) return false;
            if (harmony) Peace|=1<<Index;
            Step=Index==6 ? JourneyStep.Fate : JourneyStep.Token;
            return true;
        }
        public bool Inlay(int stele)
        {
            if (Step!=JourneyStep.Token || stele!=Index || Seals!=Index) return false;
            Seals++;
            Step=JourneyStep.Cross;
            return true;
        }
        public bool BuildBoat(Backpack bag,bool nearBench)
        {
            if (Step!=JourneyStep.Cross || !nearBench || Ship>=NeededShip ||
                !bag.TryExchange(Costs[Ship])) return false;
            Ship++;
            return true;
        }
        public bool SetSail()
        {
            if (!CanSail || AtSea) return false;
            AtSea=true;
            return true;
        }

        public void TurnBack()
        {
            AtSea=false;
            Buoys=0;
        }

        public bool PassBuoy(int gate)
        {
            if (!AtSea || gate!=Buoys) return false;
            if (gate<2) { Buoys++; return true; }
            return LandAt(Index+1);
        }

        private bool LandAt(int region)
        {
            if (!CanSail || region!=Index+1 || region>=Lands.Count) return false;
            TurnBack();
            Index=region;
            Taken=Supply=0;
            Step=JourneyStep.Seek;
            return true;
        }
        public bool Decide(int choice)
        {
            if (Step!=JourneyStep.Fate || (choice!=1 && choice!=2)) return false;
            Ending=choice;
            Step=JourneyStep.Finished;
            return true;
        }
    }
}
