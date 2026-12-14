using System.IO;
using ShanHai.Core.Gameplay;
using ShanHai.Core.Persistence;
using ShanHai.Core.World;
using UnityEngine;
using UnityEngine.Scripting;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 《山海遗梦》一键空场景可玩原型启动器（兼容 Unity 2022.3 Built-in 与 Unity 6）。
    /// 操作说明：
    /// - WASD 移动，Shift 疾跑，Space 跳跃，按住鼠标右键旋转视角
    /// - 鼠标左键：对准竹木砍树（触发多米诺倒树） / 对准地面开山镐挖坑 (-1.5m)
    /// - E 键（或鼠标中键）：锄头垫高地面 (+1.5m)
    /// - F 键：铺设青石板运矿道
    /// - Ctrl + S：即时保存 GZip 压缩增量存档到本地
    /// </summary>
    public sealed class BootstrapDemoScene : MonoBehaviour
    {
        [Header("世界种子配置")]
        public string WorldSeed = "ShanHai";

        private WorldGenerator _generator;
        private WorldSaveState _saveState;
        private ZoneManager _zoneManager;
        private Transform _player;
        private CharacterController _controller;
        private Camera _mainCam;
        private ShanHaiAtmosphere _atmosphere;
        private Light _sun;
        private SurvivalDemo _survival;
        private CombatActor _playerActor;
        private WildSpawner _wildSpawner;
        private Transform _oceanTransform;
        private const float OceanSnapStep = 6f;

        private float _yaw;
        private float _pitch = 7.5f;
        private float _verticalVelocity;
        private float _cameraDistance = 4.85f;
        private float _zoom = 4.85f;

        private void Start()
        {
            // 时间片是增量回收的预算，实际耗时仍由平台和帧余量决定。
            if (GarbageCollector.isIncremental)
                GarbageCollector.incrementalTimeSliceNanoseconds = 3_000_000UL;

            // 1. 初始化纯数学 20km 世界生成器与增量存档状态
            _generator = new WorldGenerator(WorldSeed);
            string savePath = GetSaveFilePath();
            if (File.Exists(savePath))
            {
                _saveState = WorldSaveState.LoadFromCompressedBytes(File.ReadAllBytes(savePath));
            }
            else
            {
                _saveState = new WorldSaveState(new WorldMeta { WorldName = "山海初境", SeedName = WorldSeed });
            }

            // 2. 配置青绿山水大气雾效与动态主光源
            SetupAtmosphereAndLighting();

            // 3. 动态创建 Lo-Fi HD 国风材质（原生适配 Built-in 管线，零粉红兜底）并绑定无缝地表纹理与法线图
            Material terrainMat = CreateMaterialOrFallback("ShanHai/ChinaLoFiTerrain", new Color(0.42f, 0.58f, 0.36f));
            BindTerrainTextures(terrainMat);
            Material bambooMat = CreateMaterialOrFallback("ShanHai/ChinaLoFiProp", new Color(0.24f, 0.48f, 0.22f));
            if (bambooMat.HasProperty("_WindStrength")) bambooMat.SetFloat("_WindStrength", 0.22f);
            Material rockMat = CreateMaterialOrFallback("ShanHai/ChinaLoFiProp", new Color(0.45f, 0.47f, 0.50f));

            CreateOcean();

            // 5. 创建测试玩家（出生在世界原点建木祭坛南侧，正对天际建木）
            float spawnY = _generator.GetHeight(0f, -10f) + 1.4f;
            CreatePlayer(new Vector3(0f, spawnY, -10f));

            // 6. 构建 20km 低模远景山海大地形
            var distantGo = new GameObject("DistantTerrain_20km");
            distantGo.AddComponent<DistantTerrainMesh>().Build(_generator, terrainMat);

            _survival = new GameObject("荒墟").AddComponent<SurvivalDemo>();
            _survival.transform.SetParent(transform, false);
            _survival.Initialize(_saveState, _player, _mainCam, _generator, SaveGame);
            _yaw = _player.eulerAngles.y - 7f;
            _atmosphere = _mainCam.gameObject.AddComponent<ShanHaiAtmosphere>();
            _atmosphere.Initialize(_sun);

            // 7. 启动 64m 区块多线程流式加载器（首帧同步生成脚下区块防掉穿）
            var zmGo = new GameObject("ZoneManager");
            _zoneManager = zmGo.AddComponent<ZoneManager>();
            _zoneManager.BambooPropMaterial = bambooMat;
            _zoneManager.RockPropMaterial = rockMat;
            _zoneManager.DecorateTree = _survival.DecorateTree;
            _zoneManager.DecorateRock = _survival.DecorateRock;
            _zoneManager.KeepClearOfGrass = _survival.KeepClearOfGrass;
            _zoneManager.Initialize(_generator, _saveState, _player, terrainMat);

            _survival.Warp = Warp;
            _zoneManager.OnHarvest = _survival.Drop;
            _zoneManager.OnGroundChanged = _survival.RefreshGround;

            // 8. 接入统一 HitData 战斗角色底盘与 20m 抑怪生态刷怪器（SpawnSystem）
            _playerActor = _player.GetComponent<CombatActor>();
            _playerActor.DisplayName = "巡荒者";
            _playerActor.Faction = WorldFaction.Player;
            _playerActor.MaxHealth = _survival.MaxHealth;
            _playerActor.Armor = 12f;
            _playerActor.BlockPower = 30f;
            _playerActor.ParryMultiplier = 1.5f;
            _playerActor.OnHitReceived += (res, attacker) =>
            {
                if (res.FinalHealthLoss > 0f)
                {
                    _survival.Wound();
                    ImpactVfx.SpawnHitSparks(_player.position + Vector3.up * 1.1f, -_player.forward, isCrit: false);
                }
                if (res.Parried)
                {
                    ImpactVfx.SpawnParryRing(_player.position);
                    _survival.Notify($"完美弹反！震晕{attacker?.DisplayName ?? "敌方"}（2倍易伤）");
                }
                else if (res.FinalHealthLoss > 0f) _survival.Notify($"受创 -{res.FinalHealthLoss:F0} 气血（剩余 {_playerActor.Health:F0}/{_playerActor.MaxHealth:F0}）");
            };
            _playerActor.OnDied += _ =>
            {
                _playerActor.ReviveFull();
                _survival.Retreat();
                _survival.Notify("重伤退回归巢驿，气血已复原");
            };

            var spawnerGo = new GameObject("WildSpawner");
            spawnerGo.transform.SetParent(transform, false);
            _wildSpawner = spawnerGo.AddComponent<WildSpawner>();
            _wildSpawner.Expedition = _survival;
            _wildSpawner.Initialize(_generator, _saveState, _player, _playerActor, _survival.Drop, _survival.Notify);
        }

        private void Warp(Vector3 destination, float yaw)
        {
            _controller.enabled = false;
            _verticalVelocity = 0;
            _player.position = destination;
            _yaw = yaw;
            _pitch = 8;
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                _zoneManager.BuildZoneImmediately(WorldGenerator.WorldToZone(destination.x+x*7, destination.z+z*7));
            _zoneManager.ForceRefreshAroundPlayer();
            Physics.SyncTransforms();
            _controller.enabled = true;
        }

        private void Update()
        {
            if (_player == null || _controller == null) return;

            UpdateMovementAndCamera();
            if (!_survival.HandleInput()) UpdateInteractions();

            if (SaveShortcut())
            {
                _survival.Notify("已保存山海行迹");
                SaveGame();
            }
        }

        private static bool SaveShortcut() => Input.GetKeyDown(KeyCode.S) &&
            (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
             Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand));

        private void SaveGame()
        {
            _survival.WritePack();
            string path = GetSaveFilePath();
            string temp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(temp, _saveState.SaveToCompressedBytes());
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
            }
            catch (System.Exception error) when (error is IOException || error is System.UnauthorizedAccessException)
            {
                Debug.LogException(error);
                _survival.Notify("存档写入失败，请检查目录后按 Ctrl + S 重试");
            }
        }

        private void UpdateMovementAndCamera()
        {
            bool menu = _survival.MenuOpen;
            if (!menu && Input.GetMouseButton(1))
            {
                _yaw += Input.GetAxis("Mouse X") * 3.2f;
                _pitch = Mathf.Clamp(_pitch - Input.GetAxis("Mouse Y") * 2.5f, -25f, 65f);
            }

            _player.rotation = Quaternion.Euler(0f, _yaw, 0f);
            float h = menu ? 0 : Input.GetAxisRaw("Horizontal");
            float v = menu || SaveShortcut() ? 0 : Input.GetAxisRaw("Vertical");
            bool sailing = _survival.Sailing;
            if (sailing)
            {
                _yaw += h * 73 * Time.deltaTime;
                _player.rotation = Quaternion.Euler(0,_yaw,0);
                h = 0;
            }
            Vector3 move = (_player.forward * v + _player.right * h).normalized;
            bool running = !sailing && Input.GetKey(KeyCode.LeftShift) && !_survival.Exhausted;
            float speed = sailing ? _survival.BoatSpeed : running ? (_survival.Fleet ? 10.2f : 8.4f) : 4.3f;

            if (_controller.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            if (!menu && _controller.isGrounded && Input.GetKeyDown(KeyCode.Space))
            {
                _verticalVelocity = 9.0f;
            }

            _verticalVelocity -= 20f * Time.deltaTime;
            if (sailing) _verticalVelocity = (1.33f-_player.position.y)*8;
            else if (_player.position.y < .48f)
            {
                _verticalVelocity = Mathf.Max(_verticalVelocity, (.48f-_player.position.y)*6);
                speed *= _survival.Swimmer ? .92f : .53f;
            }
            Vector3 velocity = move * speed + Vector3.up * _verticalVelocity;
            if (sailing)
            {
                Vector3 next=_player.position+velocity*Time.deltaTime;
                if (next.z<9910 || next.z>9988) velocity.z=0;
                if (next.x< -250 || next.x> -35) velocity.x=0;
            }
            _controller.Move(velocity * Time.deltaTime);
            Vector3 travelled = _controller.velocity;
            travelled.y = 0;
            BiomeType biome = _generator.GetBiome(_player.position.x, _player.position.z);
            _survival.Move(travelled.magnitude, running, BiomeCatalog.GetInfo(biome).DisplayName);
            _saveState.Meta.ElapsedWorldSeconds += Time.deltaTime;
            if (Input.GetKeyDown(KeyCode.F2)) _survival.Notify(_atmosphere.ToggleEffects());
            if (Input.GetKeyDown(KeyCode.F3)) _survival.Notify(_atmosphere.CycleWeather());
            if (Input.GetKeyDown(KeyCode.F4))
            {
                _saveState.Meta.ElapsedWorldSeconds += 225.0; // 快进 1/8 昼夜周期便于实测昼夜变化
                EnvStateSnapshot snap = EnvClock.Evaluate(_saveState.Meta.ElapsedWorldSeconds + 220.0, _generator.Seed);
                _survival.Notify($"第 {snap.DayNumber} 日 · {(snap.IsNight ? "入夜（山精活跃）" : "白昼")}");
            }
            if (_playerActor != null)
            {
                _playerActor.SetBlocking(_survival.Guarding);
                _playerActor.SyncMaxHealth(_survival.MaxHealth);
                _playerActor.Armor = 12f + _survival.GearBonus;
            }
            _atmosphere.Advance(biome, _saveState.Meta.ElapsedWorldSeconds, _player.position, _generator.Seed);

            if (_survival.Farsight) RenderSettings.fogDensity *= .65f;

            // 屋檐、门楣和墙面遮挡时收近相机，离开后平滑拉远。
            Vector3 focus = _player.position + Vector3.up * (sailing ? 1.4f : Mathf.Lerp(.44f,.93f,(_zoom-2.2f)/2.65f));
            // 肩后偏移，人物让出鼠标操作区。贴墙时先缩回偏移量。
            float shoulder = Mathf.Min(.84f,_zoom*.18f);
            if (!Physics.SphereCast(focus, .2f, _player.right, out _, shoulder, ShanHaiLayers.SolidWorldMask))
                focus += _player.right * shoulder;
            Vector3 direction = Quaternion.Euler(_pitch, _yaw, 0f) * Vector3.back;
            if (!menu && !sailing)
                _zoom=Mathf.Clamp(_zoom-Input.mouseScrollDelta.y*.42f,2.2f,7.5f);
            float distance = sailing ? 8f : _zoom;
            if (Physics.SphereCast(focus, .17f, direction, out RaycastHit obstacle, distance,
                ShanHaiLayers.SolidWorldMask, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(.14f, obstacle.distance - .08f);
            _cameraDistance = Mathf.Min(distance, _cameraDistance + Time.deltaTime * 9);
            _mainCam.transform.position = focus + direction * _cameraDistance;
            _mainCam.transform.LookAt(focus);
            _survival.ShowPlayer(_cameraDistance > .85f);

            // 动态海面按 6m 均匀内格步长吸附跟随玩家，保证 3D 海浪顶点逐点重合零闪烁
            if (_oceanTransform != null)
            {
                float snapX = Mathf.Floor(_player.position.x / OceanSnapStep) * OceanSnapStep;
                float snapZ = Mathf.Floor(_player.position.z / OceanSnapStep) * OceanSnapStep;
                _oceanTransform.position = new Vector3(snapX, WorldGenerator.SeaLevel, snapZ);
            }

            // 极速冲刺跨未加载区块边缘时的安全防掉穿托底
            float safeFloor = _generator.GetHeight(_player.position.x, _player.position.z) - 8.5f;
            if (_player.position.y < safeFloor)
            {
                _controller.enabled = false;
                _player.position = new Vector3(_player.position.x, _generator.GetHeight(_player.position.x, _player.position.z) + 1.5f, _player.position.z);
                _verticalVelocity = 0f;
                _controller.enabled = true;
            }
        }

        private void UpdateInteractions()
        {
            if (_mainCam == null) return;

            bool leftClick = Input.GetMouseButtonDown(0);
            bool raiseKey = Input.GetKeyDown(KeyCode.E) || Input.GetMouseButtonDown(2);
            bool paveKey = Input.GetKeyDown(KeyCode.F);

            if (!leftClick && !raiseKey && !paveKey) return;

            Ray ray = _mainCam.ScreenPointToRay(Input.mousePosition);
            if (!Physics.Raycast(ray, out RaycastHit hit, 32f) || (hit.point - _player.position).sqrMagnitude > 100) return;

            if (leftClick)
            {
                // 1. 统一 HitData 战斗攻击（命中野生生物/山精，失衡态触发 2x 暴击）
                var targetActor = hit.collider.GetComponentInParent<CombatActor>();
                if (targetActor != null && targetActor != _playerActor && !targetActor.IsDead)
                {
                    _survival.Swing();
                    var slash = HitData.CreateMeleeSlash(22f + _survival.GearBonus, WorldFaction.Player, 4.5f);
                    bool wasStaggered = targetActor.IsStaggered;
                    HitResolution res = targetActor.ReceiveHit(in slash, _playerActor);
                    ImpactVfx.SpawnHitSparks(hit.point, hit.normal, isCrit: wasStaggered || res.TargetStaggered);
                    WildCreatureAI.BroadcastNoise(hit.point, 18f, _playerActor);
                    if (!targetActor.IsDead)
                    {
                        string tag = wasStaggered ? "【失衡2倍暴击】" : (res.TargetStaggered ? "【震晕失衡】" : "");
                        _survival.Notify($"{tag}击中{targetActor.DisplayName} -{res.FinalHealthLoss:F0}（剩余 {targetActor.Health:F0}）");
                    }
                    return;
                }
                var tree = hit.collider.GetComponent<TreeBase>();
                if (tree != null)
                {
                    _survival.Gather();
                    ImpactVfx.SpawnWoodChips(hit.point, hit.normal);
                    var chop = HitData.CreateChop(_survival.Woodsman ? 65f : 35f, 0);
                    tree.ApplyDamage(chop.Damage.Chop, ray.direction);
                    WildCreatureAI.BroadcastNoise(hit.point, 20f, _playerActor);
                    _survival.Notify(tree.Health <= 0 ? "竹木已倒，靠近木料按 G 拾取" : "再砍一次即可伐倒");
                    return;
                }
                var rock = hit.collider.GetComponent<MineableRock>();
                if (rock != null)
                {
                    _survival.Gather();
                    ImpactVfx.SpawnRockSparks(hit.point, hit.normal);
                    WildCreatureAI.BroadcastNoise(hit.point, 22f, _playerActor);
                    _survival.Notify((rock.Hit() || (_survival.Woodsman && rock.Hit())) ? "岩块破碎，靠近石料按 G 拾取" : "再敲一次即可破岩");
                    return;
                }
            }
            if (hit.collider.GetComponent<HeightmapChunk>() == null) return;
            if (paveKey)
            {
                _zoneManager.ModifyTerrainAt(hit.point, 3f, 0f, TerrainDelta.PaintType.StonePaved);
                ImpactVfx.SpawnDustPuff(hit.point);
                _survival.Notify("已铺青石路");
                return;
            }
            if (_survival.Protects(hit.point, 3.2f))
            {
                _survival.Notify("归巢驿地基范围内可铺路，挖填请移至院外");
                return;
            }
            _zoneManager.ModifyTerrainAt(hit.point, 3.2f, leftClick ? -1.5f : 1.5f);
            ImpactVfx.SpawnDustPuff(hit.point);
            _survival.Notify(leftClick ? "已挖低地面" : "已抬高地基");
        }

        private void SetupAtmosphereAndLighting()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(.73f,.838f,.824f); // 青绿山水晨雾色
            RenderSettings.skybox = new Material(Resources.Load<Shader>("ShanHai/MorningSky"));
            RenderSettings.fogDensity = .0105f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.71f,.80f,.93f);
            RenderSettings.ambientEquatorColor = new Color(.46f,.57f,.63f);
            RenderSettings.ambientGroundColor = new Color(.42f,.34f,.31f);

#if UNITY_2023_1_OR_NEWER
            Light sun = FindAnyObjectByType<Light>();
#else
            Light sun = FindObjectOfType<Light>();
#endif
            if (sun == null)
            {
                sun = new GameObject("SunLight").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            _sun = sun;
            RenderSettings.sun = sun;
            sun.color = new Color(1f,.874f,.71f);
            sun.intensity = 1.55f;
            sun.shadowStrength = .81f;
            sun.shadowBias = .035f;
            sun.shadowNormalBias = .27f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.LookRotation(new Vector3(-.48f,-.285f,-.82f));
        }

        private void CreateOcean()
        {
            // 单层无缝自适应细分海面：内圈 80×80 均匀 6m 网格（±240m 承载丝滑 3D 海浪），外圈 6 环指数延展至 12km（零透明叠层接缝）
            var ocean = new GameObject("EastSea_WaterPlane");
            ocean.transform.position = new Vector3(0f, WorldGenerator.SeaLevel, 0f);
            var mf = ocean.AddComponent<MeshFilter>();
            var mr = ocean.AddComponent<MeshRenderer>();
            mf.sharedMesh = BuildAdaptiveOceanMesh();
            mr.sharedMaterial = CreateMaterialOrFallback("ShanHai/ChinaLoFiWater", new Color(0.11f, 0.34f, 0.42f));
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _oceanTransform = ocean.transform;
        }

        private static Mesh BuildAdaptiveOceanMesh()
        {
            const int innerHalf = 40; // 内圈 80×80 格，每格 6m，覆盖 [-240m, +240m]
            float[] outerRings = { 340f, 560f, 1050f, 2200f, 5200f, 12000f };
            int outerCount = outerRings.Length;
            int totalAxis = innerHalf * 2 + 1 + outerCount * 2;
            float[] coords = new float[totalAxis];

            int cursor = 0;
            for (int i = outerCount - 1; i >= 0; i--) coords[cursor++] = -outerRings[i];
            for (int i = -innerHalf; i <= innerHalf; i++) coords[cursor++] = i * OceanSnapStep;
            for (int i = 0; i < outerCount; i++) coords[cursor++] = outerRings[i];

            var verts = new Vector3[totalAxis * totalAxis];
            var tris = new int[(totalAxis - 1) * (totalAxis - 1) * 6];
            for (int z = 0; z < totalAxis; z++)
                for (int x = 0; x < totalAxis; x++)
                    verts[z * totalAxis + x] = new Vector3(coords[x], 0f, coords[z]);

            int t = 0;
            for (int z = 0; z < totalAxis - 1; z++)
            {
                for (int x = 0; x < totalAxis - 1; x++)
                {
                    int i00 = z * totalAxis + x;
                    int i10 = i00 + 1;
                    int i01 = i00 + totalAxis;
                    int i11 = i01 + 1;
                    tris[t++] = i00; tris[t++] = i01; tris[t++] = i11;
                    tris[t++] = i00; tris[t++] = i11; tris[t++] = i10;
                }
            }

            var mesh = new Mesh { name = "EastSea_AdaptiveWaveMesh" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(24000f, 20f, 24000f));
            return mesh;
        }

        private static void BindTerrainTextures(Material terrainMat)
        {
            if (terrainMat == null || !terrainMat.HasProperty("_UseTextures")) return;
            Texture2D grass = Resources.Load<Texture2D>("ShanHai/Textures/TerrainGrass");
            Texture2D grassN = Resources.Load<Texture2D>("ShanHai/Textures/TerrainGrass_N");
            Texture2D dirt = Resources.Load<Texture2D>("ShanHai/Textures/TerrainDirt");
            Texture2D dirtN = Resources.Load<Texture2D>("ShanHai/Textures/TerrainDirt_N");
            Texture2D rock = Resources.Load<Texture2D>("ShanHai/Textures/TerrainRock");
            Texture2D rockN = Resources.Load<Texture2D>("ShanHai/Textures/TerrainRock_N");
            Texture2D sand = Resources.Load<Texture2D>("ShanHai/Textures/TerrainSand");
            Texture2D sandN = Resources.Load<Texture2D>("ShanHai/Textures/TerrainSand_N");

            if (grass == null || dirt == null || rock == null || sand == null) return;
            terrainMat.SetTexture("_GrassTex", grass);
            if (grassN != null) terrainMat.SetTexture("_GrassNorm", grassN);
            terrainMat.SetTexture("_DirtTex", dirt);
            if (dirtN != null) terrainMat.SetTexture("_DirtNorm", dirtN);
            terrainMat.SetTexture("_RockTex", rock);
            if (rockN != null) terrainMat.SetTexture("_RockNorm", rockN);
            terrainMat.SetTexture("_SandTex", sand);
            if (sandN != null) terrainMat.SetTexture("_SandNorm", sandN);
            terrainMat.SetFloat("_UseTextures", 1f);
        }

        private void CreatePlayer(Vector3 spawnPos)
        {
            var playerGo = new GameObject("巡荒者");
            playerGo.layer = 2; // 相机和鼠标查询忽略自身，角色仍参与移动碰撞。
            playerGo.transform.position = spawnPos;
            _controller = playerGo.AddComponent<CharacterController>();
            _controller.height = 2f;
            _controller.radius = 0.45f;
            _player = playerGo.transform;

            _mainCam = Camera.main;
            if (_mainCam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                _mainCam = camGo.AddComponent<Camera>();
            }
            if (_mainCam.GetComponent<AudioListener>() == null) _mainCam.gameObject.AddComponent<AudioListener>();
            _mainCam.nearClipPlane = .075f;
            _mainCam.farClipPlane = 6000f;
            _mainCam.backgroundColor = RenderSettings.fogColor;
            _mainCam.fieldOfView = 54f;
            _mainCam.clearFlags = CameraClearFlags.Skybox;
            _mainCam.allowMSAA = true;
            _mainCam.depthTextureMode |= DepthTextureMode.Depth;
        }

        private static Material CreateMaterialOrFallback(string shaderName, Color fallbackColor)
        {
            Shader s = Shader.Find(shaderName)
                ?? Shader.Find("Standard")
                ?? Shader.Find("Diffuse");
            var mat = new Material(s);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", fallbackColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", fallbackColor);
            return mat;
        }

        private string GetSaveFilePath()
            => Path.Combine(Application.persistentDataPath, $"shanhai_{WorldSeed}.world");
    }
}
