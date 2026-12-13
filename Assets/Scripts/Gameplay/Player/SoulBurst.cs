// Implements: design/game-brief.md MVP feature 5 (Soul Burst), production/epics/micro-arena-survivor/story-005-soul-burst.md.
//
// Owner decisions (2026-11-05): +5 rage per EnemyDied (a Volatile Husk self-explosion counts), cap 100, kept across waves,
// reset on run reset. Q at 100 stomps: flat 120 DMG (no card modifiers, no crit, no on-hit procs) to every enemy within
// 6 m through IDamageable, knockback 4 m outward; bosses take the damage but are not pushed. Q does nothing while paused
// (card pick / pause), outside the Playing phase, or when Kaelen is dead; hit-stop alone does not block it.

using System;
using System.Collections.Generic;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Enemies;
using MicroArena.Gameplay.Waves;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace MicroArena.Gameplay.Player
{
    /// <summary>
    /// Scene adapter for <see cref="SoulBurstModel"/>: collects rage from the wave director's kills, reads the
    /// <c>SoulBurst</c> input action (Q), applies the shockwave through the shared <see cref="IDamageable"/> path and
    /// draws a flat expanding ring (verification visual; the real effect and bar are story 007).
    /// </summary>
    public sealed class SoulBurst : MonoBehaviour
    {
        /// <summary>
        /// Development builds only: launch option <c>-arenaAutoSoulBurst &lt;seconds&gt;</c>. Every N seconds of Playing
        /// time the rage is filled and the burst fires through <see cref="TryActivate"/> (so the same gating applies).
        /// Exists so a build screenshot can capture the shockwave.
        /// </summary>
        public const string AutoBurstArgument = "-arenaAutoSoulBurst";

        private const string ActionMapName = "Player";
        private const string ActionName = "SoulBurst";
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private SoulBurstConfig _config;
        [SerializeField] private InputActionAsset _actions;
        [Tooltip("Kaelen. Never damaged by his own burst.")]
        [SerializeField] private Health _health;
        [SerializeField] private PlayerController _player;
        [SerializeField] private RunState _runState;
        [Tooltip("Source of kills and run resets, and of the boss check. Optional in tests.")]
        [SerializeField] private WaveDirector _director;
        [Tooltip("Layers that contain enemies (the same mask AutoAttack uses).")]
        [SerializeField] private LayerMask _enemyLayers = ~0;
        [Tooltip("Optional. A fresh instance with the default values is created when empty.")]
        [SerializeField] private CombatQueryConfig _queryConfig;
        [Tooltip("Translucent material of the expanding ring.")]
        [SerializeField] private Material _ringMaterial;

        private SoulBurstModel _model;
        private DamageableQuery _query;
        private readonly List<IDamageable> _scratch = new List<IDamageable>();
        private Func<IDamageable, bool> _isBoss;
        private InputAction _action;
        private MaterialPropertyBlock _block;
        private Transform _ring;
        private Renderer _ringRenderer;
        private float _ringAge = -1f;
        private float _ringAlpha;
        private Vector3 _ringCentre;
        private Color _ringColor;
        private float _autoInterval;
        private float _autoTimer;

        /// <summary>Raised when the rage changes: (current, max). The HUD of story 007 listens here.</summary>
        public event Action<float, float> OnRageChanged;
        /// <summary>Raised after a burst: (enemies damaged).</summary>
        public event Action<int> OnBurst;

        /// <summary>Current rage, 0..<see cref="MaxRage"/>.</summary>
        public float Rage => _model.Rage;
        /// <summary>Rage needed to fire.</summary>
        public float MaxRage => _model.MaxRage;
        /// <summary>Enemies damaged by the last burst, or -1 before the first one (debug overlay).</summary>
        public int LastBurstHits { get; private set; } = -1;

        /// <summary>Injects dependencies when building the scene. Call before the object is activated.</summary>
        public void Configure(SoulBurstConfig config, InputActionAsset actions, Health health, PlayerController player,
            RunState runState, WaveDirector director, LayerMask enemyLayers, CombatQueryConfig queryConfig, Material ringMaterial)
        {
            _config = config;
            _actions = actions;
            _health = health;
            _player = player;
            _runState = runState;
            _director = director;
            _enemyLayers = enemyLayers;
            _queryConfig = queryConfig;
            _ringMaterial = ringMaterial;
        }

        /// <summary>
        /// Replaces the boss check (default: <see cref="WaveDirector.IsBoss"/> of the injected director). A delegate cannot
        /// be serialized into the scene, so the default is resolved at runtime rather than in <see cref="Configure"/>.
        /// </summary>
        public void SetBossPredicate(Func<IDamageable, bool> isBoss)
        {
            _isBoss = isBoss;
        }

        /// <summary>Counts one enemy death (subscribed to <see cref="WaveDirector.OnEnemyKilled"/>). Every kind counts, bosses and Husk explosions included.</summary>
        public void RegisterKill(EnemyDied died)
        {
            _model.AddKill();
        }

        /// <summary>Empties the bar and hides the ring (subscribed to <see cref="WaveDirector.OnRunReset"/>).</summary>
        public void ResetForNewRun()
        {
            _model.Reset();
            _ringAge = -1f;
            if (_ring != null)
            {
                _ring.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// The only activation path (Q and the debug auto-burst). Does nothing and keeps the rage unless the bar is full,
        /// no pause owner is held, the run phase is Playing and Kaelen is alive. Hit-stop does not block it.
        /// </summary>
        /// <returns>True when the burst fired.</returns>
        public bool TryActivate()
        {
            if (!_model.CanActivate(GamePause.IsPaused, _runState.Phase == RunPhase.Playing, _health.IsAlive) || !_model.TryConsume())
            {
                return false;
            }

            if (_isBoss == null && _director != null)
            {
                _isBoss = _director.IsBoss;
            }

            Vector3 origin = transform.position;
            // Colliders move via transform without Rigidbodies and auto-sync is off: sync once before querying.
            Physics.SyncTransforms();
            _query.Gather(origin, _config.ShockwaveRadius, _enemyLayers, _health.Transform, _scratch);
            int hits = 0;
            foreach (IDamageable target in _scratch)
            {
                Vector3 outward = target.Transform.position - origin;
                outward.y = 0f;
                var info = new DamageInfo
                {
                    Amount = _config.Damage,
                    IsCritical = false,
                    KnockbackDirection = outward.sqrMagnitude > 0f ? outward.normalized : _player.FacingDirection,
                    KnockbackDistance = _isBoss != null && _isBoss(target) ? 0f : _config.KnockbackDistance,
                    StunDuration = 0f,
                };
                if (target.TakeDamage(info))
                {
                    hits++;
                }
            }

            LastBurstHits = hits;
            SpawnProgressiveFireCircle(origin);
            OnBurst?.Invoke(hits);
            return true;
        }

        private static Texture2D s_fireTex;
        private static Texture2D s_flameRibbonTex;
        private static Material s_fireParticleMat;
        private static Material s_fireRibbonMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticVfx()
        {
            s_fireTex = null;
            s_flameRibbonTex = null;
            s_fireParticleMat = null;
            s_fireRibbonMat = null;
        }

        private void SpawnProgressiveFireCircle(Vector3 origin)
        {
            EnsureFireVfxResources();
            Vector3 ground = new Vector3(origin.x, 0.06f, origin.z);
            float radius = (_config != null ? _config.ShockwaveRadius : 6f) * 0.90f;

            Vector3 fwd = _player != null ? _player.FacingDirection : transform.forward;
            fwd.y = 0f;
            float startAngle = fwd.sqrMagnitude > 0.001f ? Mathf.Atan2(fwd.x, fwd.z) : 0f;

            // Matched to SoulBurst_InPlace.anim (1.833s / 1.8x speed ≈ 1.02s + 0.13s transition = 1.15s total)
            const float sweepSeconds = 0.85f;
            const float totalSeconds = 1.15f;

            var go = new GameObject("SoulBurstFireCircle");
            go.transform.position = ground;
            var vfx = go.AddComponent<ProgressiveFireCircleVfx>();
            vfx.Begin(ground, radius, startAngle, sweepSeconds, totalSeconds, s_fireRibbonMat, s_fireParticleMat);
        }

        private static void EnsureFireVfxResources()
        {
            if (s_fireTex == null)
            {
                s_fireTex = BuildRadialTex("SoulBurstFireDot", 64, r => Mathf.Pow(Mathf.Clamp01(1f - r), 1.9f));
            }
            if (s_flameRibbonTex == null)
            {
                s_flameRibbonTex = BuildRibbonFlameTex("SoulBurstFlameRibbon", 64);
            }
            Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                             ?? Shader.Find("Particles/Standard Unlit")
                             ?? Shader.Find("Sprites/Default")
                             ?? Shader.Find("Universal Render Pipeline/Lit");
            if (s_fireParticleMat == null && pShader != null)
            {
                s_fireParticleMat = MakeAdditiveMat("SoulBurstFireParticleMat", pShader, s_fireTex);
            }
            if (s_fireRibbonMat == null && pShader != null)
            {
                s_fireRibbonMat = MakeAdditiveMat("SoulBurstFlameRibbonMat", pShader, s_flameRibbonTex);
            }
        }

        private static Texture2D BuildRibbonFlameTex(string name, int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size; // 0 = inner edge, 1 = outer edge
                float band = Mathf.Sin(v * Mathf.PI);
                float core = Mathf.Pow(Mathf.Clamp01(band), 1.8f);
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float wave = 0.85f + 0.15f * Mathf.Sin(u * Mathf.PI * 4f + v * 5f);
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(core * wave));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private static Material MakeAdditiveMat(string name, Shader shader, Texture2D tex)
        {
            var mat = new Material(shader) { name = name };
            mat.SetColor(BaseColorId, Color.white);
            mat.color = Color.white;
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTexture("_MainTex", tex);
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

        private static Texture2D BuildRadialTex(string name, int size, Func<float, float> falloff)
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

        private sealed class ProgressiveFireCircleVfx : MonoBehaviour
        {
            private const int Segments = 72;

            private Vector3 _ground;
            private float _radius;
            private float _startAngle;
            private float _sweepSeconds;
            private float _totalSeconds;
            private float _elapsed;
            private bool _connected;

            private Mesh _mesh;
            private MeshRenderer _mr;
            private MaterialPropertyBlock _block;
            private ParticleSystem _trailPs;
            private ParticleSystem.EmissionModule _trailEmission;
            private Light _headLight;

            public void Begin(Vector3 ground, float radius, float startAngle, float sweepSeconds, float totalSeconds,
                Material ribbonMat, Material particleMat)
            {
                _ground = ground;
                _radius = radius;
                _startAngle = startAngle;
                _sweepSeconds = sweepSeconds;
                _totalSeconds = totalSeconds;
                _block = new MaterialPropertyBlock();

                _mesh = new Mesh { name = "ProgressiveFireRingMesh" };
                _mesh.MarkDynamic();
                gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _mr = gameObject.AddComponent<MeshRenderer>();
                _mr.sharedMaterial = ribbonMat;
                _mr.shadowCastingMode = ShadowCastingMode.Off;
                _mr.receiveShadows = false;

                if (particleMat != null)
                {
                    var tipGo = new GameObject("FlameTipEmitter");
                    tipGo.SetActive(false);
                    tipGo.transform.SetParent(transform, false);
                    _trailPs = tipGo.AddComponent<ParticleSystem>();
                    var main = _trailPs.main;
                    main.playOnAwake = true;
                    main.loop = true;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 1.1f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
                    main.gravityModifier = -0.65f;
                    main.maxParticles = 140;

                    _trailEmission = _trailPs.emission;
                    _trailEmission.enabled = true;
                    _trailEmission.rateOverTime = 70f;

                    var sh = _trailPs.shape;
                    sh.enabled = true;
                    sh.shapeType = ParticleSystemShapeType.Sphere;
                    sh.radius = 0.22f;

                    var col = _trailPs.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(
                        new[]
                        {
                            new GradientColorKey(new Color(1f, 0.88f, 0.35f), 0f),
                            new GradientColorKey(new Color(1f, 0.36f, 0.06f), 0.55f),
                            new GradientColorKey(new Color(0.55f, 0.08f, 0.02f), 1f)
                        },
                        new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
                    col.color = new ParticleSystem.MinMaxGradient(grad);

                    var sz = _trailPs.sizeOverLifetime;
                    sz.enabled = true;
                    sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.1f));

                    var psr = tipGo.GetComponent<ParticleSystemRenderer>();
                    psr.sharedMaterial = particleMat;
                    psr.shadowCastingMode = ShadowCastingMode.Off;
                    tipGo.SetActive(true);

                    _headLight = tipGo.AddComponent<Light>();
                    _headLight.type = LightType.Point;
                    _headLight.color = new Color(1f, 0.45f, 0.10f);
                    _headLight.range = 6.5f;
                    _headLight.intensity = 6f;
                    _headLight.shadows = LightShadows.None;
                }

                UpdateGeometry(0.02f, 1f);
            }

            private void Update()
            {
                _elapsed += Time.deltaTime;
                if (_elapsed >= _totalSeconds)
                {
                    if (_mesh != null) Destroy(_mesh);
                    Destroy(gameObject);
                    return;
                }

                float sweep = Mathf.Clamp01(_elapsed / _sweepSeconds);

                if (sweep >= 1f && !_connected)
                {
                    _connected = true;
                    if (_trailPs != null)
                    {
                        _trailEmission.enabled = false;
                        _trailPs.Emit(18);
                    }
                }

                // Fade cleanly during the final stretch right as the SoulBurst animation ends
                float fade = 1f;
                if (_elapsed > _sweepSeconds)
                {
                    float tOut = Mathf.Clamp01((_elapsed - _sweepSeconds) / (_totalSeconds - _sweepSeconds));
                    fade = 1f - tOut * tOut;
                }

                float connectPulse = _connected ? 1f + 0.35f * Mathf.Max(0f, 1f - (_elapsed - _sweepSeconds) * 5f) : 1f;
                UpdateGeometry(Mathf.Max(0.01f, sweep), fade * connectPulse);

                if (_trailPs != null)
                {
                    float curAngle = _startAngle + sweep * Mathf.PI * 2f;
                    Vector3 tipWorld = _ground + new Vector3(Mathf.Sin(curAngle), 0.15f, Mathf.Cos(curAngle)) * _radius;
                    _trailPs.transform.position = tipWorld;
                    if (_headLight != null)
                    {
                        _headLight.intensity = 6f * fade * connectPulse;
                    }
                }
            }

            private void UpdateGeometry(float sweep, float intensity)
            {
                int activeSegs = Mathf.Clamp(Mathf.CeilToInt(sweep * Segments), 1, Segments);
                float totalRad = sweep * Mathf.PI * 2f;
                float stepRad = totalRad / activeSegs;

                var verts = new Vector3[(activeSegs + 1) * 2];
                var uvs = new Vector2[(activeSegs + 1) * 2];
                var tris = new int[activeSegs * 6];

                for (int i = 0; i <= activeSegs; i++)
                {
                    float u = i / (float)activeSegs;
                    float ang = _startAngle + stepRad * i;
                    Vector3 dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));

                    // Taper tips softly before the circle closes; full thick ring once connected
                    float edgeTaper = _connected ? 1f : Mathf.Clamp01(Mathf.Sin(u * Mathf.PI) * 2.2f);
                    float halfWidth = Mathf.Lerp(0.14f, 0.42f, edgeTaper);
                    float innerR = Mathf.Max(0.5f, _radius - halfWidth);
                    float outerR = _radius + halfWidth;

                    verts[i * 2] = dir * innerR;
                    verts[i * 2 + 1] = dir * outerR;
                    uvs[i * 2] = new Vector2(u * 4f - Time.time * 1.2f, 0f);
                    uvs[i * 2 + 1] = new Vector2(u * 4f - Time.time * 1.2f, 1f);

                    if (i < activeSegs)
                    {
                        int vi = i * 2, ti = i * 6;
                        tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 3;
                        tris[ti + 3] = vi; tris[ti + 4] = vi + 3; tris[ti + 5] = vi + 2;
                    }
                }

                _mesh.Clear();
                _mesh.vertices = verts;
                _mesh.uv = uvs;
                _mesh.triangles = tris;
                _mesh.RecalculateNormals();
                _mesh.RecalculateBounds();

                Color c = new Color(1f, 0.42f, 0.08f, 0.95f) * (2.6f * intensity);
                c.a = Mathf.Clamp01(intensity);
                _block.SetColor(BaseColorId, c);
                _mr.SetPropertyBlock(_block);
            }
        }

        private void Awake()
        {
            _model = new SoulBurstModel(_config.RagePerKill, _config.MaxRage);
            _model.OnRageChanged += (current, max) => OnRageChanged?.Invoke(current, max);
            if (_queryConfig == null)
            {
                _queryConfig = ScriptableObject.CreateInstance<CombatQueryConfig>();
            }
            if (_player == null) _player = GetComponent<PlayerController>();
            if (_health == null) _health = GetComponent<Health>();
            _query = new DamageableQuery(_queryConfig.MaxQueryColliders);
            if (_actions == null) _actions = InputSystem.actions;
            if (_actions != null)
            {
                var map = _actions.FindActionMap(ActionMapName, false);
                _action = map?.FindAction(ActionName, false);
            }

            // Debug switches never reach a release player: Debug.isDebugBuild is true only in the Editor and development builds.
            if (Debug.isDebugBuild)
            {
                string[] args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, AutoBurstArgument);
                if (index >= 0 && index + 1 < args.Length
                    && float.TryParse(args[index + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float seconds))
                {
                    _autoInterval = Mathf.Max(0f, seconds);
                }
            }
        }

        private void OnEnable()
        {
            _action?.Enable();
            if (_director != null)
            {
                _director.OnEnemyKilled += RegisterKill;
                _director.OnRunReset += ResetForNewRun;
            }
        }

        private void OnDisable()
        {
            _action?.Disable();
            if (_director != null)
            {
                _director.OnEnemyKilled -= RegisterKill;
                _director.OnRunReset -= ResetForNewRun;
            }
        }

        private void OnDestroy()
        {
            if (_ring != null)
            {
                Destroy(_ring.gameObject);
            }
        }

        private void Update()
        {
            bool burstPressed = (_action != null && _action.WasPressedThisFrame()) ||
                                (Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame);
            if (burstPressed)
            {
                TryActivate();
            }

            if (_autoInterval > 0f && !GamePause.IsPaused && _runState.Phase == RunPhase.Playing && _health.IsAlive)
            {
                _autoTimer += Time.deltaTime;
                if (_autoTimer >= _autoInterval)
                {
                    _autoTimer = 0f;
                    _model.Fill();
                    TryActivate();
                }
            }

            TickRing(Time.deltaTime);
        }

        private void StartRing()
        {
            if (_ring == null)
            {
                GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                disc.name = "SoulBurstRing";
                disc.GetComponent<Collider>().enabled = false; // visual only: never part of an overlap query
                _ringRenderer = disc.GetComponent<Renderer>();
                _ringRenderer.sharedMaterial = _ringMaterial;
                _ringRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _ring = disc.transform;
                _block = new MaterialPropertyBlock();
                _ringColor = _ringMaterial.color;
            }
            _ringAge = 0f;
            _ringAlpha = _ringColor.a;
            _ringCentre = transform.position + new Vector3(0f, _config.RingHeightOffset, 0f); // world-space marker of the burst area
            _ring.gameObject.SetActive(true);
            TickRing(0f);
        }

        private void TickRing(float deltaTime)
        {
            if (_ringAge < 0f)
            {
                return;
            }
            _ringAge += deltaTime;
            float t = Mathf.Clamp01(_ringAge / _config.RingDuration);
            float diameter = 2f * _config.ShockwaveRadius * t;
            _ring.position = _ringCentre;
            _ring.localScale = new Vector3(diameter, _config.RingThickness * 0.5f, diameter); // cylinder is 2 units tall
            Color color = _ringColor;
            color.a = _ringAlpha * (1f - t);
            _block.SetColor(BaseColorId, color);
            _ringRenderer.SetPropertyBlock(_block);
            if (t >= 1f)
            {
                _ringAge = -1f;
                _ring.gameObject.SetActive(false);
            }
        }
    }
}
