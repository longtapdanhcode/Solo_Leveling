// Implements: production/polish-tasks.md (owner request 2026-12-14: make the rotating trap look cooler).
//
// Pure visual dressing for RotatingTrap: a plasma blade (bright core + soft glow + vertical sheet), a fading sweep trail
// on the floor behind the blade, a dark metal hub with a counter-spinning neon ring, emitter caps and sparks at both
// tips. Contact and damage are untouched (RotatingTrap still tests the TrapLength x TrapWidth box).

using MicroArena.Gameplay.Config;
using UnityEngine;
using UnityEngine.Rendering;

namespace MicroArena.Gameplay.Arena
{
    /// <summary>Builds and animates the plasma-blade look of the rotating trap. Added by <see cref="RotatingTrap"/>.</summary>
    [DisallowMultipleComponent]
    public sealed class RotatingTrapVisual : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Tooltip("[PLACEHOLDER] Core colour of the blade (HDR: above 1 blooms).")]
        [SerializeField, ColorUsage(false, true)] private Color _coreColor = new Color(6f, 0.55f, 0.9f);
        [Tooltip("[PLACEHOLDER] Colour of the glow, trail and sparks (HDR).")]
        [SerializeField, ColorUsage(false, true)] private Color _glowColor = new Color(2.2f, 0.12f, 0.45f);
        [Tooltip("[PLACEHOLDER] Angle of the floor trail behind each half of the blade.")]
        [SerializeField, Range(10f, 120f)] private float _trailDegrees = 55f;
        [Tooltip("[PLACEHOLDER] Core brightness pulse: speed (rad/s) and depth (0 = steady).")]
        [SerializeField] private float _pulseSpeed = 9f;
        [SerializeField, Range(0f, 0.6f)] private float _pulseDepth = 0.22f;
        [Tooltip("[PLACEHOLDER] Hub ring spin, degrees per second, against the blade.")]
        [SerializeField] private float _hubRingSpin = -240f;
        [Tooltip("[PLACEHOLDER] Tip ring spin, degrees per second (same feel as the hub).")]
        [SerializeField] private float _tipRingSpin = 300f;
        [Tooltip("[PLACEHOLDER] Electric arcs crawling along the blade: how many at once, and how often each re-strikes (s).")]
        [SerializeField, Range(0, 8)] private int _arcCount = 4;
        [SerializeField] private float _arcInterval = 0.07f;
        [Tooltip("[PLACEHOLDER] Arc colour (HDR).")]
        [SerializeField, ColorUsage(false, true)] private Color _arcColor = new Color(3.5f, 1.6f, 4f);

        private WaveConfig _config;
        private Material _additiveStrip;
        private Material _additivePlain;
        private Material _additiveRing;
        private Material _additiveSpark;
        private Material _metal;
        private Material _emitter;
        private Texture2D _stripTex;
        private Texture2D _ringTex;
        private Texture2D _sparkTex;
        private Renderer _core;
        private Transform _hubRing;
        private readonly System.Collections.Generic.List<Transform> _tipRings = new System.Collections.Generic.List<Transform>();
        private LineRenderer[] _arcs;
        private float[] _arcTimers;
        private float _bladeLength;
        private float _bladeY;
        private float _bladeHeight;
        private MaterialPropertyBlock _block;
        private bool _built;
        private bool _awake;

        /// <summary>Injects the trap tuning (blade size). Call before the object is first activated.</summary>
        public void Configure(WaveConfig config)
        {
            _config = config;
            if (_awake && _config != null) Build(); // added at run time: Awake already ran without a config
        }

        private void Awake()
        {
            _awake = true;
            if (_config != null) Build();
        }

        private void Build()
        {
            if (_built) return;
            _built = true;

            // The plain red box built by the scene builder stays in the prefab as a fallback; hide it.
            foreach (Renderer old in GetComponentsInChildren<Renderer>(true)) old.enabled = false;

            CreateMaterials();
            float length = _config.TrapLength;
            float width = _config.TrapWidth;
            float height = Mathf.Max(0.2f, _config.TrapHeight);
            float bladeY = height * 0.5f;

            var root = new GameObject("PlasmaBlade").transform;
            root.SetParent(transform, false);

            // Floor sweep trail first (drawn under everything else at the same queue thanks to sorting).
            AddMesh(root, "SweepTrail", BuildTrailMesh(length * 0.5f, 0.7f, _trailDegrees), _additivePlain, 0.03f);
            // Wide soft glow on the floor and at blade height, then the bright core.
            AddMesh(root, "FloorGlow", BuildStrip(length, width * 3.2f, 0.04f, horizontal: true), _additiveStrip, 0f, _glowColor * 0.55f);
            AddMesh(root, "BladeGlow", BuildStrip(length, width * 1.8f, bladeY, horizontal: true), _additiveStrip, 0f, _glowColor);
            AddMesh(root, "BladeSheet", BuildStrip(length, height * 2.2f, bladeY, horizontal: false), _additiveStrip, 0f, _glowColor * 0.9f);
            _core = AddMesh(root, "BladeCore", BuildStrip(length, width * 0.55f, bladeY + 0.02f, horizontal: true), _additiveStrip, 0f, _coreColor);

            // Hub: dark metal drum, emissive band and a ring that spins the other way.
            Transform hub = AddPrimitive(root, PrimitiveType.Cylinder, "Hub", new Vector3(0f, height * 0.45f, 0f),
                new Vector3(1.3f, height * 0.45f, 1.3f), _metal);
            AddPrimitive(hub, PrimitiveType.Cylinder, "HubBand", new Vector3(0f, 0.55f, 0f), new Vector3(0.82f, 0.25f, 0.82f), _emitter);
            _hubRing = new GameObject("HubRing").transform;
            _hubRing.SetParent(root, false);
            AddMesh(_hubRing, "Ring", BuildStrip(2.6f, 2.6f, height + 0.05f, horizontal: true), _additiveRing, 0f, _coreColor * 0.6f);
            AddMesh(root, "HubFloorRing", BuildStrip(4.2f, 4.2f, 0.05f, horizontal: true), _additiveRing, 0f, _glowColor * 0.7f);

            // Emitters and sparks at both tips.
            foreach (float sign in new[] { 1f, -1f })
            {
                var tip = new Vector3(0f, bladeY, sign * length * 0.5f);
                AddPrimitive(root, PrimitiveType.Cylinder, "Emitter", tip, new Vector3(0.55f, height * 0.6f, 0.55f), _metal);
                AddPrimitive(root, PrimitiveType.Sphere, "EmitterCore", tip + Vector3.up * height * 0.35f,
                    new Vector3(0.38f, 0.38f, 0.38f), _emitter);
                var tipRing = new GameObject("TipRing").transform;
                tipRing.SetParent(root, false);
                tipRing.localPosition = new Vector3(tip.x, 0f, tip.z); // pivot on the tip so it spins in place
                AddMesh(tipRing, "TipFlare", BuildStrip(1.8f, 1.8f, bladeY + 0.05f, horizontal: true), _additiveRing, 0f, _coreColor * 0.8f);
                _tipRings.Add(tipRing);
                AddSparks(root, tip, sign);
            }

            var light = new GameObject("HubLight").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.2f, 0.4f);
            light.intensity = 3f;
            light.range = 5f;
            light.shadows = LightShadows.None;

            _bladeLength = length;
            _bladeY = bladeY;
            _bladeHeight = height;
            CreateArcs(root);
            _block = new MaterialPropertyBlock();
        }

        // Jagged electric arcs: each covers a random stretch of the blade and is re-struck every _arcInterval seconds.
        private void CreateArcs(Transform root)
        {
            _arcs = new LineRenderer[_arcCount];
            _arcTimers = new float[_arcCount];
            for (int i = 0; i < _arcCount; i++)
            {
                var go = new GameObject("ElectricArc");
                go.transform.SetParent(root, false);
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = false; // turns with the blade
                line.sharedMaterial = _additiveStrip;
                line.textureMode = LineTextureMode.Stretch;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.numCapVertices = 2;
                line.widthMultiplier = 0.16f;
                line.startColor = line.endColor = Color.white;
                var block = new MaterialPropertyBlock();
                block.SetColor(BaseColorId, _arcColor); // HDR tint on the material: vertex colours would clamp to 1 and not bloom
                line.SetPropertyBlock(block);
                _arcs[i] = line;
                _arcTimers[i] = Random.Range(0f, _arcInterval);
                Strike(line);
            }
        }

        private void Strike(LineRenderer line)
        {
            const int points = 12;
            float half = _bladeLength * 0.5f;
            float span = Random.Range(1.5f, 4.5f);
            float start = Random.Range(-half, half - span);
            float side = Random.value < 0.5f ? -1f : 1f;
            line.positionCount = points;
            for (int p = 0; p < points; p++)
            {
                float t = p / (float)(points - 1);
                float bulge = Mathf.Sin(t * Mathf.PI); // ends stay on the blade, the middle leaps off it
                var jitter = new Vector3(
                    side * bulge * Random.Range(0.15f, 0.55f) + Random.Range(-0.08f, 0.08f),
                    bulge * Random.Range(0.05f, _bladeHeight * 0.9f),
                    Random.Range(-0.12f, 0.12f));
                line.SetPosition(p, new Vector3(0f, _bladeY, start + span * t) + jitter);
            }
            line.widthMultiplier = Random.Range(0.08f, 0.2f);
            line.enabled = Random.value > 0.15f; // a short flicker off now and then
        }

        private void Update()
        {
            if (!_built) return;
            if (_hubRing != null) _hubRing.Rotate(0f, _hubRingSpin * Time.deltaTime, 0f, Space.Self);
            foreach (Transform ring in _tipRings) ring.Rotate(0f, _tipRingSpin * Time.deltaTime, 0f, Space.Self);
            if (_arcs != null)
            {
                for (int i = 0; i < _arcs.Length; i++)
                {
                    _arcTimers[i] -= Time.deltaTime;
                    if (_arcTimers[i] > 0f) continue;
                    _arcTimers[i] = _arcInterval * Random.Range(0.6f, 1.4f);
                    Strike(_arcs[i]);
                }
            }
            if (_core != null)
            {
                float pulse = 1f + Mathf.Sin(Time.time * _pulseSpeed) * _pulseDepth;
                _block.SetColor(BaseColorId, _coreColor * pulse);
                _core.SetPropertyBlock(_block);
            }
        }

        private void OnDestroy()
        {
            foreach (Object o in new Object[] { _additiveStrip, _additivePlain, _additiveRing, _additiveSpark, _metal, _emitter, _stripTex, _ringTex, _sparkTex })
            {
                if (o != null) Destroy(o);
            }
        }

        // ---------- pieces ----------

        private Renderer AddMesh(Transform parent, string name, Mesh mesh, Material material, float y, Color? tint = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (tint.HasValue)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor(BaseColorId, tint.Value);
                renderer.SetPropertyBlock(block);
            }
            return renderer;
        }

        private static Transform AddPrimitive(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 scale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        private void AddSparks(Transform parent, Vector3 tip, float sign)
        {
            var go = new GameObject("TipSparks");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = tip;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.startColor = new ParticleSystem.MinMaxGradient(_coreColor * 0.5f, _glowColor);
            main.gravityModifier = 0.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World; // sparks are left behind as the blade turns
            main.maxParticles = 120;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 45f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.12f;
            go.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, 0.6f, sign)); // outward and up

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.3f, 0.4f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.06f;
            renderer.lengthScale = 2f;
            renderer.sharedMaterial = _additiveSpark;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        // ---------- meshes ----------

        // A flat (XZ) or upright (YZ) quad strip centred on the blade axis; uv.y runs across the width (the texture's
        // bright band), vertex alpha fades the last 6 % of each end.
        private static Mesh BuildStrip(float length, float width, float y, bool horizontal, Vector3? centre = null)
        {
            const int segments = 32;
            Vector3 c = centre ?? Vector3.zero;
            var vertices = new Vector3[(segments + 1) * 2];
            var uvs = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length];
            var triangles = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float z = Mathf.Lerp(-length * 0.5f, length * 0.5f, t);
                float endFade = Mathf.Clamp01(Mathf.Min(t, 1f - t) / 0.06f);
                for (int side = 0; side < 2; side++)
                {
                    float across = (side - 0.5f) * width;
                    int v = i * 2 + side;
                    vertices[v] = horizontal
                        ? new Vector3(c.x + across, y, c.z + z)
                        : new Vector3(c.x, y + across, c.z + z);
                    uvs[v] = new Vector2(t, side);
                    colors[v] = new Color(1f, 1f, 1f, endFade);
                }
            }
            for (int i = 0; i < segments; i++)
            {
                int v = i * 2;
                int k = i * 6;
                triangles[k] = v; triangles[k + 1] = v + 2; triangles[k + 2] = v + 1;
                triangles[k + 3] = v + 1; triangles[k + 4] = v + 2; triangles[k + 5] = v + 3;
            }
            var mesh = new Mesh { name = "TrapStrip", vertices = vertices, uv = uvs, colors = colors, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        // Two fans on the floor, one behind each half of the blade (the trap turns +Y: the +Z half moves toward +X, so
        // its trail lies toward -X, and the other way round). Alpha fades with angle and toward the hub.
        private Mesh BuildTrailMesh(float outerRadius, float innerRadius, float degrees)
        {
            const int arcSteps = 24;
            const int radialSteps = 6;
            var vertices = new System.Collections.Generic.List<Vector3>();
            var colors = new System.Collections.Generic.List<Color>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var triangles = new System.Collections.Generic.List<int>();
            Color tint = _glowColor * 0.6f;
            foreach (float sign in new[] { 1f, -1f })
            {
                int start = vertices.Count;
                for (int a = 0; a <= arcSteps; a++)
                {
                    float t = a / (float)arcSteps;
                    float angle = -degrees * t * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * sign;
                    float angularFade = Mathf.Pow(1f - t, 2.2f);
                    for (int r = 0; r <= radialSteps; r++)
                    {
                        float s = r / (float)radialSteps;
                        float radius = Mathf.Lerp(innerRadius, outerRadius, s);
                        float radialFade = Mathf.SmoothStep(0f, 1f, s) * (1f - Mathf.Pow(s, 8f) * 0.6f);
                        vertices.Add(dir * radius);
                        Color c = tint;
                        c.a = 0.55f * angularFade * radialFade;
                        colors.Add(c);
                        uvs.Add(new Vector2(0.5f, 0.5f));
                    }
                }
                int row = radialSteps + 1;
                for (int a = 0; a < arcSteps; a++)
                {
                    for (int r = 0; r < radialSteps; r++)
                    {
                        int v = start + a * row + r;
                        triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + row);
                        triangles.Add(v + 1); triangles.Add(v + row + 1); triangles.Add(v + row);
                    }
                }
            }
            var mesh = new Mesh { name = "TrapTrail" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------- materials ----------

        private void CreateMaterials()
        {
            Shader particles = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // Bright band across the strip width (gaussian), used by core, glow and sheet.
            _stripTex = MakeTexture("TrapStripTex", 4, 64, (u, v) => Mathf.Exp(-Mathf.Pow((v - 0.5f) / 0.2f, 2f)));
            // Thin ring with a dashed outer band, for the hub and tip flares.
            _ringTex = MakeTexture("TrapRingTex", 128, 128, (u, v) =>
            {
                float dx = u - 0.5f, dy = v - 0.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                float ring = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.05f, 2f));
                float dashes = Mathf.Exp(-Mathf.Pow((r - 0.93f) / 0.025f, 2f)) * (Mathf.Sin(Mathf.Atan2(dy, dx) * 12f) > 0.2f ? 1f : 0f);
                float centre = Mathf.Pow(Mathf.Clamp01(1f - r / 0.5f), 2f) * 0.6f;
                return Mathf.Clamp01(ring + dashes + centre);
            });
            _sparkTex = MakeTexture("TrapSparkTex", 32, 32, (u, v) =>
            {
                float dx = u - 0.5f, dy = v - 0.5f;
                return Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 2f), 1.6f);
            });

            _additiveStrip = MakeAdditive("TrapStripAdd", particles, _stripTex);
            _additivePlain = MakeAdditive("TrapTrailAdd", particles, null);
            _additiveRing = MakeAdditive("TrapRingAdd", particles, _ringTex);
            _additiveSpark = MakeAdditive("TrapSparkAdd", particles, _sparkTex);

            _metal = new Material(lit) { name = "TrapMetal" };
            _metal.SetColor(BaseColorId, new Color(0.08f, 0.08f, 0.11f));
            _metal.SetFloat("_Metallic", 0.9f);
            _metal.SetFloat("_Smoothness", 0.75f);

            _emitter = new Material(lit) { name = "TrapEmitter" };
            _emitter.SetColor(BaseColorId, new Color(0.2f, 0.02f, 0.06f));
            _emitter.EnableKeyword("_EMISSION");
            _emitter.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            _emitter.SetColor(EmissionColorId, _coreColor * 0.8f);
        }

        private static Material MakeAdditive(string name, Shader shader, Texture2D texture)
        {
            var mat = new Material(shader) { name = name };
            mat.SetColor(BaseColorId, Color.white);
            if (texture != null)
            {
                mat.SetTexture(BaseMapId, texture);
                mat.mainTexture = texture;
            }
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f); // additive
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private static Texture2D MakeTexture(string name, int width, int height, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float a = Mathf.Clamp01(alpha((x + 0.5f) / width, (y + 0.5f) / height));
                    pixels[y * width + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }
    }
}
