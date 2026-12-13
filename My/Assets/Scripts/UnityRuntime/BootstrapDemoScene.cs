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

        private float _yaw;
        private float _pitch = 16f;
        private float _verticalVelocity;
        private string _hudMessage = "WASD移动 | 右键转视角 | 左键砍树/挖坑 | E垫高 | F铺青石板 | Ctrl+S存档";

        private void Start()
        {
            // 1. 初始化纯数学 20km 世界生成器与增量存档状态
            _generator = new WorldGenerator(WorldSeed);
            string savePath = GetSaveFilePath();
            if (File.Exists(savePath))
            {
                _saveState = WorldSaveState.LoadFromCompressedBytes(File.ReadAllBytes(savePath));
                _hudMessage = $"已加载增量存档（{_saveState.GeneratedZones.Count} 区块，{_saveState.TerrainDeltas.Count} 地形改动）";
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

            // 7. 启动 64m 区块多线程流式加载器（首帧同步生成脚下区块防掉穿）
            var zmGo = new GameObject("ZoneManager");
            _zoneManager = zmGo.AddComponent<ZoneManager>();
            _zoneManager.BambooPropMaterial = bambooMat;
            _zoneManager.RockPropMaterial = rockMat;
            _zoneManager.Initialize(_generator, _saveState, _player, terrainMat);
        }

        private void Update()
        {
            if (_player == null || _controller == null) return;

            UpdateMovementAndCamera();
            UpdateInteractions();

            if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.S))
            {
                byte[] bytes = _saveState.SaveToCompressedBytes();
                string path = GetSaveFilePath();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, bytes);
                _hudMessage = $"已保存增量存档：{bytes.Length / 1024f:F1} KB -> {Path.GetFileName(path)}";
            }
        }

        private void UpdateMovementAndCamera()
        {
            if (Input.GetMouseButton(1))
            {
                _yaw += Input.GetAxis("Mouse X") * 3.2f;
                _pitch = Mathf.Clamp(_pitch - Input.GetAxis("Mouse Y") * 2.5f, -35f, 65f);
            }

            _player.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (_mainCam != null)
            {
                Vector3 camOffset = Quaternion.Euler(_pitch, _yaw, 0f) * new Vector3(0f, 0f, -8.5f);
                _mainCam.transform.position = _player.position + Vector3.up * 2.0f + camOffset;
                _mainCam.transform.LookAt(_player.position + Vector3.up * 1.6f);
            }

            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            Vector3 move = (_player.forward * v + _player.right * h).normalized;
            float speed = Input.GetKey(KeyCode.LeftShift) ? 28f : 10f;

            if (_controller.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            if (_controller.isGrounded && Input.GetKeyDown(KeyCode.Space))
            {
                _verticalVelocity = 9.0f;
            }

            _verticalVelocity -= 20f * Time.deltaTime;
            Vector3 velocity = move * speed + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);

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
            if (!Physics.Raycast(ray, out RaycastHit hit, 32f)) return;

            if (leftClick)
            {
                var tree = hit.collider.GetComponent<TreeBase>();
                if (tree != null)
                {
                    tree.ApplyDamage(35f, ray.direction);
                    _hudMessage = "挥斧砍伐竹木（血量归零触发多米诺刚体倒树）";
                    return;
                }
                _zoneManager.ModifyTerrainAt(hit.point, 3.2f, -1.5f);
                _hudMessage = "开山镐下挖地形（±8m 增量阵列实时刷新）";
            }
            else if (raiseKey)
            {
                _zoneManager.ModifyTerrainAt(hit.point, 3.2f, 1.5f);
                _hudMessage = "锄头抬升地基";
            }
            else if (paveKey)
            {
                _zoneManager.ModifyTerrainAt(hit.point, 3.0f, 0f, TerrainDelta.PaintType.StonePaved);
                _hudMessage = "铺设青石板运矿道";
            }
        }

        private void OnGUI()
        {
            if (_player == null || _generator == null) return;
            BiomeType biome = _generator.GetBiome(_player.position.x, _player.position.z);
            BiomeInfo info = BiomeCatalog.GetInfo(biome);
            ZoneCoord z = WorldGenerator.WorldToZone(_player.position.x, _player.position.z);

            GUI.Box(new Rect(14, 14, 540, 92), "");
            GUI.Label(new Rect(24, 20, 520, 24),
                $"《山海遗梦》原型 | 种子: {WorldSeed} | 生态: {info.DisplayName} (T{info.Tier})");
            GUI.Label(new Rect(24, 44, 520, 24),
                $"坐标: ({_player.position.x:F0}, {_player.position.y:F1}, {_player.position.z:F0}) | 64m 区块: {z}");
            GUI.Label(new Rect(24, 68, 520, 24), _hudMessage);
        }

        private void SetupAtmosphereAndLighting()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.64f, 0.78f, 0.76f); // 青绿山水晨雾色
            RenderSettings.fogDensity = 0.0018f;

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
            jianMu.transform.localScale = new Vector3(3.2f, 450f, 3.2f);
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
            var playerGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            playerGo.name = "Player";
            Destroy(playerGo.GetComponent<Collider>());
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
