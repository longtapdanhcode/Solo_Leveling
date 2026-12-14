using System.Collections.Generic;
using MicroArena.Gameplay.Bosses;
using MicroArena.Gameplay.Enemies;
using UnityEngine;

namespace MicroArena.Gameplay.Visuals
{
    /// <summary>
    /// Drives an enemy or boss Animator from gameplay states and events,
    /// disabling root motion and anchoring horizontal hip drift in-place.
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
        private HashSet<int> _triggers; // trigger parameters of the controller, read once
        [SerializeField] private EnemyBase _enemy;

        private Crawler _crawler;
        private VoidCaster _voidCaster;
        private VolatileHusk _volatileHusk;
        private BossBase _boss;
        private Transform _hips;
        private float _restHipY = -1f;
        private Vector3 _prevPosition;

        private void Awake()
        {
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
            if (_enemy == null) _enemy = GetComponent<EnemyBase>();

            _crawler = _enemy as Crawler;
            _voidCaster = _enemy as VoidCaster;
            _volatileHusk = _enemy as VolatileHusk;
            _boss = _enemy as BossBase;

            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                CacheHips();
            }

            _prevPosition = transform.position;
        }

        private void CacheHips()
        {
            if (_animator == null) return;
            _hips = FindChildRecursive(_animator.transform, "mixamorig:Hips")
                 ?? FindChildRecursive(_animator.transform, "Hips");
            if (_hips != null)
            {
                _restHipY = _hips.localPosition.y;
            }
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform match = FindChildRecursive(root.GetChild(i), targetName);
                if (match != null) return match;
            }
            return null;
        }

        private void OnEnable()
        {
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
            }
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

        private void LateUpdate()
        {
            // Keep Hips horizontal offset anchored to the enemy/boss root while alive so Mixamo jump/lunge
            // animations (such as VoidWarden's attack/cast) never displace the mesh off its hitbox or telegraph.
            if (_hips != null && (_enemy == null || _enemy.IsAlive))
            {
                Vector3 localPos = _hips.localPosition;
                float clampedY = localPos.y;
                if (_boss != null && _restHipY >= 0f)
                {
                    clampedY = Mathf.Clamp(localPos.y, Mathf.Max(0.15f, _restHipY - 0.55f), _restHipY + 0.65f);
                }
                if (Mathf.Abs(localPos.x) > 0.001f || Mathf.Abs(localPos.z) > 0.001f || !Mathf.Approximately(clampedY, localPos.y))
                {
                    _hips.localPosition = new Vector3(0f, clampedY, 0f);
                }
            }
        }

        private void HandleAttack()
        {
            if (_animator != null && _enemy != null && _enemy.IsAlive)
            {
                TrySetTrigger(AttackHash);
            }
        }

        private void HandleCast()
        {
            if (_animator != null && _enemy != null && _enemy.IsAlive)
            {
                TrySetTrigger(CastHash);
            }
        }

        private void HandleCharge()
        {
            if (_animator != null && _enemy != null && _enemy.IsAlive)
            {
                TrySetTrigger(ChargeHash);
            }
        }

        private void HandleExplode(Vector3 pos)
        {
            if (_animator != null)
            {
                TrySetTrigger(ExplodeHash);
            }
        }

        // Not every enemy controller has every trigger (e.g. no Hit state): calling a missing one logs a warning each hit.
        private void TrySetTrigger(int hash)
        {
            if (_animator == null || _animator.runtimeAnimatorController == null) return;
            if (_triggers == null)
            {
                _triggers = new HashSet<int>();
                foreach (AnimatorControllerParameter parameter in _animator.parameters)
                {
                    if (parameter.type == AnimatorControllerParameterType.Trigger) _triggers.Add(parameter.nameHash);
                }
            }
            if (_triggers.Contains(hash)) _animator.SetTrigger(hash);
        }

        private void HandleHit()
        {
            if (_animator != null && _enemy != null && _enemy.IsAlive)
            {
                TrySetTrigger(HitHash);
            }
        }
    }
}
