// Implements: design/narrative/kich_ban_chuan.md section 5.2 (Void Caster bolt), story-002.

using MicroArena.Gameplay.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace MicroArena.Gameplay.Enemies
{
    /// <summary>
    /// Straight-flying purple fireball bolt. Its direction is fixed at launch, so Kaelen dodges by moving or dashing.
    /// Hits only Kaelen, through <see cref="Health.TakeDamage"/> (dash invulnerability is respected there),
    /// and disappears on contact or when its lifetime runs out.
    /// </summary>
    public sealed class Projectile : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        private static Texture2D s_fireTex;
        private static Material s_particleMat;
        private static Material s_coreMat;
        private static Material s_flameMat;
        private static Material s_tailMat;
        private static Mesh s_sphereMesh;

        private Health _target;
        private Vector3 _velocity;
        private float _damage;
        private float _lifeRemaining;
        private float _hitRadius;

        private Transform _visualRoot;
        private Transform _outerFlame;
        private Transform _flameTail;
        private Transform _wispOrbit;
        private ParticleSystem _fireParticles;
        private TrailRenderer _trail;
        private float _age;
        private bool _built;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCachedAssets()
        {
            s_fireTex = null;
            s_particleMat = null;
            s_coreMat = null;
            s_flameMat = null;
            s_tailMat = null;
            s_sphereMesh = null;
        }

        /// <summary>Launches the purple fireball. <paramref name="direction"/> must be a flat unit vector.</summary>
        public void Launch(Health target, Vector3 direction, float speed, float damage, float lifetime, float hitRadius)
        {
            _target = target;
            _velocity = direction * speed;
            _damage = damage;
            _lifeRemaining = lifetime;
            _hitRadius = hitRadius;
            if (direction.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            }
            EnsureFireballVisual();
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            _age += deltaTime;
            transform.position += _velocity * deltaTime;
            _lifeRemaining -= deltaTime;

            AnimateFireball(deltaTime);

            if (_target != null)
            {
                Vector3 offset = _target.transform.position - transform.position;
                offset.y = 0f;
                if (_target.IsAlive && offset.sqrMagnitude <= _hitRadius * _hitRadius)
                {
                    _target.TakeDamage(new DamageInfo { Amount = _damage });
                    ReleaseTrailAndDestroy(impactBurst: true);
                    return;
                }
            }

            if (_lifeRemaining <= 0f)
            {
                ReleaseTrailAndDestroy(impactBurst: false);
            }
        }

        private void AnimateFireball(float dt)
        {
            if (!_built) return;
            float flicker = 1f + 0.14f * Mathf.Sin(_age * 34f) + 0.08f * Mathf.Cos(_age * 53f);
            if (_outerFlame != null)
            {
                _outerFlame.localScale = Vector3.one * (0.54f * flicker);
                _outerFlame.Rotate(140f * dt, 220f * dt, 90f * dt, Space.Self);
            }
            if (_flameTail != null)
            {
                float tailStretch = 1.05f + 0.22f * Mathf.Sin(_age * 42f);
                _flameTail.localScale = new Vector3(0.46f * flicker, 0.44f * flicker, tailStretch);
            }
            if (_wispOrbit != null)
            {
                _wispOrbit.Rotate(0f, 0f, 540f * dt, Space.Self);
            }
        }

        private void ReleaseTrailAndDestroy(bool impactBurst)
        {
            if (_fireParticles != null)
            {
                if (impactBurst)
                {
                    _fireParticles.Emit(16);
                }
                var emission = _fireParticles.emission;
                emission.enabled = false;
                _fireParticles.transform.SetParent(null, true);
                var cleanup = _fireParticles.gameObject.AddComponent<FireballTailCleanup>();
                cleanup.Begin(0.45f);
            }
            if (_trail != null)
            {
                _trail.emitting = false;
                _trail.transform.SetParent(null, true);
                if (_trail.gameObject.GetComponent<FireballTailCleanup>() == null)
                {
                    _trail.gameObject.AddComponent<FireballTailCleanup>().Begin(0.32f);
                }
            }
            Destroy(gameObject);
        }

        private void EnsureFireballVisual()
        {
            if (_built) return;
            _built = true;

            var hostRenderer = GetComponent<Renderer>();
            if (hostRenderer != null)
            {
                hostRenderer.enabled = false; // replace the plain purple sphere
            }

            EnsureSharedResources();

            var rootGo = new GameObject("PurpleFireballVisual");
            _visualRoot = rootGo.transform;
            _visualRoot.SetParent(transform, false);
            Vector3 s = transform.localScale;
            _visualRoot.localScale = new Vector3(
                Mathf.Abs(s.x) > 0.001f ? 1f / s.x : 1f,
                Mathf.Abs(s.y) > 0.001f ? 1f / s.y : 1f,
                Mathf.Abs(s.z) > 0.001f ? 1f / s.z : 1f);

            // 1. Hot incandescent white-magenta core
            CreatePart("FireCore", _visualRoot, s_coreMat, Vector3.zero, Vector3.one * 0.34f);

            // 2. Pulsing outer violet flame mantle
            _outerFlame = CreatePart("FireMantle", _visualRoot, s_flameMat, Vector3.zero, Vector3.one * 0.54f);

            // 3. Swept-back fireball flame cone (-Z behind flight direction)
            _flameTail = CreatePart("FireTailCone", _visualRoot, s_tailMat, new Vector3(0f, 0f, -0.34f), new Vector3(0.46f, 0.44f, 1.05f));

            // 4. Orbiting flame tongues spinning around flight axis
            var orbitGo = new GameObject("FlameWisps");
            _wispOrbit = orbitGo.transform;
            _wispOrbit.SetParent(_visualRoot, false);
            CreatePart("WispA", _wispOrbit, s_tailMat, new Vector3(0.22f, 0.06f, -0.14f), new Vector3(0.18f, 0.18f, 0.42f));
            CreatePart("WispB", _wispOrbit, s_tailMat, new Vector3(-0.20f, -0.08f, -0.18f), new Vector3(0.16f, 0.16f, 0.38f));

            // 5. Blazing world-space fire particle plume
            var fxGo = new GameObject("FireParticles");
            fxGo.transform.SetParent(_visualRoot, false);
            _fireParticles = BuildFireParticles(fxGo);

            // 6. Smooth additive flame trail ribbon
            var trailGo = new GameObject("FireTrail");
            trailGo.transform.SetParent(_visualRoot, false);
            _trail = trailGo.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = s_particleMat;
            _trail.time = 0.22f;
            _trail.startWidth = 0.50f;
            _trail.endWidth = 0.02f;
            _trail.minVertexDistance = 0.06f;
            _trail.shadowCastingMode = ShadowCastingMode.Off;
            _trail.receiveShadows = false;
            var trailGrad = new Gradient();
            trailGrad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.72f, 1f), 0f),
                    new GradientColorKey(new Color(0.68f, 0.18f, 1f), 0.45f),
                    new GradientColorKey(new Color(0.28f, 0.04f, 0.55f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.65f, 0.45f),
                    new GradientAlphaKey(0f, 1f)
                });
            _trail.colorGradient = trailGrad;

            // 7. Purple fire glow light
            var lightGo = new GameObject("FireLight");
            lightGo.transform.SetParent(_visualRoot, false);
            var pointLight = lightGo.AddComponent<Light>();
            pointLight.type = LightType.Point;
            pointLight.color = new Color(0.78f, 0.28f, 1f);
            pointLight.range = 4.5f;
            pointLight.intensity = 3.2f;
            pointLight.shadows = LightShadows.None;
        }

        private static Transform CreatePart(string name, Transform parent, Material mat, Vector3 localPos, Vector3 localScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = s_sphereMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        private static ParticleSystem BuildFireParticles(GameObject go)
        {
            go.SetActive(false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.62f);
            main.gravityModifier = -0.18f; // flames rise slightly as they trail behind
            main.maxParticles = 120;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 52f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.16f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.85f, 1f), 0f),
                    new GradientColorKey(new Color(0.78f, 0.24f, 1f), 0.38f),
                    new GradientColorKey(new Color(0.32f, 0.05f, 0.65f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.7f, 0.5f),
                    new GradientAlphaKey(0f, 1f)
                });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.05f));

            var psRenderer = go.GetComponent<ParticleSystemRenderer>();
            psRenderer.sharedMaterial = s_particleMat;
            psRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            psRenderer.shadowCastingMode = ShadowCastingMode.Off;
            psRenderer.receiveShadows = false;

            go.SetActive(true);
            return ps;
        }

        private static void EnsureSharedResources()
        {
            if (s_sphereMesh == null)
            {
                GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s_sphereMesh = temp.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(temp);
            }

            if (s_fireTex == null)
            {
                const int size = 64;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "VoidFireballGlow",
                    wrapMode = TextureWrapMode.Clamp
                };
                var px = new Color32[size * size];
                float half = size * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                        float a = r >= 1f ? 0f : Mathf.Pow(1f - r, 1.9f);
                        px[y * size + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                tex.SetPixels32(px);
                tex.Apply();
                s_fireTex = tex;
            }

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (s_coreMat == null && lit != null)
            {
                s_coreMat = MakeLitMat("VoidFireCore", lit, new Color(1f, 0.85f, 1f), new Color(5.2f, 2.2f, 7.5f));
            }
            if (s_flameMat == null && lit != null)
            {
                s_flameMat = MakeLitMat("VoidFireMantle", lit, new Color(0.66f, 0.14f, 1f), new Color(2.6f, 0.45f, 4.8f));
            }
            if (s_tailMat == null && lit != null)
            {
                s_tailMat = MakeLitMat("VoidFireTail", lit, new Color(0.45f, 0.08f, 0.88f), new Color(1.9f, 0.30f, 3.6f));
            }

            if (s_particleMat == null)
            {
                Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                                 ?? Shader.Find("Particles/Standard Unlit")
                                 ?? Shader.Find("Sprites/Default")
                                 ?? lit;
                var mat = new Material(pShader) { name = "VoidFireParticle" };
                mat.SetColor(BaseColorId, Color.white);
                mat.color = Color.white;
                mat.SetTexture(BaseMapId, s_fireTex);
                mat.SetTexture(MainTexId, s_fireTex);
                mat.mainTexture = s_fireTex;
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 2f); // additive
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.One);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)RenderQueue.Transparent;
                s_particleMat = mat;
            }
        }

        private static Material MakeLitMat(string name, Shader shader, Color baseCol, Color emissionCol)
        {
            var mat = new Material(shader) { name = name };
            mat.SetColor(BaseColorId, baseCol);
            mat.color = baseCol;
            mat.SetFloat("_Smoothness", 0.75f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor(EmissionColorId, emissionCol);
            return mat;
        }

        private sealed class FireballTailCleanup : MonoBehaviour
        {
            private float _remaining;

            public void Begin(float seconds)
            {
                _remaining = seconds;
            }

            private void Update()
            {
                _remaining -= Time.deltaTime;
                if (_remaining <= 0f)
                {
                    Destroy(gameObject);
                }
            }
        }
    }
}
