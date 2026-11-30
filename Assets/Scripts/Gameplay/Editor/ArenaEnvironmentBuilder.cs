using System;
using System.IO;
using MicroArena.Gameplay.Config;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace MicroArena.Gameplay.Editor
{
    /// <summary>
    /// Builds the "Night-City Underground Hunter Arena" visual environment around the 40x40m Arena scene
    /// without altering player/enemy prefabs, gameplay bounds, or colliders inside the playable pit.
    /// </summary>
    [InitializeOnLoad]
    public static class ArenaEnvironmentBuilder
    {
        private const string TexturesFolder = "Assets/Textures/Arena";
        private const string MaterialsFolder = "Assets/Materials/Arena";
        private const string ScenePath = "Assets/Scenes/Arena.unity";
        private const string EnvRootName = "Environment_NightArena";
        private const string LitShaderPath = "Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader";
        private const string VolumeProfilePath = "Assets/Settings/SampleSceneProfile.asset";

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        static ArenaEnvironmentBuilder()
        {
            EditorApplication.delayCall += AutoBuildIfMissing;
        }

        private static void AutoBuildIfMissing()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && active.path == ScenePath && GameObject.Find(EnvRootName) == null)
            {
                BuildCurrentArenaMap();
            }
        }

        [MenuItem("Tools/MicroArena/Build Night City Arena Map")]
        public static void BuildMenuCommand()
        {
            if (!Application.isBatchMode)
            {
                Scene active = SceneManager.GetActiveScene();
                if (!active.IsValid() || active.path != ScenePath)
                {
                    if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                    EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                }
            }
            BuildCurrentArenaMap();
        }

        public static void BuildCurrentArenaMap()
        {
            WaveConfig waveConfig = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/Data/WaveConfig.asset");
            float arenaSize = waveConfig != null ? waveConfig.ArenaSize : 40f;
            float wallHeight = waveConfig != null ? waveConfig.WallHeight : 2f;
            float wallThickness = waveConfig != null ? waveConfig.WallThickness : 1f;

            ApplyToActiveScene(arenaSize, wallHeight, wallThickness);

            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(active);
                if (!Application.isBatchMode)
                {
                    EditorSceneManager.SaveScene(active);
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[ArenaEnvironmentBuilder] Built Night-City Underground Hunter Arena map.");
        }

        public static void EnsureAssetsReady()
        {
            EnsureFolders();
            CreateOrLoadPalette();
            AssetDatabase.SaveAssets();
        }

        public static void ApplyToActiveScene(float arenaSize, float wallHeight, float wallThickness)
        {
            EnsureFolders();
            Palette palette = CreateOrLoadPalette();

            // Clear any previous environment group
            GameObject existingEnv = GameObject.Find(EnvRootName);
            if (existingEnv != null)
            {
                Object.DestroyImmediate(existingEnv);
            }

            var envRoot = new GameObject(EnvRootName);
            float half = arenaSize * 0.5f;

            // 1. Upgrade existing Floor & 4 Walls visually while preserving their exact colliders/positions
            StyleCoreFloorAndWalls(arenaSize, half, wallHeight, wallThickness, palette);

            // 2. Build Perimeter Architecture (pillars, neon rim rails, monster gates, corner floodlights)
            Transform perimeterGroup = CreateGroup("PerimeterArchitecture", envRoot.transform);
            BuildPerimeterDetails(half, wallHeight, wallThickness, perimeterGroup, palette);

            // 3. Build Sunken Upper Plaza, Sidewalk, Streetlights, Neon Signs & Elevated Metro Viaduct
            Transform streetGroup = CreateGroup("UndergroundPlazaAndMetro", envRoot.transform);
            BuildPlazaAndMetro(half, wallHeight, streetGroup, palette);

            // 4. Build Surrounding Night City Skyline (North, East, West + distant corners; South kept clear for camera)
            Transform skylineGroup = CreateGroup("NightCitySkyline", envRoot.transform);
            BuildCitySkyline(half, skylineGroup, palette);

            // 5. Configure Night Atmosphere, Lighting, Fog, Camera Clear & URP Post-Processing Volume
            ConfigureAtmosphereAndLighting(envRoot.transform, half);
        }

        #region Core Floor & Walls

        private static void StyleCoreFloorAndWalls(float size, float half, float height, float thickness, Palette p)
        {
            GameObject floor = GameObject.Find("Floor");
            if (floor != null)
            {
                floor.transform.position = new Vector3(0f, -0.1f, 0f);
                floor.transform.localScale = new Vector3(size, 0.2f, size);
                var r = floor.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = p.ArenaFloor;
            }

            ApplyWallMaterial("Wall North", new Vector3(0f, height * 0.5f, half), new Vector3(size + thickness, height, thickness), p.ConcreteWall);
            ApplyWallMaterial("Wall South", new Vector3(0f, height * 0.5f, -half), new Vector3(size + thickness, height, thickness), p.ConcreteWall);
            ApplyWallMaterial("Wall East", new Vector3(half, height * 0.5f, 0f), new Vector3(thickness, height, size + thickness), p.ConcreteWall);
            ApplyWallMaterial("Wall West", new Vector3(-half, height * 0.5f, 0f), new Vector3(thickness, height, size + thickness), p.ConcreteWall);
        }

        private static void ApplyWallMaterial(string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject wall = GameObject.Find(name);
            if (wall == null) return;
            wall.transform.position = pos;
            wall.transform.localScale = scale;
            var r = wall.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        #endregion

        #region Perimeter Architecture & Floodlights

        private static void BuildPerimeterDetails(float half, float wallHeight, float wallThickness, Transform parent, Palette p)
        {
            float innerEdge = half - wallThickness * 0.5f;

            // Inner glowing neon safety rails along the top & base of the 4 walls
            float railY = wallHeight - 0.14f;
            float baseTrimY = 0.08f;
            float span = half * 2f - 1.2f;

            // Top neon trim (cyan) + low recessed base strip (subtle blue)
            MakeProp("NeonRail_N", parent, new Vector3(0f, railY, innerEdge - 0.04f), new Vector3(span, 0.09f, 0.09f), p.NeonCyan);
            MakeProp("NeonRail_S", parent, new Vector3(0f, railY, -innerEdge + 0.04f), new Vector3(span, 0.09f, 0.09f), p.NeonCyan);
            MakeProp("NeonRail_E", parent, new Vector3(innerEdge - 0.04f, railY, 0f), new Vector3(0.09f, 0.09f, span), p.NeonCyan);
            MakeProp("NeonRail_W", parent, new Vector3(-innerEdge + 0.04f, railY, 0f), new Vector3(0.09f, 0.09f, span), p.NeonCyan);

            MakeProp("WallCap_N", parent, new Vector3(0f, wallHeight + 0.08f, half), new Vector3(half * 2f + 1.4f, 0.16f, wallThickness + 0.45f), p.DarkSteel);
            MakeProp("WallCap_S", parent, new Vector3(0f, wallHeight + 0.08f, -half), new Vector3(half * 2f + 1.4f, 0.16f, wallThickness + 0.45f), p.DarkSteel);
            MakeProp("WallCap_E", parent, new Vector3(half, wallHeight + 0.08f, 0f), new Vector3(wallThickness + 0.45f, 0.16f, half * 2f + 1.4f), p.DarkSteel);
            MakeProp("WallCap_W", parent, new Vector3(-half, wallHeight + 0.08f, 0f), new Vector3(wallThickness + 0.45f, 0.16f, half * 2f + 1.4f), p.DarkSteel);

            // Base industrial bumper bars along walls
            MakeProp("BaseTrim_N", parent, new Vector3(0f, baseTrimY, innerEdge - 0.02f), new Vector3(span, 0.16f, 0.14f), p.DarkSteel);
            MakeProp("BaseTrim_S", parent, new Vector3(0f, baseTrimY, -innerEdge + 0.02f), new Vector3(span, 0.16f, 0.14f), p.DarkSteel);
            MakeProp("BaseTrim_E", parent, new Vector3(innerEdge - 0.02f, baseTrimY, 0f), new Vector3(0.14f, 0.16f, span), p.DarkSteel);
            MakeProp("BaseTrim_W", parent, new Vector3(-innerEdge + 0.02f, baseTrimY, 0f), new Vector3(0.14f, 0.16f, span), p.DarkSteel);

            // Heavy steel buttresses spaced along N, E, W walls (skip middle of S wall for clear camera view)
            float[] offsets = { -16f, -8f, 8f, 16f };
            foreach (float o in offsets)
            {
                BuildButtress(parent, new Vector3(o, 0f, half + 0.35f), wallHeight + 0.6f, p, p.NeonCyan);
                BuildButtress(parent, new Vector3(half + 0.35f, 0f, o), wallHeight + 0.6f, p, p.NeonCyan);
                BuildButtress(parent, new Vector3(-half - 0.35f, 0f, o), wallHeight + 0.6f, p, p.NeonCyan);
            }
            // Low buttresses on South side corners only
            BuildButtress(parent, new Vector3(-16f, 0f, -half - 0.35f), wallHeight + 0.2f, p, p.NeonAmber);
            BuildButtress(parent, new Vector3(16f, 0f, -half - 0.35f), wallHeight + 0.2f, p, p.NeonAmber);

            // Monster Access Tunnel Gates centered on North, East, West walls
            BuildMonsterGate(parent, new Vector3(0f, 0f, half + 0.45f), 0f, p);
            BuildMonsterGate(parent, new Vector3(half + 0.45f, 0f, 0f), 90f, p);
            BuildMonsterGate(parent, new Vector3(-half - 0.45f, 0f, 0f), -90f, p);

            // 4 Corner Stadium / Underground Floodlight Towers (tall on N, low angled on S to protect camera)
            BuildFloodlightTower(parent, new Vector3(-half - 1.2f, 0f, half + 1.2f), 7.5f, new Vector3(38f, 135f, 0f), true, p);
            BuildFloodlightTower(parent, new Vector3(half + 1.2f, 0f, half + 1.2f), 7.5f, new Vector3(38f, -135f, 0f), true, p);
            BuildFloodlightTower(parent, new Vector3(-half - 1.2f, 0f, -half - 1.2f), 3.4f, new Vector3(28f, 45f, 0f), false, p);
            BuildFloodlightTower(parent, new Vector3(half + 1.2f, 0f, -half - 1.2f), 3.4f, new Vector3(28f, -45f, 0f), false, p);
        }

        private static void BuildButtress(Transform parent, Vector3 basePos, float height, Palette p, Material accent)
        {
            MakeProp("Buttress", parent, basePos + Vector3.up * (height * 0.5f), new Vector3(1.1f, height, 1.1f), p.DarkSteel);
            MakeProp("ButtressCap", parent, basePos + Vector3.up * (height + 0.08f), new Vector3(1.25f, 0.16f, 1.25f), p.ConcreteTrim);
            MakeProp("ButtressLight", parent, basePos + Vector3.up * (height - 0.18f), new Vector3(1.15f, 0.09f, 1.15f), accent);
        }

        private static void BuildMonsterGate(Transform parent, Vector3 pos, float yAngle, Palette p)
        {
            var gate = new GameObject("MonsterGate");
            gate.transform.SetParent(parent, false);
            gate.transform.position = pos;
            gate.transform.rotation = Quaternion.Euler(0f, yAngle, 0f);

            MakeProp("PillarL", gate.transform, new Vector3(-2.6f, 1.9f, 0f), new Vector3(0.9f, 3.8f, 1.3f), p.DarkSteel);
            MakeProp("PillarR", gate.transform, new Vector3(2.6f, 1.9f, 0f), new Vector3(0.9f, 3.8f, 1.3f), p.DarkSteel);
            MakeProp("Lintel", gate.transform, new Vector3(0f, 3.9f, 0f), new Vector3(6.4f, 0.9f, 1.45f), p.DarkSteel);
            MakeProp("HazardBar", gate.transform, new Vector3(0f, 3.38f, -0.58f), new Vector3(4.6f, 0.22f, 0.22f), p.NeonAmber);
            MakeProp("GateRecessFrame", gate.transform, new Vector3(0f, 1.65f, -0.96f), new Vector3(4.5f, 3.3f, 0.08f), p.DarkSteel);
            MakeProp("GatePortalGlow", gate.transform, new Vector3(0f, 1.60f, -1.01f), new Vector3(4.1f, 3.05f, 0.05f), p.NeonMagenta);
            MakeProp("GateFrameNeon", gate.transform, new Vector3(0f, 4.42f, -0.55f), new Vector3(5.8f, 0.12f, 0.14f), p.NeonCyan);
        }

        private static void BuildFloodlightTower(Transform parent, Vector3 pos, float height, Vector3 lightEuler, bool tall, Palette p)
        {
            var tower = new GameObject(tall ? "FloodTower_Tall" : "FloodTower_Low");
            tower.transform.SetParent(parent, false);
            tower.transform.position = pos;

            MakeProp("Base", tower.transform, Vector3.up * 0.6f, new Vector3(1.8f, 1.2f, 1.8f), p.DarkSteel);
            MakeProp("Mast", tower.transform, Vector3.up * (height * 0.5f), new Vector3(0.55f, height, 0.55f), p.DarkSteel);

            var head = new GameObject("LampHead");
            head.transform.SetParent(tower.transform, false);
            head.transform.localPosition = Vector3.up * height;
            head.transform.rotation = Quaternion.Euler(lightEuler);

            MakeProp("Housing", head.transform, Vector3.zero, new Vector3(1.8f, 0.55f, 0.6f), p.DarkSteel);
            MakeProp("Emitter", head.transform, new Vector3(0f, 0f, 0.31f), new Vector3(1.55f, 0.36f, 0.06f), p.NeonWhiteCyan);

            var spotGo = new GameObject("ArenaSpotLight");
            spotGo.transform.SetParent(head.transform, false);
            spotGo.transform.localPosition = new Vector3(0f, 0f, 0.4f);
            var spot = spotGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = tall ? new Color(0.55f, 0.85f, 1f) : new Color(0.75f, 0.88f, 1f);
            spot.intensity = tall ? 65f : 38f;
            spot.range = 42f;
            spot.spotAngle = 72f;
            spot.innerSpotAngle = 35f;
            spot.shadows = LightShadows.None;
        }

        #endregion

        #region Sunken City Plaza, Neon Billboards & Metro Overpass

        private static void BuildPlazaAndMetro(float half, float wallHeight, Transform parent, Palette p)
        {
            float deckY = wallHeight - 0.1f;

            // Upper street / plaza decks bordering N, E, W (sunken pit wall edge at +-20.5)
            MakeProp("PlazaDeck_North", parent, new Vector3(0f, deckY - 0.5f, half + 11.5f), new Vector3(84f, 1.0f, 22f), p.Asphalt);
            MakeProp("PlazaDeck_East", parent, new Vector3(half + 11.5f, deckY - 0.5f, 0f), new Vector3(22f, 1.0f, 42f), p.Asphalt);
            MakeProp("PlazaDeck_West", parent, new Vector3(-half - 11.5f, deckY - 0.5f, 0f), new Vector3(22f, 1.0f, 42f), p.Asphalt);

            // Sidewalk curbs + glowing neon handrail overlook on N, E, W
            MakeProp("Curb_North", parent, new Vector3(0f, deckY + 0.08f, half + 1.5f), new Vector3(44f, 0.16f, 2.0f), p.ConcreteTrim);
            MakeProp("Curb_East", parent, new Vector3(half + 1.5f, deckY + 0.08f, 0f), new Vector3(2.0f, 0.16f, 44f), p.ConcreteTrim);
            MakeProp("Curb_West", parent, new Vector3(-half - 1.5f, deckY + 0.08f, 0f), new Vector3(2.0f, 0.16f, 44f), p.ConcreteTrim);

            // Glowing road lane markings along North street (z = half + 6.5)
            for (float x = -32f; x <= 32f; x += 6f)
            {
                MakeProp("RoadDash", parent, new Vector3(x, deckY + 0.02f, half + 6.5f), new Vector3(2.6f, 0.03f, 0.22f), p.NeonAmber);
            }

            // Streetlights along the North & Sidewalk plazas
            float[] lampCoords = { -16f, -6f, 6f, 16f };
            foreach (float x in lampCoords)
            {
                BuildStreetLamp(parent, new Vector3(x, deckY, half + 2.1f), 0f, p);
            }
            foreach (float z in new[] { -10f, 10f })
            {
                BuildStreetLamp(parent, new Vector3(half + 2.1f, deckY, z), 90f, p);
                BuildStreetLamp(parent, new Vector3(-half - 2.1f, deckY, z), -90f, p);
            }

            // Neon Cyber Signs overlooking the arena on the North / East / West sides
            BuildNeonBillboard(parent, new Vector3(-11f, deckY + 2.4f, half + 1.8f), 8f, p.NeonSignHunter, p.NeonCyan, p);
            BuildNeonBillboard(parent, new Vector3(11f, deckY + 2.4f, half + 1.8f), -8f, p.NeonSignHunter, p.NeonMagenta, p);
            BuildNeonBillboard(parent, new Vector3(-half - 1.8f, deckY + 2.4f, 8f), -75f, p.NeonSignHunter, p.NeonCyan, p);
            BuildNeonBillboard(parent, new Vector3(half + 1.8f, deckY + 2.4f, 8f), 75f, p.NeonSignHunter, p.NeonMagenta, p);

            // Elevated Cyber-Metro Viaduct spanning East-West behind the North wall (z = half + 13.5, y = 7.2)
            float viaductZ = half + 13.5f;
            float viaductY = 7.4f;
            MakeProp("MetroDeck", parent, new Vector3(0f, viaductY, viaductZ), new Vector3(110f, 1.1f, 4.4f), p.ConcreteTrim);
            MakeProp("MetroNeonStrip", parent, new Vector3(0f, viaductY - 0.3f, viaductZ - 2.22f), new Vector3(110f, 0.22f, 0.08f), p.NeonCyan);
            MakeProp("MetroRailWall", parent, new Vector3(0f, viaductY + 0.85f, viaductZ - 2.0f), new Vector3(110f, 0.7f, 0.35f), p.DarkSteel);

            // Sleek parked Monorail / Cyber Train Silhouette on the viaduct
            MakeProp("MetroTrainBody", parent, new Vector3(-6f, viaductY + 1.9f, viaductZ), new Vector3(26f, 2.2f, 2.6f), p.DarkSteel);
            MakeProp("MetroTrainWindows", parent, new Vector3(-6f, viaductY + 2.05f, viaductZ - 1.32f), new Vector3(23f, 0.75f, 0.05f), p.NeonWhiteCyan);
            MakeProp("MetroTrainAccent", parent, new Vector3(-6f, viaductY + 1.35f, viaductZ - 1.32f), new Vector3(25.5f, 0.14f, 0.06f), p.NeonAmber);

            foreach (float px in new[] { -26f, -8f, 10f, 28f })
            {
                MakeProp("MetroPier", parent, new Vector3(px, viaductY * 0.5f, viaductZ), new Vector3(1.8f, viaductY, 2.4f), p.ConcreteWall);
            }
        }

        private static void BuildStreetLamp(Transform parent, Vector3 pos, float yRot, Palette p)
        {
            var lamp = new GameObject("StreetLamp");
            lamp.transform.SetParent(parent, false);
            lamp.transform.position = pos;
            lamp.transform.rotation = Quaternion.Euler(0f, yRot, 0f);

            MakeProp("Pole", lamp.transform, new Vector3(0f, 2.2f, 0f), new Vector3(0.16f, 4.4f, 0.16f), p.DarkSteel);
            MakeProp("Arm", lamp.transform, new Vector3(0f, 4.35f, -0.55f), new Vector3(0.14f, 0.14f, 1.25f), p.DarkSteel);
            MakeProp("Bulb", lamp.transform, new Vector3(0f, 4.24f, -0.95f), new Vector3(0.45f, 0.08f, 0.28f), p.NeonWhiteCyan);
        }

        private static void BuildNeonBillboard(Transform parent, Vector3 pos, float yRot, Material signMat, Material trimMat, Palette p)
        {
            var board = new GameObject("NeonBillboard");
            board.transform.SetParent(parent, false);
            board.transform.position = pos;
            board.transform.rotation = Quaternion.Euler(0f, yRot, 0f);

            MakeProp("LegL", board.transform, new Vector3(-2.1f, -1.6f, 0f), new Vector3(0.22f, 2.6f, 0.22f), p.DarkSteel);
            MakeProp("LegR", board.transform, new Vector3(2.1f, -1.6f, 0f), new Vector3(0.22f, 2.6f, 0.22f), p.DarkSteel);
            MakeProp("Frame", board.transform, Vector3.zero, new Vector3(5.6f, 2.6f, 0.28f), p.DarkSteel);
            MakeProp("Face", board.transform, new Vector3(0f, 0f, -0.16f), new Vector3(5.2f, 2.2f, 0.04f), signMat);
            MakeProp("TrimTop", board.transform, new Vector3(0f, 1.32f, -0.1f), new Vector3(5.7f, 0.09f, 0.18f), trimMat);
            MakeProp("TrimBot", board.transform, new Vector3(0f, -1.32f, -0.1f), new Vector3(5.7f, 0.09f, 0.18f), trimMat);
        }

        #endregion

        #region Night City Skyline

        private static void BuildCitySkyline(float half, Transform parent, Palette p)
        {
            var rng = new Random(202611);
            Material[] buildingMats = { p.SkyscraperCyan, p.SkyscraperAmber, p.SkyscraperViolet };
            Material[] crownMats = { p.NeonCyan, p.NeonAmber, p.NeonMagenta };

            // North backdrop skyline (visible across the upper background of the camera view!)
            for (float x = -58f; x <= 58f; x += 11.5f)
            {
                float z = half + 25f + (float)rng.NextDouble() * 14f;
                float h = 24f + (float)rng.NextDouble() * 38f;
                float w = 8f + (float)rng.NextDouble() * 4.5f;
                float d = 8f + (float)rng.NextDouble() * 4.5f;
                int idx = rng.Next(buildingMats.Length);
                SpawnSkyscraper(parent, new Vector3(x + (float)(rng.NextDouble() - 0.5) * 2.5f, -4f, z), w, h, d, buildingMats[idx], crownMats[idx], p, rng);
            }

            // Secondary far North layer for deep megacity horizon
            for (float x = -66f; x <= 66f; x += 13f)
            {
                float z = half + 44f + (float)rng.NextDouble() * 16f;
                float h = 36f + (float)rng.NextDouble() * 42f;
                float w = 10f + (float)rng.NextDouble() * 5f;
                float d = 10f + (float)rng.NextDouble() * 5f;
                int idx = rng.Next(buildingMats.Length);
                SpawnSkyscraper(parent, new Vector3(x, -4f, z), w, h, d, buildingMats[idx], crownMats[idx], p, rng);
            }

            // East & West flank skyscrapers
            for (float z = -12f; z <= half + 22f; z += 12.5f)
            {
                int idxE = rng.Next(buildingMats.Length);
                SpawnSkyscraper(parent, new Vector3(half + 26f + (float)rng.NextDouble() * 10f, -4f, z),
                    9f + (float)rng.NextDouble() * 4f, 22f + (float)rng.NextDouble() * 32f, 9f + (float)rng.NextDouble() * 4f,
                    buildingMats[idxE], crownMats[idxE], p, rng);

                int idxW = rng.Next(buildingMats.Length);
                SpawnSkyscraper(parent, new Vector3(-half - 26f - (float)rng.NextDouble() * 10f, -4f, z),
                    9f + (float)rng.NextDouble() * 4f, 22f + (float)rng.NextDouble() * 32f, 9f + (float)rng.NextDouble() * 4f,
                    buildingMats[idxW], crownMats[idxW], p, rng);
            }
        }

        private static void SpawnSkyscraper(Transform parent, Vector3 basePos, float w, float h, float d,
            Material facadeMat, Material crownMat, Palette p, Random rng)
        {
            var b = new GameObject("Skyscraper");
            b.transform.SetParent(parent, false);
            b.transform.position = basePos;

            // Main tower body
            MakeProp("Body", b.transform, Vector3.up * (h * 0.5f), new Vector3(w, h, d), facadeMat);

            // Stepped top penthouse & glowing neon crown strip
            float topW = w * 0.72f;
            float topD = d * 0.72f;
            float topH = Mathf.Min(7f, h * 0.18f);
            MakeProp("Penthouse", b.transform, Vector3.up * (h + topH * 0.5f), new Vector3(topW, topH, topD), p.DarkSteel);
            MakeProp("CrownNeon", b.transform, Vector3.up * (h + 0.15f), new Vector3(w + 0.25f, 0.35f, d + 0.25f), crownMat);

            // Optional tall communication spire with red aviation beacon on taller buildings
            if (h > 34f && rng.NextDouble() > 0.35)
            {
                float spireH = 6f + (float)rng.NextDouble() * 5f;
                MakeProp("Spire", b.transform, Vector3.up * (h + topH + spireH * 0.5f), new Vector3(0.25f, spireH, 0.25f), p.DarkSteel);
                MakeProp("Beacon", b.transform, Vector3.up * (h + topH + spireH + 0.25f), new Vector3(0.55f, 0.55f, 0.55f), p.NeonRedBeacon);
            }
        }

        #endregion

        #region Atmosphere, Lighting & Camera Post-Processing

        private static void ConfigureAtmosphereAndLighting(Transform envRoot, float half)
        {
            // Moonlight directional light (cool night blue, crisp soft shadows for readability)
            GameObject dirLightGo = GameObject.Find("Directional Light");
            if (dirLightGo != null)
            {
                var light = dirLightGo.GetComponent<Light>();
                if (light != null)
                {
                    light.type = LightType.Directional;
                    light.color = new Color(0.56f, 0.70f, 1.0f);
                    light.intensity = 1.05f;
                    light.shadows = LightShadows.Soft;
                }
                dirLightGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            }

            // Center overhead arena key light so Kaelen & horde are cleanly lit against the dark floor
            var centerLightGo = new GameObject("ArenaCoreLight");
            centerLightGo.transform.SetParent(envRoot, false);
            centerLightGo.transform.position = new Vector3(0f, 11f, 0f);
            var centerLight = centerLightGo.AddComponent<Light>();
            centerLight.type = LightType.Point;
            centerLight.color = new Color(0.75f, 0.88f, 1f);
            centerLight.intensity = 42f;
            centerLight.range = 34f;
            centerLight.shadows = LightShadows.None;

            // Night sky, flat midnight ambient & smooth distant city fog
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.24f, 0.29f, 0.44f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.03f, 0.05f, 0.11f);
            RenderSettings.fogDensity = 0.0085f;

            // Camera background & URP post-processing (Bloom + ACES Tonemapping)
            GameObject camGo = GameObject.Find("Main Camera");
            if (camGo != null)
            {
                var cam = camGo.GetComponent<Camera>();
                if (cam != null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = new Color(0.024f, 0.035f, 0.082f);
                    cam.farClipPlane = 220f;
                }
                var urpCam = camGo.GetComponent<UniversalAdditionalCameraData>();
                if (urpCam == null) urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
                urpCam.renderPostProcessing = true;
            }

            // Global Post-Processing Volume using SampleSceneProfile (Bloom + Vignette + ACES)
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                var volGo = new GameObject("NightPostProcessVolume");
                volGo.transform.SetParent(envRoot, false);
                var vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.priority = 1f;
                vol.sharedProfile = profile;
            }
        }

        #endregion

        #region Procedural Textures & Materials

        private sealed class Palette
        {
            public Material ArenaFloor;
            public Material ConcreteWall;
            public Material ConcreteTrim;
            public Material DarkSteel;
            public Material Asphalt;
            public Material NeonCyan;
            public Material NeonWhiteCyan;
            public Material NeonMagenta;
            public Material NeonAmber;
            public Material NeonRedBeacon;
            public Material SkyscraperCyan;
            public Material SkyscraperAmber;
            public Material SkyscraperViolet;
            public Material NeonSignHunter;
        }

        private static Palette CreateOrLoadPalette()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? AssetDatabase.LoadAssetAtPath<Shader>(LitShaderPath);

            // Generate crisp procedural PNGs
            Texture2D floorAlbedo = SaveTexture("ArenaFloor_Albedo", GenerateArenaFloorTexture(1024, emissionPass: false));
            Texture2D floorEmission = SaveTexture("ArenaFloor_Emission", GenerateArenaFloorTexture(1024, emissionPass: true));
            Texture2D wallAlbedo = SaveTexture("ConcreteWall_Albedo", GenerateConcreteTexture(512), wrapRepeat: true);
            Texture2D signTex = SaveTexture("NeonSign_Hunter", GenerateNeonSignTexture(512, 256));

            Texture2D skyAlbedo = SaveTexture("Skyscraper_Albedo", GenerateSkyscraperFacade(512, emissionPass: false, accentHue: 0.55f), wrapRepeat: true);
            Texture2D skyEmisCyan = SaveTexture("Skyscraper_EmisCyan", GenerateSkyscraperFacade(512, emissionPass: true, accentHue: 0.55f), wrapRepeat: true);
            Texture2D skyEmisAmber = SaveTexture("Skyscraper_EmisAmber", GenerateSkyscraperFacade(512, emissionPass: true, accentHue: 0.11f), wrapRepeat: true);
            Texture2D skyEmisViolet = SaveTexture("Skyscraper_EmisViolet", GenerateSkyscraperFacade(512, emissionPass: true, accentHue: 0.78f), wrapRepeat: true);

            return new Palette
            {
                ArenaFloor = MakeTexturedMat("ArenaFloor", lit, new Color(0.95f, 0.98f, 1f), floorAlbedo, floorEmission,
                    new Color(0.35f, 1.35f, 2.2f), metallic: 0.25f, smoothness: 0.56f),
                ConcreteWall = MakeTexturedMat("ArenaWallConcrete", lit, new Color(0.55f, 0.60f, 0.70f), wallAlbedo, null,
                    Color.black, metallic: 0.08f, smoothness: 0.22f, tiling: new Vector2(8f, 1f)),
                ConcreteTrim = MakeMat("ArenaConcreteTrim", lit, new Color(0.18f, 0.20f, 0.26f), metallic: 0.25f, smoothness: 0.35f),
                DarkSteel = MakeMat("ArenaDarkSteel", lit, new Color(0.08f, 0.10f, 0.14f), metallic: 0.65f, smoothness: 0.52f),
                Asphalt = MakeMat("CityNightAsphalt", lit, new Color(0.06f, 0.07f, 0.10f), metallic: 0.05f, smoothness: 0.30f),
                NeonCyan = MakeEmissiveMat("ArenaNeonCyan", lit, new Color(0.1f, 0.8f, 1f), new Color(0.25f, 1.75f, 2.6f)),
                NeonWhiteCyan = MakeEmissiveMat("ArenaNeonWhiteCyan", lit, new Color(0.8f, 0.95f, 1f), new Color(1.6f, 2.1f, 2.5f)),
                NeonMagenta = MakeEmissiveMat("ArenaNeonMagenta", lit, new Color(0.95f, 0.25f, 0.85f), new Color(2.1f, 0.45f, 1.8f)),
                NeonAmber = MakeEmissiveMat("ArenaNeonAmber", lit, new Color(1f, 0.72f, 0.18f), new Color(2.0f, 1.25f, 0.22f)),
                NeonRedBeacon = MakeEmissiveMat("ArenaRedBeacon", lit, new Color(1f, 0.15f, 0.15f), new Color(2.8f, 0.25f, 0.25f)),
                SkyscraperCyan = MakeTexturedMat("SkyscraperCyan", lit, Color.white, skyAlbedo, skyEmisCyan,
                    new Color(1.3f, 1.45f, 1.65f), metallic: 0.45f, smoothness: 0.72f, tiling: new Vector2(1.5f, 4f)),
                SkyscraperAmber = MakeTexturedMat("SkyscraperAmber", lit, Color.white, skyAlbedo, skyEmisAmber,
                    new Color(1.5f, 1.35f, 1.15f), metallic: 0.45f, smoothness: 0.72f, tiling: new Vector2(1.5f, 4f)),
                SkyscraperViolet = MakeTexturedMat("SkyscraperViolet", lit, Color.white, skyAlbedo, skyEmisViolet,
                    new Color(1.4f, 1.25f, 1.65f), metallic: 0.45f, smoothness: 0.72f, tiling: new Vector2(1.5f, 4f)),
                NeonSignHunter = MakeTexturedMat("NeonSignHunter", lit, Color.white, signTex, signTex,
                    new Color(1.6f, 1.6f, 1.8f), metallic: 0.1f, smoothness: 0.4f),
            };
        }

        private static Texture2D GenerateArenaFloorTexture(int size, bool emissionPass)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = emissionPass ? "FloorE" : "FloorA" };
            var pixels = new Color32[size * size];
            float inv = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) * inv;
                float worldZ = (v - 0.5f) * 40f; // -20 .. +20
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) * inv;
                    float worldX = (u - 0.5f) * 40f; // -20 .. +20

                    float rDist = Mathf.Sqrt(worldX * worldX + worldZ * worldZ);
                    float maxAxis = Mathf.Max(Mathf.Abs(worldX), Mathf.Abs(worldZ));
                    float angle = Mathf.Atan2(worldZ, worldX);

                    // Subtle deterministic stone grain + 2m tiled expansion grid
                    float grain = Hash01(x, y) * 0.025f;
                    float tileX = Mathf.Abs(Mathf.Repeat(worldX + 20f, 2f) - 1f);
                    float tileZ = Mathf.Abs(Mathf.Repeat(worldZ + 20f, 2f) - 1f);
                    bool tileSeam = tileX > 0.965f || tileZ > 0.965f;

                    // Outer hazard chevron rim (18.4m .. 19.35m)
                    bool hazardBand = maxAxis >= 18.4f && maxAxis <= 19.35f;
                    bool hazardYellow = hazardBand && Mathf.Repeat((worldX + worldZ) * 0.75f, 1f) < 0.5f;

                    // Neon circuit markings (center hub, 6m trap ring, 14m combat ring, 4 cardinal spokes, outer cyan border)
                    bool outerBorderGlow = Mathf.Abs(maxAxis - 18.15f) < 0.10f;
                    bool ring6m = Mathf.Abs(rDist - 6.0f) < 0.12f;
                    bool ring14m = Mathf.Abs(rDist - 14.0f) < 0.11f;
                    bool hubRing = Mathf.Abs(rDist - 1.85f) < 0.12f;
                    bool hubCore = rDist < 0.45f;

                    // Octagon framing inside 14m
                    float octDist = Mathf.Max(Mathf.Abs(worldX), Mathf.Abs(worldZ));
                    float octDiag = (Mathf.Abs(worldX) + Mathf.Abs(worldZ)) * 0.7071f;
                    float octShape = Mathf.Max(octDist, octDiag);
                    bool octagonGlow = Mathf.Abs(octShape - 11.8f) < 0.09f;

                    // Radial spokes & tick marks
                    float spokeMod = Mathf.Abs(Mathf.Sin(angle * 2f)); // 0 along N/S/E/W axes
                    bool cardinalSpoke = rDist > 2.0f && rDist < 18.0f && spokeMod * rDist < 0.075f;
                    bool ringTicks = Mathf.Abs(rDist - 6.45f) < 0.25f && Mathf.Abs(Mathf.Sin(angle * 12f)) < 0.08f;

                    // Monster Gate spawn pad grates at +-17.2m on N/E/W/S
                    bool gatePad = (Mathf.Abs(worldX) < 2.2f && Mathf.Abs(Mathf.Abs(worldZ) - 17.2f) < 1.1f) ||
                                   (Mathf.Abs(worldZ) < 2.2f && Mathf.Abs(Mathf.Abs(worldX) - 17.2f) < 1.1f);
                    bool gateGrateLine = gatePad && Mathf.Repeat((worldX + worldZ) * 3.5f, 1f) < 0.35f;

                    if (emissionPass)
                    {
                        Color em = Color.black;
                        if (outerBorderGlow || hubRing || ring6m) em = new Color(0.25f, 0.85f, 1f);
                        else if (octagonGlow || ringTicks) em = new Color(0.14f, 0.55f, 0.85f);
                        else if (ring14m || cardinalSpoke) em = new Color(0.10f, 0.38f, 0.62f);
                        else if (hubCore) em = new Color(0.45f, 0.95f, 1f);
                        else if (hazardYellow) em = new Color(0.32f, 0.20f, 0.02f);
                        pixels[y * size + x] = em;
                    }
                    else
                    {
                        Color baseCol = new Color(0.085f + grain, 0.098f + grain, 0.132f + grain);
                        if (tileSeam) baseCol *= 0.65f;
                        if (rDist < 14.0f) baseCol = Color.Lerp(baseCol, new Color(0.065f + grain, 0.078f + grain, 0.112f + grain), 0.55f);
                        if (gatePad) baseCol = gateGrateLine ? new Color(0.04f, 0.05f, 0.07f) : new Color(0.14f, 0.16f, 0.20f);
                        if (hazardBand) baseCol = hazardYellow ? new Color(0.75f, 0.54f, 0.08f) : new Color(0.06f, 0.06f, 0.07f);
                        if (outerBorderGlow || hubRing || ring6m || hubCore) baseCol = new Color(0.30f, 0.88f, 1f);
                        else if (octagonGlow || ring14m || cardinalSpoke || ringTicks) baseCol = new Color(0.20f, 0.60f, 0.88f);

                        baseCol.a = 1f;
                        pixels[y * size + x] = baseCol;
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D GenerateConcreteTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "ConcreteWall" };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                float dirtGrad = Mathf.Lerp(0.68f, 1.05f, v);
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float g = Hash01(x, y) * 0.06f;
                    bool panelSeam = Mathf.Repeat(u * 4f, 1f) < 0.03f || Mathf.Repeat(v * 2f, 1f) < 0.035f;
                    float c = (0.20f + g) * dirtGrad * (panelSeam ? 0.55f : 1f);
                    pixels[y * size + x] = new Color(c * 0.92f, c * 0.96f, c * 1.08f, 1f);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D GenerateSkyscraperFacade(int size, bool emissionPass, float accentHue)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var pixels = new Color32[size * size];
            int cols = 16;
            int rows = 32;
            var rng = new Random(Mathf.RoundToInt(accentHue * 1000f) + 77);
            bool[,] litMap = new bool[cols, rows];
            Color[,] winColors = new Color[cols, rows];

            for (int r = 0; r < rows; r++)
            {
                bool floorLitBand = rng.NextDouble() > 0.25;
                for (int c = 0; c < cols; c++)
                {
                    bool lit = floorLitBand && rng.NextDouble() > 0.52;
                    litMap[c, r] = lit;
                    if (lit)
                    {
                        double roll = rng.NextDouble();
                        if (roll < 0.45) winColors[c, r] = new Color(1.0f, 0.84f, 0.52f); // warm apartment/office
                        else if (roll < 0.82) winColors[c, r] = new Color(0.75f, 0.90f, 1.0f); // cool office fluorescent
                        else winColors[c, r] = Color.HSVToRGB(accentHue, 0.78f, 1.0f); // neon accent floor
                    }
                }
            }

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size * rows;
                int r = Mathf.Clamp((int)v, 0, rows - 1);
                float fv = v - r;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size * cols;
                    int c = Mathf.Clamp((int)u, 0, cols - 1);
                    float fu = u - c;

                    bool inWindow = fu > 0.16f && fu < 0.84f && fv > 0.22f && fv < 0.78f;
                    if (emissionPass)
                    {
                        pixels[y * size + x] = (inWindow && litMap[c, r]) ? winColors[c, r] : Color.black;
                    }
                    else
                    {
                        if (!inWindow)
                        {
                            pixels[y * size + x] = new Color(0.05f, 0.06f, 0.09f, 1f);
                        }
                        else if (litMap[c, r])
                        {
                            pixels[y * size + x] = winColors[c, r];
                        }
                        else
                        {
                            pixels[y * size + x] = new Color(0.08f, 0.11f, 0.16f, 1f);
                        }
                    }
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D GenerateNeonSignTexture(int w, int h)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "NeonSign" };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)h;
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w;
                    Color c = new Color(0.03f, 0.05f, 0.10f, 1f);

                    // Top and bottom cyber bars
                    if (v > 0.86f && v < 0.92f) c = new Color(0.25f, 0.90f, 1.0f);
                    else if (v > 0.08f && v < 0.14f) c = new Color(0.95f, 0.25f, 0.85f);

                    // Left glowing Hunter diamond emblem
                    Vector2 dp = new Vector2((u - 0.18f) * 2f, v - 0.5f);
                    float d = Mathf.Abs(dp.x) + Mathf.Abs(dp.y);
                    if (Mathf.Abs(d - 0.22f) < 0.035f || d < 0.08f) c = new Color(0.30f, 0.92f, 1.0f);

                    // Horizontal stylized data bars on the right
                    if (u > 0.36f && u < 0.90f)
                    {
                        if (Mathf.Abs(v - 0.65f) < 0.045f) c = new Color(0.90f, 0.96f, 1.0f);
                        else if (Mathf.Abs(v - 0.48f) < 0.035f && u < 0.78f) c = new Color(0.30f, 0.85f, 1.0f);
                        else if (Mathf.Abs(v - 0.33f) < 0.03f && u < 0.66f) c = new Color(0.95f, 0.35f, 0.85f);
                    }
                    c.a = 1f;
                    pixels[y * w + x] = c;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D SaveTexture(string fileName, Texture2D raw, bool wrapRepeat = false)
        {
            string path = $"{TexturesFolder}/{fileName}.png";
            byte[] png = raw.EncodeToPNG();
            Object.DestroyImmediate(raw);
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = wrapRepeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                importer.anisoLevel = 8;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material MakeMat(string name, Shader shader, Color color, float metallic, float smoothness)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            mat.SetColor(BaseColorId, color);
            mat.SetFloat(MetallicId, metallic);
            mat.SetFloat(SmoothnessId, smoothness);
            mat.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material MakeEmissiveMat(string name, Shader shader, Color baseColor, Color emissionColor)
        {
            Material mat = MakeMat(name, shader, baseColor, 0.1f, 0.6f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor(EmissionColorId, emissionColor);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material MakeTexturedMat(string name, Shader shader, Color baseColor, Texture2D albedo,
            Texture2D emissionMap, Color emissionColor, float metallic, float smoothness, Vector2? tiling = null)
        {
            Material mat = MakeMat(name, shader, baseColor, metallic, smoothness);
            mat.SetTexture(BaseMapId, albedo);
            Vector2 t = tiling ?? Vector2.one;
            mat.SetTextureScale(BaseMapId, t);

            if (emissionMap != null)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetTexture(EmissionMapId, emissionMap);
                mat.SetTextureScale(EmissionMapId, t);
                mat.SetColor(EmissionColorId, emissionColor);
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        #endregion

        #region Utilities

        private static void EnsureFolders()
        {
            EnsureFolder("Assets", "Textures");
            EnsureFolder("Assets/Textures", "Arena");
            EnsureFolder("Assets", "Materials");
            EnsureFolder("Assets/Materials", "Arena");
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }

        private static Transform CreateGroup(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static void MakeProp(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                Object.DestroyImmediate(col); // visual scenery never interferes with combat overlap queries or enemy pathing
            }
            go.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static float Hash01(int x, int y)
        {
            unchecked
            {
                int n = x * 374761393 + y * 668265263;
                n = (n ^ (n >> 13)) * 1274126177;
                n ^= n >> 16;
                return (n & 0x7fffffff) / (float)int.MaxValue;
            }
        }

        #endregion
    }
}
