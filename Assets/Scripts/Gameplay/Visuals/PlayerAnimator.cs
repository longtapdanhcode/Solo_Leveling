using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Player;
using UnityEngine;

namespace MicroArena.Gameplay.Visuals
{
    /// <summary>
    /// Bridges Kaelen's gameplay events and input state to the Animator.
    /// </summary>
    public sealed class PlayerAnimator : MonoBehaviour
    {
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int DashHash = Animator.StringToHash("Dash");
        private static readonly int SoulBurstHash = Animator.StringToHash("SoulBurst");
        private static readonly int DieHash = Animator.StringToHash("Die");
        private static readonly int ReviveHash = Animator.StringToHash("Revive");

        [SerializeField] private Animator _animator;
        [SerializeField] private PlayerController _controller;
        [SerializeField] private AutoAttack _autoAttack;
        [SerializeField] private Dash _dash;
        [SerializeField] private SoulBurst _soulBurst;
        [SerializeField] private Health _health;

        private Transform _hips;

        public void Configure(Animator animator, PlayerController controller, AutoAttack autoAttack, Dash dash, SoulBurst soulBurst, Health health)
        {
            _animator = animator;
            _controller = controller;
            _autoAttack = autoAttack;
            _dash = dash;
            _soulBurst = soulBurst;
            _health = health;
        }

        private void Awake()
        {
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
            if (_controller == null) _controller = GetComponent<PlayerController>();
            if (_autoAttack == null) _autoAttack = GetComponent<AutoAttack>();
            if (_dash == null) _dash = GetComponent<Dash>();
            if (_soulBurst == null) _soulBurst = GetComponent<SoulBurst>();
            if (_health == null) _health = GetComponent<Health>();
            CacheHips();
        }

        private void CacheHips()
        {
            if (_animator == null) return;
            _hips = FindChildRecursive(_animator.transform, "mixamorig:Hips");
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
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
            if (_autoAttack != null) _autoAttack.OnSwingStarted += HandleSwingStarted;
            if (_dash != null) _dash.OnDashStarted += HandleDashStarted;
            if (_soulBurst != null) _soulBurst.OnBurst += HandleBurst;
            if (_health != null)
            {
                _health.OnRevived += HandleRevived;
                _health.OnRunEnded += HandleDeath;
            }
        }

        private void OnDisable()
        {
            if (_autoAttack != null) _autoAttack.OnSwingStarted -= HandleSwingStarted;
            if (_dash != null) _dash.OnDashStarted -= HandleDashStarted;
            if (_soulBurst != null) _soulBurst.OnBurst -= HandleBurst;
            if (_health != null)
            {
                _health.OnRevived -= HandleRevived;
                _health.OnRunEnded -= HandleDeath;
            }
        }

        private void Update()
        {
            if (_animator == null) return;
            if (_health != null && !_health.IsAlive) return;

            float speed = _controller != null ? _controller.MoveDirection.magnitude : 0f;
            _animator.SetFloat(SpeedHash, speed);
        }

        private void LateUpdate()
        {
            // Keep Hips horizontal offset anchored to the character root while alive so non-in-place
            // animations (Run, Dash, SoulBurst) never slide the visible mesh off to the side.
            if (_hips != null && (_health == null || _health.IsAlive))
            {
                Vector3 localPos = _hips.localPosition;
                if (Mathf.Abs(localPos.x) > 0.001f || Mathf.Abs(localPos.z) > 0.001f)
                {
                    _hips.localPosition = new Vector3(0f, localPos.y, 0f);
                }
            }
        }

        public void ResetForNewRun()
        {
            if (_animator != null)
            {
                if (_hips == null) CacheHips();
                _animator.Rebind();
                _animator.Update(0f);
            }
        }

        private void HandleSwingStarted(int step)
        {
            if (_animator != null && (_health == null || _health.IsAlive))
            {
                _animator.SetTrigger(AttackHash);
            }
        }

        private void HandleDashStarted(Vector3 start)
        {
            if (_animator != null && (_health == null || _health.IsAlive))
            {
                _animator.SetTrigger(DashHash);
            }
        }

        private void HandleBurst(int hits)
        {
            if (_animator != null && (_health == null || _health.IsAlive))
            {
                _animator.SetTrigger(SoulBurstHash);
            }
        }

        private void HandleDeath()
        {
            if (_animator != null)
            {
                _animator.SetTrigger(DieHash);
            }
        }

        private void HandleRevived()
        {
            if (_animator != null)
            {
                _animator.SetTrigger(ReviveHash);
            }
        }
    }
}
