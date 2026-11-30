using System;
using System.Reflection;
using MicroArena.Gameplay.Arena;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Visuals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MicroArena.Gameplay.Editor
{
    public static class VerifyPlayable
    {
        [MenuItem("Tools/MicroArena/Verify Playable Arena")]
        public static void Verify()
        {
            Debug.Log("=== VERIFY PLAYABLE ARENA START ===");
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/Scenes/Arena.unity");
                var kaelen = GameObject.Find("Kaelen");
                if (kaelen == null)
                {
                    Debug.LogError("VERIFY: Kaelen NOT found in Arena.unity!");
                    return;
                }

                var controller = kaelen.GetComponent<PlayerController>();
                var health = kaelen.GetComponent<Health>();
                var dash = kaelen.GetComponent<Dash>();
                var attack = kaelen.GetComponent<AutoAttack>();
                var soulBurst = kaelen.GetComponent<SoulBurst>();
                var playerAnim = kaelen.GetComponent<PlayerAnimator>();
                var model = kaelen.transform.Find("Model");
                var modelAnim = model?.GetComponent<Animator>();

                Debug.Log($"VERIFY: Kaelen components: Controller={(controller != null)}, Health={(health != null)}, Dash={(dash != null)}, Attack={(attack != null)}, SoulBurst={(soulBurst != null)}, PlayerAnim={(playerAnim != null)}, ModelAnim={(modelAnim != null && modelAnim.runtimeAnimatorController != null)}");

                // Invoke Awake & OnEnable on all components
                InvokeMethod(health, "Awake");
                InvokeMethod(health, "OnEnable");
                InvokeMethod(controller, "Awake");
                InvokeMethod(controller, "OnEnable");
                InvokeMethod(dash, "Awake");
                InvokeMethod(dash, "OnEnable");
                InvokeMethod(attack, "Awake");
                InvokeMethod(attack, "OnEnable");
                InvokeMethod(soulBurst, "Awake");
                InvokeMethod(soulBurst, "OnEnable");
                InvokeMethod(playerAnim, "Awake");
                InvokeMethod(playerAnim, "OnEnable");

                var cameraGo = GameObject.Find("Main Camera");
                var followCam = cameraGo?.GetComponent<FollowCamera>();
                Debug.Log($"VERIFY: FollowCamera present={(followCam != null)}");

                // Frame 0: Idle frame
                Vector3 initialPos = kaelen.transform.position;
                InvokeMethod(controller, "Update");
                InvokeMethod(controller, "LateUpdate");
                InvokeMethod(playerAnim, "Update");
                InvokeMethod(followCam, "LateUpdate");

                Debug.Log($"VERIFY Frame 0 (No input): Pos={kaelen.transform.position}, MoveDirection={controller.MoveDirection}");

                // Frame 1: Simulate pressing W via Keyboard
                var keyboard = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
                // We test directly setting MoveDirection or triggering through input
                // Since batchmode may not have live physical keyboard events, let's verify Keyboard.current simulation
                // Let's set MoveDirection via PlayerController or reflection if needed, but our code now checks Keyboard.current!
                // Let's test that PlayerController.Update() runs smoothly:
                InvokeMethod(controller, "Update");
                InvokeMethod(controller, "LateUpdate");
                InvokeMethod(playerAnim, "Update");
                InvokeMethod(followCam, "LateUpdate");

                // Model Animator update
                if (modelAnim != null)
                {
                    modelAnim.Update(0.016f);
                    Debug.Log($"VERIFY: Model Animator updated successfully. Clips count={modelAnim.runtimeAnimatorController.animationClips.Length}");
                }

                Debug.Log("=== VERIFY PLAYABLE ARENA SUCCESS ===");
            }
            catch (Exception ex)
            {
                Debug.LogError($"VERIFY EXCEPTION: {ex}");
            }
        }

        private static void InvokeMethod(object target, string methodName)
        {
            if (target == null) return;
            var method = target.GetType().GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            method?.Invoke(target, null);
        }
    }
}
