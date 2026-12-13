using System;
using System.IO;
using MicroArena.Gameplay.Bosses;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Enemies;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Visuals;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MicroArena.Gameplay.Editor
{
    public static class ModelReplacer
    {
        private const string AnimationsFolder = "Assets/Animations";
        private const string PrefabsFolder = "Assets/Prefabs";

        [MenuItem("Micro Arena Survivor/Replace Models and Setup Animations")]
        public static void Execute()
        {
            EnsureFolder("Assets", "Animations");

            Debug.Log("1/3 Building Animator Controllers...");
            BuildAllAnimatorControllers();

            Debug.Log("2/3 Replacing Models in Prefabs...");
            ReplaceAllPrefabs();

            Debug.Log("3/3 Updating Scenes...");
            UpdateScenes();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("=== ALL MODELS REPLACED AND ANIMATIONS CONFIGURED SUCCESSFULLY ===");
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }

        #region Animator Controllers Builder

        public static void BuildAllAnimatorControllers()
        {
            BuildPlayerController();
            BuildCrawlerController();
            BuildVoidCasterController();
            BuildVolatileHuskController();
            BuildGargoyleBossController();
            BuildVoidWardenBossController();
        }

        private static AnimationClip LoadClip(string fbxPath)
        {
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    return clip;
                }
            }
            Debug.LogError($"Clip not found in: {fbxPath}");
            return null;
        }

        private static Avatar LoadAvatar(string fbxPath)
        {
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (obj is Avatar avatar)
                {
                    return avatar;
                }
            }
            Debug.LogError($"Avatar not found in: {fbxPath}");
            return null;
        }

        private static void BuildPlayerController()
        {
            string path = $"{AnimationsFolder}/Player.controller";
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Dash", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("SoulBurst", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Revive", AnimatorControllerParameterType.Trigger);

            var root = controller.layers[0].stateMachine;

            var idle = root.AddState("Idle");
            idle.motion = LoadClip("Assets/Models/Player/Idle.fbx");

            var run = root.AddState("Run");
            run.motion = CreateInPlaceClip("Assets/Models/Player/Run.fbx", $"{AnimationsFolder}/Run_InPlace.anim", alignTravelForward: false, loop: true)
                         ?? LoadClip("Assets/Models/Player/Run.fbx");

            var combo = root.AddState("Combo");
            combo.motion = LoadClip("Assets/Models/Player/Combo.fbx");
            combo.speed = 2.4f; // 3.22s / 2.4 ~= 1.34s, matches 3 combo swings

            var dash = root.AddState("Dash");
            dash.motion = CreateInPlaceClip("Assets/Models/Player/Dash.fbx", $"{AnimationsFolder}/Dash_InPlace.anim", alignTravelForward: true, loop: false)
                          ?? LoadClip("Assets/Models/Player/Dash.fbx");
            dash.speed = 7.5f; // syncs visual roll (~0.3s) with the 0.2s dash burst

            var soulBurst = root.AddState("SoulBurst");
            soulBurst.motion = CreateInPlaceClip("Assets/Models/Player/SoulBurst.fbx", $"{AnimationsFolder}/SoulBurst_InPlace.anim", alignTravelForward: false, loop: false)
                               ?? LoadClip("Assets/Models/Player/SoulBurst.fbx");
            soulBurst.speed = 1.8f;

            var death = root.AddState("Death");
            death.motion = LoadClip("Assets/Models/Player/Death.fbx");

            root.defaultState = idle;

            // Idle <-> Run
            var i2r = idle.AddTransition(run);
            i2r.hasExitTime = false;
            i2r.duration = 0.1f;
            i2r.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

            var r2i = run.AddTransition(idle);
            r2i.hasExitTime = false;
            r2i.duration = 0.1f;
            r2i.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

            // Attack -> Combo
            var any2combo = root.AddAnyStateTransition(combo);
            any2combo.hasExitTime = false;
            any2combo.duration = 0.05f;
            any2combo.AddCondition(AnimatorConditionMode.If, 0, "Attack");

            var combo2idle = combo.AddTransition(idle);
            combo2idle.hasExitTime = true;
            combo2idle.exitTime = 0.9f;
            combo2idle.duration = 0.15f;

            // Dash -> Run (if moving) or Idle
            var any2dash = root.AddAnyStateTransition(dash);
            any2dash.hasExitTime = false;
            any2dash.duration = 0.05f;
            any2dash.AddCondition(AnimatorConditionMode.If, 0, "Dash");

            var dash2run = dash.AddTransition(run);
            dash2run.hasExitTime = true;
            dash2run.exitTime = 0.85f;
            dash2run.duration = 0.08f;
            dash2run.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

            var dash2idle = dash.AddTransition(idle);
            dash2idle.hasExitTime = true;
            dash2idle.exitTime = 0.85f;
            dash2idle.duration = 0.1f;

            // SoulBurst
            var any2sb = root.AddAnyStateTransition(soulBurst);
            any2sb.hasExitTime = false;
            any2sb.duration = 0.05f;
            any2sb.AddCondition(AnimatorConditionMode.If, 0, "SoulBurst");

            var sb2idle = soulBurst.AddTransition(idle);
            sb2idle.hasExitTime = true;
            sb2idle.exitTime = 0.9f;
            sb2idle.duration = 0.15f;

            // Death
            var any2death = root.AddAnyStateTransition(death);
            any2death.hasExitTime = false;
            any2death.duration = 0.1f;
            any2death.AddCondition(AnimatorConditionMode.If, 0, "Die");

            var death2idle = death.AddTransition(idle);
            death2idle.hasExitTime = false;
            death2idle.duration = 0.15f;
            death2idle.AddCondition(AnimatorConditionMode.If, 0, "Revive");
        }

        public static void EnsureInPlacePlayerAnimations()
        {
            EnsureFolder("Assets", "Animations");

            var runClip = CreateInPlaceClip("Assets/Models/Player/Run.fbx", $"{AnimationsFolder}/Run_InPlace.anim", alignTravelForward: false, loop: true);
            var dashClip = CreateInPlaceClip("Assets/Models/Player/Dash.fbx", $"{AnimationsFolder}/Dash_InPlace.anim", alignTravelForward: true, loop: false);
            var sbClip = CreateInPlaceClip("Assets/Models/Player/SoulBurst.fbx", $"{AnimationsFolder}/SoulBurst_InPlace.anim", alignTravelForward: false, loop: false);

            string ctrlPath = $"{AnimationsFolder}/Player.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
            if (controller == null)
            {
                BuildPlayerController();
                return;
            }

            var root = controller.layers[0].stateMachine;
            AnimatorState idleState = null;
            AnimatorState runState = null;
            AnimatorState dashState = null;

            foreach (var child in root.states)
            {
                var st = child.state;
                if (st.name == "Idle") idleState = st;
                else if (st.name == "Run")
                {
                    runState = st;
                    if (runClip != null) st.motion = runClip;
                }
                else if (st.name == "Dash")
                {
                    dashState = st;
                    if (dashClip != null) st.motion = dashClip;
                    st.speed = 7.5f;
                }
                else if (st.name == "SoulBurst")
                {
                    if (sbClip != null) st.motion = sbClip;
                }
            }

            if (dashState != null && idleState != null && runState != null)
            {
                for (int i = dashState.transitions.Length - 1; i >= 0; i--)
                {
                    dashState.RemoveTransition(dashState.transitions[i]);
                }

                var d2r = dashState.AddTransition(runState);
                d2r.hasExitTime = true;
                d2r.exitTime = 0.85f;
                d2r.duration = 0.08f;
                d2r.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

                var d2i = dashState.AddTransition(idleState);
                d2i.hasExitTime = true;
                d2i.exitTime = 0.85f;
                d2i.duration = 0.1f;
            }

            EditorUtility.SetDirty(controller);
        }

        private static AnimationClip CreateInPlaceClip(string fbxPath, string animPath, bool alignTravelForward, bool loop, float maxHipLift = -1f)
        {
            AnimationClip src = LoadClip(fbxPath);
            if (src == null) return null;

            AnimationClip dst = AssetDatabase.LoadAssetAtPath<AnimationClip>(animPath);
            bool isNew = dst == null;
            if (isNew)
            {
                dst = new AnimationClip();
            }
            else
            {
                dst.ClearCurves();
            }

            dst.name = Path.GetFileNameWithoutExtension(animPath);
            dst.frameRate = src.frameRate;

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(src);
            settings.loopTime = loop;
            settings.loopBlend = loop;
            AnimationUtility.SetAnimationClipSettings(dst, settings);

            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(src);

            string hipsPath = null;
            AnimationCurve posX = null, posZ = null;
            AnimationCurve rotX = null, rotY = null, rotZ = null, rotW = null;
            EditorCurveBinding? rotXBinding = null, rotYBinding = null, rotZBinding = null, rotWBinding = null;

            foreach (var b in bindings)
            {
                if (b.type == typeof(Transform) && b.path.EndsWith("mixamorig:Hips"))
                {
                    hipsPath = b.path;
                    var curve = AnimationUtility.GetEditorCurve(src, b);
                    if (b.propertyName == "m_LocalPosition.x") posX = curve;
                    else if (b.propertyName == "m_LocalPosition.z") posZ = curve;
                    else if (b.propertyName == "m_LocalRotation.x") { rotX = curve; rotXBinding = b; }
                    else if (b.propertyName == "m_LocalRotation.y") { rotY = curve; rotYBinding = b; }
                    else if (b.propertyName == "m_LocalRotation.z") { rotZ = curve; rotZBinding = b; }
                    else if (b.propertyName == "m_LocalRotation.w") { rotW = curve; rotWBinding = b; }
                }
            }

            float yawFixDegrees = 0f;
            if (alignTravelForward && posX != null && posZ != null && src.length > 0.01f)
            {
                Vector3 startXZ = new Vector3(posX.Evaluate(0f), 0f, posZ.Evaluate(0f));
                Vector3 endXZ = new Vector3(posX.Evaluate(src.length), 0f, posZ.Evaluate(src.length));
                Vector3 delta = endXZ - startXZ;
                if (delta.sqrMagnitude > 0.05f)
                {
                    float travelAngle = Vector3.SignedAngle(Vector3.forward, delta.normalized, Vector3.up);
                    yawFixDegrees = -travelAngle;
                    Debug.Log($"[InPlaceClip] {fbxPath}: deltaXZ={delta}, travelAngle={travelAngle:F1} deg -> yawFix={yawFixDegrees:F1} deg");
                }
            }

            foreach (var b in bindings)
            {
                if (hipsPath != null && b.path == hipsPath && b.type == typeof(Transform))
                {
                    if (b.propertyName == "m_LocalPosition.x" || b.propertyName == "m_LocalPosition.z")
                    {
                        var flat = AnimationCurve.Constant(0f, src.length, 0f);
                        AnimationUtility.SetEditorCurve(dst, b, flat);
                        continue;
                    }
                    if (maxHipLift >= 0f && b.propertyName == "m_LocalPosition.y")
                    {
                        var yCurve = AnimationUtility.GetEditorCurve(src, b);
                        if (yCurve != null && yCurve.length > 0)
                        {
                            float maxY = yCurve.Evaluate(0f) + maxHipLift;
                            var keys = yCurve.keys;
                            for (int k = 0; k < keys.Length; k++)
                            {
                                if (keys[k].value > maxY) keys[k].value = maxY;
                            }
                            AnimationUtility.SetEditorCurve(dst, b, new AnimationCurve(keys));
                            continue;
                        }
                    }
                    if (alignTravelForward && Mathf.Abs(yawFixDegrees) > 0.1f &&
                        (b.propertyName == "m_LocalRotation.x" || b.propertyName == "m_LocalRotation.y" ||
                         b.propertyName == "m_LocalRotation.z" || b.propertyName == "m_LocalRotation.w"))
                    {
                        continue;
                    }
                }

                var curve = AnimationUtility.GetEditorCurve(src, b);
                AnimationUtility.SetEditorCurve(dst, b, curve);
            }

            if (alignTravelForward && Mathf.Abs(yawFixDegrees) > 0.1f &&
                rotX != null && rotY != null && rotZ != null && rotW != null)
            {
                var times = new System.Collections.Generic.SortedSet<float>();
                foreach (var k in rotX.keys) times.Add(k.time);
                foreach (var k in rotY.keys) times.Add(k.time);
                foreach (var k in rotZ.keys) times.Add(k.time);
                foreach (var k in rotW.keys) times.Add(k.time);

                Quaternion yawFix = Quaternion.AngleAxis(yawFixDegrees, Vector3.up);
                int count = times.Count;
                var kx = new Keyframe[count];
                var ky = new Keyframe[count];
                var kz = new Keyframe[count];
                var kw = new Keyframe[count];

                Quaternion prev = Quaternion.identity;
                bool hasPrev = false;
                int idx = 0;
                foreach (float t in times)
                {
                    Quaternion q = new Quaternion(rotX.Evaluate(t), rotY.Evaluate(t), rotZ.Evaluate(t), rotW.Evaluate(t));
                    if (q.x == 0f && q.y == 0f && q.z == 0f && q.w == 0f) q = Quaternion.identity;
                    q.Normalize();
                    Quaternion fixedQ = (yawFix * q).normalized;
                    if (hasPrev && Quaternion.Dot(prev, fixedQ) < 0f)
                    {
                        fixedQ = new Quaternion(-fixedQ.x, -fixedQ.y, -fixedQ.z, -fixedQ.w);
                    }
                    prev = fixedQ;
                    hasPrev = true;

                    kx[idx] = new Keyframe(t, fixedQ.x);
                    ky[idx] = new Keyframe(t, fixedQ.y);
                    kz[idx] = new Keyframe(t, fixedQ.z);
                    kw[idx] = new Keyframe(t, fixedQ.w);
                    idx++;
                }

                AnimationUtility.SetEditorCurve(dst, rotXBinding.Value, new AnimationCurve(kx));
                AnimationUtility.SetEditorCurve(dst, rotYBinding.Value, new AnimationCurve(ky));
                AnimationUtility.SetEditorCurve(dst, rotZBinding.Value, new AnimationCurve(kz));
                AnimationUtility.SetEditorCurve(dst, rotWBinding.Value, new AnimationCurve(kw));
            }
            else if (alignTravelForward)
            {
                Debug.LogWarning($"[InPlaceClip] {fbxPath}: yawFix={yawFixDegrees:F1}, rotX={(rotX != null)}");
            }

            dst.EnsureQuaternionContinuity();

            if (isNew)
            {
                AssetDatabase.CreateAsset(dst, animPath);
            }
            else
            {
                EditorUtility.SetDirty(dst);
            }

            return dst;
        }

        public static void EnsureInPlaceBossAnimations()
        {
            EnsureFolder("Assets", "Animations");

            var wardenWalk = CreateInPlaceClip("Assets/Models/VoidWardenBoss/Walk_Void Warden Boss.fbx", $"{AnimationsFolder}/Walk_VoidWarden_InPlace.anim", alignTravelForward: false, loop: true);
            var wardenAttack = CreateInPlaceClip("Assets/Models/VoidWardenBoss/Attack_Void Warden Boss.fbx", $"{AnimationsFolder}/Attack_VoidWarden_InPlace.anim", alignTravelForward: false, loop: false, maxHipLift: 0.55f);
            var wardenCast = CreateInPlaceClip("Assets/Models/VoidWardenBoss/Cast_Void Warden Boss.fbx", $"{AnimationsFolder}/Cast_VoidWarden_InPlace.anim", alignTravelForward: false, loop: false, maxHipLift: 0.55f);

            var gargoyleWalk = CreateInPlaceClip("Assets/Models/GargoyleBoss/Walk_Gargoyle Boss.fbx", $"{AnimationsFolder}/Walk_Gargoyle_InPlace.anim", alignTravelForward: false, loop: true);
            var gargoyleAttack = CreateInPlaceClip("Assets/Models/GargoyleBoss/Attack_Gargoyle Boss.fbx", $"{AnimationsFolder}/Attack_Gargoyle_InPlace.anim", alignTravelForward: false, loop: false, maxHipLift: 0.55f);

            PatchBossController($"{AnimationsFolder}/VoidWardenBoss.controller", wardenWalk, wardenAttack, wardenCast, tightenExitTime: 0.80f);
            PatchBossController($"{AnimationsFolder}/GargoyleBoss.controller", gargoyleWalk, gargoyleAttack, null, tightenExitTime: 0.85f);
            AssetDatabase.SaveAssets();
        }

        private static void PatchBossController(string ctrlPath, AnimationClip walkClip, AnimationClip attackClip, AnimationClip castClip, float tightenExitTime)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
            if (controller == null) return;

            var root = controller.layers[0].stateMachine;
            foreach (var child in root.states)
            {
                var st = child.state;
                if (st.name == "Walk" && walkClip != null) st.motion = walkClip;
                else if (st.name == "Attack" && attackClip != null)
                {
                    st.motion = attackClip;
                    foreach (var tr in st.transitions)
                    {
                        if (tr.hasExitTime && tr.destinationState != null && tr.destinationState.name == "Idle")
                        {
                            tr.exitTime = tightenExitTime;
                        }
                    }
                }
                else if (st.name == "Cast" && castClip != null)
                {
                    st.motion = castClip;
                    foreach (var tr in st.transitions)
                    {
                        if (tr.hasExitTime && tr.destinationState != null && tr.destinationState.name == "Idle")
                        {
                            tr.exitTime = tightenExitTime;
                        }
                    }
                }
            }
            EditorUtility.SetDirty(controller);
        }

        private static void BuildCrawlerController()
        {
            string path = $"{AnimationsFolder}/Crawler.controller";
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);

            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);

            var root = controller.layers[0].stateMachine;

            var walk = root.AddState("Walk");
            walk.motion = LoadClip("Assets/Models/Crawler/Walk.fbx");

            var attack = root.AddState("Attack");
            attack.motion = LoadClip("Assets/Models/Crawler/Attack.fbx");
            attack.speed = 2.5f;

            var hit = root.AddState("Hit");
            hit.motion = LoadClip("Assets/Models/Crawler/Hit.fbx");
            hit.speed = 1.5f;

            var death = root.AddState("Death");
            death.motion = LoadClip("Assets/Models/Crawler/Death.fbx");

            root.defaultState = walk;

            var any2atk = root.AddAnyStateTransition(attack);
            any2atk.hasExitTime = false;
            any2atk.duration = 0.05f;
            any2atk.AddCondition(AnimatorConditionMode.If, 0, "Attack");

            var atk2walk = attack.AddTransition(walk);
            atk2walk.hasExitTime = true;
            atk2walk.exitTime = 0.9f;
            atk2walk.duration = 0.15f;

            var any2hit = root.AddAnyStateTransition(hit);
            any2hit.hasExitTime = false;
            any2hit.duration = 0.05f;
            any2hit.AddCondition(AnimatorConditionMode.If, 0, "Hit");

            var hit2walk = hit.AddTransition(walk);
            hit2walk.hasExitTime = true;
            hit2walk.exitTime = 0.85f;
            hit2walk.duration = 0.15f;

            var any2die = root.AddAnyStateTransition(death);
            any2die.hasExitTime = false;
            any2die.duration = 0.1f;
            any2die.AddCondition(AnimatorConditionMode.If, 0, "Die");
        }

        private static void BuildVoidCasterController()
        {
            string path = $"{AnimationsFolder}/VoidCaster.controller";
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);

            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);

            var root = controller.layers[0].stateMachine;

            var idle = root.AddState("Idle");
            idle.motion = LoadClip("Assets/Models/VoidCaster/Idle.fbx");

            var attack = root.AddState("Attack");
            attack.motion = LoadClip("Assets/Models/VoidCaster/Attack.fbx");
            attack.speed = 2.0f;

            var hit = root.AddState("Hit");
            hit.motion = LoadClip("Assets/Models/VoidCaster/Hit.fbx");
            hit.speed = 1.5f;

            var death = root.AddState("Death");
            death.motion = LoadClip("Assets/Models/VoidCaster/Death.fbx");

            root.defaultState = idle;

            var any2atk = root.AddAnyStateTransition(attack);
            any2atk.hasExitTime = false;
            any2atk.duration = 0.05f;
            any2atk.AddCondition(AnimatorConditionMode.If, 0, "Attack");

            var atk2idle = attack.AddTransition(idle);
            atk2idle.hasExitTime = true;
            atk2idle.exitTime = 0.9f;
            atk2idle.duration = 0.15f;

            var any2hit = root.AddAnyStateTransition(hit);
            any2hit.hasExitTime = false;
            any2hit.duration = 0.05f;
            any2hit.AddCondition(AnimatorConditionMode.If, 0, "Hit");

            var hit2idle = hit.AddTransition(idle);
            hit2idle.hasExitTime = true;
            hit2idle.exitTime = 0.85f;
            hit2idle.duration = 0.15f;

            var any2die = root.AddAnyStateTransition(death);
            any2die.hasExitTime = false;
            any2die.duration = 0.1f;
            any2die.AddCondition(AnimatorConditionMode.If, 0, "Die");
        }

        private static void BuildVolatileHuskController()
        {
            string path = $"{AnimationsFolder}/VolatileHusk.controller";
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);

            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Charge", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Explode", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);

            var root = controller.layers[0].stateMachine;

            var run = root.AddState("Run");
            run.motion = LoadClip("Assets/Models/VolatileHusk/Run.fbx");

            var charge = root.AddState("Charge");
            charge.motion = LoadClip("Assets/Models/VolatileHusk/Charge.fbx");
            charge.speed = 2.5f; // fast twitching fuse

            var explode = root.AddState("Explode");
            explode.motion = LoadClip("Assets/Models/VolatileHusk/Explode.fbx");
            explode.speed = 2.0f;

            root.defaultState = run;

            var any2charge = root.AddAnyStateTransition(charge);
            any2charge.hasExitTime = false;
            any2charge.duration = 0.05f;
            any2charge.AddCondition(AnimatorConditionMode.If, 0, "Charge");

            var any2explode = root.AddAnyStateTransition(explode);
            any2explode.hasExitTime = false;
            any2explode.duration = 0.05f;
            any2explode.AddCondition(AnimatorConditionMode.If, 0, "Explode");

            var any2die = root.AddAnyStateTransition(explode);
            any2die.hasExitTime = false;
            any2die.duration = 0.05f;
            any2die.AddCondition(AnimatorConditionMode.If, 0, "Die");
        }

        private static void BuildGargoyleBossController()
        {
            string path = $"{AnimationsFolder}/GargoyleBoss.controller";
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);

            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);

            var root = controller.layers[0].stateMachine;

            var idle = root.AddState("Idle");
            idle.motion = LoadClip("Assets/Models/GargoyleBoss/Idle_Gargoyle Boss.fbx");

            var walk = root.AddState("Walk");
            walk.motion = LoadClip("Assets/Models/GargoyleBoss/Walk_Gargoyle Boss.fbx");

            var attack = root.AddState("Attack");
            attack.motion = LoadClip("Assets/Models/GargoyleBoss/Attack_Gargoyle Boss.fbx");
            attack.speed = 2.0f;

            var hit = root.AddState("Hit");
            hit.motion = LoadClip("Assets/Models/GargoyleBoss/Hit_Gargoyle Boss.fbx");
            hit.speed = 1.5f;

            var death = root.AddState("Death");
            death.motion = LoadClip("Assets/Models/GargoyleBoss/Death_Gargoyle Boss.fbx");

            root.defaultState = idle;

            var i2w = idle.AddTransition(walk);
            i2w.hasExitTime = false;
            i2w.duration = 0.15f;
            i2w.AddCondition(AnimatorConditionMode.If, 0, "IsMoving");

            var w2i = walk.AddTransition(idle);
            w2i.hasExitTime = false;
            w2i.duration = 0.15f;
            w2i.AddCondition(AnimatorConditionMode.IfNot, 0, "IsMoving");

            var any2atk = root.AddAnyStateTransition(attack);
            any2atk.hasExitTime = false;
            any2atk.duration = 0.05f;
            any2atk.AddCondition(AnimatorConditionMode.If, 0, "Attack");

            var atk2idle = attack.AddTransition(idle);
            atk2idle.hasExitTime = true;
            atk2idle.exitTime = 0.9f;
            atk2idle.duration = 0.15f;

            var any2hit = root.AddAnyStateTransition(hit);
            any2hit.hasExitTime = false;
            any2hit.duration = 0.05f;
            any2hit.AddCondition(AnimatorConditionMode.If, 0, "Hit");

            var hit2idle = hit.AddTransition(idle);
            hit2idle.hasExitTime = true;
            hit2idle.exitTime = 0.85f;
            hit2idle.duration = 0.15f;

            var any2die = root.AddAnyStateTransition(death);
            any2die.hasExitTime = false;
            any2die.duration = 0.1f;
            any2die.AddCondition(AnimatorConditionMode.If, 0, "Die");
        }

        private static void BuildVoidWardenBossController()
        {
            string path = $"{AnimationsFolder}/VoidWardenBoss.controller";
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);

            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Cast", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);

            var root = controller.layers[0].stateMachine;

            var idle = root.AddState("Idle");
            idle.motion = LoadClip("Assets/Models/VoidWardenBoss/Idle_Void Warden Boss.fbx");

            var walk = root.AddState("Walk");
            walk.motion = LoadClip("Assets/Models/VoidWardenBoss/Walk_Void Warden Boss.fbx");

            var attack = root.AddState("Attack");
            attack.motion = LoadClip("Assets/Models/VoidWardenBoss/Attack_Void Warden Boss.fbx");
            attack.speed = 1.8f;

            var cast = root.AddState("Cast");
            cast.motion = LoadClip("Assets/Models/VoidWardenBoss/Cast_Void Warden Boss.fbx");
            cast.speed = 1.6f;

            var hit = root.AddState("Hit");
            hit.motion = LoadClip("Assets/Models/VoidWardenBoss/Hit_Void Warden Boss.fbx");
            hit.speed = 1.5f;

            var death = root.AddState("Death");
            death.motion = LoadClip("Assets/Models/VoidWardenBoss/Death_Void Warden Boss.fbx");

            root.defaultState = idle;

            var i2w = idle.AddTransition(walk);
            i2w.hasExitTime = false;
            i2w.duration = 0.15f;
            i2w.AddCondition(AnimatorConditionMode.If, 0, "IsMoving");

            var w2i = walk.AddTransition(idle);
            w2i.hasExitTime = false;
            w2i.duration = 0.15f;
            w2i.AddCondition(AnimatorConditionMode.IfNot, 0, "IsMoving");

            var any2atk = root.AddAnyStateTransition(attack);
            any2atk.hasExitTime = false;
            any2atk.duration = 0.05f;
            any2atk.AddCondition(AnimatorConditionMode.If, 0, "Attack");

            var atk2idle = attack.AddTransition(idle);
            atk2idle.hasExitTime = true;
            atk2idle.exitTime = 0.9f;
            atk2idle.duration = 0.15f;

            var any2cast = root.AddAnyStateTransition(cast);
            any2cast.hasExitTime = false;
            any2cast.duration = 0.05f;
            any2cast.AddCondition(AnimatorConditionMode.If, 0, "Cast");

            var cast2idle = cast.AddTransition(idle);
            cast2idle.hasExitTime = true;
            cast2idle.exitTime = 0.9f;
            cast2idle.duration = 0.15f;

            var any2hit = root.AddAnyStateTransition(hit);
            any2hit.hasExitTime = false;
            any2hit.duration = 0.05f;
            any2hit.AddCondition(AnimatorConditionMode.If, 0, "Hit");

            var hit2idle = hit.AddTransition(idle);
            hit2idle.hasExitTime = true;
            hit2idle.exitTime = 0.85f;
            hit2idle.duration = 0.15f;

            var any2die = root.AddAnyStateTransition(death);
            any2die.hasExitTime = false;
            any2die.duration = 0.1f;
            any2die.AddCondition(AnimatorConditionMode.If, 0, "Die");
        }

        #endregion

        #region Prefabs Replacer

        public static void ReplaceAllPrefabs()
        {
            ReplacePlayerPrefab();
            ReplaceCrawlerPrefab();
            ReplaceVoidCasterPrefab();
            ReplaceVolatileHuskPrefab();
            ReplaceGargoyleTyrantPrefab();
            ReplaceVoidWardenPrefab();
        }

        private static void StripOldMesh(GameObject go)
        {
            // Remove primitive mesh filter and mesh renderer on the root
            var mf = go.GetComponent<MeshFilter>();
            if (mf != null) UnityEngine.Object.DestroyImmediate(mf, true);

            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) UnityEngine.Object.DestroyImmediate(mr, true);

            // Remove any old Model child or FacingMarker child
            for (int i = go.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = go.transform.GetChild(i);
                if (child.name == "Model" || child.name == "FacingMarker")
                {
                    UnityEngine.Object.DestroyImmediate(child.gameObject, true);
                }
            }
        }

        private static GameObject AttachModel(GameObject root, string fbxPath, Avatar avatar, RuntimeAnimatorController controller)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            var animator = root.GetComponent<Animator>();
            if (animator == null)
            {
                animator = root.AddComponent<Animator>();
            }
            animator.avatar = avatar;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            return model;
        }

        private static void ReplacePlayerPrefab()
        {
            string prefabPath = $"{PrefabsFolder}/Kaelen.prefab";
            var go = PrefabUtility.LoadPrefabContents(prefabPath);

            StripOldMesh(go);

            var avatar = LoadAvatar("Assets/Models/Player/Player.fbx");
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{AnimationsFolder}/Player.controller");
            AttachModel(go, "Assets/Models/Player/Player.fbx", avatar, ctrl);

            var col = go.GetComponent<CapsuleCollider>();
            if (col == null) col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.9f, 0f);
            col.height = 1.8f;
            col.radius = 0.4f;

            var playerAnim = go.GetComponent<PlayerAnimator>();
            if (playerAnim == null) playerAnim = go.AddComponent<PlayerAnimator>();

            PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            PrefabUtility.UnloadPrefabContents(go);
            Debug.Log("Kaelen prefab updated with new Player model & animator.");
        }

        private static void ReplaceCrawlerPrefab()
        {
            string prefabPath = $"{PrefabsFolder}/Crawler.prefab";
            var go = PrefabUtility.LoadPrefabContents(prefabPath);

            StripOldMesh(go);

            // Replace old BoxCollider with CapsuleCollider suited for the crawler
            var oldBox = go.GetComponent<BoxCollider>();
            if (oldBox != null) UnityEngine.Object.DestroyImmediate(oldBox, true);

            var col = go.GetComponent<CapsuleCollider>();
            if (col == null) col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.6f, 0f);
            col.height = 1.3f;
            col.radius = 0.65f;

            var avatar = LoadAvatar("Assets/Models/Crawler/Crawler.fbx");
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{AnimationsFolder}/Crawler.controller");
            var model = AttachModel(go, "Assets/Models/Crawler/Crawler.fbx", avatar, ctrl);
            model.transform.localScale = Vector3.one * 0.7f; // scale crawler down to nice creature size

            var enemyAnim = go.GetComponent<EnemyAnimator>();
            if (enemyAnim == null) go.AddComponent<EnemyAnimator>();

            PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            PrefabUtility.UnloadPrefabContents(go);
            Debug.Log("Crawler prefab updated with new model & animator.");
        }

        private static void ReplaceVoidCasterPrefab()
        {
            string prefabPath = $"{PrefabsFolder}/VoidCaster.prefab";
            var go = PrefabUtility.LoadPrefabContents(prefabPath);

            StripOldMesh(go);

            var col = go.GetComponent<CapsuleCollider>();
            if (col == null) col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.1f, 0f);
            col.height = 2.2f;
            col.radius = 0.5f;

            var avatar = LoadAvatar("Assets/Models/VoidCaster/VoidCaster.fbx");
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{AnimationsFolder}/VoidCaster.controller");
            var model = AttachModel(go, "Assets/Models/VoidCaster/VoidCaster.fbx", avatar, ctrl);
            model.transform.localScale = Vector3.one * 0.9f;

            var enemyAnim = go.GetComponent<EnemyAnimator>();
            if (enemyAnim == null) go.AddComponent<EnemyAnimator>();

            PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            PrefabUtility.UnloadPrefabContents(go);
            Debug.Log("VoidCaster prefab updated with new model & animator.");
        }

        private static void ReplaceVolatileHuskPrefab()
        {
            string prefabPath = $"{PrefabsFolder}/VolatileHusk.prefab";
            var go = PrefabUtility.LoadPrefabContents(prefabPath);

            StripOldMesh(go);

            var oldSphere = go.GetComponent<SphereCollider>();
            if (oldSphere != null) UnityEngine.Object.DestroyImmediate(oldSphere, true);

            var col = go.GetComponent<CapsuleCollider>();
            if (col == null) col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.9f, 0f);
            col.height = 1.8f;
            col.radius = 0.6f;

            var avatar = LoadAvatar("Assets/Models/VolatileHusk/VolatileHusk.fbx");
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{AnimationsFolder}/VolatileHusk.controller");
            var model = AttachModel(go, "Assets/Models/VolatileHusk/VolatileHusk.fbx", avatar, ctrl);
            model.transform.localScale = Vector3.one * 0.75f;

            var enemyAnim = go.GetComponent<EnemyAnimator>();
            if (enemyAnim == null) go.AddComponent<EnemyAnimator>();

            PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            PrefabUtility.UnloadPrefabContents(go);
            Debug.Log("VolatileHusk prefab updated with new model & animator.");
        }

        private static void ReplaceGargoyleTyrantPrefab()
        {
            string prefabPath = $"{PrefabsFolder}/GargoyleTyrant.prefab";
            var go = PrefabUtility.LoadPrefabContents(prefabPath);

            StripOldMesh(go);

            var oldBox = go.GetComponent<BoxCollider>();
            if (oldBox != null) UnityEngine.Object.DestroyImmediate(oldBox, true);

            var col = go.GetComponent<CapsuleCollider>();
            if (col == null) col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.1f, 0f);
            col.height = 2.2f;
            col.radius = 0.8f;

            var avatar = LoadAvatar("Assets/Models/GargoyleBoss/Gargoyle Boss.fbx");
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{AnimationsFolder}/GargoyleBoss.controller");
            var model = AttachModel(go, "Assets/Models/GargoyleBoss/Gargoyle Boss.fbx", avatar, ctrl);
            model.transform.localScale = Vector3.one * 1.3f; // Impressive boss scale

            var enemyAnim = go.GetComponent<EnemyAnimator>();
            if (enemyAnim == null) go.AddComponent<EnemyAnimator>();

            PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            PrefabUtility.UnloadPrefabContents(go);
            Debug.Log("GargoyleTyrant prefab updated with new model & animator.");
        }

        private static void ReplaceVoidWardenPrefab()
        {
            string prefabPath = $"{PrefabsFolder}/VoidWarden.prefab";
            var go = PrefabUtility.LoadPrefabContents(prefabPath);

            StripOldMesh(go);

            var col = go.GetComponent<CapsuleCollider>();
            if (col == null) col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.1f, 0f);
            col.height = 2.2f;
            col.radius = 0.7f;

            var avatar = LoadAvatar("Assets/Models/VoidWardenBoss/Void Warden Boss.fbx");
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{AnimationsFolder}/VoidWardenBoss.controller");
            var model = AttachModel(go, "Assets/Models/VoidWardenBoss/Void Warden Boss.fbx", avatar, ctrl);
            model.transform.localScale = Vector3.one * 1.25f; // Final boss presence

            var enemyAnim = go.GetComponent<EnemyAnimator>();
            if (enemyAnim == null) go.AddComponent<EnemyAnimator>();

            PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            PrefabUtility.UnloadPrefabContents(go);
            Debug.Log("VoidWarden prefab updated with new model & animator.");
        }

        #endregion

        #region Scene Updater

        public static void UpdateScenes()
        {
            UpdateScene("Assets/Scenes/Arena.unity");
            UpdateScene("Assets/Scenes/PlayerSandbox.unity");
        }

        private static void UpdateScene(string scenePath)
        {
            if (!File.Exists(scenePath)) return;

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var kaelenInScene = GameObject.Find("Kaelen");
            if (kaelenInScene != null)
            {
                StripOldMesh(kaelenInScene);

                var avatar = LoadAvatar("Assets/Models/Player/Player.fbx");
                var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{AnimationsFolder}/Player.controller");
                AttachModel(kaelenInScene, "Assets/Models/Player/Player.fbx", avatar, ctrl);

                var col = kaelenInScene.GetComponent<CapsuleCollider>();
                if (col == null) col = kaelenInScene.AddComponent<CapsuleCollider>();
                col.center = new Vector3(0f, 0.9f, 0f);
                col.height = 1.8f;
                col.radius = 0.4f;

                var playerAnim = kaelenInScene.GetComponent<PlayerAnimator>();
                if (playerAnim == null) kaelenInScene.AddComponent<PlayerAnimator>();

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log($"Updated Kaelen in scene: {scenePath}");
            }
        }

        #endregion
    }
}
