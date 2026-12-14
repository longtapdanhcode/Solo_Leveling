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
            // 2048 px over 40 m (~2 cm/px), high-quality compression: at 1024 with default DXT the neon rings broke into blocks.
            GenerateArenaFloorTextures(FloorTextureSize, out Texture2D floorAlbedoRaw, out Texture2D floorEmissionRaw);
            Texture2D floorAlbedo = SaveTexture("ArenaFloor_Albedo", floorAlbedoRaw, highQuality: true);
            Texture2D floorEmission = SaveTexture("ArenaFloor_Emission", floorEmissionRaw, highQuality: true);
            Texture2D wallAlbedo = SaveTexture("ConcreteWall_Albedo", GenerateConcreteTexture(512), wrapRepeat: true);
            Texture2D signTex = SaveTexture("NeonSign_Hunter", GenerateNeonSignTexture(512, 256));

            Texture2D skyAlbedo = SaveTexture("Skyscraper_Albedo", GenerateSkyscraperFacade(512, emissionPass: false, accentHue: 0.55f), wrapRepeat: true);
            Texture2D skyEmisCyan = SaveTexture("Skyscraper_EmisCyan", GenerateSkyscraperFacade(512, emissionPass: true, accentHue: 0.55f), wrapRepeat: true);
            Texture2D skyEmisAmber = SaveTexture("Skyscraper_EmisAmber", GenerateSkyscraperFacade(512, emissionPass: true, accentHue: 0.11f), wrapRepeat: true);
            Texture2D skyEmisViolet = SaveTexture("Skyscraper_EmisViolet", GenerateSkyscraperFacade(512, emissionPass: true, accentHue: 0.78f), wrapRepeat: true);

            return new Palette
            {
                ArenaFloor = UseAlbedoAlphaSmoothness(MakeTexturedMat("ArenaFloor", lit, new Color(0.95f, 0.98f, 1f), floorAlbedo, floorEmission,
                    new Color(0.35f, 1.35f, 2.2f), metallic: 0.25f, smoothness: 1f)),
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

        // The floor texture spans the whole 40 m floor (u,v 0..1 -> -20..+20 m). Every marking is drawn from its distance in
        // metres with a one-pixel smoothstep edge, so rings stay round instead of stepping pixel by pixel (the old version
        // tested each pixel in or out). Albedo alpha carries smoothness (wet patches, matte seams) for the floor material.
        private const float FloorWorldSize = 40f;
        private const int FloorTextureSize = 2048;

        private static void GenerateArenaFloorTextures(int size, out Texture2D albedo, out Texture2D emission)
        {
            albedo = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "FloorA" };
            emission = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "FloorE" };
            var albedoPx = new Color32[size * size];
            var emissionPx = new Color32[size * size];
            float aa = FloorWorldSize / size; // edge softness: one pixel, in metres

            var neonBright = new Color(0.25f, 0.85f, 1f);
            var neonMid = new Color(0.14f, 0.55f, 0.85f);
            var neonDim = new Color(0.10f, 0.38f, 0.62f);
            var neonCore = new Color(0.45f, 0.95f, 1f);
            var hazardGlow = new Color(0.32f, 0.20f, 0.02f);
            var lineBright = new Color(0.30f, 0.88f, 1f);
            var lineMid = new Color(0.20f, 0.60f, 0.88f);

            for (int y = 0; y < size; y++)
            {
                float wz = ((y + 0.5f) / size - 0.5f) * FloorWorldSize;
                for (int x = 0; x < size; x++)
                {
                    float wx = ((x + 0.5f) / size - 0.5f) * FloorWorldSize;
                    float r = Mathf.Sqrt(wx * wx + wz * wz);
                    float ax = Mathf.Abs(wx);
                    float az = Mathf.Abs(wz);
                    float maxAxis = Mathf.Max(ax, az);
                    float angle = Mathf.Atan2(wz, wx);

                    // --- Neon markings: coverage 0..1 ---
                    float dBorder = Mathf.Abs(maxAxis - 18.15f);
                    float dRing6 = Mathf.Abs(r - 6.0f);
                    float dHub = Mathf.Abs(r - 1.85f);
                    float outerBorder = Line(dBorder, 0.10f, aa);
                    float ring6 = Line(dRing6, 0.12f, aa);
                    float hubRing = Line(dHub, 0.12f, aa);
                    float hubCore = Line(r, 0.45f, aa);
                    float ring14 = Line(Mathf.Abs(r - 14.0f), 0.11f, aa);

                    float octShape = Mathf.Max(maxAxis, (ax + az) * 0.7071f);
                    float octagon = Line(Mathf.Abs(octShape - 11.8f), 0.09f, aa);

                    float spoke = Line(Mathf.Min(ax, az), 0.04f, aa) * Band(r, 2.0f, 18.0f, aa);

                    const float tickStep = Mathf.PI / 12f; // 24 ticks, every 15 degrees
                    float tickAngle = Mathf.Repeat(angle, tickStep);
                    float tickDist = Mathf.Min(tickAngle, tickStep - tickAngle) * r;
                    float ticks = Line(tickDist, 0.045f, aa) * Band(r, 6.2f, 6.7f, aa);

                    float bright = Mathf.Max(Mathf.Max(outerBorder, hubRing), ring6);
                    float mid = Mathf.Max(octagon, ticks);
                    float dim = Mathf.Max(ring14, spoke);

                    // --- Hazard chevron rim (18.4 .. 19.35 m) ---
                    float hazardBand = Band(maxAxis, 18.4f, 19.35f, aa);
                    float hazardYellow = hazardBand * Stripe((wx + wz) * 0.75f, 0.5f, 0.75f * 1.41421f, aa);

                    // --- Monster gate grates at +-17.2 m ---
                    float padNS = BoxCoverage(ax - 2.2f, Mathf.Abs(az - 17.2f) - 1.1f, aa);
                    float padEW = BoxCoverage(az - 2.2f, Mathf.Abs(ax - 17.2f) - 1.1f, aa);
                    float gatePad = Mathf.Max(padNS, padEW);
                    float grate = gatePad * Stripe((wx + wz) * 3.5f, 0.35f, 3.5f * 1.41421f, aa);

                    // --- Floor panels: 2 m tiles, each a slightly different shade, bevelled seams ---
                    float tx = Mathf.Repeat(wx + 20f, 2f);
                    float tz = Mathf.Repeat(wz + 20f, 2f);
                    float edge = Mathf.Min(Mathf.Min(tx, 2f - tx), Mathf.Min(tz, 2f - tz));
                    float seam = Line(edge, 0.025f, aa);
                    float bevelLight = Mathf.Max(Band(tx, 0.025f, 0.075f, aa), Band(tz, 0.025f, 0.075f, aa));
                    float bevelShade = Mathf.Max(Band(2f - tx, 0.025f, 0.075f, aa), Band(2f - tz, 0.025f, 0.075f, aa));
                    int tileX = Mathf.FloorToInt((wx + 20f) / 2f);
                    int tileZ = Mathf.FloorToInt((wz + 20f) / 2f);
                    float tileTint = (Hash01(tileX * 7 + 3, tileZ * 13 + 5) - 0.5f) * 0.024f;

                    // --- Wear: grime patches, fine detail, short scratches, wet puddles ---
                    float grime = Fbm(wx * 0.35f, wz * 0.35f);
                    float detail = Fbm(wx * 2.2f + 11f, wz * 2.2f + 7f);
                    float scratch = Smooth01(0.80f, 0.90f, ValueNoise((wx * 0.7f + wz * 0.3f) * 0.8f, (wz * 0.7f - wx * 0.3f) * 14f));
                    float wet = Smooth01(0.58f, 0.72f, Fbm(wx * 0.18f + 31f, wz * 0.18f + 17f));
                    float grain = Hash01(x, y) * 0.012f;

                    // ----- Albedo (rgb) + smoothness (a) -----
                    float shade = 0.085f + grain + tileTint + (detail - 0.5f) * 0.03f + (grime - 0.5f) * 0.045f + scratch * 0.02f;
                    Color baseCol = new Color(shade, shade + 0.013f, shade + 0.047f);
                    float inner = 1f - Smooth01(13.9f, 14.1f, r); // the 14 m combat ring is a touch darker
                    baseCol = Color.Lerp(baseCol, baseCol * 0.8f, inner * 0.55f);
                    baseCol *= Mathf.Lerp(1f, 0.82f, wet);
                    baseCol += new Color(0.012f, 0.012f, 0.014f) * bevelLight;
                    baseCol *= 1f - 0.12f * bevelShade;
                    baseCol *= Mathf.Lerp(1f, 0.6f, seam);

                    Color pad = Color.Lerp(new Color(0.14f, 0.16f, 0.20f), new Color(0.04f, 0.05f, 0.07f), grate);
                    baseCol = Color.Lerp(baseCol, pad, gatePad);
                    Color hazard = Color.Lerp(new Color(0.06f, 0.06f, 0.07f), new Color(0.75f, 0.54f, 0.08f), hazardYellow / Mathf.Max(hazardBand, 1e-4f));
                    baseCol = Color.Lerp(baseCol, hazard * Mathf.Lerp(1f, 0.85f, grime), hazardBand);
                    baseCol = Color.Lerp(baseCol, lineMid, Mathf.Max(mid, dim));
                    baseCol = Color.Lerp(baseCol, lineBright, Mathf.Max(bright, hubCore));

                    float smooth = 0.42f + detail * 0.08f;
                    smooth = Mathf.Lerp(smooth, 0.88f, wet);
                    smooth = Mathf.Lerp(smooth, 0.20f, seam);
                    smooth = Mathf.Lerp(smooth, 0.35f, hazardBand);
                    smooth = Mathf.Lerp(smooth, 0.50f, gatePad);
                    smooth = Mathf.Lerp(smooth, 0.70f, Mathf.Max(Mathf.Max(bright, mid), Mathf.Max(dim, hubCore)));
                    baseCol.a = smooth;
                    albedoPx[y * size + x] = baseCol;

                    // ----- Emission: sharp line + a faint halo around the brightest rings -----
                    float dBright = Mathf.Min(dBorder, Mathf.Min(dRing6, dHub));
                    float halo = 0.10f * Mathf.Exp(-Mathf.Max(0f, dBright - 0.12f) / 0.3f);
                    Color em = neonBright * Mathf.Max(bright, halo);
                    em = Max(em, neonMid * mid);
                    em = Max(em, neonDim * dim);
                    em = Max(em, neonCore * hubCore);
                    em = Max(em, hazardGlow * hazardYellow);
                    em.a = 1f;
                    emissionPx[y * size + x] = em;
                }
            }

            albedo.SetPixels32(albedoPx);
            albedo.Apply(true);
            emission.SetPixels32(emissionPx);
            emission.Apply(true);
        }

        /// <summary>GLSL-style smoothstep (Mathf.SmoothStep interpolates between values instead).</summary>
        private static float Smooth01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Coverage of a line of half-width <paramref name="halfWidth"/> at distance <paramref name="dist"/>.</summary>
        private static float Line(float dist, float halfWidth, float aa) => 1f - Smooth01(halfWidth - aa, halfWidth + aa, dist);

        /// <summary>Coverage of <paramref name="v"/> lying between <paramref name="lo"/> and <paramref name="hi"/>.</summary>
        private static float Band(float v, float lo, float hi, float aa) => Smooth01(lo - aa, lo + aa, v) * (1f - Smooth01(hi - aa, hi + aa, v));

        /// <summary>Coverage of a box given its signed distances along two axes (negative inside).</summary>
        private static float BoxCoverage(float dx, float dz, float aa) => 1f - Smooth01(-aa, aa, Mathf.Max(dx, dz));

        /// <summary>Coverage of the "on" part (fraction <paramref name="duty"/>) of a stripe pattern of phase
        /// <paramref name="phase"/>; <paramref name="phasePerMetre"/> converts the phase distance to metres.</summary>
        private static float Stripe(float phase, float duty, float phasePerMetre, float aa)
        {
            float f = Mathf.Repeat(phase, 1f);
            float sd = f < duty ? -Mathf.Min(f, duty - f) : Mathf.Min(f - duty, 1f - f);
            return 1f - Smooth01(-aa, aa, sd / phasePerMetre);
        }

        /// <summary>Bilinear value noise in 0..1 on an integer lattice.</summary>
        private static float ValueNoise(float px, float pz)
        {
            int ix = Mathf.FloorToInt(px);
            int iz = Mathf.FloorToInt(pz);
            float fx = px - ix;
            float fz = pz - iz;
            fx = fx * fx * (3f - 2f * fx);
            fz = fz * fz * (3f - 2f * fz);
            float a = Hash01(ix, iz);
            float b = Hash01(ix + 1, iz);
            float c = Hash01(ix, iz + 1);
            float d = Hash01(ix + 1, iz + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
        }

        /// <summary>Three octaves of <see cref="ValueNoise"/>, normalised to 0..1.</summary>
        private static float Fbm(float px, float pz)
        {
            return (ValueNoise(px, pz) * 0.5f + ValueNoise(px * 2.03f, pz * 2.03f) * 0.25f + ValueNoise(px * 4.01f, pz * 4.01f) * 0.125f) / 0.875f;
        }

        private static Color Max(Color a, Color b) => new Color(Mathf.Max(a.r, b.r), Mathf.Max(a.g, b.g), Mathf.Max(a.b, b.b), Mathf.Max(a.a, b.a));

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

        private static Texture2D SaveTexture(string fileName, Texture2D raw, bool wrapRepeat = false, bool highQuality = false)
        {
            string path = $"{TexturesFolder}/{fileName}.png";
            int width = raw.width;
            byte[] png = raw.EncodeToPNG();
            Object.DestroyImmediate(raw);
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = wrapRepeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                importer.anisoLevel = 8;
                if (highQuality)
                {
                    importer.maxTextureSize = Mathf.Max(importer.maxTextureSize, width);
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.filterMode = FilterMode.Trilinear;
                }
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

        // Smoothness from the albedo alpha (scaled by _Smoothness). URP Lit derives the keyword from _SmoothnessTextureChannel
        // when it validates a material (LitGUI.SetMaterialKeywords, opaque only), so property and keyword are set together.
        private static Material UseAlbedoAlphaSmoothness(Material mat)
        {
            mat.SetFloat("_SmoothnessTextureChannel", 1f); // SmoothnessMapChannel.AlbedoAlpha
            mat.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            EditorUtility.SetDirty(mat);
            return mat;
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
