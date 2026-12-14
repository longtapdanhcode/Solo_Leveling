using System;
using System.Collections.Generic;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Player;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace MicroArena.Gameplay.Cards
{
    /// <summary>
    /// Procedural visual effects for all 9 upgrade card skills so every picked core skill is
    /// immediately readable on Kaelen, on her attacks, and on afflicted enemies.
    /// </summary>
    internal sealed partial class CardSkillVfx : IDisposable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        private static Texture2D s_softGlowTex;
        private static Texture2D s_ringTex;
        private static Material s_additiveParticleMat;
        private static Material s_ringAdditiveMat;
        private static Material s_lightningMat;
        private static Material s_meteorRockMat;
        private static Mesh s_sphereMesh;
        private static Mesh s_quadMesh;

        private readonly Transform _hostRoot;
        private readonly Health _health;
        private readonly PlayerController _player;
        private readonly Dictionary<IDamageable, EnemyBurnVfx> _burnVfx = new Dictionary<IDamageable, EnemyBurnVfx>();
        private readonly List<IDamageable> _staleBurns = new List<IDamageable>();

        // Persistent aura attachments on Kaelen
        private GameObject _auraRoot;
        private TrailRenderer _speedTrailL;
        private TrailRenderer _speedTrailR;
        private ParticleSystem _speedWindPs;
        private ParticleSystem _powerAuraPs;
        private ParticleSystem _bloodAuraPs;
        private GameObject _rageRoot;
        private ParticleSystem _ragePs;
        private Transform _rageRing;
        private Transform _vitalityRing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAssets()
        {
            s_softGlowTex = null;
            s_ringTex = null;
            s_additiveParticleMat = null;
            s_ringAdditiveMat = null;
            s_lightningMat = null;
            s_meteorRockMat = null;
            s_sphereMesh = null;
            s_quadMesh = null;
            ResetSignatureStatics();
        }

        public CardSkillVfx(Transform hostRoot, Health health, PlayerController player)
        {
            _hostRoot = hostRoot;
            _health = health;
            _player = player;
        }

        public void ResetAll()
        {
            foreach (var kv in _burnVfx)
            {
                if (kv.Value != null) kv.Value.StopAndFade();
            }
            _burnVfx.Clear();

            if (_speedTrailL != null) { _speedTrailL.emitting = false; _speedTrailL.Clear(); }
            if (_speedTrailR != null) { _speedTrailR.emitting = false; _speedTrailR.Clear(); }
            SetEmitting(_speedWindPs, false);
            SetEmitting(_powerAuraPs, false);
            SetEmitting(_bloodAuraPs, false);
            SetEmitting(_ragePs, false);
            if (_rageRoot != null) _rageRoot.SetActive(false);
            if (_vitalityRing != null) _vitalityRing.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            ResetAll();
            if (_auraRoot != null)
            {
                UnityEngine.Object.Destroy(_auraRoot);
                _auraRoot = null;
            }
        }

        public void OnCardPicked(CardConfig card, ModifierStack stack)
        {
            if (card == null || _health == null) return;
            EnsureSharedResources();
            EnsurePlayerAuras();

            Vector3 pos = _health.transform.position;
            switch (card.Effect)
            {
                case CardEffectKind.HealAndMaxHealth:
                    PlayHealBurst(pos, new Color(0.24f, 0.96f, 0.48f), 22);
                    break;
                case CardEffectKind.DamagePercent:
                    SpawnRing(pos, 1.8f, new Color(1f, 0.78f, 0.22f) * 2f, 0.45f);
                    break;
                case CardEffectKind.MoveSpeedPercent:
                    SpawnRing(pos, 1.8f, new Color(0.25f, 0.95f, 1f) * 2f, 0.45f);
                    break;
                case CardEffectKind.Burn:
                    SpawnRing(pos, 2.2f, new Color(1f, 0.35f, 0.08f) * 2.2f, 0.5f);
                    break;
                case CardEffectKind.ChainLightning:
                    SpawnRing(pos, 2.2f, new Color(0.35f, 0.9f, 1f) * 2.4f, 0.5f);
                    break;
                case CardEffectKind.BloodVortex:
                    SpawnRing(pos, 2.4f, new Color(0.95f, 0.12f, 0.26f) * 2.2f, 0.55f);
                    break;
                case CardEffectKind.Meteor:
                    SpawnRing(pos, 2.4f, new Color(1f, 0.48f, 0.12f) * 2.4f, 0.55f);
                    break;
                case CardEffectKind.VoidRage:
                    SpawnRing(pos, 2.4f, new Color(0.85f, 0.20f, 1f) * 2.4f, 0.55f);
                    break;
            }
            PlayPickSignature(card.Effect, pos); // per-card motion on top of the coloured ring
        }

        public void Tick(float dt, ModifierStack stack)
        {
            if (_health == null) return;
            if (stack == null)
            {
                ResetAll();
                return;
            }

            EnsureSharedResources();
            EnsurePlayerAuras();

            bool alive = _health.IsAlive;
            float healthFrac = _health.Max > 0f ? _health.Current / _health.Max : 1f;
            bool isMoving = alive && _player != null && _player.MoveDirection.sqrMagnitude > 0.04f;

            // 1. MoveSpeedPercent: cyan-white speed wind ribbons & gusts behind Kaelen
            bool hasSpeed = alive && stack.MoveSpeedMultiplier > 1.01f;
            if (_speedTrailL != null) _speedTrailL.emitting = hasSpeed && isMoving;
            if (_speedTrailR != null) _speedTrailR.emitting = hasSpeed && isMoving;
            SetEmitting(_speedWindPs, hasSpeed && isMoving);

            // 2. DamagePercent: warm golden battle sparks
            SetEmitting(_powerAuraPs, alive && stack.DamageMultiplier > 1.01f);

            // 3. HealAndMaxHealth: soft emerald vitality floor ring
            if (_vitalityRing != null)
            {
                bool hasMaxHp = alive && stack.MaxHealthBonus > 0.01f;
                _vitalityRing.gameObject.SetActive(hasMaxHp);
                if (hasMaxHp)
                {
                    float pulse = 1f + 0.06f * Mathf.Sin(Time.time * 3f);
                    _vitalityRing.localScale = new Vector3(1.55f * pulse, 1f, 1.55f * pulse);
                }
            }

            // 4. BloodVortex: subtle crimson blood mist orbiting Kaelen
            SetEmitting(_bloodAuraPs, alive && stack.KillHealPercent > 0.01f);

            // 5. VoidRage: intense purple-crimson berserk aura below HP threshold
            bool raging = alive && stack.IsRaging(healthFrac);
            if (_rageRoot != null)
            {
                _rageRoot.SetActive(raging);
                if (raging && _rageRing != null)
                {
                    float p = 1f + 0.12f * Mathf.Sin(Time.time * 9f);
                    _rageRing.localScale = new Vector3(2.2f * p, 1f, 2.2f * p);
                    _rageRing.Rotate(0f, 110f * dt, 0f, Space.Self);
                }
            }
            SetEmitting(_ragePs, raging);
        }

        #region Swing Arc VFX (Burn / BloodVortex / ChainLightning / Damage / VoidRage)

        public void OnSwingStarted(int step, ModifierStack stack, float slashRadius)
        {
            if (_health == null || stack == null) return;
            EnsureSharedResources();

            bool hasBurn = stack.BurnDamagePerSecond > 0f;
            bool hasBlood = stack.KillHealPercent > 0f || stack.SwingRadiusMultiplier > 1.01f;
            bool hasChainStep = stack.ChainDamage > 0f && step == 2;
            bool hasDmg = stack.DamageMultiplier > 1.01f;
            float healthFrac = _health.Max > 0f ? _health.Current / _health.Max : 1f;
            bool isRaging = stack.IsRaging(healthFrac);

            // Only show elemental/skill slash waves when at least one combat card modifies the slash
            if (!hasBurn && !hasBlood && !hasChainStep && !hasDmg && !isRaging) return;

            Transform t = _health.transform;
            Vector3 origin = t.position + Vector3.up * 0.95f;
            Vector3 forward = t.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            Quaternion facing = Quaternion.LookRotation(forward.normalized, Vector3.up);

            float tilt = step == 0 ? 18f : step == 1 ? -22f : 6f;

            if (hasBlood)
            {
                SpawnSlashArc(origin, facing, tilt, slashRadius, new Color(0.95f, 0.10f, 0.25f) * 2.4f, 0.22f);
            }
            if (hasBurn)
            {
                SpawnSlashArc(origin + Vector3.up * 0.06f, facing, tilt * 0.8f, slashRadius * 0.94f, new Color(1f, 0.40f, 0.08f) * 2.6f, 0.20f);
                SpawnBurstParticles(origin + forward * (slashRadius * 0.5f), new Color(1f, 0.45f, 0.1f), 10, 0.35f);
            }
            if (hasChainStep)
            {
                SpawnSlashArc(origin + Vector3.up * 0.1f, facing, -tilt, slashRadius * 1.02f, new Color(0.35f, 0.92f, 1f) * 2.8f, 0.22f);
            }
            else if (isRaging && !hasBlood && !hasBurn)
            {
                SpawnSlashArc(origin, facing, tilt, slashRadius, new Color(0.85f, 0.18f, 0.95f) * 2.6f, 0.20f);
            }
            else if (hasDmg && !hasBlood && !hasBurn)
            {
                SpawnSlashArc(origin, facing, tilt, slashRadius * 0.92f, new Color(1f, 0.78f, 0.22f) * 2.0f, 0.18f);
            }

            PlaySwingSignatures(origin, facing, slashRadius, hasBurn, stack.KillHealPercent > 0f, hasChainStep, hasDmg, isRaging);
        }

        private void SpawnSlashArc(Vector3 origin, Quaternion facing, float rollTilt, float radius, Color hdrColor, float duration)
        {
            var go = new GameObject("SkillSlashArc");
            go.transform.position = origin;
            go.transform.rotation = facing * Quaternion.Euler(0f, 0f, rollTilt);
            var arc = go.AddComponent<SlashArcVfx>();
            arc.Begin(radius, hdrColor, duration, s_ringAdditiveMat != null ? s_ringAdditiveMat : s_additiveParticleMat);
        }

        #endregion

        #region Burn VFX on Enemies (Vết Chém Hỏa Ngục)

        public void NotifyBurnApplied(IDamageable target, int stacks)
        {
            if (target == null || target.Transform == null || !target.IsAlive) return;
            EnsureSharedResources();

            if (!_burnVfx.TryGetValue(target, out EnemyBurnVfx vfx) || vfx == null)
            {
                var go = new GameObject("EnemyBurnVfx");
                vfx = go.AddComponent<EnemyBurnVfx>();
                vfx.Init(target, s_additiveParticleMat);
                _burnVfx[target] = vfx;
            }
            vfx.SetStacks(stacks);
        }

        public void SyncActiveBurns(Dictionary<IDamageable, BurnStatus> activeBurns)
        {
            if (_burnVfx.Count == 0) return;
            _staleBurns.Clear();
            foreach (var kv in _burnVfx)
            {
                IDamageable target = kv.Key;
                if (target == null || !target.IsAlive || target.Transform == null ||
                    !activeBurns.TryGetValue(target, out BurnStatus st) || !st.IsActive)
                {
                    _staleBurns.Add(target);
                }
                else if (kv.Value != null)
                {
                    kv.Value.SetStacks(st.Stacks);
                }
            }
            for (int i = 0; i < _staleBurns.Count; i++)
            {
                IDamageable key = _staleBurns[i];
                if (_burnVfx.TryGetValue(key, out EnemyBurnVfx vfx) && vfx != null)
                {
                    vfx.StopAndFade();
                }
                _burnVfx.Remove(key);
            }
        }

        #endregion

        #region Chain Lightning VFX (Lôi Chấn)

        public void SpawnChainLightning(Vector3 originPos, IReadOnlyList<IDamageable> jumpedTargets)
        {
            EnsureSharedResources();
            Vector3 prev = originPos + Vector3.up * 0.9f;
            Color boltColor = new Color(0.45f, 0.94f, 1f);

            SpawnBurstParticles(prev, boltColor, 10, 0.35f);
            SpawnRing(originPos, 1.4f, boltColor * 2.2f, 0.25f);

            if (jumpedTargets == null) return;
            for (int i = 0; i < jumpedTargets.Count; i++)
            {
                IDamageable target = jumpedTargets[i];
                if (target == null || target.Transform == null) continue;

                Vector3 next = target.Transform.position + Vector3.up * 0.9f;
                CreateLightningArc(prev, next, boltColor);
                SpawnBurstParticles(next, boltColor, 14, 0.4f);
                SpawnRing(target.Transform.position, 1.5f, boltColor * 2.5f, 0.28f);
                prev = next;
            }
        }

        private void CreateLightningArc(Vector3 start, Vector3 end, Color color)
        {
            var go = new GameObject("LightningBoltArc");
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = s_lightningMat;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.startWidth = 0.24f;
            lr.endWidth = 0.14f;
            lr.startColor = Color.white;
            lr.endColor = color;
            go.AddComponent<LightningArcVfx>().Begin(start, end, 0.24f);
        }

        #endregion

        #region Blood Vortex Drain VFX (Vòng Xoáy Huyết Thần)

        public void SpawnBloodKillDrain(Vector3 enemyPos)
        {
            if (_health == null) return;
            EnsureSharedResources();

            Vector3 start = new Vector3(enemyPos.x, 0.7f, enemyPos.z);
            Color crimson = new Color(0.95f, 0.12f, 0.26f);
            SpawnBurstParticles(start, crimson, 10, 0.35f);

            var go = new GameObject("BloodDrainOrb");
            go.transform.position = start;
            var orb = go.AddComponent<BloodDrainOrbVfx>();
            orb.Begin(start, _health.transform, crimson, s_additiveParticleMat, () =>
            {
                if (_health != null && _health.IsAlive)
                {
                    PlayHealBurst(_health.transform.position, new Color(0.28f, 0.95f, 0.45f), 8);
                }
            });
        }

        #endregion

        #region Meteor Marker, Falling Rock & Explosion (Sao Băng Giáng Trần)

        public GameObject CreateMeteorStrikeVisual(Vector3 groundPos, float radius, float delaySeconds)
        {
            EnsureSharedResources();

            // 1. Glowing fiery target ring on floor
            var marker = new GameObject("MeteorTargetReticle");
            marker.transform.position = new Vector3(groundPos.x, 0.04f, groundPos.z);
            marker.AddComponent<MeshFilter>().sharedMesh = s_quadMesh;
            var mr = marker.AddComponent<MeshRenderer>();
            mr.sharedMaterial = s_ringAdditiveMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            marker.AddComponent<MeteorReticlePulse>().Begin(radius * 2.1f, new Color(1f, 0.42f, 0.10f) * 2.2f);

            // 2. Blazing meteor boulder streaking down from above to land right at delaySeconds
            var rockGo = new GameObject("FallingMeteor");
            Vector3 skyStart = groundPos + new Vector3(-4.2f, 15.5f, -3.2f);
            rockGo.transform.position = skyStart;
            rockGo.AddComponent<MeteorFallVfx>().Begin(skyStart, groundPos, Mathf.Max(0.08f, delaySeconds),
                s_sphereMesh, s_meteorRockMat, s_additiveParticleMat);

            return marker;
        }

        public void SpawnMeteorImpact(Vector3 groundPos, float radius)
        {
            EnsureSharedResources();
            Color fire = new Color(1f, 0.45f, 0.10f);
            SpawnRing(groundPos, radius * 1.15f, fire * 2.6f, 0.5f);
            SpawnRing(groundPos, radius * 0.65f, new Color(1f, 0.85f, 0.35f) * 2.2f, 0.32f);
            SpawnBurstParticles(groundPos + Vector3.up * 0.4f, fire, 38, 0.75f, 2.2f);
            SpawnBurstParticles(groundPos + Vector3.up * 0.3f, new Color(1f, 0.82f, 0.3f), 20, 0.55f, 1.3f);
            SpawnPointFlash(groundPos + Vector3.up * 1.2f, fire, 10f, radius * 3.2f, 0.45f);
            MeteorImpactExtras(groundPos, radius);
        }

        #endregion

        #region Player Auras & Helpers

        private void EnsurePlayerAuras()
        {
            if (_auraRoot != null || _health == null) return;

            _auraRoot = new GameObject("CardSkillAuras");
            _auraRoot.transform.SetParent(_health.transform, false);

            // Speed trails (Giày Bão) attached left & right of Kaelen's hips/ankles
            _speedTrailL = CreateRibbonTrail("SpeedTrailL", _auraRoot.transform, new Vector3(-0.32f, 0.45f, -0.05f), new Color(0.28f, 0.94f, 1f));
            _speedTrailR = CreateRibbonTrail("SpeedTrailR", _auraRoot.transform, new Vector3(0.32f, 0.45f, -0.05f), new Color(0.28f, 0.94f, 1f));
            _speedWindPs = CreateAuraParticles("SpeedWindPs", _auraRoot.transform, new Vector3(0f, 0.45f, 0f),
                new Color(0.38f, 0.96f, 1f), rate: 26f, speed: 1.8f, size: 0.24f, gravity: -0.05f);

            // Damage golden sparks (Sức Mạnh Thô)
            _powerAuraPs = CreateAuraParticles("PowerAuraPs", _auraRoot.transform, new Vector3(0f, 0.9f, 0f),
                new Color(1f, 0.78f, 0.22f), rate: 10f, speed: 0.7f, size: 0.22f, gravity: -0.35f);

            // Blood mist (Vòng Xoáy Huyết Thần)
            _bloodAuraPs = CreateAuraParticles("BloodAuraPs", _auraRoot.transform, new Vector3(0f, 0.75f, 0f),
                new Color(0.95f, 0.14f, 0.28f), rate: 12f, speed: 0.6f, size: 0.28f, gravity: -0.25f);

            // Vitality foot ring (Huyết Nhũ)
            _vitalityRing = CreateRingChild("VitalityRing", _auraRoot.transform, new Vector3(0f, 0.03f, 0f), new Color(0.25f, 0.95f, 0.5f) * 1.4f);
            _vitalityRing.gameObject.SetActive(false);

            // Berserk aura (Cuồng Nộ Hư Vô)
            _rageRoot = new GameObject("VoidRageAura");
            _rageRoot.transform.SetParent(_auraRoot.transform, false);
            _ragePs = CreateAuraParticles("RageFlames", _rageRoot.transform, new Vector3(0f, 0.65f, 0f),
                new Color(0.90f, 0.18f, 0.95f), rate: 34f, speed: 1.6f, size: 0.42f, gravity: -0.6f);
            _rageRing = CreateRingChild("RageRing", _rageRoot.transform, new Vector3(0f, 0.04f, 0f), new Color(0.95f, 0.15f, 0.55f) * 2.2f);
            _rageRoot.SetActive(false);
        }

        private TrailRenderer CreateRibbonTrail(string name, Transform parent, Vector3 localPos, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = s_additiveParticleMat;
            tr.time = 0.28f;
            tr.startWidth = 0.22f;
            tr.endWidth = 0f;
            tr.minVertexDistance = 0.05f;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.emitting = false;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(col, 0.4f), new GradientColorKey(col, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = grad;
            return tr;
        }

        private ParticleSystem CreateAuraParticles(string name, Transform parent, Vector3 localPos, Color col,
            float rate, float speed, float size, float gravity)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.65f, size);
            main.startColor = col;
            main.gravityModifier = gravity;
            main.maxParticles = 120;

            var em = ps.emission;
            em.enabled = false;
            em.rateOverTime = rate;

            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.42f;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(col, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            colLife.color = new ParticleSystem.MinMaxGradient(grad);

            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.1f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = s_additiveParticleMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            go.SetActive(true);
            return ps;
        }

        private Transform CreateRingChild(string name, Transform parent, Vector3 localPos, Color hdrColor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.AddComponent<MeshFilter>().sharedMesh = s_quadMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = s_ringAdditiveMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetColor(BaseColorId, hdrColor);
            r.SetPropertyBlock(block);
            return go.transform;
        }

        private void PlayHealBurst(Vector3 pos, Color color, int count)
        {
            SpawnRing(pos, 1.7f, color * 2f, 0.45f);
            SpawnBurstParticles(pos + Vector3.up * 0.6f, color, count, 0.55f, 1.2f);
        }

        private void SpawnRing(Vector3 pos, float radius, Color hdrColor, float seconds)
        {
            var go = new GameObject("CardFxRing");
            go.transform.position = new Vector3(pos.x, 0.04f, pos.z);
            go.AddComponent<MeshFilter>().sharedMesh = s_quadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = s_ringAdditiveMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.AddComponent<ExpandingRingVfx>().Begin(radius * 2f, hdrColor, seconds);
        }

        private void SpawnBurstParticles(Vector3 pos, Color color, int count, float lifetime, float sizeScale = 1f)
        {
            var go = new GameObject("CardFxBurst");
            go.SetActive(false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.6f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f * sizeScale, 6.2f * sizeScale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f * sizeScale, 0.42f * sizeScale);
            main.startColor = color;
            main.gravityModifier = -0.25f;
            var em = ps.emission;
            em.enabled = false;
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.25f * sizeScale;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = s_additiveParticleMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(true);
            ps.Emit(count);
            go.AddComponent<TimedDestroyVfx>().Begin(lifetime + 0.15f);
        }

        private static void SpawnPointFlash(Vector3 pos, Color color, float intensity, float range, float seconds)
        {
            var go = new GameObject("CardFxFlash");
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            go.AddComponent<FlashFadeVfx>().Begin(intensity, seconds);
        }

        private static void SetEmitting(ParticleSystem ps, bool active)
        {
            if (ps == null) return;
            var em = ps.emission;
            if (em.enabled != active) em.enabled = active;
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
                s_quadMesh = new Mesh { name = "VfxFlatQuad" };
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
            if (s_softGlowTex == null)
            {
                s_softGlowTex = MakeRadialTex("CardGlowTex", 64, r => Mathf.Pow(Mathf.Clamp01(1f - r), 2.1f));
            }
            if (s_ringTex == null)
            {
                s_ringTex = MakeRadialTex("CardRingTex", 128, r => Mathf.Exp(-Mathf.Pow((r - 0.85f) / 0.065f, 2f)));
            }

            Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                             ?? Shader.Find("Particles/Standard Unlit")
                             ?? Shader.Find("Sprites/Default")
                             ?? Shader.Find("Universal Render Pipeline/Lit");

            if (s_additiveParticleMat == null && pShader != null)
            {
                s_additiveParticleMat = MakeAdditiveMat("CardParticleAdd", pShader, s_softGlowTex);
            }
            if (s_ringAdditiveMat == null && pShader != null)
            {
                s_ringAdditiveMat = MakeAdditiveMat("CardRingAdd", pShader, s_ringTex);
            }
            if (s_lightningMat == null && pShader != null)
            {
                s_lightningMat = MakeAdditiveMat("CardLightningAdd", pShader, null);
            }
            if (s_meteorRockMat == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (lit != null)
                {
                    s_meteorRockMat = new Material(lit) { name = "MeteorRockMat" };
                    s_meteorRockMat.SetColor(BaseColorId, new Color(1f, 0.45f, 0.12f));
                    s_meteorRockMat.EnableKeyword("_EMISSION");
                    s_meteorRockMat.SetColor(EmissionColorId, new Color(4.5f, 1.4f, 0.2f));
                }
            }
        }

        private static Material MakeAdditiveMat(string name, Shader shader, Texture2D tex)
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
            mat.SetFloat("_Blend", 2f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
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

        #region MonoBehaviour VFX Runners

        private sealed class SlashArcVfx : MonoBehaviour
        {
            private Mesh _mesh;
            private MeshRenderer _renderer;
            private MaterialPropertyBlock _block;
            private Color _color;
            private float _duration;
            private float _elapsed;

            public void Begin(float radius, Color color, float duration, Material mat)
            {
                _color = color;
                _duration = Mathf.Max(0.05f, duration);
                _block = new MaterialPropertyBlock();

                _mesh = BuildCrescentMesh(radius, 125f, 20);
                gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _renderer = gameObject.AddComponent<MeshRenderer>();
                _renderer.sharedMaterial = mat;
                _renderer.shadowCastingMode = ShadowCastingMode.Off;
                _renderer.receiveShadows = false;
                Apply(0f);
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = _elapsed / _duration;
                if (t >= 1f)
                {
                    Destroy(_mesh);
                    Destroy(gameObject);
                    return;
                }
                Apply(t);
            }

            private void Apply(float t)
            {
                float s = Mathf.Lerp(0.85f, 1.12f, t);
                transform.localScale = new Vector3(s, 1f, s);
                Color c = _color;
                c.a *= (1f - t);
                _block.SetColor(BaseColorId, c);
                _renderer.SetPropertyBlock(_block);
            }

            private static Mesh BuildCrescentMesh(float radius, float arcDeg, int segments)
            {
                var verts = new Vector3[(segments + 1) * 2];
                var uvs = new Vector2[(segments + 1) * 2];
                var tris = new int[segments * 6];
                float start = -arcDeg * 0.5f * Mathf.Deg2Rad;
                float step = arcDeg * Mathf.Deg2Rad / segments;

                for (int i = 0; i <= segments; i++)
                {
                    float u = i / (float)segments;
                    float ang = start + step * i;
                    float taper = Mathf.Sin(u * Mathf.PI); // thick in center, sharp tips
                    float outerR = radius;
                    float innerR = Mathf.Max(0.25f, radius * (1f - 0.36f * taper));
                    Vector3 dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                    verts[i * 2] = dir * innerR;
                    verts[i * 2 + 1] = dir * outerR;
                    uvs[i * 2] = new Vector2(0.5f, 0f);
                    uvs[i * 2 + 1] = new Vector2(0.5f, 1f);

                    if (i < segments)
                    {
                        int vi = i * 2;
                        int ti = i * 6;
                        tris[ti] = vi;
                        tris[ti + 1] = vi + 1;
                        tris[ti + 2] = vi + 3;
                        tris[ti + 3] = vi;
                        tris[ti + 4] = vi + 3;
                        tris[ti + 5] = vi + 2;
                    }
                }
                var m = new Mesh { name = "SlashCrescent", vertices = verts, uv = uvs, triangles = tris };
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
        }

        private sealed class EnemyBurnVfx : MonoBehaviour
        {
            private IDamageable _target;
            private ParticleSystem _flames;
            private ParticleSystem.EmissionModule _emission;
            private float _fadeTimer = -1f;

            public void Init(IDamageable target, Material mat)
            {
                _target = target;
                transform.position = target.Transform.position + Vector3.up * 0.65f;

                var psGo = new GameObject("BurnFlames");
                psGo.SetActive(false);
                psGo.transform.SetParent(transform, false);
                _flames = psGo.AddComponent<ParticleSystem>();
                var main = _flames.main;
                main.playOnAwake = true;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.65f);
                main.gravityModifier = -0.8f;
                main.maxParticles = 90;

                _emission = _flames.emission;
                _emission.enabled = true;
                _emission.rateOverTime = 24f;

                var shape = _flames.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.42f;

                var col = _flames.colorOverLifetime;
                col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(1f, 0.86f, 0.35f), 0f),
                        new GradientColorKey(new Color(1f, 0.36f, 0.08f), 0.45f),
                        new GradientColorKey(new Color(0.55f, 0.08f, 0.05f), 1f)
                    },
                    new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
                col.color = new ParticleSystem.MinMaxGradient(grad);

                var sz = _flames.sizeOverLifetime;
                sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.1f));

                var psr = psGo.GetComponent<ParticleSystemRenderer>();
                psr.sharedMaterial = mat;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psGo.SetActive(true);
            }

            public void SetStacks(int stacks)
            {
                if (_flames == null || _fadeTimer >= 0f) return;
                _emission.rateOverTime = 16f + Mathf.Clamp(stacks, 1, 5) * 14f;
            }

            public void StopAndFade()
            {
                if (_fadeTimer >= 0f) return;
                _fadeTimer = 0.55f;
                if (_flames != null) _emission.enabled = false;
            }

            private void Update()
            {
                if (_fadeTimer >= 0f)
                {
                    _fadeTimer -= Time.deltaTime;
                    if (_fadeTimer <= 0f) Destroy(gameObject);
                    return;
                }
                if (_target == null || !_target.IsAlive || _target.Transform == null)
                {
                    StopAndFade();
                    return;
                }
                transform.position = _target.Transform.position + Vector3.up * 0.65f;
            }
        }

        private sealed class LightningArcVfx : MonoBehaviour
        {
            private LineRenderer _lr;
            private Vector3 _start;
            private Vector3 _end;
            private float _duration;
            private float _elapsed;

            public void Begin(Vector3 start, Vector3 end, float duration)
            {
                _lr = GetComponent<LineRenderer>();
                _start = start;
                _end = end;
                _duration = duration;
                RebuildJaggedPath();
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                if (_elapsed >= _duration)
                {
                    Destroy(gameObject);
                    return;
                }
                float fade = 1f - (_elapsed / _duration);
                _lr.widthMultiplier = fade;
                if (Random.value < 0.45f) RebuildJaggedPath();
            }

            private void RebuildJaggedPath()
            {
                const int segments = 10;
                _lr.positionCount = segments + 1;
                Vector3 dir = _end - _start;
                float len = dir.magnitude;
                float jitter = Mathf.Clamp(len * 0.16f, 0.18f, 0.75f);

                for (int i = 0; i <= segments; i++)
                {
                    float t = i / (float)segments;
                    Vector3 pt = Vector3.Lerp(_start, _end, t);
                    if (i > 0 && i < segments)
                    {
                        pt += new Vector3(Random.Range(-jitter, jitter), Random.Range(-jitter * 0.4f, jitter * 0.5f), Random.Range(-jitter, jitter));
                    }
                    _lr.SetPosition(i, pt);
                }
            }
        }

        private sealed class BloodDrainOrbVfx : MonoBehaviour
        {
            private Vector3 _start;
            private Transform _target;
            private float _elapsed;
            private const float Duration = 0.28f;
            private Action _onArrived;

            public void Begin(Vector3 start, Transform target, Color color, Material particleMat, Action onArrived)
            {
                _start = start;
                _target = target;
                _onArrived = onArrived;

                var tr = gameObject.AddComponent<TrailRenderer>();
                tr.sharedMaterial = particleMat;
                tr.time = 0.18f;
                tr.startWidth = 0.28f;
                tr.endWidth = 0f;
                tr.shadowCastingMode = ShadowCastingMode.Off;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(new Color(0.5f, 0.05f, 0.15f), 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                tr.colorGradient = grad;
            }

            private void Update()
            {
                if (_target == null)
                {
                    Destroy(gameObject);
                    return;
                }
                _elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(_elapsed / Duration);
                Vector3 end = _target.position + Vector3.up * 0.9f;
                Vector3 arcPos = Vector3.Lerp(_start, end, t * t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 1.1f);
                transform.position = arcPos;
                if (t >= 1f)
                {
                    _onArrived?.Invoke();
                    Destroy(gameObject);
                }
            }
        }

        private sealed class MeteorReticlePulse : MonoBehaviour
        {
            private MeshRenderer _mr;
            private MaterialPropertyBlock _block;
            private float _baseScale;
            private Color _color;

            public void Begin(float scale, Color color)
            {
                _mr = GetComponent<MeshRenderer>();
                _block = new MaterialPropertyBlock();
                _baseScale = scale;
                _color = color;
            }

            private void Update()
            {
                float p = 0.92f + 0.10f * Mathf.Sin(Time.time * 16f);
                transform.localScale = new Vector3(_baseScale * p, 1f, _baseScale * p);
                transform.Rotate(0f, 90f * Time.deltaTime, 0f, Space.Self);
                _block.SetColor(BaseColorId, _color * (0.85f + 0.25f * Mathf.Sin(Time.time * 20f)));
                _mr.SetPropertyBlock(_block);
            }
        }

        private sealed class MeteorFallVfx : MonoBehaviour
        {
            private Vector3 _start;
            private Vector3 _end;
            private float _duration;
            private float _elapsed;

            public void Begin(Vector3 start, Vector3 end, float duration, Mesh sphereMesh, Material rockMat, Material particleMat)
            {
                _start = start;
                _end = end;
                _duration = duration;

                // Glowing molten meteor core
                gameObject.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
                var mr = gameObject.AddComponent<MeshRenderer>();
                mr.sharedMaterial = rockMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                transform.localScale = new Vector3(0.95f, 0.95f, 1.15f);
                transform.rotation = Quaternion.LookRotation((end - start).normalized);

                var tr = gameObject.AddComponent<TrailRenderer>();
                tr.sharedMaterial = particleMat;
                tr.time = 0.25f;
                tr.startWidth = 1.1f;
                tr.endWidth = 0.1f;
                tr.shadowCastingMode = ShadowCastingMode.Off;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.85f, 0.3f), 0f), new GradientColorKey(new Color(1f, 0.28f, 0.05f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                tr.colorGradient = grad;
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(_elapsed / _duration);
                transform.position = Vector3.Lerp(_start, _end, t * t);
                if (t >= 1f)
                {
                    Destroy(gameObject);
                }
            }
        }

        private sealed class ExpandingRingVfx : MonoBehaviour
        {
            private MeshRenderer _mr;
            private MaterialPropertyBlock _block;
            private float _size;
            private Color _color;
            private float _duration;
            private float _elapsed;

            public void Begin(float size, Color color, float duration)
            {
                _mr = GetComponent<MeshRenderer>();
                _block = new MaterialPropertyBlock();
                _size = size;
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
                float s = Mathf.Lerp(0.18f, 1f, 1f - Mathf.Pow(1f - t, 3f)) * _size;
                transform.localScale = new Vector3(s, 1f, s);
                Color c = _color;
                c.a *= (1f - t) * (1f - t);
                _block.SetColor(BaseColorId, c);
                _mr.SetPropertyBlock(_block);
            }
        }

        private sealed class FlashFadeVfx : MonoBehaviour
        {
            private Light _light;
            private float _intensity;
            private float _duration;
            private float _elapsed;

            public void Begin(float intensity, float duration)
            {
                _light = GetComponent<Light>();
                _intensity = intensity;
                _duration = Mathf.Max(0.05f, duration);
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                float t = _elapsed / _duration;
                if (t >= 1f) { Destroy(gameObject); return; }
                _light.intensity = _intensity * (1f - t) * (1f - t);
            }
        }

        private sealed class TimedDestroyVfx : MonoBehaviour
        {
            private float _remaining;
            public void Begin(float seconds) => _remaining = seconds;
            private void Update()
            {
                _remaining -= Time.deltaTime;
                if (_remaining <= 0f) Destroy(gameObject);
            }
        }

        #endregion
    }
}
