// Implements: design/game-brief.md MVP 1 (Dash on Space, WASD direction or current facing, i-frames, no auto-aim), story-001.

using System;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MicroArena.Gameplay.Player
{
    /// <summary>
    /// Scene adapter for <see cref="DashModel"/>. Moves Kaelen along a fixed direction (WASD, else the WASD facing;
    /// never toward an enemy) and passes through enemies because it moves the transform and uses no collision.
    /// </summary>
    public sealed class Dash : MonoBehaviour
    {
        private const string ActionMapName = "Player";
        private const string DashActionName = "Dash";

        [SerializeField] private PlayerConfig _config;
        [SerializeField] private InputActionAsset _actions;
        [SerializeField] private PlayerController _player;
        [SerializeField] private Health _health;

        private DashModel _model;
        private InputAction _dashAction;
        private Vector3 _direction;
        private float _previousProgress;

        /// <summary>Raised when the charge count changes: (current, max).</summary>
        public event Action<int, int> OnChargesChanged;
        /// <summary>Raised when a dash starts: (Kaelen's position before moving). Story 004 decoy and meteor.</summary>
        public event Action<Vector3> OnDashStarted;

        /// <summary>Stored charges.</summary>
        public int Charges => _model.Charges;
        /// <summary>Maximum charges.</summary>
        public int MaxCharges => _model.MaxCharges;
        /// <summary>Progress (0..1) of the next charge.</summary>
        public float RechargeProgress => _model.RechargeProgress;
        /// <summary>True while travelling.</summary>
        public bool IsDashing => _model.State == DashState.Dashing;

        /// <summary>Injects dependencies when building the object at runtime. Call before the object is activated.</summary>
        public void Configure(PlayerConfig config, InputActionAsset actions, PlayerController player, Health health)
        {
            _config = config;
            _actions = actions;
            _player = player;
            _health = health;
        }

        /// <summary>Restores full charges and cancels any dash.</summary>
        public void ResetForNewRun()
        {
            _model.Reset();
            _player.SetMovementLocked(false);
        }

        private void Awake()
        {
            if (_config == null) _config = ScriptableObject.CreateInstance<PlayerConfig>();
            if (_player == null) _player = GetComponent<PlayerController>();
            if (_health == null) _health = GetComponent<Health>();
            _model = new DashModel(_config);
            _model.OnChargesChanged += (current, max) => OnChargesChanged?.Invoke(current, max);
            if (_actions == null) _actions = InputSystem.actions;
            if (_actions != null)
            {
                var map = _actions.FindActionMap(ActionMapName, false);
                _dashAction = map?.FindAction(DashActionName, false);
            }
        }

        private void OnEnable()
        {
            _dashAction?.Enable();
        }

        private void OnDisable()
        {
            _dashAction?.Disable();
            if (_model != null && _model.State == DashState.Dashing)
            {
                _model.Reset();
                _player?.SetMovementLocked(false);
            }
        }

        private void Update()
        {
            // No dash while a pause owner (card pick) is held: it would place decoys or meteors behind the screen.
            bool dashPressed = (_dashAction != null && _dashAction.WasPressedThisFrame()) ||
                               (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame);
            if ((_health == null || _health.IsAlive) && !GamePause.IsPaused && dashPressed && _model.TryStart())
            {
                if (_player != null)
                {
                    _player.RefreshMoveDirection();
                }

                if (_player != null && _player.MoveDirection.sqrMagnitude > 0.01f)
                {
                    _direction = _player.MoveDirection.normalized;
                }
                else
                {
                    Vector3 fwd = transform.forward;
                    fwd.y = 0f;
                    _direction = fwd.sqrMagnitude > 0.01f ? fwd.normalized : (_player != null ? _player.FacingDirection : Vector3.forward);
                }

                _previousProgress = 0f;
                _health?.GrantInvulnerability(_config.DashInvulnerability);
                _player?.SetMovementLocked(true);
                _player?.SetFacing(_direction);
                transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
                OnDashStarted?.Invoke(transform.position);
            }

            bool wasDashing = IsDashing;
            _model.Tick(Time.deltaTime);

            if (wasDashing)
            {
                transform.position += _direction * (_config.DashDistance * (_model.Progress - _previousProgress));
                _previousProgress = _model.Progress;
                transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
                if (!IsDashing)
                {
                    _player?.SetMovementLocked(false);
                    _player?.SetFacing(_direction);
                }
            }
        }
    }
}
