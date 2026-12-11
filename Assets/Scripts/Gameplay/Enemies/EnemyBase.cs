// Implements: design/narrative/kich_ban_chuan.md section 5, design/game-brief.md MVP 3,
// production/epics/micro-arena-survivor/story-002-enemies.md (shared HP, knockback, stun, death event).

using System;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using UnityEngine;

namespace MicroArena.Gameplay.Enemies
{
    /// <summary>Payload of <see cref="EnemyBase.OnDied"/>, consumed by waves, rage and cards.</summary>
    public struct EnemyDied
    {
        /// <summary>Kind of the enemy that died.</summary>
        public EnemyKind Kind;

        /// <summary>World position at the moment of death.</summary>
        public Vector3 Position;
    }

    /// <summary>
    /// Shared enemy body: HP, entry into the damage pipeline, knockback slide, stun and death.
    /// Subclasses only implement <see cref="Act"/>, which is skipped while stunned or once Kaelen is down.
    /// <para>Moves by transform on a kinematic <see cref="Rigidbody"/> so PhysX treats it as a moving body rather
    /// than rebuilding a static collider every frame. Auto Sync Transforms is off, so every overlap query that
    /// can see enemies must call <see cref="Physics.SyncTransforms"/> first (AutoAttack, Health, VolatileHusk do).</para>
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public abstract class EnemyBase : MonoBehaviour, IDamageable
    {
        [SerializeField] private EnemyConfig _config;
        [Tooltip("Kaelen. Enemies hurt him only through Health.TakeDamage.")]
        [SerializeField] private Health _target;
        [Tooltip("Optional. Used by enemies that query an area. A fresh default instance is created when empty.")]
        [SerializeField] private CombatQueryConfig _queryConfig;
        // Visual only: how long the knockback push is spread over (same as the story-001 dummy).
        [SerializeField, Min(0.01f)] private float _knockbackSlideSeconds = 0.15f;

        private Renderer _renderer;
        private Material _tintMaterial; // per-enemy copy, created on the first SetColor and destroyed with the enemy
        private float _health;
        private float _stunRemaining;
        private float _slideRemaining;
        private Vector3 _slideVelocity;
        private IEnemyTargetOverride _targetOverride;
        private static readonly System.Collections.Generic.List<EnemyBase> ActiveBodies = new System.Collections.Generic.List<EnemyBase>();

        /// <summary>Raised once when the enemy dies, just before its object is destroyed.</summary>
        public event Action<EnemyDied> OnDied;
        /// <summary>Raised whenever this enemy takes damage and survives.</summary>
        public event Action OnHit;
        /// <summary>Raised whenever a damage packet lands: (current HP, never below 0; max HP). Story 007 boss bar.</summary>
        public event Action<float, float> OnHealthChanged;

        /// <inheritdoc />
        public Transform Transform => transform;
        /// <inheritdoc />
        public bool IsAlive { get; private set; }
        /// <summary>Current HP.</summary>
        public float CurrentHealth => _health;
        /// <summary>Max HP (the starting HP).</summary>
        public float MaxHealth => StartingHealth;
        /// <summary>Kind from the config.</summary>
        public virtual EnemyKind Kind => _config.Kind;
        /// <summary>True while stunned (no acting).</summary>
        public bool IsStunned => _stunRemaining > 0f;

        /// <summary>Starting and max HP. Bosses override this to read their <see cref="BossConfig"/> instead of an <see cref="EnemyConfig"/>.</summary>
        protected virtual float StartingHealth => _config.MaxHealth;
        /// <summary>Run speed in metres per second used by <see cref="Move"/>.</summary>
        protected virtual float MoveSpeed => _config.MoveSpeed;
        /// <summary>
        /// True when knockback and stun in a damage packet are ignored (damage still applies). Bosses are immune to both
        /// from every source (combo, cards, Soul Burst, revive shock) - decided 2026-11-05, story 006.
        /// </summary>
        protected virtual bool IgnoresCrowdControl => false;

        /// <summary>Tuning values of this enemy.</summary>
        protected EnemyConfig Config => _config;
        /// <summary>Kaelen.</summary>
        protected Health Target => _target;
        /// <summary>Area-query sizing (never null after Awake).</summary>
        protected CombatQueryConfig QueryConfig => _queryConfig;
        /// <summary>True when this frame's target point is the decoy (story 004), not Kaelen. Attacks must not hurt the decoy.</summary>
        protected bool IsTargetingDecoy { get; private set; }
        /// <summary>Flat (XZ) distance to Kaelen (or the decoy while <see cref="IsTargetingDecoy"/>), updated each frame before <see cref="Act"/>.</summary>
        protected float DistanceToTarget { get; private set; }
        /// <summary>Flat unit direction to Kaelen (or the decoy), updated each frame before <see cref="Act"/>.</summary>
        protected Vector3 DirectionToTarget { get; private set; } = Vector3.forward;
        /// <summary>Colour of the body at spawn.</summary>
        protected Color BaseColor { get; private set; }
        /// <summary>The material assigned at spawn. Shared, owned by whoever spawned the enemy; never destroy it.</summary>
        protected Material SharedMaterial { get; private set; }

        /// <summary>Injects dependencies when building the object at runtime. Call before the object is activated.</summary>
        public void Configure(EnemyConfig config, Health target, CombatQueryConfig queryConfig = null)
        {
            _config = config;
            _target = target;
            if (queryConfig != null)
            {
                _queryConfig = queryConfig;
            }
        }

        /// <summary>Sets the point to chase instead of Kaelen while it exists (story 004 decoy). Null = always Kaelen.</summary>
        public void SetTargetOverride(IEnemyTargetOverride targetOverride)
        {
            _targetOverride = targetOverride;
        }

        /// <summary>Initialises HP, the kinematic body and caches the renderer. Overrides must call the base.</summary>
        protected virtual void Awake()
        {
            ActiveBodies.Add(this);
            if (_queryConfig == null)
            {
                _queryConfig = ScriptableObject.CreateInstance<CombatQueryConfig>();
            }
            Rigidbody body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            _renderer = GetComponentInChildren<Renderer>();
            if (_renderer != null)
            {
                SharedMaterial = _renderer.sharedMaterial;
                BaseColor = SharedMaterial != null ? SharedMaterial.color : Color.white;
            }
            _health = StartingHealth;
            IsAlive = true;
            if (GetComponent<EnemyHealthBar>() == null)
            {
                gameObject.AddComponent<EnemyHealthBar>();
            }
        }

        /// <summary>Destroys the tint copy, if any. Overrides must call the base.</summary>
        protected virtual void OnDestroy()
        {
            ActiveBodies.Remove(this);
            if (_tintMaterial != null)
            {
                Destroy(_tintMaterial);
            }
        }

        /// <summary>Clears any lingering dying enemy corpses on run reset.</summary>
        public static void ClearAllDying()
        {
            for (int i = ActiveBodies.Count - 1; i >= 0; i--)
            {
                if (ActiveBodies[i] != null && !ActiveBodies[i].IsAlive)
                {
                    Destroy(ActiveBodies[i].gameObject);
                }
            }
        }

        /// <inheritdoc />
        public bool TakeDamage(in DamageInfo info)
        {
            if (!IsAlive)
            {
                return false;
            }
            if (!IgnoresCrowdControl && info.KnockbackDistance > 0f)
            {
                _slideRemaining = _knockbackSlideSeconds;
                _slideVelocity = info.KnockbackDirection * (info.KnockbackDistance / _knockbackSlideSeconds);
            }
            if (!IgnoresCrowdControl && info.StunDuration > 0f)
            {
                _stunRemaining = Mathf.Max(_stunRemaining, info.StunDuration);
                OnStunned();
            }
            _health -= info.Amount;
            OnHealthChanged?.Invoke(Mathf.Max(0f, _health), StartingHealth);
            if (_health <= 0f)
            {
                Die();
            }
            else
            {
                OnHit?.Invoke();
            }
            return true;
        }

        /// <summary>
        /// Removes the enemy without a death: <see cref="OnDied"/> is NOT raised, so it counts as no kill.
        /// Used by the wave director to clear leftovers when a wave ends by timer or boss kill, and on restart.
        /// </summary>
        public virtual void DespawnSilently()
        {
            IsAlive = false;
            Destroy(gameObject);
        }

        /// <summary>Per-frame behaviour. Not called while stunned, dead, or while Kaelen is down.</summary>
        protected abstract void Act(float deltaTime);

        /// <summary>Called when a stun lands, so subclasses can cancel a windup.</summary>
        protected virtual void OnStunned()
        {
        }

        /// <summary>Called by <see cref="Die"/> before <see cref="OnDied"/> is raised, so listeners see the enemy already cleaned up.</summary>
        protected virtual void OnDying()
        {
        }

        /// <summary>Moves on the ground plane at <see cref="EnemyConfig.MoveSpeed"/>.</summary>
        protected void Move(Vector3 direction, float deltaTime)
        {
            transform.position += direction * (MoveSpeed * deltaTime);
        }

        /// <summary>Tints this enemy only. The first call gives it its own material copy.</summary>
        protected void SetColor(Color color)
        {
            if (_tintMaterial == null)
            {
                _tintMaterial = new Material(SharedMaterial);
                _renderer.sharedMaterial = _tintMaterial;
            }
            _tintMaterial.color = color;
        }

        /// <summary>Raises <see cref="OnDied"/> and destroys the object after death animation. Safe to call once only.</summary>
        protected void Die()
        {
            IsAlive = false;
            OnDying();
            OnDied?.Invoke(new EnemyDied { Kind = Kind, Position = transform.position });

            Collider[] colliders = GetComponentsInChildren<Collider>();
            for (int i = 0; i < colliders.Length; i++)
            {
                colliders[i].enabled = false;
            }

            var animator = GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.SetTrigger("Die");
                Destroy(gameObject, 2.5f);
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (_slideRemaining > 0f)
            {
                float step = Mathf.Min(deltaTime, _slideRemaining);
                transform.position += _slideVelocity * step;
                _slideRemaining -= step;
            }
            if (_stunRemaining > 0f)
            {
                _stunRemaining -= deltaTime;
                return;
            }
            if (!IsAlive || !_target.IsAlive)
            {
                return;
            }

            Vector3 aimPoint = _target.transform.position;
            IsTargetingDecoy = false;
            if (_targetOverride != null && _targetOverride.TryGetTargetPosition(out Vector3 decoy))
            {
                aimPoint = decoy;
                IsTargetingDecoy = true;
            }
            Vector3 toTarget = aimPoint - transform.position;
            toTarget.y = 0f;
            DistanceToTarget = toTarget.magnitude;
            if (DistanceToTarget > 0f)
            {
                DirectionToTarget = toTarget / DistanceToTarget;
            }
            Act(deltaTime);
        }
    }
}
