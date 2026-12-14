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
    /// Dresses the 40x40m Arena scene as the "Night-City Underground Hunter Arena". The geometry is the Blender-made
    /// <c>Assets/Models/Arena/ArenaMap.fbx</c> (floor, walls, perimeter, plaza, metro, skyline), exported from the source
    /// file <c>art-source/arena/ArenaMap.blend</c> (kept outside Assets/ so Unity does not import it); this builder places it,
    /// keeps the gameplay Floor/Wall boxes as invisible colliders, and adds the lights, fog and post-processing.
    /// Player/enemy prefabs and the gameplay bounds are never changed. It runs only when called: from the menu,
    /// from <see cref="ArenaSceneBuilder"/>, or with <c>-executeMethod</c> (<see cref="BuildFromCommandLine"/>).
    /// </summary>
    public static class ArenaEnvironmentBuilder
    {
        private const string TexturesFolder = "Assets/Textures/Arena";
        private const string MaterialsFolder = "Assets/Materials/Arena";
        private const string ArenaModelPath = "Assets/Models/Arena/ArenaMap.fbx";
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

        [MenuItem("Tools/MicroArena/Build Night City Arena Map")]
        public static void BuildMenuCommand()
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid() || active.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            BuildCurrentArenaMap();
        }

        /// <summary>
        /// Entry point for <c>-batchmode -executeMethod</c>: opens the Arena scene, rebuilds the environment and saves
        /// the scene. Throws (non-zero exit) on failure.
        /// </summary>
        public static void BuildFromCommandLine()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            BuildCurrentArenaMap();
        }

        /// <summary>Rebuilds the environment in the active scene (expected to be the Arena scene) and saves it.</summary>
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
                if (!EditorSceneManager.SaveScene(active))
                {
                    throw new InvalidOperationException($"[ArenaEnvironmentBuilder] Could not save {active.path}.");
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[ArenaEnvironmentBuilder] Built Night-City Underground Hunter Arena map.");
        }

        /// <summary>Creates the arena textures and materials (the FBX's remap targets) without touching any scene.</summary>
        public static void EnsureAssetsReady()
        {
            EnsureFolders();
            EnsureArenaModelMaterials(CreateOrLoadPalette());
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Replaces the environment in the active scene: hides the Floor/Wall box renderers (their colliders stay),
        /// instantiates the arena FBX, adds the floodlight spots and configures atmosphere and post-processing.
        /// The FBX was modelled for a 40 m arena with 2 m x 1 m walls; other values log a warning.
        /// </summary>
        public static void ApplyToActiveScene(float arenaSize, float wallHeight, float wallThickness)
        {
            EnsureFolders();
            Palette palette = CreateOrLoadPalette();
            GameObject model = EnsureArenaModelMaterials(palette);

            if (!Mathf.Approximately(arenaSize, 40f) || !Mathf.Approximately(wallHeight, 2f) || !Mathf.Approximately(wallThickness, 1f))
            {
                Debug.LogWarning($"[ArenaEnvironmentBuilder] {ArenaModelPath} is modelled for a 40 m arena with 2 m x 1 m walls, " +
                                 $"but WaveConfig says {arenaSize} m, {wallHeight} m x {wallThickness} m. Re-export the model from Blender.");
            }

            // Clear any previous environment group
            GameObject existingEnv = GameObject.Find(EnvRootName);
            if (existingEnv != null)
            {
                Object.DestroyImmediate(existingEnv);
            }

            var envRoot = new GameObject(EnvRootName);
            float half = arenaSize * 0.5f;

            // 1. Gameplay Floor & 4 Walls become invisible colliders at their exact positions/sizes
            HideCoreFloorAndWalls(arenaSize, half, wallHeight, wallThickness);

            // 2. The Blender-made arena (floor, walls, perimeter, plaza, metro, skyline), no colliders
            var arena = (GameObject)PrefabUtility.InstantiatePrefab(model, envRoot.transform);
            arena.name = "ArenaMap";
            arena.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            arena.transform.localScale = Vector3.one;

            // 3. Spot lights in the four floodlight towers modelled in the FBX
            Transform lightsGroup = CreateGroup("FloodlightSpots", envRoot.transform);
            BuildFloodlightSpots(half, lightsGroup);

            // 4. Configure Night Atmosphere, Lighting, Fog, Camera Clear & URP Post-Processing Volume
            ConfigureAtmosphereAndLighting(envRoot.transform, half);
        }

        #region Core Floor & Walls

        private static void HideCoreFloorAndWalls(float size, float half, float height, float thickness)
        {
            HideBox("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(size, 0.2f, size));
            HideBox("Wall North", new Vector3(0f, height * 0.5f, half), new Vector3(size + thickness, height, thickness));
            HideBox("Wall South", new Vector3(0f, height * 0.5f, -half), new Vector3(size + thickness, height, thickness));
            HideBox("Wall East", new Vector3(half, height * 0.5f, 0f), new Vector3(thickness, height, size + thickness));
            HideBox("Wall West", new Vector3(-half, height * 0.5f, 0f), new Vector3(thickness, height, size + thickness));
        }

        // Keeps the box collider exactly where gameplay expects it; only its renderer is switched off.
        private static void HideBox(string name, Vector3 pos, Vector3 scale)
        {
            GameObject box = GameObject.Find(name);
            if (box == null)
            {
                Debug.LogWarning($"[ArenaEnvironmentBuilder] '{name}' not found; its collider is missing from the scene.");
                return;
            }
            box.transform.position = pos;
            box.transform.localScale = scale;
            var r = box.GetComponent<Renderer>();
            if (r != null) r.enabled = false;
        }

        #endregion

        #region Arena Model & Floodlights

        // Points the FBX's materials (named after the palette materials in Blender) at Assets/Materials/Arena.
        // The .meta already holds these remaps; this repairs them if the importer settings were reset.
        private static GameObject EnsureArenaModelMaterials(Palette palette)
        {
            var importer = AssetImporter.GetAtPath(ArenaModelPath) as ModelImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"[ArenaEnvironmentBuilder] Missing arena model {ArenaModelPath}. Export it from Blender first.");
            }

            var map = importer.GetExternalObjectMap();
            bool changed = false;
            foreach (Material mat in palette.All())
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), mat.name);
                if (!map.TryGetValue(id, out Object current) || current != mat)
                {
                    importer.AddRemap(id, mat);
                    changed = true;
                }
            }
            if (importer.addCollider || importer.importLights || importer.importCameras)
            {
                importer.addCollider = false; // gameplay collision is the Floor/Wall boxes only
                importer.importLights = false;
                importer.importCameras = false;
                changed = true;
            }
            if (changed)
            {
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(ArenaModelPath);
        }

        // Floodlight tower spots; tower bases and lamp head angles match the towers modelled in ArenaMap.fbx
        // (tall pair behind the North corners, low pair at the South corners to keep the camera clear).
        private static void BuildFloodlightSpots(float half, Transform parent)
        {
            AddFloodlightSpot(parent, new Vector3(-half - 1.2f, 0f, half + 1.2f), 7.5f, new Vector3(38f, 135f, 0f), true);
            AddFloodlightSpot(parent, new Vector3(half + 1.2f, 0f, half + 1.2f), 7.5f, new Vector3(38f, -135f, 0f), true);
            AddFloodlightSpot(parent, new Vector3(-half - 1.2f, 0f, -half - 1.2f), 3.4f, new Vector3(28f, 45f, 0f), false);
            AddFloodlightSpot(parent, new Vector3(half + 1.2f, 0f, -half - 1.2f), 3.4f, new Vector3(28f, -45f, 0f), false);
        }

        private static void AddFloodlightSpot(Transform parent, Vector3 towerBase, float height, Vector3 lampEuler, bool tall)
        {
            Quaternion lampRotation = Quaternion.Euler(lampEuler);
            var spotGo = new GameObject(tall ? "ArenaSpotLight_Tall" : "ArenaSpotLight_Low");
            spotGo.transform.SetParent(parent, false);
            spotGo.transform.SetPositionAndRotation(towerBase + Vector3.up * height + lampRotation * new Vector3(0f, 0f, 0.4f), lampRotation);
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

            public Material[] All() => new[]
            {
                ArenaFloor, ConcreteWall, ConcreteTrim, DarkSteel, Asphalt, NeonCyan, NeonWhiteCyan, NeonMagenta,
                NeonAmber, NeonRedBeacon, SkyscraperCyan, SkyscraperAmber, SkyscraperViolet, NeonSignHunter,
            };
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
            SetEmission(mat, false);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // URP Lit re-derives _EMISSION from the GI flags whenever it validates a material (BaseShaderGUI.SetMaterialKeywords:
        // enabled only if globalIlluminationFlags has AnyEmissive). Setting the keyword alone left EmissiveIsBlack in place,
        // so every editor load switched the neon off again and rewrote the .mat. Keyword and flag must change together.
        private static void SetEmission(Material mat, bool enabled)
        {
            if (enabled)
            {
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
        }

        private static Material MakeEmissiveMat(string name, Shader shader, Color baseColor, Color emissionColor)
        {
            Material mat = MakeMat(name, shader, baseColor, 0.1f, 0.6f);
            SetEmission(mat, true);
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
                SetEmission(mat, true);
                mat.SetTexture(EmissionMapId, emissionMap);
                mat.SetTextureScale(EmissionMapId, t);
                mat.SetColor(EmissionColorId, emissionColor);
            }
            else
            {
                SetEmission(mat, false);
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
