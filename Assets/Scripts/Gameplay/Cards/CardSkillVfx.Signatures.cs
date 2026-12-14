// Implements: production/polish-tasks.md (owner request 2026-12-14: "skills only differ by colour, give each its own detailed animation").
//
// Signature motion for every card skill, on top of the shared crescent / ring of CardSkillVfx.cs:
//   Burn        flames licking up along the slash, embers, heat flash
//   BloodVortex blood spray that falls with gravity, droplets orbiting Kaelen in a closing vortex
//   Chain       crackling bolts across the slash arc, fast blue sparks, a white flash
//   Damage      gold shards flying out, ground shock ring, a second delayed slash
//   VoidRage    void motes pulled INTO Kaelen (implosion), a dark violet core flash
//   Meteor      debris, ground dust wave, a scorch mark that fades, lingering ground flames
//   Decoy       holographic glitch squares and a scan ring
// Card pick bursts are also one per card instead of one coloured ring each.
// Pure presentation: nothing here reads or changes damage, timing or hit areas.

using MicroArena.Gameplay.Config;
using UnityEngine;
using UnityEngine.Rendering;

namespace MicroArena.Gameplay.Cards
{
    internal sealed partial class CardSkillVfx
    {
        private static Material s_alphaBlendMat;   // darkening effects (scorch); soft glow texture, alpha blended
        private static Material s_squareAddMat;    // hologram glitch squares

        // ---------- one-shot particle burst with every knob the signatures need ----------

        private struct Burst
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public Color Start;
            public Color End;
            public int Count;
            public Vector2 Life;
            public Vector2 Speed;
            public Vector2 Size;
            public float Gravity;
            public ParticleSystemShapeType Shape;
            public float Radius;
            public float Angle;
            public float Arc;
            public bool Stretch;
            public float StretchLength;
            public float Drag;
            public float OrbitalY;
            public float Radial;
            public float ShrinkTo;      // size at end of life, multiplier
            public bool Local;          // simulate in the effect's space (vortex, orbit)
            public Material Material;

            public static Burst At(Vector3 position, Color start, int count) => new Burst
            {
                Position = position,
                Rotation = Quaternion.identity,
                Start = start,
                End = start,
                Count = count,
                Life = new Vector2(0.3f, 0.6f),
                Speed = new Vector2(1f, 3f),
                Size = new Vector2(0.1f, 0.25f),
                Shape = ParticleSystemShapeType.Sphere,
                Radius = 0.2f,
                Angle = 25f,
                Arc = 360f,
                StretchLength = 2f,
                ShrinkTo = 0.2f,
            };
        }

        private static void Emit(in Burst b)
        {
            var go = new GameObject("CardFxSignature");
            go.SetActive(false);
            // A flat circle is tilted on the shape, not the transform, so the orbit / radial axes stay world-aligned.
            bool flatCircle = b.Shape == ParticleSystemShapeType.Circle;
            go.transform.SetPositionAndRotation(b.Position, flatCircle ? Quaternion.identity : b.Rotation);
            var ps = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = b.Local ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(b.Life.x, b.Life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(b.Speed.x, b.Speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(b.Size.x, b.Size.y);
            main.startColor = b.Start;
            main.gravityModifier = b.Gravity;
            main.maxParticles = Mathf.Max(8, b.Count);

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = b.Shape;
            shape.radius = b.Radius;
            shape.angle = b.Angle;
            shape.arc = b.Arc;
            if (b.Shape == ParticleSystemShapeType.Box) shape.scale = Vector3.one * (b.Radius * 2f);
            if (flatCircle) shape.rotation = b.Rotation.eulerAngles;

            if (b.Drag > 0f)
            {
                ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.drag = b.Drag;
                limit.dampen = 0f;
            }
            if (b.OrbitalY != 0f || b.Radial != 0f)
            {
                ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
                velocity.enabled = true;
                velocity.orbitalY = b.OrbitalY;
                velocity.radial = b.Radial;
            }

            ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 0.25f), new GradientColorKey(b.End, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, b.ShrinkTo));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = b.Material != null ? b.Material : s_additiveParticleMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (b.Material != null && b.Material == s_alphaBlendMat)
            {
                renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard; // scorch lies flat on the floor
            }
            else if (b.Stretch)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.08f;
                renderer.lengthScale = b.StretchLength;
            }

            go.SetActive(true);
            ps.Emit(b.Count);
            go.AddComponent<TimedDestroyVfx>().Begin(b.Life.y + 0.2f);
        }

        // Points along the slash crescent (same shape as SlashArcVfx: 125 degrees in front of Kaelen).
        private static Vector3 ArcPoint(Vector3 origin, Quaternion facing, float radius, float t)
        {
            float angle = Mathf.Lerp(-62.5f, 62.5f, t) * Mathf.Deg2Rad;
            return origin + facing * (new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius);
        }

        private static void EnsureSignatureResources()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader == null) return;
            if (s_alphaBlendMat == null)
            {
                s_alphaBlendMat = MakeAdditiveMat("CardScorchBlend", shader, s_softGlowTex);
                s_alphaBlendMat.SetFloat("_Blend", 0f); // alpha
                s_alphaBlendMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            }
            if (s_squareAddMat == null)
            {
                var tex = new Texture2D(8, 8, TextureFormat.RGBA32, false) { name = "HoloSquareTex", filterMode = FilterMode.Point };
                var pixels = new Color32[64];
                for (int i = 0; i < 64; i++)
                {
                    int x = i % 8, y = i / 8;
                    bool edge = x == 0 || y == 0 || x == 7 || y == 7;
                    pixels[i] = new Color(1f, 1f, 1f, edge ? 1f : 0.35f);
                }
                tex.SetPixels32(pixels);
                tex.Apply();
                s_squareAddMat = MakeAdditiveMat("CardHoloSquareAdd", shader, tex);
            }
        }

        // ---------- swing signatures ----------

        private void PlaySwingSignatures(Vector3 origin, Quaternion facing, float radius, bool burn, bool blood, bool chain,
            bool damage, bool rage)
        {
            EnsureSignatureResources();
            if (burn) BurnSwing(origin, facing, radius);
            if (blood) BloodSwing(origin, facing, radius);
            if (chain) ChainSwing(origin, facing, radius);
            if (damage && !burn && !blood) GoldSwing(origin, facing, radius);
            if (rage) VoidSwing(origin, facing, radius);
        }

        private static void BurnSwing(Vector3 origin, Quaternion facing, float radius)
        {
            var flameStart = new Color(1f, 0.55f, 0.12f);
            for (int i = 0; i < 5; i++)
            {
                Vector3 p = ArcPoint(origin, facing, radius * 0.85f, i / 4f);
                Burst flames = Burst.At(p, flameStart, 5);
                flames.End = new Color(0.9f, 0.08f, 0.02f);
                flames.Life = new Vector2(0.25f, 0.5f);
                flames.Speed = new Vector2(0.4f, 1.2f);
                flames.Size = new Vector2(0.25f, 0.5f);
                flames.Gravity = -0.9f; // flames rise
                flames.Radius = 0.18f;
                flames.ShrinkTo = 0.1f;
                Emit(flames);
            }
            Burst embers = Burst.At(ArcPoint(origin, facing, radius * 0.7f, 0.5f), new Color(1f, 0.75f, 0.3f), 18);
            embers.End = new Color(1f, 0.2f, 0.05f);
            embers.Life = new Vector2(0.4f, 0.9f);
            embers.Speed = new Vector2(2f, 5f);
            embers.Size = new Vector2(0.04f, 0.09f);
            embers.Gravity = -0.3f;
            embers.Radius = radius * 0.4f;
            embers.Stretch = true;
            embers.Drag = 2f;
            Emit(embers);
            SpawnPointFlash(origin, new Color(1f, 0.45f, 0.1f), 4f, radius * 2f, 0.18f);
        }

        private static void BloodSwing(Vector3 origin, Quaternion facing, float radius)
        {
            var crimson = new Color(0.9f, 0.05f, 0.12f);
            for (int i = 0; i < 5; i++)
            {
                float t = i / 4f;
                Vector3 p = ArcPoint(origin, facing, radius * 0.9f, t);
                Burst spray = Burst.At(p, new Color(1f, 0.2f, 0.25f), 6);
                spray.End = new Color(0.35f, 0f, 0.03f);
                spray.Rotation = Quaternion.LookRotation(p - origin + Vector3.up * 0.4f);
                spray.Shape = ParticleSystemShapeType.Cone;
                spray.Angle = 30f;
                spray.Radius = 0.05f;
                spray.Life = new Vector2(0.35f, 0.7f);
                spray.Speed = new Vector2(2.5f, 5f);
                spray.Size = new Vector2(0.06f, 0.14f);
                spray.Gravity = 2.2f; // droplets fall
                spray.Stretch = true;
                spray.StretchLength = 1.4f;
                spray.ShrinkTo = 0.6f;
                Emit(spray);
            }
            Burst vortex = Burst.At(origin - Vector3.up * 0.5f, crimson, 26);
            vortex.End = new Color(0.4f, 0f, 0.05f);
            vortex.Shape = ParticleSystemShapeType.Circle;
            vortex.Rotation = Quaternion.Euler(90f, 0f, 0f);
            vortex.Radius = radius * 0.9f;
            vortex.Life = new Vector2(0.5f, 0.75f);
            vortex.Speed = new Vector2(0f, 0.2f);
            vortex.Size = new Vector2(0.12f, 0.22f);
            vortex.OrbitalY = 5f;    // swirl around Kaelen
            vortex.Radial = -1.6f;   // and close in
            vortex.Local = true;
            Emit(vortex);
        }

        private void ChainSwing(Vector3 origin, Quaternion facing, float radius)
        {
            var bolt = new Color(0.45f, 0.94f, 1f);
            for (int i = 0; i < 4; i++)
            {
                float a = Random.Range(0f, 0.75f);
                Vector3 start = ArcPoint(origin, facing, radius * Random.Range(0.6f, 1f), a);
                Vector3 end = ArcPoint(origin, facing, radius * Random.Range(0.6f, 1f), a + Random.Range(0.15f, 0.3f));
                CreateLightningArc(start, end, bolt);
            }
            Burst sparks = Burst.At(ArcPoint(origin, facing, radius * 0.8f, 0.5f), new Color(0.8f, 0.98f, 1f), 26);
            sparks.End = bolt;
            sparks.Radius = radius * 0.5f;
            sparks.Life = new Vector2(0.12f, 0.3f);
            sparks.Speed = new Vector2(6f, 12f);
            sparks.Size = new Vector2(0.03f, 0.07f);
            sparks.Stretch = true;
            sparks.StretchLength = 3f;
            sparks.Drag = 4f;
            Emit(sparks);
            SpawnPointFlash(origin, new Color(0.6f, 0.9f, 1f), 7f, radius * 2.4f, 0.12f);
        }

        private void GoldSwing(Vector3 origin, Quaternion facing, float radius)
        {
            Burst shards = Burst.At(ArcPoint(origin, facing, radius * 0.6f, 0.5f), new Color(1f, 0.92f, 0.55f), 16);
            shards.End = new Color(1f, 0.6f, 0.1f);
            shards.Rotation = facing;
            shards.Shape = ParticleSystemShapeType.Cone;
            shards.Angle = 55f;
            shards.Radius = 0.3f;
            shards.Life = new Vector2(0.25f, 0.5f);
            shards.Speed = new Vector2(5f, 9f);
            shards.Size = new Vector2(0.05f, 0.12f);
            shards.Stretch = true;
            shards.StretchLength = 2.5f;
            shards.Drag = 5f;
            Emit(shards);
            SpawnRing(ArcPoint(origin, facing, radius * 0.55f, 0.5f), radius * 0.55f, new Color(1f, 0.75f, 0.2f) * 2f, 0.25f);
        }

        private static void VoidSwing(Vector3 origin, Quaternion facing, float radius)
        {
            Burst implode = Burst.At(origin, new Color(0.75f, 0.3f, 1f), 30);
            implode.End = new Color(0.25f, 0f, 0.45f);
            implode.Shape = ParticleSystemShapeType.Sphere;
            implode.Radius = radius * 1.1f;
            implode.Life = new Vector2(0.3f, 0.45f);
            implode.Speed = new Vector2(0f, 0f);
            implode.Size = new Vector2(0.1f, 0.2f);
            implode.Radial = -radius * 3f; // pulled into Kaelen
            implode.ShrinkTo = 0.05f;
            implode.Local = true;
            Emit(implode);
            Burst core = Burst.At(origin, new Color(0.55f, 0.1f, 0.9f), 1);
            core.Life = new Vector2(0.22f, 0.22f);
            core.Speed = Vector2.zero;
            core.Size = new Vector2(1.6f, 1.6f);
            core.ShrinkTo = 0.1f;
            Emit(core);
        }

        // ---------- card pick signatures ----------

        private void PlayPickSignature(CardEffectKind kind, Vector3 position)
        {
            EnsureSignatureResources();
            Vector3 chest = position + Vector3.up * 0.9f;
            switch (kind)
            {
                case CardEffectKind.HealAndMaxHealth:
                    Spiral(position, new Color(0.45f, 1f, 0.6f), new Color(0.1f, 0.6f, 0.3f), rise: 2.2f, count: 40);
                    break;
                case CardEffectKind.DamagePercent:
                    SpawnRing(position, 2.8f, new Color(1f, 0.8f, 0.25f) * 2.4f, 0.4f);
                    GoldSwing(chest, Quaternion.identity, 1.5f);
                    GoldSwing(chest, Quaternion.Euler(0f, 180f, 0f), 1.5f);
                    break;
                case CardEffectKind.MoveSpeedPercent:
                    WindGust(position);
                    break;
                case CardEffectKind.Burn:
                    Spiral(position, new Color(1f, 0.6f, 0.15f), new Color(0.9f, 0.1f, 0.02f), rise: 3f, count: 50);
                    BurnSwing(chest, Quaternion.identity, 1.2f);
                    break;
                case CardEffectKind.ChainLightning:
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 sky = position + new Vector3(Random.Range(-1.5f, 1.5f), 7f, Random.Range(-1.5f, 1.5f));
                        CreateLightningArc(sky, chest, new Color(0.45f, 0.94f, 1f));
                    }
                    ChainSwing(chest, Quaternion.identity, 1.4f);
                    break;
                case CardEffectKind.BloodVortex:
                    BloodSwing(chest, Quaternion.identity, 2f);
                    Spiral(position, new Color(1f, 0.15f, 0.25f), new Color(0.4f, 0f, 0.05f), rise: 1.6f, count: 40);
                    break;
                case CardEffectKind.Meteor:
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 ground = position + Quaternion.Euler(0f, i * 120f, 0f) * new Vector3(0f, 0f, 2.2f);
                        Burst streak = Burst.At(ground + new Vector3(-1.5f, 6f, -1f), new Color(1f, 0.7f, 0.3f), 14);
                        streak.End = new Color(1f, 0.2f, 0.02f);
                        streak.Rotation = Quaternion.LookRotation(new Vector3(1.5f, -6f, 1f));
                        streak.Shape = ParticleSystemShapeType.Cone;
                        streak.Angle = 3f;
                        streak.Radius = 0.1f;
                        streak.Life = new Vector2(0.4f, 0.5f);
                        streak.Speed = new Vector2(12f, 15f);
                        streak.Size = new Vector2(0.15f, 0.3f);
                        streak.Stretch = true;
                        streak.StretchLength = 3f;
                        Emit(streak);
                    }
                    SpawnRing(position, 2.6f, new Color(1f, 0.5f, 0.12f) * 2.4f, 0.55f);
                    break;
                case CardEffectKind.VoidRage:
                    VoidSwing(chest, Quaternion.identity, 2.4f);
                    SpawnRing(position, 2.6f, new Color(0.8f, 0.2f, 1f) * 2.4f, 0.5f);
                    SpawnPointFlash(chest, new Color(0.7f, 0.2f, 1f), 8f, 6f, 0.35f);
                    break;
                case CardEffectKind.Decoy:
                    SpawnDecoyFx(position);
                    break;
            }
        }

        private static void Spiral(Vector3 position, Color start, Color end, float rise, int count)
        {
            Burst spiral = Burst.At(position + Vector3.up * 0.1f, start, count);
            spiral.End = end;
            spiral.Shape = ParticleSystemShapeType.Circle;
            spiral.Rotation = Quaternion.Euler(90f, 0f, 0f);
            spiral.Radius = 1f;
            spiral.Life = new Vector2(0.7f, 1.1f);
            spiral.Speed = new Vector2(0f, 0.3f);
            spiral.Size = new Vector2(0.1f, 0.22f);
            spiral.Gravity = -rise * 0.5f;
            spiral.OrbitalY = 4f;
            spiral.Radial = -0.4f;
            spiral.Local = true;
            Emit(spiral);
        }

        private void WindGust(Vector3 position)
        {
            Burst streaks = Burst.At(position + Vector3.up * 0.5f, new Color(0.7f, 1f, 1f), 36);
            streaks.End = new Color(0.2f, 0.8f, 1f);
            streaks.Shape = ParticleSystemShapeType.Circle;
            streaks.Rotation = Quaternion.Euler(90f, 0f, 0f);
            streaks.Radius = 1.4f;
            streaks.Life = new Vector2(0.35f, 0.6f);
            streaks.Speed = new Vector2(0f, 0.5f);
            streaks.Size = new Vector2(0.04f, 0.08f);
            streaks.OrbitalY = 9f;
            streaks.Radial = 2f;
            streaks.Stretch = true;
            streaks.StretchLength = 4f;
            streaks.Local = true;
            Emit(streaks);
            SpawnRing(position, 2.4f, new Color(0.3f, 0.95f, 1f) * 2f, 0.35f);
        }

        // ---------- meteor and decoy extras ----------

        private void MeteorImpactExtras(Vector3 ground, float radius)
        {
            EnsureSignatureResources();
            Burst debris = Burst.At(ground + Vector3.up * 0.2f, new Color(1f, 0.6f, 0.25f), 26);
            debris.End = new Color(0.25f, 0.08f, 0.02f);
            debris.Shape = ParticleSystemShapeType.Hemisphere;
            debris.Rotation = Quaternion.Euler(-90f, 0f, 0f);
            debris.Radius = radius * 0.3f;
            debris.Life = new Vector2(0.6f, 1.1f);
            debris.Speed = new Vector2(4f, 9f);
            debris.Size = new Vector2(0.08f, 0.2f);
            debris.Gravity = 2.6f;
            debris.Stretch = true;
            debris.StretchLength = 1.5f;
            debris.ShrinkTo = 0.7f;
            Emit(debris);

            Burst dust = Burst.At(ground + Vector3.up * 0.15f, new Color(1f, 0.55f, 0.3f), 40);
            dust.End = new Color(0.4f, 0.15f, 0.05f);
            dust.Shape = ParticleSystemShapeType.Circle;
            dust.Rotation = Quaternion.Euler(90f, 0f, 0f);
            dust.Radius = radius * 0.3f;
            dust.Life = new Vector2(0.45f, 0.7f);
            dust.Speed = new Vector2(0f, 0f);
            dust.Size = new Vector2(0.4f, 0.7f);
            dust.Radial = radius * 2.2f; // shock wave racing out along the ground
            dust.Drag = 1.5f;
            dust.ShrinkTo = 1.4f;
            dust.Local = true;
            Emit(dust);

            Burst flames = Burst.At(ground, new Color(1f, 0.55f, 0.15f), 30);
            flames.End = new Color(0.8f, 0.1f, 0.02f);
            flames.Shape = ParticleSystemShapeType.Circle;
            flames.Rotation = Quaternion.Euler(90f, 0f, 0f);
            flames.Radius = radius * 0.8f;
            flames.Life = new Vector2(0.8f, 1.4f);
            flames.Speed = new Vector2(0.2f, 0.6f);
            flames.Size = new Vector2(0.25f, 0.45f);
            flames.Gravity = -0.5f;
            Emit(flames);

            if (s_alphaBlendMat != null)
            {
                Burst scorch = Burst.At(ground + Vector3.up * 0.03f, new Color(0.05f, 0.02f, 0.02f, 0.85f), 1);
                scorch.End = new Color(0.05f, 0.02f, 0.02f);
                scorch.Rotation = Quaternion.Euler(90f, 0f, 0f);
                scorch.Life = new Vector2(2.2f, 2.2f);
                scorch.Speed = Vector2.zero;
                scorch.Size = new Vector2(radius * 2.4f, radius * 2.4f);
                scorch.ShrinkTo = 1f;
                scorch.Material = s_alphaBlendMat;
                Emit(scorch);
            }
        }

        /// <summary>Holographic glitch burst where a decoy appears (dash with Dịch Chuyển Phân Thân).</summary>
        public void SpawnDecoyFx(Vector3 position)
        {
            EnsureSharedResources();
            EnsureSignatureResources();
            Burst glitch = Burst.At(position + Vector3.up * 0.9f, new Color(0.5f, 1f, 1f), 30);
            glitch.End = new Color(0.1f, 0.5f, 1f);
            glitch.Shape = ParticleSystemShapeType.Box;
            glitch.Radius = 0.5f;
            glitch.Life = new Vector2(0.35f, 0.7f);
            glitch.Speed = new Vector2(0.3f, 1.2f);
            glitch.Size = new Vector2(0.08f, 0.2f);
            glitch.Gravity = -0.4f;
            glitch.Material = s_squareAddMat;
            Emit(glitch);
            SpawnRing(position, 1.6f, new Color(0.3f, 0.95f, 1f) * 2.2f, 0.4f);
        }

        private static void ResetSignatureStatics()
        {
            s_alphaBlendMat = null;
            s_squareAddMat = null;
        }
    }
}
