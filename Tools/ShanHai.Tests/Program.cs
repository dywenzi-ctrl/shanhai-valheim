using System;
using System.Collections.Generic;
using System.Diagnostics;
using ShanHai.Core.Building;
using ShanHai.Core.Gameplay;
using ShanHai.Core.Inventory;
using ShanHai.Core.Math;
using ShanHai.Core.Persistence;
using ShanHai.Core.World;

namespace ShanHai.Tests
{
    /// <summary>
    /// 《山海遗梦》纯 C# 核心引擎全量自动化单元测试与性能基准套件。
    /// 覆盖：确定性世界生成、65×65 区块无缝拼接、±8m 增量挖坑、WearNTear 承重与万级性能、
    /// 轻量化 ZDO 压缩存档与自动清理、三槽膳食/弹反/派系矩阵。
    /// </summary>
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.WriteLine("============================================================");
            Console.WriteLine("  《山海遗梦》核心引擎层全量自动化测试与性能基准");
            Console.WriteLine("============================================================");

            Run("1. 种子哈希与世界生成确定性校验", TestWorldDeterminism);
            Run("2. 中心新手保护、同心圆 6+1 生态与世界边缘瀑布校验", TestBiomesAndEdgeDrop);
            Run("3. Location 撒点不重叠（每 64m 区块至多 1 个）校验", TestLocationsPlacement);
            Run("4. 64m 区块 65×65 顶点无缝边界与生成性能基准", TestHeightmapSeamlessAndPerf);
            Run("5. TerrainDelta 挖坑 ±8m 限幅与稀疏序列化校验", TestTerrainDeltaClampAndSerialization);
            Run("6. WearNTear 竹木/楠木/青砖/玄铁极限高度与石材禁悬空校验", TestWearNTearMechanics);
            Run("7. 4m 长柱 vs 2×2m 短柱衰减边界实测对比", TestLongVsShortPillarMath);
            Run("8. WearNTear 万级建筑节点解算性能基准测试", TestWearNTearTenThousandNodesPerf);
            Run("9. 轻量化 ZDO 增量存档压缩率与 2 日掉落物清理校验", TestPersistenceAndDropCleanup);
            Run("10. 三槽膳食衰减、0.25s 弹反、安居度与多派系内斗校验", TestSurvivalAndCombatRules);

            Run("11. 背包堆叠、负重与部分拾取", TestBackpackCapacity);
            Run("12. 工作台解锁、等级与制作原子性", TestWorkshop);
            Run("13. 归巢驿修缮、执灯与旧档兼容", TestLodge);
            Run("14. 家仓部分取出、静养和存档恢复", TestStorage);
            Run("15. 驿膳三槽、补吃边界、完整存读档与过期", TestLodgeMeals);
            Run("16. 统一 HitData 抗性倍率、非线性护甲与弹反失衡管线", TestHitDataPipeline);
            Run("17. EnvClock 30分钟昼夜节律与全局风场确定性校验", TestEnvClockCycle);
            Run("18. SpawnPlanner 20m 基础设施抑怪圈与 GlobalKeys 门控", TestSpawnSuppressionAndKeys);
            Run("19. RaidPlanner 偷家袭击进度门控校验", TestRaidGlobalKeysGate);
            Run("20. DungeonGenerator y=5000m 高空地宫拼图无重叠与必刷密室校验", TestSkyDungeonGenerator);
            Run("21. 七域巡荒、六次造访、重载、双路径和终局",TestPilgrimage);
            Run("22. 山神预警、完美化解、失衡与死亡",TestDuel);
            Run("23. 六组种子实地选址与航路校验",TestSurvey);
            Run("24. Unity 模型二进制、八套衣装与九组关节动作",TestModels);

            Console.WriteLine("============================================================");
            Console.WriteLine($"总计：通过 {_passed} 项，失败 {_failed} 项");
            Console.WriteLine("============================================================");
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                test();
                sw.Stop();
                _passed++;
                Console.WriteLine($"[PASS] {name} ({sw.ElapsedMilliseconds} ms)");
            }
            catch (Exception ex)
            {
                sw.Stop();
                _failed++;
                Console.WriteLine($"[FAIL] {name} ({sw.ElapsedMilliseconds} ms)");
                Console.WriteLine($"       原因：{ex.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception(message);
            }
        }

        private static void TestBackpackCapacity()
        {
            var bag = new Backpack(slots: 2, weight: 46);
            Assert(bag.AddUpTo(new ItemAmount(ItemId.Timber, 19)) == 19, "应放入首组松木");
            Assert(bag.AddUpTo(new ItemAmount(ItemId.Stone, 4)) == 2, "应按负重部分拾取青石");
            Assert(bag.AddUpTo(new ItemAmount(ItemId.Bamboo, 1)) == 0, "占满槽位时应保留掉落");
            Assert(bag.AddUpTo(new ItemAmount(ItemId.Timber, 3)) == 1, "满槽背包仍应填充松木堆叠");
            Assert(bag.Weight == 46 && bag.UsedSlots == 2 && bag.Count(ItemId.Timber) == 20, "负重或槽位统计错误");
            Assert(!bag.TryExchange(new[] { new ItemAmount(ItemId.Stone, 4) }), "材料不足仍扣减库存");
            Assert(bag.Count(ItemId.Stone) == 2, "失败后库存变化");
        }

        private static void TestWorkshop()
        {
            var bag = new Backpack(slots: 1, weight: 20);
            WorkshopRecipe boards = Workshop.Recipes[0];
            bag.AddUpTo(new ItemAmount(ItemId.Timber, 3));
            Assert(!boards.TryCraft(bag, 1, false) && !boards.TryCraft(bag, 0, true), "未解锁或无工作台仍可制作");
            Assert(!boards.TryCraft(bag, 1, true), "材料仍占槽时不得吞掉无法入包的成品");
            Assert(bag.Count(ItemId.Timber) == 3 && bag.Count(ItemId.Plank) == 0, "制作失败后库存变化");
            Assert(bag.TryExchange(new[] { new ItemAmount(ItemId.Timber, 1) }), "应能消耗松木");
            Assert(boards.TryCraft(bag, 1, true), "制作应允许复用被清空的材料槽");
            Assert(bag.Count(ItemId.Plank) == 4 && bag.Weight == 4 && bag.UsedSlots == 1, "制作结果不一致");
        }

        private static void TestLodge()
        {
            var generator = new WorldGenerator("ShanHai");
            for (int x = -8; x <= 8; x++)
            for (int z = -22; z <= -14; z++)
                Assert(System.Math.Abs(generator.GetHeight(x, z) - 16f) < .12f, "默认宅地不平整");

            var oldWorld = new WorldSaveState(new WorldMeta());
            EntityData player = oldWorld.CreateEntity("m2.pack", 0, 0, 0);
            player.SetString("m2.kind", "pack");
            var lodge = new JingweiLodge(player);
            var bag = new Backpack();
            bag.AddUpTo(new ItemAmount(ItemId.Bamboo, 12));
            bag.AddUpTo(new ItemAmount(ItemId.Timber, 6));
            bag.AddUpTo(new ItemAmount(ItemId.Stone, 5));
            Assert(lodge.Stage == LodgeStage.Screens && lodge.Deposit(bag, ItemId.Stone) == 0, "旧档初始进度错误");
            Assert(bag.TryExchange(new[] { new ItemAmount(ItemId.Timber, 4) }), "起始材料无法建工作台");
            bag.AddUpTo(new ItemAmount(ItemId.Timber, 6));
            Assert(Workshop.Recipes[0].TryCraft(bag, 1, true), "松木不足以制作格扇");
            Assert(!lodge.TryRepair(bag, true, false) && !lodge.TryRepair(bag, false, true), "在远处或无工作台时完成修缮");
            Assert(lodge.TryRepair(bag, true, true) && lodge.Stage == LodgeStage.Pond, "补窗失败");
            Assert(!lodge.TryRepair(bag, true, true) && bag.Count(ItemId.Stone) == 5, "蓄水失败却消耗青石");
            var loaded = WorldSaveState.LoadFromCompressedBytes(oldWorld.SaveToCompressedBytes());
            lodge = new JingweiLodge(loaded.Entities[player.EntityId]);
            Assert(lodge.Stage == LodgeStage.Pond, "中途读档回退");
            bag.AddUpTo(new ItemAmount(ItemId.Stone, 6));
            Assert(lodge.TryRepair(bag, true, true) && lodge.Stage == LodgeStage.Lamps, "蓄水失败");
            Assert(lodge.TryRepair(bag, true, true) && lodge.Complete, "归巢任务不能完成");
            Assert(!lodge.TryRepair(bag, true, true) && bag.Count(ItemId.Bamboo) == 4 &&
                bag.Count(ItemId.Timber) == 4 && bag.Count(ItemId.Stone) == 3, "重复结算消耗了额外材料");
            Assert(lodge.RestSeconds == 600, "家园安居度未计入静养");
        }

        private static void TestStorage()
        {
            var world = new WorldSaveState(new WorldMeta());
            EntityData player = world.CreateEntity("m2.pack", 0, 0, 0);
            player.SetInt("lodge.stage", (int)LodgeStage.Home);
            var lodge = new JingweiLodge(player);
            var pack = new Backpack();
            pack.AddUpTo(new ItemAmount(ItemId.Stone, 25));
            Assert(lodge.Deposit(pack, ItemId.Stone) == 20 && pack.Count(ItemId.Stone) == 5, "入仓应只转移一叠");
            lodge.Rest();
            lodge.Tick(12);
            lodge.WriteTime();
            var saved = WorldSaveState.LoadFromCompressedBytes(world.SaveToCompressedBytes());
            lodge = new JingweiLodge(saved.Entities[player.EntityId]);
            Assert(lodge.Complete && lodge.RestSeconds == 588 && lodge.Stored(ItemId.Stone) == 20, "家仓或静养时间丢失");
            var small = new Backpack(1, 7);
            Assert(lodge.Withdraw(small, ItemId.Stone) == 2 && lodge.Withdraw(small, ItemId.Stone) == 0, "超出负重");
            Assert(lodge.Stored(ItemId.Stone) == 18 && small.Weight == 6, "部分取出后数量不守恒");
            lodge.Tick(590);
            Assert(lodge.RestSeconds == 0, "剩余静养时间为负数");
        }

        private static void TestPilgrimage()
        {
            for(int ending=1;ending<=2;ending++)
            {
                var world=new WorldSaveState(new WorldMeta());
                var record=world.CreateEntity("m2.pack",0,0,0);
                var route=new Pilgrimage(record);
                var bag=new Backpack();
                void Reload()
                {
                    route.Write(record);
                    world=WorldSaveState.LoadFromCompressedBytes(world.SaveToCompressedBytes());
                    record=world.Entities[record.EntityId];
                    route=new Pilgrimage(record);
                }
                Assert(!route.Created && route.Outfit==1 && !route.Dress(false,3) && route.Dress(true,0),"旧档或衣装解锁错误");
                for (int i=0;i<7;i++)
                {
                    Assert(route.Index==i && route.Seals==i && route.Female && !route.Summon(),"进度越级");
                    Assert(route.ReadGlyph() && !route.ReadGlyph(),"重复读符");
                    if(i<6)
                    {
                        for(int j=0;j<route.Land.Required;j++)
                        {
                            Assert(!route.Summon() && route.Collect(j) && !route.Collect(j),"重复祭品或提前献祭");
                            Reload();
                        }
                    }
                    if(i<6) Assert(route.Herbs>0 && route.UseHerb(),"缺失可用的灵草");
                    Assert(route.Craft() && !route.Craft() && route.Gear==i+1,"装备重复锻造");
                    Assert(route.Summon() && !route.Summon(),"召唤重复");
                    Reload();
                    bool harmony=(ending+i)%2==0;
                    Assert(!route.Resolve(true,2,false) && !route.Resolve(false,0,false),"跳过对决");
                    Assert(route.Resolve(harmony,3,!harmony) && route.Forgiven(i)==harmony,"结算失败");
                    if (i==6) break;
                    Assert(!route.Inlay(i+1) && route.Inlay(i) && !route.Inlay(i),"信物重复");
                    Reload();
                    if(!route.CanSail)
                    {
                        Assert(!route.BuildBoat(bag,true) && !route.SetSail(),"材料不足造舟");
                        foreach (ItemAmount cost in Pilgrimage.BoatCost(route.NeededShip)) bag.AddUpTo(cost);
                        Assert(!route.BuildBoat(bag,false) && route.BuildBoat(bag,true),"造舟条件");
                    }
                    Assert(!route.PassBuoy(0) && route.SetSail() && !route.SetSail(),"重复出海");
                    Assert(!route.PassBuoy(1) && route.PassBuoy(0),"跳过航标");
                    route.TurnBack();
                    Assert(route.Buoys==0 && !route.AtSea && route.SetSail(),"折返重航");
                    for (int j=0;j<3;j++)
                    {
                        Reload();
                        Assert(route.AtSea && route.Buoys==j && route.PassBuoy(j) && !route.PassBuoy(j),"海路重载");
                    }
                    Assert(!route.AtSea && route.Buoys==0 && route.Index==i+1,"抵岸后航程未清空");
                    Reload();
                }
                Assert(route.Decide(ending) && !route.Decide(3-ending),"结局重复");
                Reload();
                Assert(route.Ending==ending && route.Step==JourneyStep.Finished && route.Dress(false,3),"终章存档");
                bag.UnlockCarryingBonus(); bag.UnlockCarryingBonus();
                Assert(bag.WeightLimit==130,"重复加成");
            }
        }

        private static void TestDuel()
        {
            for(int i=0;i<7;i++)
            {
                var duel=new MountainDuel(i);
                float hp=25, stamina=75;
                for(int j=0;j<3;j++)
                {
                    Assert(duel.Tick(duel.Remaining),"蓄势结束应命中");
                    float d=duel.InsideSafe ? 5 : 1;
                    Assert(duel.Resolve(d,true,.25f,false,false,ref hp,ref stamina)==Impact.Parried,"完美化解失败");
                    Assert(duel.Resolve(d,true,.25f,false,false,ref hp,ref stamina)==Impact.Miss,"重复命中");
                }
                Assert(hp==25 && stamina==75 && duel.Parries==3 && duel.Strike(1)==24,"反震加成");
                duel.Tick(4);
                Assert(duel.Resolve(duel.InsideSafe?1:6,false,0,false,false,ref hp,ref stamina)==Impact.Miss,"安全区判错");
                duel.Tick(4);
                hp=1;
                Assert(duel.Resolve(duel.InsideSafe?6:1,false,0,false,false,ref hp,ref stamina)==Impact.Fallen,"力竭判定");
                while(duel.Life>0) duel.Strike(3);
                Assert(!duel.Tick(5),"已败山神反击");
            }
        }

        private static void TestSurvey()
        {
            foreach(string seed in new[]{"ShanHai","荒墟","昆仑","test","东海","行者"})
            {
                var world=new WorldGenerator(seed);
                for(int i=0;i<7;i++)
                {
                    var site=SurveyRoute.Find(world,i);
                    float y=world.GetHeightAndBiome(site.X,site.Z,out var biome);
                    if(seed=="ShanHai")Console.WriteLine($"       {i+1} {biome}  ({site.X:F1},{site.Z:F1}) {y:F1}m");
                    Assert(biome==Pilgrimage.Lands[i].Biome && (i==6 ? y<-1 : y>1),$"{seed} {i} 祭坛地貌不符");
                }
            }
        }


        private static void TestModels()
        {
            using var reader=new System.IO.BinaryReader(System.IO.File.OpenRead(
                System.IO.Path.Combine(AppContext.BaseDirectory,"Travellers.bytes")));
            Assert(reader.ReadInt32()==0x485831,"模型版本");
            int count=reader.ReadInt32();
            var models=new Dictionary<string,HashSet<string>>();
            void FloatArray(int n)
            {
                for(int i=0;i<n;i++) Assert(float.IsFinite(reader.ReadSingle()),"非有限数值");
            }
            for(int i=0;i<count;i++)
            {
                string name=reader.ReadString();
                var joints=new HashSet<string>();
                models.Add(name,joints);
                int parts=reader.ReadInt32();
                for(int j=0;j<parts;j++)
                {
                    string joint=reader.ReadString();
                    string parent=reader.ReadString();
                    Assert(j==0?parent=="":joints.Contains(parent),"父关节未就绪");
                    Assert(joints.Add(joint),"重名关节");
                    FloatArray(3);
                    int faces=reader.ReadInt32();
                    Assert(faces>=0 && faces*3<65535,"网格超出 16 位索引");
                    for(int f=0;f<faces;f++)
                    {
                        reader.ReadByte(); reader.ReadByte(); reader.ReadByte();
                        FloatArray(9);
                    }
                }
            }
            for(int i=0;i<11;i++)
            {
                var joints=models["Beast"+i];
                Assert(joints.Contains("head"),"神兽无头");
                if(joints.Contains("armL"))
                    Assert(joints.IsSupersetOf(new[]{"armR","hipL","hipR"}),"巡游动作缺失关节");
            }
            Assert(models.ContainsKey("Seal") && models.ContainsKey("Shrine"),"缺少祭场模型");
            for(int i=0;i<7;i++) Assert(models.ContainsKey("Offering"+i),"祭品缺失");
            for(int i=1;i<=3;i++) Assert(models.ContainsKey("Ship"+i),"舟具缺失");
            int clips=reader.ReadInt32();
            var names=new HashSet<string>();
            for(int i=0;i<clips;i++)
            {
                Assert(names.Add(reader.ReadString()) && reader.ReadSingle()>0,"动作重名或无时长");
                int bones=reader.ReadInt32(), frames=reader.ReadInt32();
                Assert(frames>1 && bones>0,"关键帧缺失");
                var keys=new HashSet<string>();
                for(int j=0;j<bones;j++) keys.Add(reader.ReadString());
                foreach(string body in new[]{"M","F"})
                    for(int k=0;k<4;k++) Assert(models[body+k].IsSupersetOf(keys),"换装后缺少动作关节");
                FloatArray(frames*(1+bones*3));
            }
            Assert(names.SetEquals(new[]{"Idle","Walk","Run","Guard","Gather","Strike","Salute","Jump","Hit"}),"动作库不全");
            Assert(reader.BaseStream.Position==reader.BaseStream.Length,"资源尾部错位");
        }


        private static void TestLodgeMeals()
        {
            var world = new WorldSaveState(new WorldMeta());
            var record = world.CreateEntity("m2.pack",0,0,0);
            var meals = new LodgeMeals(record);
            Assert(meals.MaxHealth == 25 && meals.MaxStamina == 75, "旧档初始膳食应为空");
            Assert(!meals.TryServe(0,false) && !meals.TryServe(-1,true) && !meals.TryServe(3,true), "错误地点或菜号");
            for (int i=0; i<3; i++) Assert(meals.TryServe(i,true), "无法装满膳食槽");
            Assert(meals.MaxHealth == 83 && meals.MaxStamina == 133,"三槽加成出错");
            meals.Tick(300);
            Assert(!meals.TryServe(1,true), "正好半程时不能补吃");
            meals.Tick(1);
            Assert(meals.TryServe(1,true) && meals.Remaining(1)==600,"过半可补茶");
            meals.Write(record);
            var restored = WorldSaveState.LoadFromCompressedBytes(world.SaveToCompressedBytes()).Entities[record.EntityId];
            var loaded = new LodgeMeals(restored);
            Assert(loaded.MaxHealth==meals.MaxHealth && loaded.MaxStamina==meals.MaxStamina &&
                loaded.Remaining(0)==599 && loaded.Remaining(2)==419,"读档后膳食刷新或丢失");
            loaded.Tick(600);
            loaded.Write(restored);
            loaded = new LodgeMeals(restored);
            Assert(loaded.MaxStamina==75 && loaded.MaxHealth==25, "过期膳食不应复活");
        }

        private static void TestWorldDeterminism()
        {
            var g1 = new WorldGenerator("ShanHai2026");
            var g2 = new WorldGenerator("ShanHai2026");
            var g3 = new WorldGenerator("KunLun2026");

            for (int i = -5; i <= 5; i++)
            {
                float x = i * 733.5f;
                float z = -i * 612.25f;
                float h1 = g1.GetHeightAndBiome(x, z, out BiomeType b1);
                float h2 = g2.GetHeightAndBiome(x, z, out BiomeType b2);
                Assert(System.Math.Abs(h1 - h2) < 1e-6f && b1 == b2, "相同种子在不同实例上结果不一致！");
            }

            Assert(g1.Seed != g3.Seed, "不同种子产生了相同哈希！");
            Assert(g1.Locations.Count == g2.Locations.Count && g1.Locations.Count > 50,
                $"预期生成大量确定性 Location，实际为 {g1.Locations.Count}");
        }

        private static void TestBiomesAndEdgeDrop()
        {
            var gen = new WorldGenerator("ShanHai");

            // 原点必须为陆地且为桃源翠野
            float h0 = gen.GetHeightAndBiome(0f, 0f, out BiomeType b0);
            Assert(b0 == BiomeType.TaoYuan && h0 > 10f, $"原点应为安全的桃源翠野高地，实际 biome={b0}, h={h0}");

            // 世界尽头 10500m 处应跌入深渊
            float edgeH = gen.GetHeight(10500f, 0f);
            Assert(edgeH <= -150f, $"边缘归墟瀑布高度异常：{edgeH}");

            // 全图抽样应覆盖全部 6+1 种中国风生态
            var seen = new HashSet<BiomeType>();
            for (int x = -9200; x <= 9200; x += 200)
            {
                for (int z = -9200; z <= 9200; z += 200)
                {
                    if (x * x + z * z > 9400f * 9400f) continue;
                    seen.Add(gen.GetBiome(x, z));
                }
            }

            Console.WriteLine($"       全图覆盖生态数：{seen.Count}/7 ({string.Join(", ", seen)})");
            Assert(seen.Count == 7, $"未完整覆盖全部 7 种生态，当前仅覆盖 {seen.Count} 种");
        }

        private static void TestLocationsPlacement()
        {
            var gen = new WorldGenerator("ShanHai");
            var usedZones = new HashSet<ZoneCoord>();
            bool hasOriginAltar = false;
            int bossCount = 0;

            foreach (var loc in gen.Locations)
            {
                Assert(usedZones.Add(loc.Zone), $"同一 64m 区块 {loc.Zone} 重复放置了多个 Location！");
                if (loc.Type == LocationType.JianMuAltar) hasOriginAltar = true;
                if (loc.Type >= LocationType.BossAltar_T1 && loc.Type <= LocationType.BossAltar_T6) bossCount++;
            }

            Console.WriteLine($"       共放置 {gen.Locations.Count} 处大型兴趣点（含 {bossCount} 座妖王祭坛、{gen.Rivers.Count} 条河道段）");
            Assert(hasOriginAltar, "缺少原点建木祭坛！");
            Assert(bossCount >= 10, $"妖王祭坛数量过少：{bossCount}");
        }

        private static void TestHeightmapSeamlessAndPerf()
        {
            var gen = new WorldGenerator("ShanHai");
            var hmA = new HeightmapData(new ZoneCoord(0, 0));
            var hmB = new HeightmapData(new ZoneCoord(1, 0));

            var sw = Stopwatch.StartNew();
            hmA.Build(gen, null);
            hmB.Build(gen, null);
            sw.Stop();

            // 校验区块 (0,0) 右边界 (vx=64) 与区块 (1,0) 左边界 (vx=0) 的 65 个顶点高度 100% 精确重合
            for (int vz = 0; vz < TerrainDelta.VertsPerSide; vz++)
            {
                float hA = hmA.FinalHeights[TerrainDelta.ToIndex(64, vz)];
                float hB = hmB.FinalHeights[TerrainDelta.ToIndex(0, vz)];
                Assert(System.Math.Abs(hA - hB) < 1e-5f, $"相邻 64m 区块在 vz={vz} 出现裂缝：{hA} vs {hB}");
            }

            // 性能基准：连续构建 25 个活跃区块（5×5 活跃圈）
            var sw25 = Stopwatch.StartNew();
            for (int x = -2; x <= 2; x++)
            {
                for (int z = -2; z <= 2; z++)
                {
                    var hm = new HeightmapData(new ZoneCoord(x, z));
                    hm.Build(gen, null);
                }
            }
            sw25.Stop();
            Console.WriteLine($"       构建整套 5×5（25 个 64m 区块 = 105,625 顶点）仅耗时：{sw25.ElapsedMilliseconds} ms");
            Assert(sw25.ElapsedMilliseconds < 2000, $"25 区块构建过慢：{sw25.ElapsedMilliseconds} ms");
        }

        private static void TestTerrainDeltaClampAndSerialization()
        {
            var delta = new TerrainDelta(new ZoneCoord(2, -3));
            // 故意连续挖深 20 次企图突破 -8m 限制
            for (int i = 0; i < 20; i++)
            {
                delta.ApplyRaiseOrLower(32f, 32f, 4f, -2.5f);
            }
            float centerDelta = delta.GetHeightDelta(32, 32);
            Assert(System.Math.Abs(centerDelta - (-8.0f)) < 1e-4f, $"±8m 硬限幅未生效，实际为 {centerDelta}");

            delta.ApplyPaint(10f, 10f, 3f, TerrainDelta.PaintType.StonePaved);
            Assert(delta.GetPaint(10, 10) == TerrainDelta.PaintType.StonePaved, "青石板涂色未生效");

            using var ms = new System.IO.MemoryStream();
            using (var bw = new System.IO.BinaryWriter(ms, System.Text.Encoding.UTF8, true))
            {
                delta.Serialize(bw);
            }
            long rawBytes = ms.Length;
            ms.Position = 0;
            TerrainDelta restored;
            using (var br = new System.IO.BinaryReader(ms))
            {
                restored = TerrainDelta.Deserialize(br);
            }

            Assert(System.Math.Abs(restored.GetHeightDelta(32, 32) - (-8.0f)) < 0.002f, "反序列化高度精度丢失");
            Assert(restored.GetPaint(10, 10) == TerrainDelta.PaintType.StonePaved, "反序列化涂色丢失");
            Console.WriteLine($"       局部挖坑+铺石板稀疏序列化仅占：{rawBytes} 字节");
        }

        private static void TestWearNTearMechanics()
        {
            // 测试 1：竹木垂直柱子（每节 2m）极限高度应落在约 14~18m
            int woodMaxHeight = MeasureTowerHeight(BuildingMaterial.BambooWood, 2.0f, 20);
            int ironMaxHeight = MeasureTowerHeight(BuildingMaterial.IronCoreWood, 2.0f, 40);
            Console.WriteLine($"       2m 阶梯测得极限高度：竹木={woodMaxHeight}m，玄铁榫卯暗骨={ironMaxHeight}m");
            Assert(woodMaxHeight >= 14 && woodMaxHeight <= 18, $"竹木极限高度偏离预期：{woodMaxHeight}m");
            Assert(ironMaxHeight >= 46 && ironMaxHeight <= 60, $"玄铁暗骨极限高度偏离预期：{ironMaxHeight}m");

            // 测试 2：青砖石材横向悬空必须坍塌（HorizontalLoss = 1.0）
            var stoneNodes = new[]
            {
                new StructuralNode { PieceId = 1, X = 0, Y = 0, Z = 0, Material = BuildingMaterial.GreenStone, IsGrounded = true },
                new StructuralNode { PieceId = 2, X = 1.0f, Y = 0, Z = 0, Material = BuildingMaterial.GreenStone, IsGrounded = false }
            };
            int collapsed = WearNTearSolver.Solve(stoneNodes, new[] { new StructuralEdge(0, 1) });
            Assert(collapsed == 1 && stoneNodes[1].ShouldCollapse, "青砖石材横向悬空 1m 应立即崩塌！");

            // 测试 3：木头搭在接地青砖石基上应重置支撑为接近满格绿色
            var hybridNodes = new[]
            {
                new StructuralNode { PieceId = 1, X = 0, Y = 0, Z = 0, Material = BuildingMaterial.GreenStone, IsGrounded = true },
                new StructuralNode { PieceId = 2, X = 0, Y = 2, Z = 0, Material = BuildingMaterial.GreenStone, IsGrounded = false },
                new StructuralNode { PieceId = 3, X = 0, Y = 4, Z = 0, Material = BuildingMaterial.BambooWood, IsGrounded = false }
            };
            int hybridCollapse = WearNTearSolver.Solve(hybridNodes, new[]
            {
                new StructuralEdge(0, 1),
                new StructuralEdge(1, 2)
            });
            Assert(hybridCollapse == 0, "搭在石基上的竹木不应坍塌");
            Assert(WearNTearSolver.EvaluateColor(in hybridNodes[2]) == StabilityColor.GreenStrong,
                $"搭在石基上的首层竹木应获充裕绿色支撑，实际支撑={hybridNodes[2].Support}");
        }

        private static int MeasureTowerHeight(BuildingMaterial material, float stepMeters, int count)
        {
            var nodes = new StructuralNode[count];
            var edges = new List<StructuralEdge>(count - 1);
            for (int i = 0; i < count; i++)
            {
                nodes[i] = new StructuralNode
                {
                    PieceId = i + 1,
                    X = 0f,
                    Y = i * stepMeters,
                    Z = 0f,
                    Material = material,
                    IsGrounded = (i == 0)
                };
                if (i > 0) edges.Add(new StructuralEdge(i - 1, i));
            }

            WearNTearSolver.Solve(nodes, edges);
            int maxSurvivedY = 0;
            for (int i = 0; i < count; i++)
            {
                if (!nodes[i].ShouldCollapse)
                {
                    maxSurvivedY = (int)System.Math.Round((i + 1) * stepMeters);
                }
            }
            return maxSurvivedY;
        }

        private static void TestLongVsShortPillarMath()
        {
            // 复现《AI开发参考手册》指出的 4m 楠木长柱 vs 两根 2m 楠木短柱的衰减特性
            var n4 = new[]
            {
                new StructuralNode { PieceId = 1, Y = 0f, Material = BuildingMaterial.NanMuLog, IsGrounded = true },
                new StructuralNode { PieceId = 2, Y = 4f, Material = BuildingMaterial.NanMuLog, IsGrounded = false }
            };
            WearNTearSolver.Solve(n4, new[] { new StructuralEdge(0, 1) });

            var n2x2 = new[]
            {
                new StructuralNode { PieceId = 1, Y = 0f, Material = BuildingMaterial.NanMuLog, IsGrounded = true },
                new StructuralNode { PieceId = 2, Y = 2f, Material = BuildingMaterial.NanMuLog, IsGrounded = false },
                new StructuralNode { PieceId = 3, Y = 4f, Material = BuildingMaterial.NanMuLog, IsGrounded = false }
            };
            WearNTearSolver.Solve(n2x2, new[] { new StructuralEdge(0, 1), new StructuralEdge(1, 2) });

            float ratio4m = n4[1].Support / 140f;
            float ratio2x2m = n2x2[2].Support / 140f;
            Console.WriteLine($"       4m 单根剩余支撑比={ratio4m:P1} (损耗 {1 - ratio4m:P1}) vs 2×2m 剩余支撑比={ratio2x2m:P1} (损耗 {1 - ratio2x2m:P1})");
            Assert(ratio2x2m > ratio4m, "验证经典源码现象：2×2m 复合衰减应略优于单根 4m 长跨度衰减");
        }

        private static void TestWearNTearTenThousandNodesPerf()
        {
            // 构建 10,000 个构件组成的巨型中式城寨网格（50×50 地基 × 4 层）
            const int side = 50;
            const int layers = 4;
            const int total = side * side * layers;
            var nodes = new StructuralNode[total];
            var edges = new List<StructuralEdge>(total * 3);

            int Idx(int x, int y, int z) => (y * side + z) * side + x;

            for (int y = 0; y < layers; y++)
            {
                for (int z = 0; z < side; z++)
                {
                    for (int x = 0; x < side; x++)
                    {
                        int id = Idx(x, y, z);
                        nodes[id] = new StructuralNode
                        {
                            PieceId = id,
                            X = x * 2f,
                            Y = y * 2f,
                            Z = z * 2f,
                            Material = y == 0 ? BuildingMaterial.GreenStone : BuildingMaterial.NanMuLog,
                            IsGrounded = (y == 0)
                        };
                        if (y > 0) edges.Add(new StructuralEdge(Idx(x, y - 1, z), id));
                        if (x > 0) edges.Add(new StructuralEdge(Idx(x - 1, y, z), id));
                        if (z > 0) edges.Add(new StructuralEdge(Idx(x, y, z - 1), id));
                    }
                }
            }

            var sw = Stopwatch.StartNew();
            int collapsed = WearNTearSolver.Solve(nodes, edges);
            sw.Stop();

            Console.WriteLine($"       10,000 构件大型城寨全局力学解算耗时：{sw.ElapsedMilliseconds} ms，坍塌数={collapsed}");
            Assert(collapsed == 0, "完整支承城寨不应坍塌");
            Assert(sw.ElapsedMilliseconds < 250, $"万级构件解算超时：{sw.ElapsedMilliseconds} ms");
        }

        private static void TestPersistenceAndDropCleanup()
        {
            var meta = new WorldMeta { WorldName = "测试山海", SeedName = "ShanHai" };
            meta.GlobalKeys.Add("defeated_t1_boss");
            var save = new WorldSaveState(meta);

            // 模拟探索了 60 个区块、建造了 1,000 个建筑件、改造了 2 块地形
            for (int i = 0; i < 60; i++) save.GeneratedZones.Add(new ZoneCoord(i % 10, i / 10));
            for (int i = 0; i < 1000; i++)
            {
                var piece = save.CreateEntity("cn_roof_tile_2m", i * 2f, 12f, (i % 20) * 2f);
                piece.SetFloat("hp", 200f);
            }

            var td = save.GetOrCreateTerrainDelta(new ZoneCoord(0, 0));
            td.ApplyRaiseOrLower(16f, 16f, 5f, -3f);

            // 添加 3 个测试掉落物：领地内、领地外、深水沉底
            save.CreateEntity("drop_wood", 10f, 12f, 10f, isDroppedItem: true);
            save.CreateEntity("drop_stone", 500f, 12f, 500f, isDroppedItem: true);
            save.CreateEntity("drop_ore", 12f, -4.5f, 12f, isDroppedItem: true);

            // 推进 2.1 个游戏日，执行自动清理
            save.Meta.ElapsedWorldSeconds = WorldSaveState.GameDaySeconds * 2.1;
            int cleaned = save.CleanupExpiredDrops(new[] { new BaseProtectionZone(10f, 10f, 25f) });
            Assert(cleaned == 2, $"应清理领地外和深水沉底共 2 个掉落物，保留领地内 1 个，实际清理={cleaned}");

            byte[] bytes = save.SaveToCompressedBytes();
            var loaded = WorldSaveState.LoadFromCompressedBytes(bytes);

            Assert(loaded.Meta.SeedName == "ShanHai", "读取种子不匹配");
            Assert(loaded.Entities.Count == 1001, $"读取实体总数应为 1001，实际={loaded.Entities.Count}");
            Assert(loaded.TerrainDeltas.Count == 1, "地形增量数量不匹配");
            Console.WriteLine($"       60 区块 + 1,001 实体 + 地形改造 GZip 压缩存档仅占：{bytes.Length / 1024.0:F1} KB");
        }

        private static void TestSurvivalAndCombatRules()
        {
            // 三槽膳食测试
            var food = new FoodStatusManager();
            var braisedPork = new FoodRecipe("pork", "红烧野猪肉", FoodCategory.HealthFocused, 50f, 15f, 2f, 1200f);
            var bambooTea = new FoodRecipe("tea", "翠竹清茶", FoodCategory.StaminaFocused, 15f, 55f, 1f, 1200f);
            Assert(food.TryEat(braisedPork), "吃第一份肉失败");
            Assert(!food.TryEat(braisedPork), "满时段不应重复吃同一道菜");
            Assert(food.TryEat(bambooTea), "吃第二份茶饮失败");
            Assert(food.ComputeMaxHealth() > 85f && food.ComputeMaxStamina() > 140f, "膳食上限增益异常");

            // 时间衰减后依然保有基础下限，绝不饿死
            food.Tick(1300f);
            Assert(System.Math.Abs(food.ComputeMaxHealth() - FoodStatusManager.BaseMaxHealth) < 1e-4f, "过期后应回到基础血量下限");

            // 0.25s 精准弹反测试（75 格挡 × 1.5 倍率 = 112.5）
            CombatRules.ResolveBlockOrParry(100f, 75f, 1.5f, 0.18f, out float dmg, out bool parried, out float stam);
            Assert(parried && dmg == 0f && stam == 0f, "0.18s 内 100 伤害应触发精准弹反且零伤零耗耐");

            // 超出窗口则走普通格挡，溢出 25 伤害
            CombatRules.ResolveBlockOrParry(100f, 75f, 1.5f, 0.35f, out float dmg2, out bool parried2, out _);
            Assert(!parried2 && System.Math.Abs(dmg2 - 25f) < 1e-4f, "超时窗口应按普通格挡溢出 25 伤害");

            // 安居度 15 => 22 分钟静养 Buff
            Assert(System.Math.Abs(CombatRules.ComputeRestedDurationSeconds(15) - 22f * 60f) < 1e-4f, "安居静养时长公式错误");

            // 多派系内斗关系矩阵
            Assert(FactionMatrix.IsHostile(WorldFaction.ForestSpirits, WorldFaction.TombUndead), "山精与古冢尸傀应自发敌对内斗");
            Assert(!FactionMatrix.IsHostile(WorldFaction.WildlifePeaceful, WorldFaction.Player), "温顺野鹿不应主动敌对玩家");
        }

        private static void TestHitDataPipeline()
        {
            // 1. 验证 Valheim 经典非线性护甲公式
            // Armor(10) < 50/2 => 50 - 10 = 40
            float lowArmor = HitResolver.ApplyArmor(50f, 10f);
            Assert(System.Math.Abs(lowArmor - 40f) < 1e-4f, $"低甲线性减伤错误：{lowArmor}");

            // Armor(50) >= 50/2 => (50 / 200) * 50 = 12.5
            float highArmor = HitResolver.ApplyArmor(50f, 50f);
            Assert(System.Math.Abs(highArmor - 12.5f) < 1e-4f, $"高甲非线性减伤错误：{highArmor}");
            Assert(HitResolver.ApplyArmor(10f, 999f) > 0f, "超高护甲也不应绝对 0 伤");

            // 2. 验证抗性与失衡 2x 易伤 + 0.25s 精准弹反
            var hit = new HitData
            {
                Damage = new DamageTypes { Blunt = 20f, Spirit = 10f, Poison = 50f },
                AttackerFaction = WorldFaction.Player,
                StaggerMultiplier = 1f
            };
            var undeadRes = new DamageResistances
            {
                Blunt = DamageModifier.Weak,     // 20 * 1.5 = 30
                Spirit = DamageModifier.VeryWeak,// 10 * 2.0 = 20
                Poison = DamageModifier.Immune   // 50 * 0 = 0  => 共 50
            };

            var normalHit = HitResolver.ResolveCombatHit(hit, undeadRes, 10f, 80f, false, false, 0f, 1f, 0f);
            Assert(System.Math.Abs(normalHit.RawAfterResistance - 50f) < 1e-4f, $"抗性汇总错误：{normalHit.RawAfterResistance}");
            Assert(System.Math.Abs(normalHit.FinalHealthLoss - 40f) < 1e-4f, $"护甲后血量损失错误：{normalHit.FinalHealthLoss}");
            Assert(normalHit.TargetStaggered, "40 伤害达到 80 血量的 50% (>40%) 应触发失衡");

            var staggeredHit = HitResolver.ResolveCombatHit(hit, undeadRes, 10f, 80f, true, false, 0f, 1f, 0f);
            Assert(System.Math.Abs(staggeredHit.RawAfterResistance - 100f) < 1e-4f, "失衡态应承受 2x 伤害");

            var parryHit = HitResolver.ResolveCombatHit(hit, undeadRes, 10f, 80f, false, true, 40f, 1.5f, 0.15f);
            Assert(parryHit.Parried && parryHit.AttackerStaggered && parryHit.FinalHealthLoss == 0f && parryHit.StaminaCost == 0f,
                "0.15s 内 50 伤害 <= 60 弹反力应触发完美弹反并反震攻击者失衡");
        }

        private static void TestEnvClockCycle()
        {
            var morning = EnvClock.Evaluate(300, 12345);  // 第 5 分钟（白昼）
            var noon = EnvClock.Evaluate(630, 12345);     // 第 10.5 分钟（正午）
            var night = EnvClock.Evaluate(1500, 12345);   // 第 25 分钟（黑夜）
            var day2 = EnvClock.Evaluate(1850, 12345);    // 第 2 天

            Assert(!morning.IsNight && !noon.IsNight && night.IsNight, "21分白昼/9分黑夜划分错误");
            Assert(noon.SunElevationDeg > morning.SunElevationDeg && noon.SunElevationDeg > 55f, "正午太阳高度角异常");
            Assert(night.SunElevationDeg < 0f && day2.DayNumber == 2, "夜间太阳角或天数递增异常");
            float windLen = (float)System.Math.Sqrt(noon.WindDirX * noon.WindDirX + noon.WindDirZ * noon.WindDirZ);
            Assert(System.Math.Abs(windLen - 1f) < 1e-4f && noon.WindStrength >= 0.1f, "风向矢量未归一化");
        }

        private static void TestSpawnSuppressionAndKeys()
        {
            var gen = new WorldGenerator("ShanHai");
            var suppression = new[] { new SpawnSuppressionZone(0f, -18f, 20f) };
            Assert(SpawnPlanner.IsSuppressed(5f, -15f, suppression), "归巢驿 20m 内必须被抑怪保护");
            Assert(!SpawnPlanner.IsSuppressed(35f, -18f, suppression), "20m 保护圈外不应被抑制");

            var nightSpiritRule = new SpawnRule
            {
                CreatureId = "forest_spirit",
                DisplayName = "幽林山精",
                Biome = BiomeType.TaoYuan,
                SpawnDay = false,
                SpawnNight = true,
                RequiredGlobalKey = "defeated_t1_boss"
            };
            var keys = new HashSet<string>();
            Assert(!SpawnPlanner.CanSpawnRuleApply(nightSpiritRule, BiomeType.TaoYuan, 16f, true, keys), "未斩 T1 妖王前不应满足进度刷怪");
            keys.Add("defeated_t1_boss");
            Assert(!SpawnPlanner.CanSpawnRuleApply(nightSpiritRule, BiomeType.TaoYuan, 16f, false, keys), "夜间专属怪白天不应刷出");
            Assert(SpawnPlanner.CanSpawnRuleApply(nightSpiritRule, BiomeType.TaoYuan, 16f, true, keys), "夜间且具备 GlobalKey 应允许刷出");

            bool found = SpawnPlanner.TryFindSpawnPoint(gen, nightSpiritRule, 0f, -18f, true, keys, suppression, new Random(42),
                out float sx, out float sy, out float sz);
            Assert(found && !SpawnPlanner.IsSuppressed(sx, sz, suppression) && sy >= 1.5f, "应在 20m 抑怪圈外找到合法陆地刷怪点");
        }

        private static void TestRaidGlobalKeysGate()
        {
            var raids = new[]
            {
                new RaidEventDefinition { Id = "raid_t1", WarningBanner = "林深起妖风", RequiredGlobalKey = "", ForbiddenGlobalKey = "defeated_t1_boss", AllowedBiome = BiomeType.TaoYuan },
                new RaidEventDefinition { Id = "raid_t2", WarningBanner = "古冢阴气动", RequiredGlobalKey = "defeated_t1_boss", AllowedBiome = BiomeType.TaoYuan }
            };

            var keys = new HashSet<string>();
            var beforeBoss = RaidPlanner.GetEligibleRaids(raids, BiomeType.TaoYuan, keys);
            Assert(beforeBoss.Count == 1 && beforeBoss[0].Id == "raid_t1", "新手期仅允许触发 T1 袭击");

            keys.Add("defeated_t1_boss");
            var afterBoss = RaidPlanner.GetEligibleRaids(raids, BiomeType.TaoYuan, keys);
            Assert(afterBoss.Count == 1 && afterBoss[0].Id == "raid_t2", "斩杀 T1 妖王后应切换为 T2 袭击");
        }

        private static void TestSkyDungeonGenerator()
        {
            var theme = DungeonGenerator.CreateBronzeTombTheme();
            var layout = DungeonGenerator.Generate(2026, 850f, -640f, theme, minRooms: 8, maxRooms: 16);

            Assert(layout != null && layout.Rooms.Count >= 8, $"高空地宫房间数不足：{layout?.Rooms.Count}");
            Assert(System.Math.Abs(layout.EntranceWorldY - DungeonGenerator.SkyDungeonAltitudeY) < 1e-4f, "地宫应建于 y=5000m 高空");

            bool hasObjective = false;
            for (int i = 0; i < layout.Rooms.Count; i++)
            {
                var a = layout.Rooms[i];
                if (a.IsObjectiveRoom) hasObjective = true;
                for (int j = i + 1; j < layout.Rooms.Count; j++)
                {
                    var b = layout.Rooms[j];
                    float dx = System.Math.Abs(a.CenterX - b.CenterX);
                    float dz = System.Math.Abs(a.CenterZ - b.CenterZ);
                    bool overlap = dx < (a.HalfX + b.HalfX - 0.21f) && dz < (a.HalfZ + b.HalfZ - 0.21f);
                    Assert(!overlap, $"地宫房间 {i}({a.TemplateId}) 与 {j}({b.TemplateId}) 发生穿模重叠！");
                }
            }

            Assert(hasObjective, "高空地宫未满足必刷核心秘宝房约束！");
            Console.WriteLine($"       青铜古冢高空拼图（y={layout.EntranceWorldY}m）生成 {layout.Rooms.Count} 间零穿模房间，含核心秘宝房");
        }
    }
}
