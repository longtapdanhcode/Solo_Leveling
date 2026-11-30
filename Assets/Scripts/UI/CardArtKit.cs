using System;
using System.Collections.Generic;
using MicroArena.Gameplay.Config;
using UnityEngine;

namespace MicroArena.UI
{
    /// <summary>
    /// Procedurally generates anti-aliased UI sprites (9-sliced panels, borders, glow frames, gradients,
    /// and vector-style icons for each <see cref="CardEffectKind"/>) with no external texture dependencies.
    /// </summary>
    public sealed class CardArtAssets : IDisposable
    {
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();

        public Sprite PanelRounded { get; }
        public Sprite BorderRounded { get; }
        public Sprite PillRounded { get; }
        public Sprite PillBorder { get; }
        public Sprite SoftGlow { get; }
        public Sprite VerticalFade { get; }
        public Sprite HorizontalCenterFade { get; }
        public Sprite RadialGlow { get; }
        public Sprite CircleRing { get; }

        private readonly Dictionary<CardEffectKind, Sprite> _effectIcons = new Dictionary<CardEffectKind, Sprite>();

        public CardArtAssets()
        {
            PanelRounded = Track(CreateRoundedRect("CardPanelRounded", 64, 14f, 0f, false, 1f));
            BorderRounded = Track(CreateRoundedRect("CardBorderRounded", 64, 14f, 2.2f, true, 1f));
            PillRounded = Track(CreateRoundedRect("CardPillRounded", 48, 22f, 0f, false, 1f));
            PillBorder = Track(CreateRoundedRect("CardPillBorder", 48, 22f, 2.0f, true, 1f));
            SoftGlow = Track(CreateSoftGlow("CardSoftGlow", 80, 18f, 16f));
            VerticalFade = Track(CreateVerticalFade("CardVerticalFade", 64));
            HorizontalCenterFade = Track(CreateHorizontalCenterFade("CardDividerFade", 64));
            RadialGlow = Track(CreateRadialGlow("CardRadialGlow", 96));
            CircleRing = Track(CreateCircleRing("CardCircleRing", 96, 2.5f));
        }

        public Sprite GetEffectIcon(CardEffectKind kind)
        {
            if (_effectIcons.TryGetValue(kind, out Sprite cached))
            {
                return cached;
            }
            Sprite created = Track(CreateEffectIconSprite(kind, 128));
            _effectIcons[kind] = created;
            return created;
        }

        public void Dispose()
        {
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                if (_owned[i] != null)
                {
                    UnityEngine.Object.Destroy(_owned[i]);
                }
            }
            _owned.Clear();
            _effectIcons.Clear();
        }

        private Sprite Track(Sprite sprite)
        {
            if (sprite != null)
            {
                if (sprite.texture != null) _owned.Add(sprite.texture);
                _owned.Add(sprite);
            }
            return sprite;
        }

        private static Texture2D NewTex(string name, int w, int h)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
        }

        private static Sprite CreateRoundedRect(string name, int size, float radius, float strokeWidth, bool borderOnly, float sliceScale)
        {
            Texture2D tex = NewTex(name, size, size);
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float boxHalf = half - 1.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f - half, y + 0.5f - half);
                    float d = SdRoundedBox(p, new Vector2(boxHalf, boxHalf), radius);
                    float alpha;
                    if (borderOnly)
                    {
                        float inner = d + strokeWidth;
                        float aOuter = Mathf.Clamp01(0.5f - d);
                        float aInner = Mathf.Clamp01(0.5f + inner);
                        alpha = Mathf.Min(aOuter, aInner);
                    }
                    else
                    {
                        alpha = Mathf.Clamp01(0.5f - d);
                    }
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();

            float b = Mathf.Min(half - 2f, (radius + strokeWidth) * sliceScale);
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        private static Sprite CreateSoftGlow(string name, int size, float radius, float glowExtent)
        {
            Texture2D tex = NewTex(name, size, size);
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float boxHalf = half - glowExtent;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f - half, y + 0.5f - half);
                    float d = SdRoundedBox(p, new Vector2(boxHalf, boxHalf), radius);
                    float alpha;
                    if (d <= 0f)
                    {
                        alpha = 0.85f;
                    }
                    else
                    {
                        float t = Mathf.Clamp01(1f - d / glowExtent);
                        alpha = t * t * t * 0.85f;
                    }
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();

            float b = Mathf.Min(half - 2f, radius + glowExtent);
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        private static Sprite CreateVerticalFade(string name, int height)
        {
            Texture2D tex = NewTex(name, 2, height);
            var pixels = new Color32[2 * height];
            for (int y = 0; y < height; y++)
            {
                float t = y / (float)(height - 1); // 0 = bottom, 1 = top
                float a = Mathf.Pow(t, 1.8f);
                byte ab = (byte)(a * 255f);
                pixels[y * 2] = new Color32(255, 255, 255, ab);
                pixels[y * 2 + 1] = new Color32(255, 255, 255, ab);
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, 2, height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateHorizontalCenterFade(string name, int width)
        {
            Texture2D tex = NewTex(name, width, 2);
            var pixels = new Color32[width * 2];
            for (int x = 0; x < width; x++)
            {
                float u = x / (float)(width - 1);
                float a = Mathf.Sin(u * Mathf.PI);
                a = a * a;
                byte ab = (byte)(a * 255f);
                pixels[x] = new Color32(255, 255, 255, ab);
                pixels[width + x] = new Color32(255, 255, 255, ab);
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, width, 2), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateRadialGlow(string name, int size)
        {
            Texture2D tex = NewTex(name, size, size);
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float t = Mathf.Clamp01(1f - dist);
                    float a = t * t * (0.4f + 0.6f * t);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateCircleRing(string name, int size, float width)
        {
            Texture2D tex = NewTex(name, size, size);
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float ringRadius = half - width - 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half));
                    float d = Mathf.Abs(r - ringRadius) - width * 0.5f;
                    float a = Mathf.Clamp01(0.5f - d);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateEffectIconSprite(CardEffectKind kind, int size)
        {
            Texture2D tex = NewTex($"Icon_{kind}", size, size);
            var pixels = new Color32[size * size];
            float invHalf = 2f / size;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Normalized coords in [-1, 1] with (0,0) center, +Y up
                    Vector2 p = new Vector2((x + 0.5f) * invHalf - 1f, (y + 0.5f) * invHalf - 1f);
                    Color c = SampleEffectIcon(kind, p, size);
                    pixels[y * size + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Color SampleEffectIcon(CardEffectKind kind, Vector2 p, int size)
        {
            float px = 2f / size; // pixel width in normalized [-1,1] space
            switch (kind)
            {
                case CardEffectKind.DamagePercent:
                    return DrawSwordIcon(p, px);
                case CardEffectKind.MoveSpeedPercent:
                    return DrawSpeedWingIcon(p, px);
                case CardEffectKind.HealAndMaxHealth:
                    return DrawHeartPlusIcon(p, px);
                case CardEffectKind.Burn:
                    return DrawFlameIcon(p, px);
                case CardEffectKind.ChainLightning:
                    return DrawLightningIcon(p, px);
                case CardEffectKind.Decoy:
                    return DrawDecoyIcon(p, px);
                case CardEffectKind.BloodVortex:
                    return DrawVortexIcon(p, px);
                case CardEffectKind.Meteor:
                    return DrawMeteorIcon(p, px);
                case CardEffectKind.VoidRage:
                    return DrawVoidCrownIcon(p, px);
                default:
                    return DrawSwordIcon(p, px);
            }
        }

        private static float Coverage(float sdf, float px)
        {
            return Mathf.Clamp01(0.5f - sdf / px);
        }

        private static Color Layer(Color under, Color over)
        {
            float a = over.a + under.a * (1f - over.a);
            if (a <= 0.0001f) return Color.clear;
            Vector3 rgb = new Vector3(over.r, over.g, over.b) * over.a + new Vector3(under.r, under.g, under.b) * under.a * (1f - over.a);
            rgb /= a;
            return new Color(rgb.x, rgb.y, rgb.z, a);
        }

        private static Color DrawSwordIcon(Vector2 p, float px)
        {
            // Diagonal blade from (-0.42, -0.42) to (+0.58, +0.58)
            Vector2 pr = Rotate(p, -45f * Mathf.Deg2Rad);
            // Blade body (tapered towards +Y)
            float blade = SdBox(pr - new Vector2(0f, 0.14f), new Vector2(0.11f * (1f - Mathf.Clamp01((pr.y - 0.35f) / 0.45f) * 0.85f), 0.56f));
            float core = SdSegment(pr, new Vector2(0f, -0.35f), new Vector2(0f, 0.56f)) - 0.022f;
            float guard = SdRoundedBox(pr - new Vector2(0f, -0.38f), new Vector2(0.28f, 0.055f), 0.025f);
            float grip = SdSegment(pr, new Vector2(0f, -0.40f), new Vector2(0f, -0.72f)) - 0.045f;
            float pommel = Vector2.Distance(pr, new Vector2(0f, -0.75f)) - 0.085f;

            float metalD = Mathf.Min(blade, Mathf.Min(guard, pommel));
            Color res = new Color(0.95f, 0.97f, 1f, Coverage(metalD, px));
            res = Layer(res, new Color(0.75f, 0.25f, 0.25f, Coverage(grip, px)));
            res = Layer(res, new Color(1f, 0.55f, 0.45f, Coverage(core, px) * 0.85f));
            return res;
        }

        private static Color DrawSpeedWingIcon(Vector2 p, float px)
        {
            // Swept wing feathers + wind motion lines
            float f1 = SdSegment(p, new Vector2(-0.55f, 0.45f), new Vector2(0.55f, 0.25f)) - 0.10f;
            float f2 = SdSegment(p, new Vector2(-0.48f, 0.14f), new Vector2(0.45f, -0.02f)) - 0.09f;
            float f3 = SdSegment(p, new Vector2(-0.35f, -0.16f), new Vector2(0.32f, -0.28f)) - 0.08f;
            float curveSpine = SdSegment(p, new Vector2(-0.55f, 0.45f), new Vector2(-0.18f, -0.52f)) - 0.08f;
            float wingD = Mathf.Min(Mathf.Min(f1, f2), Mathf.Min(f3, curveSpine));

            float streak1 = SdSegment(p, new Vector2(-0.72f, -0.46f), new Vector2(0.15f, -0.58f)) - 0.032f;
            float streak2 = SdSegment(p, new Vector2(-0.60f, -0.66f), new Vector2(0.35f, -0.76f)) - 0.028f;

            Color res = new Color(0.42f, 0.94f, 0.88f, Coverage(wingD, px));
            res = Layer(res, new Color(0.92f, 1f, 1f, Coverage(Mathf.Min(streak1, streak2), px)));
            return res;
        }

        private static Color DrawHeartPlusIcon(Vector2 p, float px)
        {
            // Heart shape centered slightly upward
            Vector2 q = p - new Vector2(0f, -0.55f);
            float heartD = SdHeart(new Vector2(Mathf.Abs(q.x), q.y) * 0.82f) / 0.82f;
            // Bright white medical plus inside
            Vector2 pc = p - new Vector2(0f, 0.04f);
            float cross = Mathf.Min(
                SdRoundedBox(pc, new Vector2(0.24f, 0.075f), 0.02f),
                SdRoundedBox(pc, new Vector2(0.075f, 0.24f), 0.02f));

            Color res = new Color(0.95f, 0.28f, 0.42f, Coverage(heartD, px));
            res = Layer(res, new Color(0.92f, 1f, 0.95f, Coverage(cross, px)));
            return res;
        }

        private static Color DrawFlameIcon(Vector2 p, float px)
        {
            // Outer stylized flame built from overlapping teardrop curves
            float mainFlame = SdTeardrop(p - new Vector2(0f, -0.10f), 0.46f, 0.68f);
            float sideLeft = SdTeardrop(Rotate(p - new Vector2(-0.22f, -0.18f), 0.35f), 0.24f, 0.44f);
            float sideRight = SdTeardrop(Rotate(p - new Vector2(0.22f, -0.16f), -0.32f), 0.23f, 0.40f);
            float outerD = Mathf.Min(mainFlame, Mathf.Min(sideLeft, sideRight));
            float innerD = SdTeardrop(p - new Vector2(0f, -0.22f), 0.22f, 0.36f);

            Color res = new Color(0.98f, 0.42f, 0.14f, Coverage(outerD, px));
            res = Layer(res, new Color(1f, 0.86f, 0.32f, Coverage(innerD, px)));
            return res;
        }

        private static Color DrawLightningIcon(Vector2 p, float px)
        {
            float t1 = SdTriangle(p, new Vector2(0.28f, 0.78f), new Vector2(-0.42f, -0.02f), new Vector2(0.08f, 0.04f));
            float t2 = SdTriangle(p, new Vector2(0.42f, 0.02f), new Vector2(-0.28f, -0.78f), new Vector2(-0.08f, -0.04f));
            float midBridge = SdBox(p, new Vector2(0.22f, 0.08f));
            float boltD = Mathf.Min(Mathf.Min(t1, t2), midBridge);

            float auraD = boltD - 0.05f;
            Color res = new Color(0.25f, 0.72f, 1f, Coverage(auraD, px) * 0.45f);
            res = Layer(res, new Color(0.98f, 0.88f, 0.28f, Coverage(boltD, px)));
            return res;
        }

        private static Color DrawDecoyIcon(Vector2 p, float px)
        {
            // Back phantom diamond + front sharp diamond + glowing core
            Vector2 pBack = p - new Vector2(-0.20f, 0.12f);
            float backD = (Mathf.Abs(pBack.x) * 1.15f + Mathf.Abs(pBack.y) * 0.85f) - 0.44f;
            Vector2 pFront = p - new Vector2(0.16f, -0.10f);
            float frontD = (Mathf.Abs(pFront.x) * 1.15f + Mathf.Abs(pFront.y) * 0.85f) - 0.46f;
            float frontInner = (Mathf.Abs(pFront.x) * 1.15f + Mathf.Abs(pFront.y) * 0.85f) - 0.22f;

            Color res = new Color(0.32f, 0.65f, 1f, Coverage(backD, px) * 0.55f);
            res = Layer(res, new Color(0.55f, 0.85f, 1f, Coverage(frontD, px)));
            res = Layer(res, new Color(0.95f, 0.98f, 1f, Coverage(frontInner, px)));
            return res;
        }

        private static Color DrawVortexIcon(Vector2 p, float px)
        {
            float r = p.magnitude;
            float angle = Mathf.Atan2(p.y, p.x);
            // Two spiral slash arcs
            float arc1 = Mathf.Abs(r - (0.50f + 0.08f * Mathf.Sin(angle))) - 0.10f;
            float mask1 = Mathf.Sin(angle) > -0.25f ? arc1 : 1f;
            float arc2 = Mathf.Abs(r - (0.50f - 0.08f * Mathf.Sin(angle))) - 0.10f;
            float mask2 = Mathf.Sin(angle) < 0.25f ? arc2 : 1f;

            float ring = Mathf.Abs(r - 0.52f) - 0.08f;
            float slashGap = Mathf.Abs(p.x + p.y * 0.45f) - 0.07f;
            float crescent = Mathf.Max(ring, -slashGap);
            float core = r - 0.18f;

            Color res = new Color(0.96f, 0.22f, 0.36f, Coverage(Mathf.Min(crescent, Mathf.Min(mask1, mask2)), px));
            res = Layer(res, new Color(1f, 0.72f, 0.78f, Coverage(core, px)));
            return res;
        }

        private static Color DrawMeteorIcon(Vector2 p, float px)
        {
            // Meteor head at bottom-left, fiery trail to top-right
            Vector2 headPos = new Vector2(-0.22f, -0.26f);
            float head = Vector2.Distance(p, headPos) - 0.25f;
            float trail1 = SdSegment(p, headPos, new Vector2(0.58f, 0.64f)) - Mathf.Lerp(0.24f, 0.04f, Mathf.Clamp01((p.x + p.y + 0.5f) / 1.5f));
            float trail2 = SdSegment(p, new Vector2(-0.08f, -0.02f), new Vector2(0.64f, 0.42f)) - 0.055f;
            float trail3 = SdSegment(p, new Vector2(-0.36f, -0.02f), new Vector2(0.28f, 0.68f)) - 0.045f;
            float impactArc = Mathf.Abs(new Vector2((p.x + 0.22f) * 0.78f, (p.y + 0.48f) * 2.1f).magnitude - 0.42f) - 0.035f;

            Color res = new Color(1f, 0.45f, 0.12f, Coverage(Mathf.Min(trail1, Mathf.Min(trail2, trail3)), px));
            res = Layer(res, new Color(1f, 0.88f, 0.42f, Coverage(head, px)));
            res = Layer(res, new Color(1f, 0.68f, 0.25f, Coverage(impactArc, px) * 0.85f));
            return res;
        }

        private static Color DrawVoidCrownIcon(Vector2 p, float px)
        {
            // Monarch 3-spike crown + glowing void eye in center
            float s1 = SdTriangle(p, new Vector2(-0.56f, 0.36f), new Vector2(-0.46f, -0.34f), new Vector2(-0.14f, -0.34f));
            float s2 = SdTriangle(p, new Vector2(0f, 0.62f), new Vector2(-0.24f, -0.34f), new Vector2(0.24f, -0.34f));
            float s3 = SdTriangle(p, new Vector2(0.56f, 0.36f), new Vector2(0.14f, -0.34f), new Vector2(0.46f, -0.34f));
            float baseBar = SdRoundedBox(p - new Vector2(0f, -0.44f), new Vector2(0.50f, 0.12f), 0.05f);
            float crownD = Mathf.Min(Mathf.Min(s1, s2), Mathf.Min(s3, baseBar));

            // Glowing void eye inside center
            Vector2 pe = p - new Vector2(0f, -0.06f);
            float eyeOuter = new Vector2(pe.x * 1.0f, pe.y * 1.9f).magnitude - 0.20f;
            float eyePupil = SdRoundedBox(pe, new Vector2(0.035f, 0.12f), 0.02f);

            Color res = new Color(0.76f, 0.42f, 1f, Coverage(crownD, px));
            res = Layer(res, new Color(0.12f, 0.04f, 0.22f, Coverage(eyeOuter, px)));
            res = Layer(res, new Color(0.95f, 0.85f, 1f, Coverage(eyePupil, px)));
            return res;
        }

        private static Vector2 Rotate(Vector2 p, float rad)
        {
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            return new Vector2(c * p.x - s * p.y, s * p.x + c * p.y);
        }

        private static float SdRoundedBox(Vector2 p, Vector2 b, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - b + new Vector2(r, r);
            return Mathf.Min(Mathf.Max(q.x, q.y), 0f) + new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude - r;
        }

        private static float SdBox(Vector2 p, Vector2 b)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - b;
            return new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f);
        }

        private static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(0.0001f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude;
        }

        private static float SdTriangle(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
            Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d = Vector2.Min(Vector2.Min(
                new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
                new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
        }

        private static float SdHeart(Vector2 p)
        {
            if (p.y + p.x > 1.0f)
            {
                return Mathf.Sqrt(Vector2.SqrMagnitude(p - new Vector2(0.25f, 0.75f))) - Mathf.Sqrt(2f) / 4f;
            }
            float d1 = Vector2.SqrMagnitude(p - new Vector2(0f, 1f));
            float t = Mathf.Max(p.x + p.y, 0f) * 0.5f;
            float d2 = Vector2.SqrMagnitude(p - new Vector2(t, t));
            return Mathf.Sqrt(Mathf.Min(d1, d2)) * Mathf.Sign(p.x - p.y);
        }

        private static float SdTeardrop(Vector2 p, float width, float height)
        {
            float t = Mathf.Clamp01((p.y + height * 0.5f) / height);
            float r = width * Mathf.Sin(Mathf.Pow(t, 0.65f) * Mathf.PI);
            float dy = Mathf.Max(0f, Mathf.Abs(p.y) - height * 0.5f);
            return Mathf.Sqrt(dy * dy + Mathf.Max(0f, Mathf.Abs(p.x) - r) * Mathf.Max(0f, Mathf.Abs(p.x) - r))
                   + Mathf.Min(0f, Mathf.Max(Mathf.Abs(p.x) - r, Mathf.Abs(p.y) - height * 0.5f));
        }
    }
}
