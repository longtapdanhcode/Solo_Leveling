using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace MicroArena.Gameplay.Bosses
{
    /// <summary>
    /// Dedicated Boss VFX for Wave 5 (Gargoyle Tyrant molten earth slam) and Wave 10 (Void Warden
    /// dark-purple &amp; abyssal-black aura, fan slashes, gravity vortex, ground burst, and void meteors).
    /// Zero colliders; runs cleanly on scaled time.
    /// </summary>
    internal sealed class BossSkillVfx : IDisposable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private static Texture2D s_glowTex;
        private static Texture2D s_ringTex;
        private static Material s_addMat;
        private static Material s_alphaDarkMat;
        private static Material s_ringAddMat;
        private static Material s_lavaRockMat;
        private static Material s_lavaGlowMat;
        private static Material s_voidRockMat;
        private static Material s_voidGlowMat;
        private static Mesh s_quadMesh;
        private static Mesh s_sphereMesh;

        private readonly BossBase _boss;
        private readonly bool _isWarden;
        private readonly Dictionary<Telegraph, GameObject> _activeWindups = new Dictionary<Telegraph, GameObject>();

        private GameObject _auraRoot;
        private Transform _voidFloorRing;
        private ParticleSystem _voidMistPs;
        private bool _phaseTwo;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_glowTex = null;
            s_ringTex = null;
            s_addMat = null;
            s_alphaDarkMat = null;
            s_ringAddMat = null;
            s_lavaRockMat = null;
            s_lavaGlowMat = null;
            s_voidRockMat = null;
            s_voidGlowMat = null;
            s_quadMesh = null;
            s_sphereMesh = null;
        }

        public BossSkillVfx(BossBase boss)
        {
            _boss = boss;
            _isWarden = boss is VoidWarden;
            EnsureSharedResources();
            if (_isWarden)
            {
                AttachVoidWardenAura();
            }
        }

        public void OnPhaseTwoStarted()
        {
            _phaseTwo = true;
            if (_boss == null) return;
            Vector3 p = new Vector3(_boss.transform.position.x, 0.05f, _boss.transform.position.z);
            Color deepPurple = new Color(0.58f, 0.08f, 0.96f);
            Color crimsonVoid = new Color(0.92f, 0.10f, 0.45f);

            SpawnShockRing(p, 16f, deepPurple * 2.8f, 0.85f);
            SpawnShockRing(p + Vector3.up * 0.03f, 11f, crimsonVoid * 2.5f, 0.65f);
            SpawnBurst(p + Vector3.up * 1.1f, deepPurple, new Color(0.06f, 0.01f, 0.12f), 45, 0.9f, 2.2f, additive: true);
            SpawnBurst(p + Vector3.up * 0.8f, new Color(0.05f, 0.01f, 0.08f, 0.9f), Color.black, 24, 1.1f, 2.6f, additive: false);
            SpawnFlash(p + Vector3.up * 1.8f, crimsonVoid, 12f, 16f, 0.9f);

            if (_voidMistPs != null)
            {
                var em = _voidMistPs.emission;
                em.rateOverTime = 48f;
            }
        }

        public void Tick(float dt)
        {
            if (_voidFloorRing != null && _boss != null && _boss.IsAlive)
            {
                float speed = _phaseTwo ? 85f : 38f;
                _voidFloorRing.Rotate(0f, speed * dt, 0f, Space.Self);
                float pulse = 1f + 0.06f * Mathf.Sin(Time.time * (_phaseTwo ? 7f : 3f));
                _voidFloorRing.localScale = new Vector3(4.8f * pulse, 1f, 4.8f * pulse);
            }
        }

        public void OnTelegraphPlaced(Telegraph telegraph)
        {
            if (telegraph == null || _boss == null) return;
            EnsureSharedResources();
            TelegraphShape shape = telegraph.Shape;
            Vector3 ground = new Vector3(shape.Origin.x, 0.05f, shape.Origin.z);

            if (!_isWarden)
            {
                // Gargoyle Tyrant (Wave 5) Slam wind-up: molten lava gathering ring + sparks
                var go = new GameObject("GargoyleSlamWindup");
                go.transform.position = ground;
                go.AddComponent<MeshFilter>().sharedMesh = s_quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = s_ringAddMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.AddComponent<WindupRingVfx>().Begin(shape.Radius * 2f, new Color(1f, 0.38f, 0.08f) * 2.2f, telegraph.Duration);
                SpawnBurst(ground + Vector3.up * 0.6f, new Color(1f, 0.55f, 0.12f), new Color(1f, 0.25f, 0.05f), 14, 0.6f, 1.1f, additive: true);
                _activeWindups[telegraph] = go;
                return;
            }

            // Void Warden (Wave 10)
            if (!shape.IsCircle)
            {
                // Triple Slash wind-up: dark purple shadow sparks gathering along fan origin
                SpawnBurst(ground + Vector3.up * 1.1f, new Color(0.55f, 0.12f, 0.98f), new Color(0.08f, 0.01f, 0.14f), 12, 0.45f, 1.1f, additive: true);
            }
            else if (telegraph.Damage <= 0f)
            {
                // Pull Gravity Vortex windup
                var go = new GameObject("VoidPullVortex");
                go.transform.position = ground;
                go.AddComponent<PullVortexVfx>().Begin(shape.Radius, telegraph.Duration + 2.1f, s_quadMesh, s_ringAddMat, s_alphaDarkMat);
                _activeWindups[telegraph] = go;
            }
            else if (shape.Radius < 3.2f)
            {
                // Phase 2 Void Meteor: dark-purple portal ring + falling obsidian-violet meteor
                var go = new GameObject("VoidMeteorWindup");
                go.transform.position = ground;
                go.AddComponent<MeshFilter>().sharedMesh = s_quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = s_ringAddMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.AddComponent<WindupRingVfx>().Begin(shape.Radius * 2.1f, new Color(0.62f, 0.10f, 1f) * 2.4f, telegraph.Duration);

                var meteorGo = new GameObject("VoidFallingMeteor");
                Vector3 sky = ground + new Vector3(3.5f, 15f, -2.5f);
                meteorGo.transform.position = sky;
                meteorGo.AddComponent<VoidMeteorFallVfx>().Begin(sky, ground, Mathf.Max(0.1f, telegraph.Duration), s_sphereMesh, s_voidRockMat, s_addMat);
                _activeWindups[telegraph] = go;
            }
            else
            {
                // Ground Burst wind-up (4m): converging dark purple void ring
                var go = new GameObject("VoidBurstWindup");
                go.transform.position = ground;
                go.AddComponent<MeshFilter>().sharedMesh = s_quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = s_ringAddMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.AddComponent<WindupRingVfx>().Begin(shape.Radius * 2f, new Color(0.55f, 0.08f, 0.98f) * 2.6f, telegraph.Duration);
                _activeWindups[telegraph] = go;
            }
        }

        public void OnTelegraphRemoved(Telegraph telegraph)
        {
            if (telegraph == null) return;
            if (_activeWindups.TryGetValue(telegraph, out GameObject windup))
            {
                if (windup != null) UnityEngine.Object.Destroy(windup);
                _activeWindups.Remove(telegraph);
            }

            if (telegraph.Progress < 1f || telegraph.Damage <= 0f) return;

            EnsureSharedResources();
            TelegraphShape shape = telegraph.Shape;
            Vector3 ground = new Vector3(shape.Origin.x, 0.05f, shape.Origin.z);

            if (!_isWarden)
            {
                PlayGargoyleSlamImpact(ground, shape.Radius);
                return;
            }

            if (!shape.IsCircle)
            {
                PlayVoidFanSlash(ground, shape.Direction, shape.Radius, shape.HalfAngleDegrees * 2f);
            }
            else if (shape.Radius >= 3.2f)
            {
                PlayVoidGroundBurst(ground, shape.Radius);
            }
            else
            {
                PlayVoidMeteorImpact(ground, shape.Radius);
            }
        }

        public void ClearAll()
        {
            foreach (var kv in _activeWindups)
            {
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            _activeWindups.Clear();
        }

        public void Dispose()
        {
            ClearAll();
            if (_auraRoot != null)
            {
                UnityEngine.Object.Destroy(_auraRoot);
                _auraRoot = null;
            }
        }

        #region Wave 5: Gargoyle Tyrant Molten Slam

        private void PlayGargoyleSlamImpact(Vector3 ground, float radius)
        {
            Color lavaOrange = new Color(1f, 0.40f, 0.08f);
            Color hotGold = new Color(1f, 0.80f, 0.25f);

            SpawnShockRing(ground, radius * 2.3f, lavaOrange * 2.8f, 0.45f);
            SpawnShockRing(ground + Vector3.up * 0.03f, radius * 1.45f, hotGold * 2.4f, 0.32f);
            SpawnBurst(ground + Vector3.up * 0.4f, lavaOrange, hotGold, 36, 0.65f, 1.8f, additive: true);
            SpawnBurst(ground + Vector3.up * 0.3f, new Color(0.22f, 0.16f, 0.14f, 0.85f), new Color(0.12f, 0.10f, 0.10f, 0.7f), 18, 0.8f, 2.0f, additive: false);
            SpawnFlash(ground + Vector3.up * 1.3f, lavaOrange, 10f, radius * 3f, 0.45f);

            // Erupting magma-cracked earth pillars around the slam circle perimeter
            SpawnSpikeRing(ground, radius * 0.82f, 8, s_lavaRockMat, s_lavaGlowMat, 1.9f, 0.58f);
        }

        #endregion

        #region Wave 10: Void Warden Dark Purple & Abyssal Black Skills

        private void AttachVoidWardenAura()
        {
            if (_boss == null) return;
            _auraRoot = new GameObject("VoidWardenAura");
            _auraRoot.transform.SetParent(_boss.transform, false);

            // Rotating dark-purple rune/shadow disc at Void Warden's feet
            var ringGo = new GameObject("VoidFloorCircle");
            ringGo.transform.SetParent(_auraRoot.transform, false);
            ringGo.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            ringGo.AddComponent<MeshFilter>().sharedMesh = s_quadMesh;
            var mr = ringGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = s_ringAddMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            block.SetColor(BaseColorId, new Color(0.45f, 0.06f, 0.88f, 0.9f) * 1.8f);
            mr.SetPropertyBlock(block);
            _voidFloorRing = ringGo.transform;

            // Dark black-purple mist continuously swirling around Void Warden
            var psGo = new GameObject("VoidShadowMist");
            psGo.SetActive(false);
            psGo.transform.SetParent(_auraRoot.transform, false);
            psGo.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            _voidMistPs = psGo.AddComponent<ParticleSystem>();
            var main = _voidMistPs.main;
            main.playOnAwake = true;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
            main.gravityModifier = -0.35f;
            main.maxParticles = 140;

            var em = _voidMistPs.emission;
            em.enabled = true;
            em.rateOverTime = 26f;

            var sh = _voidMistPs.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.85f;

            var col = _voidMistPs.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.48f, 0.08f, 0.92f), 0f),
                    new GradientColorKey(new Color(0.14f, 0.02f, 0.25f), 0.5f),
                    new GradientColorKey(new Color(0.03f, 0.01f, 0.06f), 1f)
                },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var psr = psGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = s_alphaDarkMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psGo.SetActive(true);
        }

        private void PlayVoidFanSlash(Vector3 ground, Vector3 dir, float range, float arcDeg)
        {
            Quaternion rot = Quaternion.LookRotation(dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward, Vector3.up);

            // Outer electric dark-purple slash crescent sweeping forward
            SpawnVoidCrescent(ground + Vector3.up * 1.15f, rot, range, arcDeg, new Color(0.52f, 0.08f, 1.0f) * 2.8f, 0.28f, s_ringAddMat);
            // Inner pitch-black shadow slash blade
            SpawnVoidCrescent(ground + Vector3.up * 1.18f, rot, range * 0.88f, arcDeg * 0.95f, new Color(0.06f, 0.01f, 0.12f, 0.95f), 0.26f, s_alphaDarkMat);

            Vector3 midArc = ground + dir * (range * 0.55f) + Vector3.up * 0.9f;
            SpawnBurst(midArc, new Color(0.55f, 0.12f, 1f), new Color(0.10f, 0.02f, 0.18f), 22, 0.48f, 1.4f, additive: true);
            SpawnBurst(midArc, new Color(0.06f, 0.01f, 0.10f, 0.9f), Color.black, 14, 0.55f, 1.6f, additive: false);
            SpawnFlash(midArc, new Color(0.55f, 0.10f, 1f), 7f, 9f, 0.28f);
        }

        private void PlayVoidGroundBurst(Vector3 ground, float radius)
        {
            Color voidPurple = new Color(0.55f, 0.08f, 1f);
            Color abyssBlack = new Color(0.06f, 0.01f, 0.12f, 0.95f);

            // Double dark-purple + black shockwave rings
            SpawnShockRing(ground, radius * 2.4f, voidPurple * 3.0f, 0.55f);
            SpawnShockRing(ground + Vector3.up * 0.04f, radius * 1.8f, new Color(0.85f, 0.25f, 1f) * 2.4f, 0.38f);

            // Expanding pitch-black void dome at center
            var dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "VoidBlackDome";
            UnityEngine.Object.Destroy(dome.GetComponent<Collider>());
            dome.transform.position = ground + Vector3.up * 0.4f;
            var dmr = dome.GetComponent<MeshRenderer>();
            dmr.sharedMaterial = s_alphaDarkMat;
            dmr.shadowCastingMode = ShadowCastingMode.Off;
            dome.AddComponent<VoidDomeExpand>().Begin(radius * 1.4f, abyssBlack, 0.42f);

            // Abyssal obsidian-violet spires erupting around the blast circle
            SpawnSpikeRing(ground, radius * 0.85f, 8, s_voidRockMat, s_voidGlowMat, 2.5f, 0.65f);

            SpawnBurst(ground + Vector3.up * 0.7f, voidPurple, new Color(0.25f, 0.03f, 0.45f), 40, 0.75f, 2.0f, additive: true);
            SpawnBurst(ground + Vector3.up * 0.6f, abyssBlack, Color.black, 28, 0.9f, 2.4f, additive: false);
            SpawnFlash(ground + Vector3.up * 1.6f, voidPurple, 12f, radius * 3.2f, 0.55f);
        }

        private void PlayVoidMeteorImpact(Vector3 ground, float radius)
        {
            Color voidPurple = new Color(0.58f, 0.10f, 1f);
            SpawnShockRing(ground, radius * 2.3f, voidPurple * 2.8f, 0.42f);
            SpawnBurst(ground + Vector3.up * 0.4f, voidPurple, new Color(0.20f, 0.02f, 0.35f), 24, 0.55f, 1.5f, additive: true);
            SpawnBurst(ground + Vector3.up * 0.4f, new Color(0.06f, 0.01f, 0.10f, 0.9f), Color.black, 14, 0.65f, 1.7f, additive: false);
            SpawnFlash(ground + Vector3.up * 1.0f, voidPurple, 8f, radius * 3f, 0.35f);
        }

        #endregion

        #region Shared Primitives & Spawners

        private static void SpawnVoidCrescent(Vector3 pos, Quaternion rot, float radius, float arcDeg, Color color, float duration, Material mat)
        {
            var go = new GameObject("VoidSlashWave");
            go.transform.position = pos;
            go.transform.rotation = rot;
            go.AddComponent<VoidFanSlashVfx>().Begin(radius, arcDeg, color, duration, mat);
        }

        private static void SpawnShockRing(Vector3 pos, float maxDiam, Color color, float duration)
        {
            var go = new GameObject("BossShockRing");
            go.transform.position = pos;
            go.AddComponent<MeshFilter>().sharedMesh = s_quadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = s_ringAddMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            go.AddComponent<RingExpandVfx>().Begin(maxDiam, color, duration);
        }

        private static void SpawnSpikeRing(Vector3 center, float radius, int count, Material bodyMat, Material glowMat, float height, float duration)
        {
            for (int i = 0; i < count; i++)
            {
                float ang = i * (Mathf.PI * 2f / count) + Random.Range(-0.12f, 0.12f);
                Vector3 pos = center + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * radius;

                var spikeRoot = new GameObject("BossSpike");
                spikeRoot.transform.position = pos;
                spikeRoot.transform.rotation = Quaternion.Euler(Random.Range(-14f, 14f), -ang * Mathf.Rad2Deg, Random.Range(-14f, 14f));

                var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.Destroy(body.GetComponent<Collider>());
                body.transform.SetParent(spikeRoot.transform, false);
                body.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
                body.transform.localScale = new Vector3(0.42f, height, 0.42f);
                var bmr = body.GetComponent<Renderer>();
                bmr.sharedMaterial = bodyMat;
                bmr.shadowCastingMode = ShadowCastingMode.Off;

                var core = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.Destroy(core.GetComponent<Collider>());
                core.transform.SetParent(spikeRoot.transform, false);
                core.transform.localPosition = new Vector3(0f, height * 0.55f, 0f);
                core.transform.localScale = new Vector3(0.18f, height * 0.85f, 0.46f);
                var cmr = core.GetComponent<Renderer>();
                cmr.sharedMaterial = glowMat;
                cmr.shadowCastingMode = ShadowCastingMode.Off;

                spikeRoot.AddComponent<SpikeEruptVfx>().Begin(duration);
            }
        }

        private static void SpawnBurst(Vector3 pos, Color startCol, Color endCol, int count, float life, float sizeScale, bool additive)
        {
            var go = new GameObject("BossFxBurst");
            go.SetActive(false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f * sizeScale, 7.2f * sizeScale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f * sizeScale, 0.65f * sizeScale);
            main.gravityModifier = -0.25f;

            var em = ps.emission;
            em.enabled = false;
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.45f * sizeScale;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(startCol, 0f), new GradientColorKey(endCol, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = additive ? s_addMat : s_alphaDarkMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(true);
            ps.Emit(count);
            go.AddComponent<BossFxCleanup>().Begin(life + 0.15f);
        }

        private static void SpawnFlash(Vector3 pos, Color color, float intensity, float range, float duration)
        {
            var go = new GameObject("BossFxFlash");
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            go.AddComponent<BossFlashFade>().Begin(intensity, duration);
        }

        private static void EnsureSharedResources()
        {
            if (s_sphereMesh == null)
            {
                GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s_sphereMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                UnityEngine.Object.DestroyImmediate(tmp);
            }
            if (s_quadMesh == null)
            {
                s_quadMesh = new Mesh { name = "BossFxQuad" };
                s_quadMesh.vertices = new[]
                {
                    new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f),
                    new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f)
                };
                s_quadMesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                s_quadMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                s_quadMesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                s_quadMesh.RecalculateBounds();
            }
            if (s_glowTex == null) s_glowTex = MakeRadialTex("BossGlowTex", 64, r => Mathf.Pow(Mathf.Clamp01(1f - r), 2f));
            if (s_ringTex == null) s_ringTex = MakeRadialTex("BossRingTex", 128, r => Mathf.Exp(-Mathf.Pow((r - 0.85f) / 0.065f, 2f)));

            Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                             ?? Shader.Find("Particles/Standard Unlit")
                             ?? Shader.Find("Sprites/Default")
                             ?? Shader.Find("Universal Render Pipeline/Lit");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            if (s_addMat == null && pShader != null) s_addMat = MakeBlendMat("BossAddMat", pShader, s_glowTex, additive: true);
            if (s_alphaDarkMat == null && pShader != null) s_alphaDarkMat = MakeBlendMat("BossDarkMat", pShader, s_glowTex, additive: false);
            if (s_ringAddMat == null && pShader != null) s_ringAddMat = MakeBlendMat("BossRingAddMat", pShader, s_ringTex, additive: true);

            if (s_lavaRockMat == null && lit != null) s_lavaRockMat = MakeLitMat("LavaRock", lit, new Color(0.18f, 0.11f, 0.09f), null);
            if (s_lavaGlowMat == null && lit != null) s_lavaGlowMat = MakeLitMat("LavaGlow", lit, new Color(1f, 0.42f, 0.08f), new Color(3.6f, 1.1f, 0.15f));
            if (s_voidRockMat == null && lit != null) s_voidRockMat = MakeLitMat("VoidRock", lit, new Color(0.05f, 0.02f, 0.10f), new Color(0.15f, 0.02f, 0.35f));
            if (s_voidGlowMat == null && lit != null) s_voidGlowMat = MakeLitMat("VoidGlow", lit, new Color(0.55f, 0.08f, 1f), new Color(2.4f, 0.25f, 4.5f));
        }

        private static Material MakeBlendMat(string name, Shader shader, Texture2D tex, bool additive)
        {
            var mat = new Material(shader) { name = name };
            mat.SetColor(BaseColorId, Color.white);
            mat.color = Color.white;
            if (tex != null)
            {
                mat.SetTexture(BaseMapId, tex);
                mat.SetTexture(MainTexId, tex);
                mat.mainTexture = tex;
            }
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private static Material MakeLitMat(string name, Shader shader, Color baseCol, Color? emission)
        {
            var mat = new Material(shader) { name = name };
            mat.SetColor(BaseColorId, baseCol);
            mat.color = baseCol;
            mat.SetFloat("_Smoothness", 0.65f);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, emission.Value);
            }
            return mat;
        }

        private static Texture2D MakeRadialTex(string name, int size, Func<float, float> falloff)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float a = r >= 1f ? 0f : Mathf.Clamp01(falloff(r));
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        #endregion

        #region VFX Behaviours

        private sealed class WindupRingVfx : MonoBehaviour
        {
            private MeshRenderer _mr;
            private MaterialPropertyBlock _block;
            private float _maxDiam;
            private Color _color;
            private float _duration;
            private float _elapsed;

            public void Begin(float maxDiam, Color color, float duration)
            {
                _mr = GetComponent<MeshRenderer>();
                _block = new MaterialPropertyBlock();
                _maxDiam = maxDiam;
                _color = color;
                _duration = Mathf.Max(0.1f, duration);
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(_elapsed / _duration);
                float d = Mathf.Lerp(_maxDiam * 0.35f, _maxDiam, t);
                transform.localScale = new Vector3(d, 1f, d);
                transform.Rotate(0f, 120f * Time.deltaTime, 0f, Space.Self);
                _block.SetColor(BaseColorId, _color * (0.5f + 0.7f * t));
                _mr.SetPropertyBlock(_block);
            }
        }

        private sealed class PullVortexVfx : MonoBehaviour
        {
            private readonly List<Transform> _rings = new List<Transform>();
            private readonly List<MeshRenderer> _rends = new List<MeshRenderer>();
            private float _radius;
            private float _remaining;
            private MaterialPropertyBlock _block;

            public void Begin(float radius, float duration, Mesh quadMesh, Material ringMat, Material darkMat)
            {
                _radius = radius;
                _remaining = duration;
                _block = new MaterialPropertyBlock();

                for (int i = 0; i < 3; i++)
                {
                    var go = new GameObject($"VortexRing_{i}");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(0f, 0.02f * i, 0f);
                    go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = ringMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    _rings.Add(go.transform);
                    _rends.Add(mr);
                }

                // Black shadow core
                var core = new GameObject("VortexShadowCore");
                core.transform.SetParent(transform, false);
                core.transform.localPosition = new Vector3(0f, 0.06f, 0f);
                core.transform.localScale = new Vector3(4.5f, 1f, 4.5f);
                core.AddComponent<MeshFilter>().sharedMesh = quadMesh;
                var cmr = core.AddComponent<MeshRenderer>();
                cmr.sharedMaterial = darkMat;
                cmr.shadowCastingMode = ShadowCastingMode.Off;
                var cb = new MaterialPropertyBlock();
                cb.SetColor(BaseColorId, new Color(0.04f, 0.01f, 0.08f, 0.92f));
                cmr.SetPropertyBlock(cb);
            }

            private void Update()
            {
                _remaining -= Time.deltaTime;
                if (_remaining <= 0f) { Destroy(gameObject); return; }

                for (int i = 0; i < _rings.Count; i++)
                {
                    float phase = Mathf.Repeat(Time.time * 0.9f + i / 3f, 1f);
                    float d = Mathf.Lerp(_radius * 2f, 0.8f, phase);
                    _rings[i].localScale = new Vector3(d, 1f, d);
                    _rings[i].Rotate(0f, -150f * Time.deltaTime, 0f, Space.Self);
                    Color c = new Color(0.55f, 0.08f, 1f, Mathf.Sin(phase * Mathf.PI)) * 2.4f;
                    _block.SetColor(BaseColorId, c);
                    _rends[i].SetPropertyBlock(_block);
                }
            }
        }

        private sealed class VoidFanSlashVfx : MonoBehaviour
        {
            private Mesh _mesh;
            private MeshRenderer _mr;
            private MaterialPropertyBlock _block;
            private Color _color;
            private float _duration;
            private float _elapsed;

            public void Begin(float radius, float arcDeg, Color color, float duration, Material mat)
            {
                _color = color;
                _duration = Mathf.Max(0.05f, duration);
                _block = new MaterialPropertyBlock();
                _mesh = BuildFanCrescent(radius, arcDeg, 24);
                gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _mr = gameObject.AddComponent<MeshRenderer>();
                _mr.sharedMaterial = mat;
                _mr.shadowCastingMode = ShadowCastingMode.Off;
                Apply(0f);
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = _elapsed / _duration;
                if (t >= 1f) { Destroy(_mesh); Destroy(gameObject); return; }
                Apply(t);
            }

            private void Apply(float t)
            {
                float s = Mathf.Lerp(0.45f, 1.06f, 1f - Mathf.Pow(1f - t, 2.5f));
                transform.localScale = new Vector3(s, 1f, s);
                Color c = _color;
                c.a *= (1f - t);
                _block.SetColor(BaseColorId, c);
                _mr.SetPropertyBlock(_block);
            }

            private static Mesh BuildFanCrescent(float radius, float arcDeg, int segs)
            {
                var verts = new Vector3[(segs + 1) * 2];
                var uvs = new Vector2[(segs + 1) * 2];
                var tris = new int[segs * 6];
                float start = -arcDeg * 0.5f * Mathf.Deg2Rad;
                float step = arcDeg * Mathf.Deg2Rad / segs;
                for (int i = 0; i <= segs; i++)
                {
                    float u = i / (float)segs;
                    float a = start + step * i;
                    float taper = Mathf.Sin(u * Mathf.PI);
                    float outerR = radius;
                    float innerR = Mathf.Max(0.4f, radius * (1f - 0.35f * taper));
                    Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    verts[i * 2] = d * innerR;
                    verts[i * 2 + 1] = d * outerR;
                    uvs[i * 2] = new Vector2(0.5f, 0f);
                    uvs[i * 2 + 1] = new Vector2(0.5f, 1f);
                    if (i < segs)
                    {
                        int vi = i * 2, ti = i * 6;
                        tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 3;
                        tris[ti + 3] = vi; tris[ti + 4] = vi + 3; tris[ti + 5] = vi + 2;
                    }
                }
                var m = new Mesh { name = "VoidFanCrescent", vertices = verts, uv = uvs, triangles = tris };
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
        }

        private sealed class VoidMeteorFallVfx : MonoBehaviour
        {
            private Vector3 _start;
            private Vector3 _end;
            private float _duration;
            private float _elapsed;

            public void Begin(Vector3 start, Vector3 end, float duration, Mesh sphereMesh, Material rockMat, Material trailMat)
            {
                _start = start;
                _end = end;
                _duration = duration;
                gameObject.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
                var mr = gameObject.AddComponent<MeshRenderer>();
                mr.sharedMaterial = rockMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                transform.localScale = new Vector3(0.95f, 0.95f, 1.2f);
                transform.rotation = Quaternion.LookRotation((end - start).normalized);

                var tr = gameObject.AddComponent<TrailRenderer>();
                tr.sharedMaterial = trailMat;
                tr.time = 0.25f;
                tr.startWidth = 1.0f;
                tr.endWidth = 0f;
                tr.shadowCastingMode = ShadowCastingMode.Off;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(new Color(0.62f, 0.12f, 1f), 0f), new GradientColorKey(new Color(0.10f, 0.02f, 0.20f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                tr.colorGradient = grad;
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(_elapsed / _duration);
                transform.position = Vector3.Lerp(_start, _end, t * t);
                if (t >= 1f) Destroy(gameObject);
            }
        }

        private sealed class VoidDomeExpand : MonoBehaviour
        {
            private MeshRenderer _mr;
            private MaterialPropertyBlock _block;
            private float _maxDiam;
            private Color _color;
            private float _duration;
            private float _elapsed;

            public void Begin(float maxDiam, Color color, float duration)
            {
                _mr = GetComponent<MeshRenderer>();
                _block = new MaterialPropertyBlock();
                _maxDiam = maxDiam;
                _color = color;
                _duration = duration;
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = _elapsed / _duration;
                if (t >= 1f) { Destroy(gameObject); return; }
                float d = Mathf.Lerp(0.3f, 1f, 1f - Mathf.Pow(1f - t, 3f)) * _maxDiam;
                transform.localScale = Vector3.one * d;
                Color c = _color;
                c.a *= (1f - t);
                _block.SetColor(BaseColorId, c);
                _mr.SetPropertyBlock(_block);
            }
        }

        private sealed class SpikeEruptVfx : MonoBehaviour
        {
            private float _duration;
            private float _elapsed;

            public void Begin(float duration)
            {
                _duration = duration;
                transform.localScale = new Vector3(1f, 0.05f, 1f);
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = _elapsed / _duration;
                if (t >= 1f) { Destroy(gameObject); return; }
                float yScale = t < 0.18f ? Mathf.Lerp(0.05f, 1f, t / 0.18f) : t < 0.55f ? 1f : Mathf.Lerp(1f, 0f, (t - 0.55f) / 0.45f);
                transform.localScale = new Vector3(1f, yScale, 1f);
            }
        }

        private sealed class RingExpandVfx : MonoBehaviour
        {
            private MeshRenderer _mr;
            private MaterialPropertyBlock _block;
            private float _maxDiam;
            private Color _color;
            private float _duration;
            private float _elapsed;

            public void Begin(float maxDiam, Color color, float duration)
            {
                _mr = GetComponent<MeshRenderer>();
                _block = new MaterialPropertyBlock();
                _maxDiam = maxDiam;
                _color = color;
                _duration = Mathf.Max(0.05f, duration);
                Apply(0f);
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = _elapsed / _duration;
                if (t >= 1f) { Destroy(gameObject); return; }
                Apply(t);
            }

            private void Apply(float t)
            {
                float d = Mathf.Lerp(0.15f, 1f, 1f - Mathf.Pow(1f - t, 3f)) * _maxDiam;
                transform.localScale = new Vector3(d, 1f, d);
                Color c = _color;
                c.a *= (1f - t) * (1f - t);
                _block.SetColor(BaseColorId, c);
                _mr.SetPropertyBlock(_block);
            }
        }

        private sealed class BossFlashFade : MonoBehaviour
        {
            private Light _light;
            private float _intensity;
            private float _duration;
            private float _elapsed;
            public void Begin(float intensity, float duration) { _light = GetComponent<Light>(); _intensity = intensity; _duration = duration; }
            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = _elapsed / _duration;
                if (t >= 1f) { Destroy(gameObject); return; }
                _light.intensity = _intensity * (1f - t) * (1f - t);
            }
        }

        private sealed class BossFxCleanup : MonoBehaviour
        {
            private float _remaining;
            public void Begin(float seconds) => _remaining = seconds;
            private void Update() { _remaining -= Time.deltaTime; if (_remaining <= 0f) Destroy(gameObject); }
        }

        #endregion
    }
}
