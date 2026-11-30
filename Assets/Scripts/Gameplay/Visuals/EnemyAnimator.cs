using MicroArena.Gameplay.Bosses;
using MicroArena.Gameplay.Enemies;
using UnityEngine;

namespace MicroArena.Gameplay.Visuals
{
    /// <summary>
    /// Drives an enemy or boss Animator from gameplay states and events.
    /// </summary>
    public sealed class EnemyAnimator : MonoBehaviour
    {
        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int CastHash = Animator.StringToHash("Cast");
        private static readonly int ChargeHash = Animator.StringToHash("Charge");
        private static readonly int ExplodeHash = Animator.StringToHash("Explode");
        private static readonly int HitHash = Animator.StringToHash("Hit");
        private static readonly int DieHash = Animator.StringToHash("Die");

        [SerializeField] private Animator _animator;
        [SerializeField] private EnemyBase _enemy;

        private Crawler _crawler;
        private VoidCaster _voidCaster;
        private VolatileHusk _volatileHusk;
        private BossBase _boss;
        private Vector3 _prevPosition;

        private void Awake()
        {
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
            if (_enemy == null) _enemy = GetComponent<EnemyBase>();

            _crawler = _enemy as Crawler;
            _voidCaster = _enemy as VoidCaster;
            _volatileHusk = _enemy as VolatileHusk;
            _boss = _enemy as BossBase;

            _prevPosition = transform.position;
        }

        private void OnEnable()
        {
            if (_enemy != null)
            {
                _enemy.OnHit += HandleHit;
            }
            if (_crawler != null)
            {
                _crawler.OnAttackStarted += HandleAttack;
            }
            if (_voidCaster != null)
            {
                _voidCaster.OnAttackStarted += HandleAttack;
            }
            if (_volatileHusk != null)
            {
                _volatileHusk.OnFuseStarted += HandleCharge;
                _volatileHusk.OnExploded += HandleExplode;
            }
            if (_boss != null)
            {
                _boss.OnAttackStarted += HandleAttack;
                _boss.OnCastStarted += HandleCast;
            }
        }

        private void OnDisable()
        {
            if (_enemy != null)
            {
                _enemy.OnHit -= HandleHit;
            }
            if (_crawler != null)
            {
                _crawler.OnAttackStarted -= HandleAttack;
            }
            if (_voidCaster != null)
            {
                _voidCaster.OnAttackStarted -= HandleAttack;
            }
            if (_volatileHusk != null)
            {
                _volatileHusk.OnFuseStarted -= HandleCharge;
                _volatileHusk.OnExploded -= HandleExplode;
            }
            if (_boss != null)
            {
                _boss.OnAttackStarted -= HandleAttack;
                _boss.OnCastStarted -= HandleCast;
            }
        }

        private void Update()
        {
            if (_animator == null || _enemy == null || !_enemy.IsAlive) return;

            Vector3 currentPos = transform.position;
            Vector3 diff = currentPos - _prevPosition;
            diff.y = 0f;
            _prevPosition = currentPos;

            bool isMoving = diff.sqrMagnitude > 0.00005f;
            _animator.SetBool(IsMovingHash, isMoving);
        }

        private void HandleAttack()
        {
            if (_animator != null && _enemy != null && _enemy.IsAlive)
            {
                _animator.SetTrigger(AttackHash);
            }
        }

        private void HandleCast()
        {
            if (_animator != null && _enemy != null && _enemy.IsAlive)
            {
                _animator.SetTrigger(CastHash);
            }
        }

        private void HandleCharge()
        {
            if (_animator != null && _enemy != null && _enemy.IsAlive)
            {
                _animator.SetTrigger(ChargeHash);
            }
        }

        private void HandleExplode(Vector3 pos)
        {
            if (_animator != null)
            {
                _animator.SetTrigger(ExplodeHash);
            }
        }

        private void HandleHit()
        {
            if (_animator != null && _enemy != null && _enemy.IsAlive)
            {
                _animator.SetTrigger(HitHash);
            }
        }
    }
}
