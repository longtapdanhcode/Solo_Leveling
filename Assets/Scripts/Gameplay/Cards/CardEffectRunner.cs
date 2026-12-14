// Implements: production/epics/micro-arena-survivor/story-004-upgrade-cards.md (milestone 2: Rare and Legendary cards),
// design/narrative/kich_ban_chuan.md sections 6.2 and 6.3. Decisions 2026-11-05: card damage (burn, chain, meteor) is flat,
// with no damage multiplier, crit or hit-stop; a meteor pending at wave end still lands; everything clears on run reset.

using System;
using System.Collections.Generic;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Enemies;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Waves;
using UnityEngine;
using UnityEngine.Rendering;

namespace MicroArena.Gameplay.Cards
{
    /// <summary>
    /// Runs the event-driven card effects on scaled time (they pause with the card pick and hit-stop):
    /// burn stacks on slash hits (Vết Chém Hỏa Ngục), chain lightning on combo step 3 (Lôi Chấn), the dash decoy that
    /// enemies chase (Dịch Chuyển Phân Thân, via <see cref="IEnemyTargetOverride"/>), heal per kill (Vòng Xoáy Huyết
    /// Thần) and the delayed meteor at the dash start (Sao Băng Giáng Trần). Every effect is off while its
    /// <see cref="ModifierStack"/> number is 0.
    /// </summary>
    public sealed class CardEffectRunner : MonoBehaviour, IEnemyTargetOverride
    {
        private struct PendingMeteor
        {
            public Vector3 Position;
            public float Remaining;
            public bool Landed;
            public GameObject Marker;
        }

        [SerializeField] private CardEffectConfig _config;
        [SerializeField] private WaveDirector _director;
        [SerializeField] private AutoAttack _autoAttack;
        [SerializeField] private Dash _dash;
        [SerializeField] private Health _health;
        [Tooltip("Layers searched by the chain lightning and the meteor. Kaelen is always skipped.")]
        [SerializeField] private LayerMask _enemyLayers = ~0;
        [Tooltip("Optional. A fresh instance with the default values is created when empty.")]
        [SerializeField] private CombatQueryConfig _queryConfig;

        private ModifierStack _stack;
        private DamageableQuery _query;
        private readonly List<IDamageable> _scratch = new List<IDamageable>();
        private readonly List<IDamageable> _chain = new List<IDamageable>();
        private readonly Dictionary<IDamageable, BurnStatus> _burns = new Dictionary<IDamageable, BurnStatus>();
        private readonly List<IDamageable> _burnKeys = new List<IDamageable>();
        private readonly List<PendingMeteor> _meteors = new List<PendingMeteor>();
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static Material s_hologramMaterial;
        private static Material s_hologramRingMaterial;

        private readonly List<Mesh> _decoyMeshes = new List<Mesh>();
        private Renderer[] _decoyRenderers;
        private MaterialPropertyBlock _decoyBlock;
        private GameObject _decoy;
        private float _decoyRemaining;
        private float _decoyDuration;
        private CardSkillVfx _vfx;

        /// <summary>Raised when a card skill goes off (burn applied, chain lightning, kill drain, meteor, decoy). Audio listens; never changes state.</summary>
        public event Action<CardSkillEvent> OnSkillTriggered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticMaterials()
        {
            s_hologramMaterial = null;
            s_hologramRingMaterial = null;
        }

        /// <summary>Injects dependencies when building the scene. Call before the object is activated.</summary>
        public void Configure(CardEffectConfig config, WaveDirector director, AutoAttack autoAttack, Dash dash, Health health,
            LayerMask enemyLayers, CombatQueryConfig queryConfig)
        {
            _config = config;
            _director = director;
            _autoAttack = autoAttack;
            _dash = dash;
            _health = health;
            _enemyLayers = enemyLayers;
            _queryConfig = queryConfig;
        }

        /// <summary>Sets the run's modifiers (owned by <see cref="CardController"/>) and gives them the Cuồng Nộ threshold.</summary>
        public void SetModifiers(ModifierStack stack)
        {
            _stack = stack;
            _stack?.SetRageThreshold(_config.VoidRageThreshold);
        }

        /// <summary>Notifies skill VFX when a card is picked so immediate pickup effects can play.</summary>
        public void NotifyCardPicked(CardConfig card)
        {
            _vfx?.OnCardPicked(card, _stack);
        }

        /// <summary>Clears burns and destroys the decoy and every pending meteor (new run).</summary>
        public void ResetForNewRun()
        {
            _burns.Clear();
            DestroyDecoy();
            _vfx?.ResetAll();
            foreach (PendingMeteor meteor in _meteors)
            {
                if (meteor.Marker != null)
                {
                    Destroy(meteor.Marker);
                }
            }
            _meteors.Clear();
        }

        /// <inheritdoc />
        public bool TryGetTargetPosition(out Vector3 position)
        {
            if (_decoy != null && _decoyRemaining > 0f)
            {
                position = _decoy.transform.position;
                return true;
            }
            position = default;
            return false;
        }

        private void Awake()
        {
            if (_queryConfig == null)
            {
                _queryConfig = ScriptableObject.CreateInstance<CombatQueryConfig>();
            }
            _query = new DamageableQuery(_queryConfig.MaxQueryColliders);
            _director.SetEnemyTargetOverride(this);
            PlayerController pc = _health != null ? _health.GetComponent<PlayerController>() : null;
            _vfx = new CardSkillVfx(transform, _health, pc);
        }

        private void OnEnable()
        {
            if (_autoAttack != null)
            {
                _autoAttack.OnSwingStarted += HandleSwingStarted;
                _autoAttack.OnSwingResolved += HandleSwingResolved;
            }
            _dash.OnDashStarted += HandleDashStarted;
            _director.OnEnemyKilled += HandleEnemyKilled;
        }

        private void OnDisable()
        {
            if (_autoAttack != null)
            {
                _autoAttack.OnSwingStarted -= HandleSwingStarted;
                _autoAttack.OnSwingResolved -= HandleSwingResolved;
            }
            _dash.OnDashStarted -= HandleDashStarted;
            _director.OnEnemyKilled -= HandleEnemyKilled;
        }

        private void OnDestroy()
        {
            DestroyDecoy();
            _vfx?.Dispose();
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
            {
                return; // paused or hit-stop
            }
            _vfx?.Tick(deltaTime, _stack);
            TickDecoy(deltaTime);
            TickMeteors(deltaTime);
            TickBurns(deltaTime);
        }

        private void HandleSwingStarted(int step)
        {
            float radius = _stack != null ? _stack.SwingRadius(3f) : 3f;
            _vfx?.OnSwingStarted(step, _stack, radius);
        }

        private void HandleSwingResolved(int step, IReadOnlyList<IDamageable> struck)
        {
            if (_stack == null || struck.Count == 0)
            {
                return;
            }
            if (_stack.BurnDamagePerSecond > 0f)
            {
                foreach (IDamageable target in struck)
                {
                    if (!target.IsAlive)
                    {
                        continue;
                    }
                    if (!_burns.TryGetValue(target, out BurnStatus burn))
                    {
                        burn = new BurnStatus();
                        _burns.Add(target, burn);
                    }
                    burn.AddStack(_config.MaxBurnStacks, _config.BurnDuration);
                    _vfx?.NotifyBurnApplied(target, burn.Stacks);
                }
                OnSkillTriggered?.Invoke(CardSkillEvent.BurnApplied);
            }
            if (_stack.ChainDamage > 0f && step == _config.ChainComboStep - 1)
            {
                ReleaseChain(struck);
            }
        }

        // Chains from ONE source: the struck enemy nearest Kaelen (each jump hits a different enemy, no double hits).
        private void ReleaseChain(IReadOnlyList<IDamageable> struck)
        {
            Vector3 kaelen = _health.transform.position;
            IDamageable source = null;
            float best = float.MaxValue;
            foreach (IDamageable target in struck)
            {
                Vector3 offset = target.Transform.position - kaelen;
                offset.y = 0f;
                if (offset.sqrMagnitude < best)
                {
                    best = offset.sqrMagnitude;
                    source = target;
                }
            }
            if (source == null)
            {
                return;
            }
            Vector3 origin = source.Transform.position; // still valid this frame even if the slash killed it
            Physics.SyncTransforms();
            _query.Gather(origin, _config.ChainRange, _enemyLayers, _health.transform, _scratch);
            ChainTargets.Select(source, origin, _scratch, _config.ChainRange, _config.ChainTargets, _chain);
            _vfx?.SpawnChainLightning(origin, _chain);
            OnSkillTriggered?.Invoke(CardSkillEvent.ChainLightning);
            float damage = _stack.ChainDamage;
            foreach (IDamageable target in _chain)
            {
                target.TakeDamage(new DamageInfo { Amount = damage });
            }
        }

        private void HandleDashStarted(Vector3 start)
        {
            if (_stack == null)
            {
                return;
            }
            if (_stack.DecoySeconds > 0f)
            {
                PlaceDecoy(start, _stack.DecoySeconds);
                _vfx?.SpawnDecoyFx(start);
                OnSkillTriggered?.Invoke(CardSkillEvent.DecoyPlaced);
            }
            if (_stack.MeteorDamage > 0f)
            {
                Vector3 ground = new Vector3(start.x, 0f, start.z);
                _meteors.Add(new PendingMeteor
                {
                    Position = ground,
                    Remaining = _config.MeteorDelay,
                    Marker = CreateMeteorMarker(ground),
                });
                OnSkillTriggered?.Invoke(CardSkillEvent.MeteorCast);
            }
        }

        private void HandleEnemyKilled(EnemyDied died)
        {
            if (_stack != null && _stack.KillHealPercent > 0f)
            {
                _health.Heal(_stack.KillHeal(_health.Max)); // ignored while Kaelen is dead
                _vfx?.SpawnBloodKillDrain(died.Position);
                OnSkillTriggered?.Invoke(CardSkillEvent.BloodDrain);
            }
        }

        private void PlaceDecoy(Vector3 position, float seconds)
        {
            DestroyDecoy();

            EnsureHologramMaterials();
            _decoy = new GameObject("DashDecoy");
            _decoy.transform.position = position;
            _decoy.transform.rotation = _health != null ? _health.transform.rotation : Quaternion.identity;

            SkinnedMeshRenderer[] skinnedMeshes = _health != null
                ? _health.GetComponentsInChildren<SkinnedMeshRenderer>(false)
                : System.Array.Empty<SkinnedMeshRenderer>();

            if (skinnedMeshes.Length > 0 && s_hologramMaterial != null)
            {
                for (int i = 0; i < skinnedMeshes.Length; i++)
                {
                    SkinnedMeshRenderer smr = skinnedMeshes[i];
                    if (smr == null || !smr.enabled) continue;

                    var baked = new Mesh { name = $"DecoyPose_{smr.name}" };
                    smr.BakeMesh(baked, true);
                    _decoyMeshes.Add(baked);

                    var part = new GameObject(smr.name);
                    part.transform.SetParent(_decoy.transform, false);
                    // Preserve exact world position & rotation matching BakeMesh(..., useScale: true)
                    part.transform.position = smr.transform.position;
                    part.transform.rotation = smr.transform.rotation;
                    part.transform.localScale = Vector3.one;

                    part.AddComponent<MeshFilter>().sharedMesh = baked;
                    var mr = part.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = s_hologramMaterial;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }

                // Subtle ocean-blue hologram base ring on the ground under the clone
                if (s_hologramRingMaterial != null)
                {
                    GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    ring.name = "HologramRing";
                    Destroy(ring.GetComponent<Collider>());
                    ring.transform.SetParent(_decoy.transform, false);
                    ring.transform.position = new Vector3(position.x, 0.02f, position.z);
                    ring.transform.localScale = new Vector3(1.25f, 0.012f, 1.25f);
                    var ringRend = ring.GetComponent<Renderer>();
                    ringRend.sharedMaterial = s_hologramRingMaterial;
                    ringRend.shadowCastingMode = ShadowCastingMode.Off;
                    ringRend.receiveShadows = false;
                }
            }
            else
            {
                // Fallback when running in headless/bare-capsule tests without character SkinnedMeshRenderer
                GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                fallback.name = "DecoyFallback";
                Destroy(fallback.GetComponent<Collider>());
                fallback.transform.SetParent(_decoy.transform, false);
                fallback.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                var rend = fallback.GetComponent<Renderer>();
                rend.sharedMaterial = s_hologramMaterial != null ? s_hologramMaterial : _config.DecoyMaterial;
                rend.shadowCastingMode = ShadowCastingMode.Off;
            }

            _decoyRenderers = _decoy.GetComponentsInChildren<Renderer>();
            if (_decoyBlock == null) _decoyBlock = new MaterialPropertyBlock();
            _decoyRemaining = seconds;
            _decoyDuration = Mathf.Max(0.05f, seconds);
            ApplyDecoyHologramEffect();
        }

        private void TickDecoy(float deltaTime)
        {
            if (_decoy == null)
            {
                return;
            }
            _decoyRemaining -= deltaTime;
            if (_decoyRemaining <= 0f)
            {
                DestroyDecoy();
                return;
            }
            ApplyDecoyHologramEffect();
        }

        private void ApplyDecoyHologramEffect()
        {
            if (_decoyRenderers == null || _decoyBlock == null) return;

            float fade = Mathf.Clamp01(_decoyRemaining / Mathf.Min(0.35f, _decoyDuration));
            float shimmer = 0.82f + 0.18f * Mathf.Sin(Time.time * 18f);
            Color baseCol = new Color(0.10f, 0.68f, 1.0f, 0.48f * fade * shimmer);
            Color emisCol = new Color(0.14f, 1.35f, 2.75f) * (fade * shimmer);

            _decoyBlock.SetColor(BaseColorId, baseCol);
            _decoyBlock.SetColor(EmissionColorId, emisCol);
            for (int i = 0; i < _decoyRenderers.Length; i++)
            {
                if (_decoyRenderers[i] != null)
                {
                    _decoyRenderers[i].SetPropertyBlock(_decoyBlock);
                }
            }
        }

        private void DestroyDecoy()
        {
            if (_decoy != null)
            {
                Destroy(_decoy);
            }
            for (int i = 0; i < _decoyMeshes.Count; i++)
            {
                if (_decoyMeshes[i] != null)
                {
                    Destroy(_decoyMeshes[i]);
                }
            }
            _decoyMeshes.Clear();
            _decoyRenderers = null;
            _decoy = null;
            _decoyRemaining = 0f;
            _decoyDuration = 0f;
        }

        private static void EnsureHologramMaterials()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (lit == null) return;

            if (s_hologramMaterial == null)
            {
                s_hologramMaterial = MakeHologramMat("DashDecoyHologram", lit,
                    new Color(0.10f, 0.68f, 1.0f, 0.48f), new Color(0.14f, 1.35f, 2.75f));
            }
            if (s_hologramRingMaterial == null)
            {
                s_hologramRingMaterial = MakeHologramMat("DashDecoyRing", lit,
                    new Color(0.15f, 0.82f, 1.0f, 0.35f), new Color(0.22f, 1.65f, 3.2f));
            }
        }

        private static Material MakeHologramMat(string name, Shader shader, Color baseCol, Color emissionCol)
        {
            var mat = new Material(shader) { name = name };
            mat.SetColor(BaseColorId, baseCol);
            mat.color = baseCol;
            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 0f);   // Alpha
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Smoothness", 0.85f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.EnableKeyword("_EMISSION");
            mat.SetColor(EmissionColorId, emissionCol);
            return mat;
        }

        private GameObject CreateMeteorMarker(Vector3 ground)
        {
            if (_vfx != null)
            {
                return _vfx.CreateMeteorStrikeVisual(ground, _config.MeteorRadius, _config.MeteorDelay);
            }

            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "MeteorMarker";
            Destroy(marker.GetComponent<Collider>());
            float diameter = _config.MeteorRadius * 2f;
            float thickness = _config.MeteorMarkerThickness;
            marker.transform.position = ground + Vector3.up * (thickness * 0.5f);
            marker.transform.localScale = new Vector3(diameter, thickness * 0.5f, diameter); // cylinder primitive is 2 units tall
            if (_config.MeteorMaterial != null)
            {
                marker.GetComponent<Renderer>().sharedMaterial = _config.MeteorMaterial;
            }
            return marker;
        }

        private void TickMeteors(float deltaTime)
        {
            for (int i = _meteors.Count - 1; i >= 0; i--)
            {
                PendingMeteor meteor = _meteors[i];
                meteor.Remaining -= deltaTime;
                if (!meteor.Landed && meteor.Remaining <= 0f)
                {
                    meteor.Landed = true;
                    meteor.Remaining = _config.MeteorMarkerLinger;
                    _meteors[i] = meteor;
                    LandMeteor(meteor.Position); // may restart the run, which clears _meteors
                    if (i >= _meteors.Count)
                    {
                        continue;
                    }
                    meteor = _meteors[i];
                }
                if (meteor.Landed && meteor.Remaining <= 0f)
                {
                    if (meteor.Marker != null)
                    {
                        Destroy(meteor.Marker);
                    }
                    _meteors.RemoveAt(i);
                }
                else
                {
                    _meteors[i] = meteor;
                }
            }
        }

        private void LandMeteor(Vector3 position)
        {
            if (_stack == null)
            {
                return;
            }
            _vfx?.SpawnMeteorImpact(position, _config.MeteorRadius);
            OnSkillTriggered?.Invoke(CardSkillEvent.MeteorImpact);
            Physics.SyncTransforms();
            _query.Gather(position, _config.MeteorRadius, _enemyLayers, _health.transform, _scratch);
            _chain.Clear();
            _chain.AddRange(_scratch); // copy: a kill can complete the wave and despawn the rest mid-loop
            float damage = _stack.MeteorDamage;
            foreach (IDamageable target in _chain)
            {
                target.TakeDamage(new DamageInfo { Amount = damage, StunDuration = _config.MeteorStun });
            }
        }

        private void TickBurns(float deltaTime)
        {
            if (_burns.Count == 0)
            {
                return;
            }
            float dps = _stack != null ? _stack.BurnDamagePerSecond : 0f;
            _burnKeys.Clear();
            _burnKeys.AddRange(_burns.Keys);
            foreach (IDamageable target in _burnKeys)
            {
                if (!_burns.TryGetValue(target, out BurnStatus burn))
                {
                    continue; // cleared by a run reset during this loop
                }
                if (!target.IsAlive || !burn.IsActive)
                {
                    _burns.Remove(target);
                    continue;
                }
                float damage = burn.Tick(deltaTime, dps);
                if (damage > 0f)
                {
                    target.TakeDamage(new DamageInfo { Amount = damage }); // no knockback, stun or hit-stop
                }
                if (!burn.IsActive || !target.IsAlive)
                {
                    _burns.Remove(target);
                }
            }
            _vfx?.SyncActiveBurns(_burns);
        }
    }
}
