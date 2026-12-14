using System;
using System.Collections.Generic;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Feel;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Visuals;
using MicroArena.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace MicroArena.Gameplay.Editor
{
    /// <summary>
    /// Builds Assets/Scenes/MainMenu.unity featuring:
    /// - Left-side "SOLO-LEVELING" title, hunter menu tiles, interactive Status / Controls / Settings modals
    /// - Right-side live 3D Kaelen showcase standing on a Solo-Leveling glowing gate pedestal in a night city
    /// - Registers MainMenu.unity as index 0 in EditorBuildSettings ahead of Arena.unity.
    /// </summary>
    public static class MainMenuSceneBuilder
    {
        private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
        private const string ArenaScenePath = "Assets/Scenes/Arena.unity";
        private const string KaelenPrefabPath = "Assets/Prefabs/Kaelen.prefab";
        private const string PlayerConfigPath = "Assets/Data/PlayerConfig.asset";
        private const string SoulBurstConfigPath = "Assets/Data/SoulBurstConfig.asset";
        private const string RegularFontPath = "Assets/Fonts/BeVietnamPro/BeVietnamPro-Regular SDF.asset";
        private const string BoldFontPath = "Assets/Fonts/BeVietnamPro/BeVietnamPro-Bold SDF.asset";
        private const string VolumeProfilePath = "Assets/Settings/SampleSceneProfile.asset";
        private const string MatsFolder = "Assets/Materials/Arena";

        [MenuItem("Tools/MicroArena/Build Main Menu Scene")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            ArenaEnvironmentBuilder.EnsureAssetsReady();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildAtmosphereAndCamera();
            BuildShowcaseStage();
            MainMenuShowcase showcase = BuildKaelenShowcase();
            BuildMainMenuUi(showcase);
            AudioSceneSetup.ApplyToMainMenu(scene, AudioSceneSetup.EnsureConfig()); // polish T3: menu music + UI sounds

            EditorSceneManager.SaveScene(scene, MainMenuScenePath);
            UpdateBuildSettings();
            AssetDatabase.SaveAssets();

            Debug.Log("[MainMenuSceneBuilder] Built Assets/Scenes/MainMenu.unity and updated Build Settings.");
        }

        private static void BuildAtmosphereAndCamera()
        {
            // Moonlight key directional light angled to sculpt Kaelen cleanly
            var dirGo = new GameObject("Directional Light");
            var dir = dirGo.AddComponent<Light>();
            dir.type = LightType.Directional;
            dir.color = new Color(0.70f, 0.80f, 1.0f);
            dir.intensity = 1.15f;
            dir.shadows = LightShadows.Soft;
            dirGo.transform.rotation = Quaternion.Euler(34f, -38f, 0f);

            // Warm front-left key fill so Kaelen's outfit, glasses and yellow pants read vibrantly
            CreatePointLight("KaelenFrontFill", new Vector3(-0.2f, 2.0f, -2.5f), new Color(1.0f, 0.94f, 0.88f), 11f, 7.5f);

            // Cool cyan rim light behind right shoulder for Hero Solo-Leveling silhouette glow
            CreatePointLight("KaelenCyanRim", new Vector3(2.4f, 2.2f, 1.6f), new Color(0.24f, 0.86f, 1.0f), 16f, 6.5f);

            // Violet under-glow from pedestal onto boots & floor
            CreatePointLight("PedestalGlowLight", new Vector3(1.18f, 0.35f, 0f), new Color(0.45f, 0.35f, 1.0f), 9f, 5.5f);

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.26f, 0.31f, 0.45f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.024f, 0.036f, 0.095f);
            RenderSettings.fogDensity = 0.017f;

            // Hero portrait camera framing Kaelen cleanly on the right half
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.08f);
            cam.fieldOfView = 34f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 180f;
            camGo.transform.position = new Vector3(0f, 1.32f, -4.65f);
            camGo.transform.LookAt(new Vector3(0f, 1.05f, 0f));

            camGo.AddComponent<AudioListener>();
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                var volGo = new GameObject("MenuPostProcessVolume");
                var vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.priority = 1f;
                vol.sharedProfile = profile;
            }
        }

        private static void CreatePointLight(string name, Vector3 pos, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private static void BuildShowcaseStage()
        {
            var root = new GameObject("MenuEnvironment");

            Material floorMat = LoadMat("CityNightAsphalt");
            Material darkSteel = LoadMat("ArenaDarkSteel");
            Material concrete = LoadMat("ArenaWallConcrete");
            Material neonCyan = LoadMat("ArenaNeonCyan");
            Material neonMagenta = LoadMat("ArenaNeonMagenta");
            Material neonAmber = LoadMat("ArenaNeonAmber");
            Material hunterSign = LoadMat("NeonSignHunter");
            Material[] skyMats = { LoadMat("SkyscraperCyan"), LoadMat("SkyscraperAmber"), LoadMat("SkyscraperViolet") };
            Material[] crownMats = { neonCyan, neonAmber, neonMagenta };

            // Rooftop / underground wet concrete ground plane
            MakeBox("FloorDeck", root.transform, new Vector3(0f, -0.35f, 12f), new Vector3(90f, 0.4f, 70f), floorMat);

            // Distant Gate Arch framing the right-side hero pedestal (z = 4.6)
            float stageX = 1.18f;
            MakeBox("GatePillar_L", root.transform, new Vector3(stageX - 2.3f, 2.2f, 4.6f), new Vector3(0.7f, 5.0f, 0.9f), darkSteel);
            MakeBox("GatePillar_R", root.transform, new Vector3(stageX + 2.3f, 2.2f, 4.6f), new Vector3(0.7f, 5.0f, 0.9f), darkSteel);
            MakeBox("GateHeader", root.transform, new Vector3(stageX, 4.75f, 4.6f), new Vector3(5.6f, 0.7f, 1.0f), darkSteel);
            MakeBox("GateNeon_InnerL", root.transform, new Vector3(stageX - 1.92f, 2.2f, 4.15f), new Vector3(0.08f, 4.4f, 0.08f), neonCyan);
            MakeBox("GateNeon_InnerR", root.transform, new Vector3(stageX + 1.92f, 2.2f, 4.15f), new Vector3(0.08f, 4.4f, 0.08f), neonCyan);
            MakeBox("GateNeon_Top", root.transform, new Vector3(stageX, 4.38f, 4.15f), new Vector3(3.9f, 0.1f, 0.1f), neonMagenta);

            // Subtle Hunter billboard hanging over right background
            MakeBox("GateSign", root.transform, new Vector3(stageX, 5.45f, 4.1f), new Vector3(3.6f, 1.25f, 0.08f), hunterSign);

            // Rooftop railing strips
            MakeBox("EdgeStrip", root.transform, new Vector3(6f, -0.14f, 8.5f), new Vector3(44f, 0.06f, 0.14f), neonCyan);
            MakeBox("SideRail", root.transform, new Vector3(stageX, -0.1f, 8.5f), new Vector3(24f, 0.25f, 0.25f), concrete);

            // Night-City Skyline silhouettes behind Kaelen
            var rng = new Random(7711);
            for (float x = -18f; x <= 28f; x += 5.5f)
            {
                float z = 16f + (float)rng.NextDouble() * 14f;
                float h = 14f + (float)rng.NextDouble() * 24f;
                float w = 3.8f + (float)rng.NextDouble() * 2.4f;
                float d = 3.8f + (float)rng.NextDouble() * 2.4f;
                int idx = rng.Next(skyMats.Length);
                MakeBox("CityTower", root.transform, new Vector3(x, h * 0.5f - 2f, z), new Vector3(w, h, d), skyMats[idx]);
                MakeBox("CityCrown", root.transform, new Vector3(x, h - 1.9f, z), new Vector3(w + 0.15f, 0.25f, d + 0.15f), crownMats[idx]);
            }
        }

        private static MainMenuShowcase BuildKaelenShowcase()
        {
            Material darkSteel = LoadMat("ArenaDarkSteel");
            Material neonCyan = LoadMat("ArenaNeonCyan");
            Material neonMagenta = LoadMat("ArenaNeonMagenta");

            // Pedestal root located cleanly in the right half of camera view (x = +1.18m)
            var pedestalRoot = new GameObject("KaelenStage");
            pedestalRoot.transform.position = new Vector3(1.18f, 0f, 0f);

            // Multi-tier sleek hex/cylindrical Gate Pedestal
            MakeCylinder("PedestalOuterBase", pedestalRoot.transform, new Vector3(0f, -0.12f, 0f), new Vector3(2.35f, 0.11f, 2.35f), darkSteel);
            MakeCylinder("PedestalDeck", pedestalRoot.transform, new Vector3(0f, -0.048f, 0f), new Vector3(1.75f, 0.04f, 1.75f), darkSteel);

            // Glowing concentric pulse ring
            GameObject pulseRing = MakeCylinder("PedestalPulseRing", pedestalRoot.transform, new Vector3(0f, -0.025f, 0f), new Vector3(1.88f, 0.015f, 1.88f), neonCyan);
            MakeCylinder("PedestalInnerRing", pedestalRoot.transform, new Vector3(0f, -0.005f, 0f), new Vector3(1.22f, 0.008f, 1.22f), neonMagenta);

            // Orbiting Solo-Leveling mana shards around pedestal
            var orbitGroup = new GameObject("ManaOrbitGroup");
            orbitGroup.transform.SetParent(pedestalRoot.transform, false);
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.PI * 2f / 6f;
                float r = 1.32f;
                var pos = new Vector3(Mathf.Cos(angle) * r, 0.26f + (i % 2) * 0.18f, Mathf.Sin(angle) * r);
                GameObject shard = MakeBox($"ManaShard_{i}", orbitGroup.transform, pos, new Vector3(0.08f, 0.24f, 0.08f), i % 2 == 0 ? neonCyan : neonMagenta);
                shard.transform.localRotation = Quaternion.Euler(15f, -angle * Mathf.Rad2Deg, 22f);
            }

            // Turntable holds Kaelen cleanly centered at pedestal y = 0
            var turntable = new GameObject("KaelenTurntable");
            turntable.transform.SetParent(pedestalRoot.transform, false);
            turntable.transform.localPosition = Vector3.zero;

            GameObject kaelenPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KaelenPrefabPath);
            Animator modelAnimator = null;
            if (kaelenPrefab != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(kaelenPrefab);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                inst.name = "KaelenShowcaseModel";
                inst.transform.SetParent(turntable.transform, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;

                // Strip gameplay & physics scripts so this menu copy strictly showcases visuals & animations
                StripComponent<PlayerController>(inst);
                StripComponent<AutoAttack>(inst);
                StripComponent<Dash>(inst);
                StripComponent<SoulBurst>(inst);
                StripComponent<Health>(inst);
                StripComponent<HitStop>(inst);
                StripComponent<PlayerAnimator>(inst);
                StripComponent<Collider>(inst);

                modelAnimator = inst.GetComponentInChildren<Animator>();
                if (modelAnimator != null)
                {
                    modelAnimator.applyRootMotion = false;
                }
            }
            else
            {
                Debug.LogWarning("[MainMenuSceneBuilder] Kaelen.prefab not found; showcase created without character prefab.");
            }

            var showcase = pedestalRoot.AddComponent<MainMenuShowcase>();
            showcase.Configure(modelAnimator, turntable.transform, orbitGroup.transform, pulseRing.transform, baseYaw: 158f);
            EditorUtility.SetDirty(showcase);
            return showcase;
        }

        private static void StripComponent<T>(GameObject go) where T : Component
        {
            T[] comps = go.GetComponentsInChildren<T>(true);
            for (int i = comps.Length - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(comps[i]);
            }
        }

        private static void BuildMainMenuUi(MainMenuShowcase showcase)
        {
            var uiGo = new GameObject("MainMenuController");
            var ctrl = uiGo.AddComponent<MainMenuController>();

            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(RegularFontPath);
            TMP_FontAsset boldFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BoldFontPath);
            PlayerConfig playerCfg = AssetDatabase.LoadAssetAtPath<PlayerConfig>(PlayerConfigPath);
            SoulBurstConfig soulCfg = AssetDatabase.LoadAssetAtPath<SoulBurstConfig>(SoulBurstConfigPath);

            ctrl.Configure(font, boldFont, playerCfg, soulCfg, showcase);
            EditorUtility.SetDirty(ctrl);
        }

        private static void UpdateBuildSettings()
        {
            var desired = new List<EditorBuildSettingsScene>();
            AddBuildScene(desired, MainMenuScenePath);
            AddBuildScene(desired, ArenaScenePath);

            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
            {
                if (existing.path == MainMenuScenePath || existing.path == ArenaScenePath) continue;
                desired.Add(existing);
            }

            EditorBuildSettings.scenes = desired.ToArray();
        }

        private static void AddBuildScene(List<EditorBuildSettingsScene> list, string path)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null)
            {
                list.Add(new EditorBuildSettingsScene(path, true));
            }
        }

        private static Material LoadMat(string name)
        {
            string path = $"{MatsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            return new Material(lit);
        }

        private static GameObject MakeBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject MakeCylinder(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }
    }
}
