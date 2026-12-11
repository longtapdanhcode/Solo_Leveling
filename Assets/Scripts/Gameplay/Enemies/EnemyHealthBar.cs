using MicroArena.Gameplay.Bosses;
using UnityEngine;
using UnityEngine.UI;

namespace MicroArena.Gameplay.Enemies
{
    /// <summary>
    /// Overhead billboarded health bar for enemies.
    /// Initially full green, reveals red damage fill when hurt, and disappears upon death.
    /// </summary>
    [RequireComponent(typeof(EnemyBase))]
    public sealed class EnemyHealthBar : MonoBehaviour
    {
        private EnemyBase _enemy;
        private GameObject _canvasObject;
        private Canvas _canvas;
        private RectTransform _greenFill;
        private Camera _mainCamera;
        private float _heightOffset = 2.0f;

        private void Awake()
        {
            _enemy = GetComponent<EnemyBase>();
            BuildHealthBar();
        }

        private void OnEnable()
        {
            if (_enemy != null)
            {
                _enemy.OnHealthChanged += HandleHealthChanged;
                _enemy.OnDied += HandleDied;
            }
        }

        private void OnDisable()
        {
            if (_enemy != null)
            {
                _enemy.OnHealthChanged -= HandleHealthChanged;
                _enemy.OnDied -= HandleDied;
            }
        }

        private void Start()
        {
            _mainCamera = Camera.main;
            UpdateHeightOffset();
            if (_enemy != null)
            {
                HandleHealthChanged(_enemy.CurrentHealth, _enemy.MaxHealth);
            }
        }

        private void UpdateHeightOffset()
        {
            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                float topY = col.bounds.max.y - transform.position.y;
                _heightOffset = Mathf.Max(1.3f, topY + 0.35f);
            }
            else
            {
                _heightOffset = (_enemy is BossBase) ? 2.8f : 2.0f;
            }
        }

        private void BuildHealthBar()
        {
            if (_canvasObject != null) return;

            float barWidth = (_enemy is BossBase) ? 140f : 100f;
            float barHeight = 14f;

            // 1. Root Canvas GameObject
            _canvasObject = new GameObject("OverheadHealthBar");
            _canvasObject.transform.SetParent(transform, false);
            _canvasObject.transform.localPosition = new Vector3(0f, _heightOffset, 0f);
            _canvasObject.transform.localScale = Vector3.one * 0.01f;

            _canvas = _canvasObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 30;

            var canvasRect = (RectTransform)_canvasObject.transform;
            canvasRect.sizeDelta = new Vector2(barWidth + 4f, barHeight + 4f);

            // 2. Dark Background / Border
            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.transform.SetParent(_canvasObject.transform, false);
            var borderRect = (RectTransform)borderGo.transform;
            borderRect.anchorMin = Vector2.zero;
            borderRect.anchorMax = Vector2.one;
            borderRect.offsetMin = Vector2.zero;
            borderRect.offsetMax = Vector2.zero;

            var borderImg = borderGo.AddComponent<Image>();
            borderImg.color = new Color(0.08f, 0.08f, 0.08f, 0.9f);
            borderImg.raycastTarget = false;

            // 3. Red Bar (Underlay representing lost health)
            var redGo = new GameObject("RedDamageFill", typeof(RectTransform));
            redGo.transform.SetParent(borderGo.transform, false);
            var redRect = (RectTransform)redGo.transform;
            redRect.anchorMin = Vector2.zero;
            redRect.anchorMax = Vector2.one;
            redRect.offsetMin = new Vector2(2f, 2f);
            redRect.offsetMax = new Vector2(-2f, -2f);

            var redImg = redGo.AddComponent<Image>();
            redImg.color = new Color(0.92f, 0.18f, 0.18f, 1f); // Bright Red
            redImg.raycastTarget = false;

            // 4. Green Bar (Foreground representing remaining health)
            var greenGo = new GameObject("GreenHealthFill", typeof(RectTransform));
            greenGo.transform.SetParent(redGo.transform, false);
            _greenFill = (RectTransform)greenGo.transform;
            _greenFill.anchorMin = Vector2.zero;
            _greenFill.anchorMax = Vector2.one;
            _greenFill.pivot = new Vector2(0f, 0.5f);
            _greenFill.offsetMin = Vector2.zero;
            _greenFill.offsetMax = Vector2.zero;

            var greenImg = greenGo.AddComponent<Image>();
            greenImg.color = new Color(0.2f, 0.85f, 0.25f, 1f); // Vibrant Green
            greenImg.raycastTarget = false;
        }

        private void LateUpdate()
        {
            if (_canvasObject == null || !_canvasObject.activeSelf) return;

            if (_enemy != null && !_enemy.IsAlive)
            {
                _canvasObject.SetActive(false);
                return;
            }

            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
                if (_mainCamera == null) return;
            }

            _canvasObject.transform.position = transform.position + Vector3.up * _heightOffset;
            _canvasObject.transform.rotation = _mainCamera.transform.rotation;
        }

        private void HandleHealthChanged(float current, float max)
        {
            if (current <= 0f)
            {
                if (_canvasObject != null)
                {
                    _canvasObject.SetActive(false);
                }
                return;
            }

            float fraction = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            if (_greenFill != null)
            {
                _greenFill.anchorMax = new Vector2(fraction, 1f);
            }
        }

        private void HandleDied(EnemyDied died)
        {
            if (_canvasObject != null)
            {
                _canvasObject.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (_canvasObject != null)
            {
                Destroy(_canvasObject);
            }
        }
    }
}
