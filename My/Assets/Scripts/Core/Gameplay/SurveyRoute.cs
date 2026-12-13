using System;
using ShanHai.Core.World;

namespace ShanHai.Core.Gameplay
{
    public readonly struct SurveySite
    {
        public readonly float X,Z;
        public SurveySite(float x,float z) { X=x; Z=z; }
    }

    /// <summary>从已有世界选取平缓的巡山落点，保留地表生成与旧建筑坐标。归墟在外海浮台。</summary>
    public static class SurveyRoute
    {
        public static SurveySite Find(WorldGenerator world,int land)
        {
            if (land==6) return new SurveySite(0,9970);
            var biome=Pilgrimage.Lands[land].Biome;
            var random=new Random(unchecked(world.Seed+311*land));
            float best=float.MaxValue;
            SurveySite chosen=new SurveySite(0,68);
            void Check(float x,float z)
            {
                float h=world.GetHeightAndBiome(x,z,out BiomeType actual);
                if (actual!=biome || h<1.3f) return;
                float score=0;
                for (int i=0;i<16;i++)
                {
                    double a=i*System.Math.PI/4;
                    float d=i<8 ? 10 : 21;
                    float level=world.GetHeight(x+(float)System.Math.Sin(a)*d,z+(float)System.Math.Cos(a)*d);
                    if (level<.48f) return;
                    score=System.Math.Max(score,System.Math.Abs(h-level));
                    if (score>=best) return;
                }
                best=score;
                chosen=new SurveySite(x,z);
            }
            if (land==0)
            {
                for(int i=0;i<48;i++)
                {
                    double angle=i*2.4;
                    float radius=72+i;
                    Check((float)System.Math.Sin(angle)*radius,(float)System.Math.Cos(angle)*radius);
                }
            }
            else
            {
                foreach (WorldLocation loc in world.Locations)
                    if ((int)loc.Type==land+1) Check(loc.X,loc.Z);
            }
            float min=land switch { 0=>65,1=>1200,2=>2050,3=>1800,4=>3800,_=>6100 };
            float max=land switch { 0=>150,1=>3390,2=>5190,3=>8100,4=>7600,_=>9200 };
            for (int i=0;i<4096 && (best==float.MaxValue || (best>1.85f && i<320));i++)
            {
                double a=random.NextDouble()*System.Math.PI*2;
                double d=min+(max-min)*random.NextDouble();
                Check((float)(d*System.Math.Cos(a)),(float)(d*System.Math.Sin(a)));
            }
            return chosen;
        }
    }

    public enum Impact { Miss, Guarded, Parried, Wounded, Fallen }

    /// <summary>能预判的山神攻势。仅在蓄势结束时结算，化解三次可和解。</summary>
    public sealed class MountainDuel
    {
        public readonly int Tier;
        public readonly float Maximum;
        public float Life { get; private set; }
        public int Parries { get; private set; }
        public int Wave { get; private set; }
        public float Remaining { get; private set; }
        public float Stunned { get; private set; }
        public bool Charged => Remaining<=Windup && Stunned<=0;
        public float Windup => .99f-.046f*Tier;
        public bool InsideSafe => Tier==2 || Tier==5 || (Tier==6 && Wave%2==1);
        public float Radius => InsideSafe ? 3.5f : Tier==0 ? 3.8f : Tier==6 ? 5f : 3.15f;
        public bool Tracks => Tier==1 || Tier==3 || Tier==4;
        public MountainDuel(int tier)
        {
            Tier=tier;
            Life=Maximum=80+tier*33;
            Remaining=2.4f;
        }
        public float Strike(int gear)
        {
            float damage=System.Math.Min(Life,(9+gear*3)*(Stunned>0?2:1));
            Life-=damage;
            return damage;
        }
        public bool Tick(float dt)
        {
            if (Life<=0 || dt<=0) return false;
            Stunned=System.Math.Max(0,Stunned-dt);
            Remaining-=dt;
            return Remaining<=0;
        }
        public Impact Resolve(float distance,bool blocking,float guardSeconds,bool dodging,bool efficient,
                              ref float hp,ref float stamina)
        {
            if (Remaining>0 || Life<=0) return Impact.Miss;
            bool danger=InsideSafe ? distance>Radius : distance<=Radius;
            Remaining=2.66f-.129f*Tier;
            Wave++;
            if (!danger || dodging) return Impact.Miss;
            float damage=8+Tier*2;
            if (blocking)
            {
                CombatRules.ResolveBlockOrParry(damage,8,3,guardSeconds,out float reduced,out bool perfect,out float cost);
                if (perfect)
                {
                    Parries++;
                    Stunned=1.43f;
                    Remaining+=1.13f;
                    return Impact.Parried;
                }
                if (efficient) cost*=.5f;
                if(stamina>=cost)
                {
                    stamina-=cost;
                    damage=reduced;
                    if (damage<=0) return Impact.Guarded;
                }
            }
            hp=System.Math.Max(0,hp-damage);
            return hp<=0 ? Impact.Fallen : Impact.Wounded;
        }
    }
}
