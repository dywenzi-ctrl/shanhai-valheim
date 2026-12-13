using System.IO;
using ShanHai.Core.Persistence;
using ShanHai.Core.World;
using UnityEngine;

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
        private SurvivalDemo _survival;

        private float _yaw;
        private float _pitch = 11f;
        private float _verticalVelocity;
        private float _cameraDistance = 6f;

        private void Start()
        {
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

            // 3. 动态创建 Lo-Fi HD 国风材质（原生适配 Built-in 管线，零粉红兜底）
            Material terrainMat = CreateMaterialOrFallback("ShanHai/ChinaLoFiTerrain", new Color(0.42f, 0.58f, 0.36f));
            Material bambooMat = CreateMaterialOrFallback("ShanHai/ChinaLoFiProp", new Color(0.24f, 0.48f, 0.22f));
            if (bambooMat.HasProperty("_WindStrength")) bambooMat.SetFloat("_WindStrength", 0.22f);
            Material rockMat = CreateMaterialOrFallback("ShanHai/ChinaLoFiProp", new Color(0.45f, 0.47f, 0.50f));
            Material altarStoneMat = CreateMaterialOrFallback("ShanHai/ChinaLoFiProp", new Color(0.56f, 0.54f, 0.48f));

            // 4. 创建东海沧溟动态波光海平面、天际发光“建木”与 8 柱建木祭坛石圈
            CreateOceanAndJianMuAltar(altarStoneMat);

            // 5. 创建测试玩家（出生在世界原点建木祭坛南侧，正对天际建木）
            float spawnY = _generator.GetHeight(0f, -10f) + 1.4f;
            CreatePlayer(new Vector3(0f, spawnY, -10f));

            // 6. 构建 20km 低模远景山海大地形
            var distantGo = new GameObject("DistantTerrain_20km");
            distantGo.AddComponent<DistantTerrainMesh>().Build(_generator, terrainMat);

            _survival = new GameObject("山海遗梦").AddComponent<SurvivalDemo>();
            _survival.transform.SetParent(transform, false);
            _survival.Initialize(_saveState, _player, _mainCam, _generator, SaveGame);
            _yaw = _player.eulerAngles.y;

            // 7. 启动 64m 区块多线程流式加载器（首帧同步生成脚下区块防掉穿）
            var zmGo = new GameObject("ZoneManager");
            _zoneManager = zmGo.AddComponent<ZoneManager>();
            _zoneManager.BambooPropMaterial = bambooMat;
            _zoneManager.RockPropMaterial = rockMat;
            _zoneManager.DecorateTree = _survival.DecorateTree;
            _zoneManager.Initialize(_generator, _saveState, _player, terrainMat);

            _zoneManager.OnHarvest = _survival.Drop;
            _zoneManager.OnGroundChanged = _survival.RefreshGround;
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
            Vector3 move = (_player.forward * v + _player.right * h).normalized;
            bool running = Input.GetKey(KeyCode.LeftShift) && !_survival.Exhausted;
            float speed = running ? 8.4f : 4.3f;

            if (_controller.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            if (!menu && _controller.isGrounded && Input.GetKeyDown(KeyCode.Space))
            {
                _verticalVelocity = 9.0f;
            }

            _verticalVelocity -= 20f * Time.deltaTime;
            Vector3 velocity = move * speed + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);
            Vector3 travelled = _controller.velocity;
            travelled.y = 0;
            BiomeType biome = _generator.GetBiome(_player.position.x, _player.position.z);
            _survival.Move(travelled.magnitude, running, BiomeCatalog.GetInfo(biome).DisplayName);
            _saveState.Meta.ElapsedWorldSeconds += Time.deltaTime;

            // 屋檐、门楣和墙面遮挡时收近相机，离开后平滑拉远。
            Vector3 focus = _player.position + Vector3.up * .46f;
            Vector3 direction = Quaternion.Euler(_pitch, _yaw, 0f) * Vector3.back;
            float distance = 6f;
            if (Physics.SphereCast(focus, .17f, direction, out RaycastHit obstacle, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(.14f, obstacle.distance - .08f);
            _cameraDistance = Mathf.Min(distance, _cameraDistance + Time.deltaTime * 9);
            _mainCam.transform.position = focus + direction * _cameraDistance;
            _mainCam.transform.LookAt(focus);
            _survival.ShowPlayer(_cameraDistance > .85f);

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
                var tree = hit.collider.GetComponent<TreeBase>();
                if (tree != null)
                {
                    tree.ApplyDamage(35f, ray.direction);
                    _survival.Notify(tree.Health <= 0 ? "竹木已倒，靠近金色木料按 G 拾取" : "再砍一次即可伐倒");
                    return;
                }
                var rock = hit.collider.GetComponent<MineableRock>();
                if (rock != null)
                {
                    _survival.Notify(rock.Hit() ? "岩块破碎，靠近金色石料按 G 拾取" : "再敲一次即可破岩");
                    return;
                }
            }
            if (hit.collider.GetComponent<HeightmapChunk>() == null) return;
            if (paveKey)
            {
                _zoneManager.ModifyTerrainAt(hit.point, 3f, 0f, TerrainDelta.PaintType.StonePaved);
                _survival.Notify("已铺青石路");
                return;
            }
            if (_survival.Protects(hit.point, 3.2f))
            {
                _survival.Notify("归巢驿地基范围内可铺路，挖填请移至院外");
                return;
            }
            _zoneManager.ModifyTerrainAt(hit.point, 3.2f, leftClick ? -1.5f : 1.5f);
            _survival.Notify(leftClick ? "已挖低地面" : "已抬高地基");
        }

        private void SetupAtmosphereAndLighting()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.64f, 0.78f, 0.76f); // 青绿山水晨雾色
            RenderSettings.fogDensity = 0.004f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.74f,.84f,.86f);
            RenderSettings.ambientEquatorColor = new Color(.54f,.60f,.61f);
            RenderSettings.ambientGroundColor = new Color(.42f,.37f,.29f);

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
            sun.color = new Color(1.0f, 0.94f, 0.82f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(34f, -42f, 0f);
        }

        private void CreateOceanAndJianMuAltar(Material stoneMat)
        {
            // 1. 覆盖 20km 的东海沧溟动态海平面（y = 0）
            var ocean = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ocean.name = "EastSea_WaterPlane";
            Destroy(ocean.GetComponent<Collider>());
            ocean.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            ocean.transform.position = new Vector3(0f, WorldGenerator.SeaLevel, 0f);
            ocean.transform.localScale = new Vector3(22000f, 22000f, 1f);
            ocean.GetComponent<Renderer>().sharedMaterial = CreateMaterialOrFallback("ShanHai/ChinaLoFiWater", new Color(0.11f, 0.34f, 0.42f));

            // 2. 原点贯通天际的“建木”光柱视觉锚点（替代世界树 Yggdrasil）
            float altarY = _generator.GetHeight(0f, 0f);
            var jianMu = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            jianMu.name = "JianMu_SkyPillar";
            Destroy(jianMu.GetComponent<Collider>());
            jianMu.transform.position = new Vector3(0f, altarY + 450f, 0f);
            jianMu.transform.localScale = new Vector3(.56f, 450f, .56f);
            jianMu.GetComponent<Renderer>().sharedMaterial = CreateMaterialOrFallback("Unlit/Color", new Color(0.95f, 0.86f, 0.52f));

            // 3. 环绕原点的 8 根上古石碑祭坛圈（出生即具史诗仪式感）
            var altarRoot = new GameObject("JianMuAltarRing");
            for (int i = 0; i < 8; i++)
            {
                float rad = i * Mathf.PI * 0.25f;
                float px = Mathf.Cos(rad) * 14f;
                float pz = Mathf.Sin(rad) * 14f;
                float py = _generator.GetHeight(px, pz);

                var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pillar.name = $"AltarStele_{i + 1}";
                pillar.transform.SetParent(altarRoot.transform, false);
                pillar.transform.position = new Vector3(px, py + 2.4f, pz);
                pillar.transform.rotation = Quaternion.Euler(0f, -i * 45f, 0f);
                pillar.transform.localScale = new Vector3(1.1f, 5.2f, 2.2f);
                if (stoneMat != null) pillar.GetComponent<Renderer>().sharedMaterial = stoneMat;
            }
        }

        private void CreatePlayer(Vector3 spawnPos)
        {
            var playerGo = new GameObject("行脚匠");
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
            _mainCam.clearFlags = CameraClearFlags.SolidColor;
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
