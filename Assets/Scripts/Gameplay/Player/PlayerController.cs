// Implements: design/game-brief.md MVP 1 (WASD movement + facing, no mouse aiming), story-001.

using MicroArena.Gameplay.Cards;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MicroArena.Gameplay.Player
{
    /// <summary>
    /// Kaelen's movement and facing on the XZ ground plane. WASD moves and sets facing. While swinging,
    /// <see cref="AutoAttack"/> overrides the visual facing toward its target; afterwards facing returns to the
    /// WASD facing. Also the root of the "new run" reset.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class PlayerController : MonoBehaviour
    {
        private const string ActionMapName = "Player";
        private const string MoveActionName = "Move";

        [SerializeField] private PlayerConfig _config;
        [SerializeField] private InputActionAsset _actions;
        [SerializeField] private Health _health;
        [SerializeField] private Dash _dash;
        [SerializeField] private AutoAttack _autoAttack;

        private InputAction _move;
        private Vector3 _facing = Vector3.forward;
        private bool _hasAimOverride;
        private Vector3 _aimOverride;
        private bool _movementLocked;
        private ModifierStack _modifiers;

        /// <summary>Direction faced from the last WASD input (ground plane, normalized). Dash uses this when standing still.</summary>
        public Vector3 FacingDirection => _facing;
        /// <summary>Current WASD direction (zero when no key is held), normalized to at most length 1.</summary>
        public Vector3 MoveDirection { get; private set; }
        /// <summary>True while movement is locked (e.g. while dashing).</summary>
        public bool IsMovementLocked => _movementLocked;

        /// <summary>Updates the facing direction (used when a dash aligns Kaelen's facing).</summary>
        public void SetFacing(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
            {
                _facing = direction.normalized;
            }
        }

        /// <summary>Injects dependencies when building the object at runtime. Call before the object is activated.</summary>
        public void Configure(PlayerConfig config, InputActionAsset actions, Health health, Dash dash, AutoAttack autoAttack)
        {
            _config = config;
            _actions = actions;
            _health = health;
            _dash = dash;
            _autoAttack = autoAttack;
        }

        /// <summary>Makes the visual face <paramref name="direction"/> until <see cref="ClearAimOverride"/> (used while swinging).</summary>
        public void SetAimOverride(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 0f)
            {
                _hasAimOverride = true;
                _aimOverride = direction.normalized;
            }
        }

        /// <summary>Returns the visual facing to the WASD facing.</summary>
        public void ClearAimOverride()
        {
            _hasAimOverride = false;
        }

        /// <summary>Blocks or allows WASD movement (the dash locks it while travelling).</summary>
        public void SetMovementLocked(bool locked)
        {
            _movementLocked = locked;
        }

        /// <summary>Sets the run's card modifiers (story 004): walking speed only, never the dash. Null = no modifiers.</summary>
        public void SetModifiers(ModifierStack modifiers)
        {
            _modifiers = modifiers;
        }

        /// <summary>Restores HP, revive, dash charges and the combo for a new run.</summary>
        public void ResetForNewRun()
        {
            _health.ResetForNewRun();
            _dash.ResetForNewRun();
            _autoAttack.ResetForNewRun();
            GetComponent<MicroArena.Gameplay.Visuals.PlayerAnimator>()?.ResetForNewRun();
        }

        private void Awake()
        {
            if (_config == null)
            {
                _config = ScriptableObject.CreateInstance<PlayerConfig>();
            }
            if (_health == null)
            {
                _health = GetComponent<Health>();
            }
            if (_dash == null)
            {
                _dash = GetComponent<Dash>();
            }
            if (_autoAttack == null)
            {
                _autoAttack = GetComponent<AutoAttack>();
            }
            if (_actions == null)
            {
                _actions = InputSystem.actions;
            }
            if (_actions != null)
            {
                var map = _actions.FindActionMap(ActionMapName, false);
                if (map != null)
                {
                    _move = map.FindAction(MoveActionName, false);
                }
            }
        }

        private void OnEnable()
        {
            _move?.Enable();
        }

        private void OnDisable()
        {
            _move?.Disable();
        }

        /// <summary>Reads the latest movement input (InputSystem action with keyboard fallback) and updates <see cref="MoveDirection"/>.</summary>
        public Vector3 RefreshMoveDirection()
        {
            if (GamePause.IsPaused || (_health != null && !_health.IsAlive))
            {
                MoveDirection = Vector3.zero;
                return MoveDirection;
            }

            Vector2 input = Vector2.zero;
            if (_move != null && _move.enabled)
            {
                try { input = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f); } catch {}
            }
            if (input.sqrMagnitude < 0.01f)
            {
                input = Vector2.zero;
            }
            if (input.sqrMagnitude == 0f && Keyboard.current != null)
            {
                float x = 0f;
                float y = 0f;
                if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) y += 1f;
                if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) y -= 1f;
                if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) x -= 1f;
                if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) x += 1f;
                input = Vector2.ClampMagnitude(new Vector2(x, y), 1f);
            }
            MoveDirection = new Vector3(input.x, 0f, input.y);
            return MoveDirection;
        }

        private void Update()
        {
            RefreshMoveDirection();
            if (MoveDirection.sqrMagnitude > 0f)
            {
                if (!_movementLocked)
                {
                    _facing = MoveDirection.normalized;
                    float speed = (_config != null ? _config.MoveSpeed : 7f) * (_modifiers != null ? _modifiers.MoveSpeedMultiplier : 1f);
                    transform.position += MoveDirection * (speed * Time.deltaTime);
                }
            }
        }

        private void LateUpdate()
        {
            if (_movementLocked) return;

            Vector3 look = _hasAimOverride ? _aimOverride : _facing;
            if (look.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(look, Vector3.up);
            }
        }
    }
}
