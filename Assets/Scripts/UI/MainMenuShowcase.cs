using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

namespace MicroArena.UI
{
    /// <summary>
    /// Drives the 3D Kaelen character showcase on the right side of the Main Menu:
    /// anchors hips to the pedestal center, performs random asset animations periodically or on click,
    /// supports horizontal mouse-drag turntable rotation, and pulses pedestal aura rings.
    /// </summary>
    public sealed class MainMenuShowcase : MonoBehaviour
    {
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int SoulBurstHash = Animator.StringToHash("SoulBurst");
        private static readonly int DashHash = Animator.StringToHash("Dash");

        [SerializeField] private Animator _animator;
        [SerializeField] private Transform _turntable;
        [SerializeField] private Transform _orbitGroup;
        [SerializeField] private Transform _pulseRing;
        [SerializeField] private float _baseYaw = 160f;
        [SerializeField] private float _minActionInterval = 4.5f;
        [SerializeField] private float _maxActionInterval = 8.0f;

        private Transform _hips;
        private float _yaw;
        private float _actionTimer;
        private float _burstPulseTimer;
        private float _pointerDownX;
        private float _pointerDownTime;
        private bool _dragging;
        private int _lastTriggerIndex = -1;
        private Vector3 _pulseRingBaseScale = Vector3.one;

        public void Configure(Animator animator, Transform turntable, Transform orbitGroup, Transform pulseRing, float baseYaw = 160f)
        {
            _animator = animator;
            _turntable = turntable;
            _orbitGroup = orbitGroup;
            _pulseRing = pulseRing;
            _baseYaw = baseYaw;
            _yaw = baseYaw;
            if (_turntable != null)
            {
                _turntable.localRotation = Quaternion.Euler(0f, _yaw, 0f);
            }
            if (_pulseRing != null)
            {
                _pulseRingBaseScale = _pulseRing.localScale;
            }
            CacheHips();
        }

        private void Awake()
        {
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
            if (_turntable == null) _turntable = transform;
            _yaw = _baseYaw;
            _turntable.localRotation = Quaternion.Euler(0f, _yaw, 0f);
            if (_pulseRing != null) _pulseRingBaseScale = _pulseRing.localScale;
            CacheHips();
            _actionTimer = 2.6f; // trigger first showcase move shortly after opening menu
        }

        private void CacheHips()
        {
            if (_animator == null) return;
            _hips = FindChildRecursive(_animator.transform, "mixamorig:Hips");
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform hit = FindChildRecursive(root.GetChild(i), targetName);
                if (hit != null) return hit;
            }
            return null;
        }

        private void Update()
        {
            HandlePointerInteraction();
            TickShowcaseAnimations();
            TickPedestalVisuals();
        }

        private void LateUpdate()
        {
            if (_hips != null)
            {
                Vector3 localPos = _hips.localPosition;
                if (Mathf.Abs(localPos.x) > 0.001f || Mathf.Abs(localPos.z) > 0.001f)
                {
                    _hips.localPosition = new Vector3(0f, localPos.y, 0f);
                }
            }
        }

        private void HandlePointerInteraction()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || _turntable == null) return;

            Vector2 pos = mouse.position.ReadValue();
            bool overRightHalf = pos.x >= Screen.width * 0.42f;
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            if (mouse.leftButton.wasPressedThisFrame && overRightHalf && !overUi)
            {
                _dragging = true;
                _pointerDownX = pos.x;
                _pointerDownTime = Time.unscaledTime;
            }

            if (_dragging)
            {
                if (mouse.leftButton.isPressed)
                {
                    float deltaX = mouse.delta.ReadValue().x;
                    _yaw -= deltaX * 0.45f;
                    _turntable.localRotation = Quaternion.Euler(0f, _yaw, 0f);
                }
                else
                {
                    _dragging = false;
                    float dragDist = Mathf.Abs(pos.x - _pointerDownX);
                    float elapsed = Time.unscaledTime - _pointerDownTime;
                    // Quick tap/click on character triggers a random animation showcase
                    if (dragDist < 10f && elapsed < 0.35f)
                    {
                        TriggerRandomAction();
                        _actionTimer = Random.Range(_minActionInterval, _maxActionInterval);
                    }
                }
            }
            else
            {
                // Subtle alive idle sway around the current facing angle
                float sway = Mathf.Sin(Time.unscaledTime * 0.7f) * 4.5f;
                _turntable.localRotation = Quaternion.Euler(0f, _yaw + sway, 0f);
            }
        }

        private void TickShowcaseAnimations()
        {
            if (_animator == null) return;

            _actionTimer -= Time.unscaledDeltaTime;
            if (_actionTimer <= 0f)
            {
                TriggerRandomAction();
                _actionTimer = Random.Range(_minActionInterval, _maxActionInterval);
            }
        }

        public void TriggerRandomAction()
        {
            if (_animator == null) return;

            // Choose between Attack (Combo), SoulBurst, and Dash so it matches existing Player.controller states safely
            int choice = Random.Range(0, 3);
            if (choice == _lastTriggerIndex)
            {
                choice = (choice + 1) % 3;
            }
            _lastTriggerIndex = choice;

            _animator.ResetTrigger(AttackHash);
            _animator.ResetTrigger(SoulBurstHash);
            _animator.ResetTrigger(DashHash);

            switch (choice)
            {
                case 0:
                    _animator.SetTrigger(AttackHash);
                    break;
                case 1:
                    _animator.SetTrigger(SoulBurstHash);
                    _burstPulseTimer = 1.1f;
                    break;
                default:
                    _animator.SetTrigger(DashHash);
                    break;
            }
        }

        private void TickPedestalVisuals()
        {
            if (_orbitGroup != null)
            {
                _orbitGroup.Rotate(0f, 18f * Time.unscaledDeltaTime, 0f, Space.Self);
            }

            if (_pulseRing != null)
            {
                float s = 1f + 0.025f * Mathf.Sin(Time.unscaledTime * 2.4f);
                if (_burstPulseTimer > 0f)
                {
                    _burstPulseTimer -= Time.unscaledDeltaTime;
                    s += 0.08f * Mathf.Sin((1.1f - _burstPulseTimer) * Mathf.PI / 1.1f);
                }
                _pulseRing.localScale = new Vector3(_pulseRingBaseScale.x * s, _pulseRingBaseScale.y, _pulseRingBaseScale.z * s);
            }
        }
    }
}
