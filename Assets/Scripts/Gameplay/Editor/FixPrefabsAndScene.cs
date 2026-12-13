using System;
using System.Reflection;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Enemies;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Visuals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MicroArena.Gameplay.Editor
{
    [InitializeOnLoad]
    public static class FixPrefabsAndScene
    {
        static FixPrefabsAndScene()
        {
            EditorApplication.delayCall += RunIfEditMode;
        }

        private static void RunIfEditMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
            if (AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Dash_InPlace.anim") == null ||
                AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Attack_VoidWarden_InPlace.anim") == null)
            {
                Execute();
            }
        }

        [MenuItem("Tools/MicroArena/Fix Prefabs and Arena Scene")]
        public static void Execute()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            Debug.Log("=== FIX PREFABS AND SCENE START ===");
            try
            {
                ModelReplacer.EnsureInPlacePlayerAnimations();
                ModelReplacer.EnsureInPlaceBossAnimations();

                FixKaelenPrefab();
                FixEnemyPrefab("Assets/Prefabs/Crawler.prefab", "Assets/Models/Crawler/Crawler.fbx", "Assets/Animations/Crawler.controller");
                FixEnemyPrefab("Assets/Prefabs/VoidCaster.prefab", "Assets/Models/VoidCaster/VoidCaster.fbx", "Assets/Animations/VoidCaster.controller");
                FixEnemyPrefab("Assets/Prefabs/VolatileHusk.prefab", "Assets/Models/VolatileHusk/VolatileHusk.fbx", "Assets/Animations/VolatileHusk.controller");
                FixEnemyPrefab("Assets/Prefabs/GargoyleTyrant.prefab", "Assets/Models/GargoyleBoss/Gargoyle Boss.fbx", "Assets/Animations/GargoyleBoss.controller");
                FixEnemyPrefab("Assets/Prefabs/VoidWarden.prefab", "Assets/Models/VoidWardenBoss/Void Warden Boss.fbx", "Assets/Animations/VoidWardenBoss.controller");

                FixArenaScene();

                VerifyMovement();

                AssetDatabase.SaveAssets();
                Debug.Log("=== FIX PREFABS AND SCENE COMPLETE SUCCESSFULLY ===");
            }
            catch (Exception ex)
            {
                Debug.LogError($"FixPrefabsAndScene Exception: {ex}");
            }
        }

        private static void FixKaelenPrefab()
        {
            string prefabPath = "Assets/Prefabs/Kaelen.prefab";
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                // Remove root Animator if present
                var rootAnim = root.GetComponent<Animator>();
                if (rootAnim != null)
                {
                    UnityEngine.Object.DestroyImmediate(rootAnim);
                    Debug.Log("Removed Animator from Kaelen prefab root.");
                }

                // Check child Model
                Transform model = root.transform.Find("Model");
                if (model == null)
                {
                    var fbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Player/Player.fbx");
                    if (fbx != null)
                    {
                        var modelGo = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
                        modelGo.name = "Model";
                        modelGo.transform.localPosition = Vector3.zero;
                        modelGo.transform.localRotation = Quaternion.identity;
                        modelGo.transform.localScale = Vector3.one;
                        model = modelGo.transform;
                    }
                }

                if (model != null)
                {
                    var anim = model.GetComponent<Animator>();
                    if (anim == null) anim = model.gameObject.AddComponent<Animator>();
                    anim.avatar = AssetDatabase.LoadAssetAtPath<Avatar>("Assets/Models/Player/Player.fbx");
                    anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/Player.controller");
                    anim.applyRootMotion = false;
                    Debug.Log($"Configured Animator on Kaelen/Model (avatar={anim.avatar?.name}, ctrl={anim.runtimeAnimatorController?.name}).");
                }

                // Ensure PlayerAnimator on root
                var playerAnim = root.GetComponent<PlayerAnimator>();
                if (playerAnim == null)
                {
                    root.AddComponent<PlayerAnimator>();
                    Debug.Log("Added PlayerAnimator to Kaelen prefab root.");
                }

                // Ensure PlayerController has _actions assigned
                var controller = root.GetComponent<PlayerController>();
                if (controller != null)
                {
                    var so = new SerializedObject(controller);
                    var actionsProp = so.FindProperty("_actions");
                    if (actionsProp.objectReferenceValue == null)
                    {
                        actionsProp.objectReferenceValue = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
                        so.ApplyModifiedPropertiesWithoutUndo();
                        Debug.Log("Assigned InputSystem_Actions to PlayerController on Kaelen prefab.");
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Debug.Log("Saved Kaelen.prefab.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void FixEnemyPrefab(string prefabPath, string fbxPath, string ctrlPath)
        {
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                // Remove root Animator if present
                var rootAnim = root.GetComponent<Animator>();
                if (rootAnim != null)
                {
                    UnityEngine.Object.DestroyImmediate(rootAnim);
                    Debug.Log($"Removed Animator from {root.name} prefab root.");
                }

                // Configure child Model
                Transform model = root.transform.Find("Model");
                if (model != null)
                {
                    var anim = model.GetComponent<Animator>();
                    if (anim == null) anim = model.gameObject.AddComponent<Animator>();
                    anim.avatar = AssetDatabase.LoadAssetAtPath<Avatar>(fbxPath);
                    anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ctrlPath);
                    anim.applyRootMotion = false;
                    Debug.Log($"Configured Animator on {root.name}/Model (avatar={anim.avatar?.name}, ctrl={anim.runtimeAnimatorController?.name}).");
                }

                // Ensure EnemyAnimator on root
                var enemyAnim = root.GetComponent<EnemyAnimator>();
                if (enemyAnim == null)
                {
                    root.AddComponent<EnemyAnimator>();
                    Debug.Log($"Added EnemyAnimator to {root.name} prefab root.");
                }

                // Ensure Boss prefabs rest on the floor (y = 0) instead of legacy primitive Y offset
                if (root.GetComponent<MicroArena.Gameplay.Bosses.BossBase>() != null)
                {
                    root.transform.position = Vector3.zero;
                }

                // Ensure EnemyHealthBar on root
                var healthBar = root.GetComponent<EnemyHealthBar>();
                if (healthBar == null)
                {
                    root.AddComponent<EnemyHealthBar>();
                    Debug.Log($"Added EnemyHealthBar to {root.name} prefab root.");
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Debug.Log($"Saved {prefabPath}.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void FixArenaScene()
        {
            string scenePath = "Assets/Scenes/Arena.unity";
            var scene = EditorSceneManager.OpenScene(scenePath);
            var kaelen = GameObject.Find("Kaelen");
            if (kaelen == null)
            {
                Debug.LogError("FixArenaScene: Kaelen not found in scene!");
                return;
            }

            // Remove root Animator if present on scene instance
            var rootAnim = kaelen.GetComponent<Animator>();
            if (rootAnim != null)
            {
                UnityEngine.Object.DestroyImmediate(rootAnim);
                Debug.Log("Removed Animator from Kaelen scene root.");
            }

            // Ensure child Model has Animator configured
            Transform model = kaelen.transform.Find("Model");
            if (model != null)
            {
                var anim = model.GetComponent<Animator>();
                if (anim == null) anim = model.gameObject.AddComponent<Animator>();
                anim.avatar = AssetDatabase.LoadAssetAtPath<Avatar>("Assets/Models/Player/Player.fbx");
                anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/Player.controller");
                anim.applyRootMotion = false;
                Debug.Log($"Scene Kaelen/Model Animator: avatar={anim.avatar?.name}, ctrl={anim.runtimeAnimatorController?.name}");
            }

            // Ensure PlayerAnimator on scene Kaelen
            var playerAnim = kaelen.GetComponent<PlayerAnimator>();
            if (playerAnim == null)
            {
                kaelen.AddComponent<PlayerAnimator>();
                Debug.Log("Added PlayerAnimator to scene Kaelen.");
            }

            // Adjust Kaelen's initial ground position: y = 0 rests capsule (center 0.9, height 1.8) on floor (y = 0)
            kaelen.transform.position = new Vector3(0f, 0f, 0f);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("Saved Arena.unity.");
        }

        private static void VerifyMovement()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Arena.unity");
            var kaelen = GameObject.Find("Kaelen");
            var controller = kaelen.GetComponent<PlayerController>();
            var health = kaelen.GetComponent<Health>();
            var playerAnim = kaelen.GetComponent<PlayerAnimator>();
            var model = kaelen.transform.Find("Model");
            var anim = model?.GetComponent<Animator>();

            Debug.Log($"VERIFY: Kaelen at pos {kaelen.transform.position}");
            Debug.Log($"VERIFY: Controller={(controller != null ? "OK" : "MISSING")}, Health={(health != null ? "OK" : "MISSING")}, PlayerAnimator={(playerAnim != null ? "OK" : "MISSING")}, ModelAnimator={(anim != null && anim.runtimeAnimatorController != null ? "OK" : "MISSING")}");

            // Simulate Awake on Health and Controller
            var healthAwake = typeof(Health).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance);
            healthAwake?.Invoke(health, null);

            var ctrlAwake = typeof(PlayerController).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance);
            ctrlAwake?.Invoke(controller, null);

            var ctrlEnable = typeof(PlayerController).GetMethod("OnEnable", BindingFlags.NonPublic | BindingFlags.Instance);
            ctrlEnable?.Invoke(controller, null);

            var animAwake = typeof(PlayerAnimator).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance);
            animAwake?.Invoke(playerAnim, null);

            // Test simulated movement
            Vector3 before = kaelen.transform.position;
            var ctrlUpdate = typeof(PlayerController).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);

            // Call Update with simulated keyboard input or fallback
            ctrlUpdate?.Invoke(controller, null);
            Debug.Log($"VERIFY: Controller Update executed without error. MoveDirection={controller.MoveDirection}");

            if (anim != null)
            {
                anim.Update(0.02f);
                Debug.Log($"VERIFY: Model Animator evaluated without error. Current state clips count={anim.runtimeAnimatorController.animationClips.Length}");
                var dashClip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Dash_InPlace.anim");
                if (dashClip != null)
                {
                    dashClip.SampleAnimation(anim.gameObject, dashClip.length * 0.5f);
                    var hips = FindChildRecursive(anim.transform, "mixamorig:Hips");
                    if (hips != null)
                    {
                        Debug.Log($"VERIFY: Dash_InPlace at 50% Hips.localPos={hips.localPosition}, Hips.localEuler={hips.localEulerAngles}");
                    }
                    anim.Rebind();
                }
            }
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChildRecursive(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
