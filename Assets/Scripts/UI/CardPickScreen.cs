// Implements: production/epics/micro-arena-survivor/story-004-upgrade-cards.md (card pick screen: name, description,
// rarity; pick with 1/2/3 or a click). Story 007: TextMeshPro with Be Vietnam Pro (Vietnamese diacritics), no legacy Text.

using System;
using System.Collections.Generic;
using MicroArena.Gameplay.Cards;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MicroArena.UI
{
    /// <summary>
    /// Runtime-built Solo-Leveling-inspired UGUI upgrade card selection screen.
    /// Pauses the game through <see cref="GamePause"/> while shown and animates on unscaled time
    /// so entrance reveals, hover scaling, and rarity glow pulses work smoothly at time scale 0.
    /// </summary>
    public sealed class CardPickScreen : MonoBehaviour, ICardPickView
    {
        [Header("Fonts (Be Vietnam Pro TMP font assets)")]
        [SerializeField] private TMP_FontAsset _font;
        [SerializeField] private TMP_FontAsset _boldFont;

        [Header("Layout (presentation only)")]
        [SerializeField] private Vector2 _referenceResolution = new Vector2(1920f, 1080f);
        [SerializeField] private Vector2 _cardSize = new Vector2(440f, 560f);
        [SerializeField, Min(0f)] private float _cardSpacing = 60f;
        [SerializeField] private int _sortingOrder = 100;
        [SerializeField] private string _title = "CHỌN MỘT THẺ NÂNG CẤP";
        [SerializeField] private Color _dimColor = new Color(0f, 0f, 0f, 0.7f);
        [SerializeField] private Color _cardColor = new Color(0.12f, 0.12f, 0.16f, 0.97f);
        [SerializeField] private Color _textColor = new Color(0.95f, 0.95f, 0.95f);

        [Header("Rarity labels and colors")]
        [SerializeField] private string _commonLabel = "THƯỜNG";
        [SerializeField] private string _rareLabel = "HIẾM";
        [SerializeField] private string _legendaryLabel = "HUYỀN THOẠI";
        [SerializeField] private Color _commonColor = new Color(0.8f, 0.8f, 0.8f);
        [SerializeField] private Color _rareColor = new Color(0.3f, 0.6f, 1f);
        [SerializeField] private Color _legendaryColor = new Color(1f, 0.7f, 0.15f);

        private static readonly Key[] PickKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5 };
        private static readonly Key[] PickPadKeys = { Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5 };
        private static readonly Color SystemCyan = new Color(0.32f, 0.84f, 1f);

        private sealed class CardSlot
        {
            public GameObject SlotObject;
            public RectTransform VisualRect;
            public CanvasGroup CanvasGroup;
            public Image OuterGlow;
            public Image TopGradient;
            public Image Border;
            public Image MedallionRing;
            public Image MedallionGlow;
            public RectTransform IconRect;
            public Image ActionPillBg;
            public TextMeshProUGUI ActionPillText;
            public Color RarityColor;
            public bool IsLegendary;
            public float FocusBlend;
        }

        private sealed class CardPointerRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            private CardPickScreen _owner;
            private int _index;

            public void Bind(CardPickScreen owner, int index)
            {
                _owner = owner;
                _index = index;
            }

            public void OnPointerEnter(PointerEventData eventData)
            {
                _owner?.SetHovered(_index, true);
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                _owner?.SetHovered(_index, false);
            }
        }

        private GameObject _root;
        private Image _dimImage;
        private CanvasGroup _headerGroup;
        private CanvasGroup _hintGroup;
        private RectTransform _row;
        private CardArtAssets _art;
        private CardController _cardController;

        private readonly List<CardSlot> _cards = new List<CardSlot>();
        private Action<int> _onPicked;
        private int _shownFrame = -1;
        private int _count;
        private int _hoveredIndex = -1;
        private int _focusedIndex = -1;
        private float _showElapsed;

        /// <inheritdoc />
        public bool IsShown { get; private set; }

        /// <summary>Sets the TextMeshPro font assets when building the scene. Call before the screen is first shown.</summary>
        public void Configure(TMP_FontAsset font, TMP_FontAsset boldFont)
        {
            _font = font;
            _boldFont = boldFont;
        }

        /// <inheritdoc />
        public void Show(IReadOnlyList<CardConfig> cards, Action<int> onPicked)
        {
            EnsureBuilt();
            UiKit.EnsureEventSystem();
            if (_cardController == null)
            {
                _cardController = GetComponent<CardController>();
            }

            ClearCards();
            _count = cards.Count;
            for (int i = 0; i < cards.Count; i++)
            {
                _cards.Add(BuildCard(cards[i], i));
            }

            _onPicked = onPicked;
            _shownFrame = Time.frameCount;
            _showElapsed = 0f;
            _hoveredIndex = -1;
            _focusedIndex = _cards.Count > 0 ? 0 : -1;

            _root.SetActive(true);
            IsShown = true;
            GamePause.Acquire(this);

            if (EventSystem.current != null && _cards.Count > 0)
            {
                EventSystem.current.SetSelectedGameObject(_cards[0].VisualRect.gameObject);
            }
            UpdateVisuals(0f);
        }

        /// <inheritdoc />
        public void Hide()
        {
            _onPicked = null;
            IsShown = false;
            _hoveredIndex = -1;
            _focusedIndex = -1;
            if (_root != null)
            {
                _root.SetActive(false);
            }
            GamePause.Release(this);
        }

        private void OnDisable()
        {
            Hide();
        }

        private void OnDestroy()
        {
            _art?.Dispose();
            _art = null;
        }

        private void Update()
        {
            if (!IsShown)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _showElapsed += dt;
            UpdateVisuals(dt);

            if (Time.frameCount == _shownFrame)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            int limit = Mathf.Min(_count, PickKeys.Length);
            for (int i = 0; i < limit; i++)
            {
                if (keyboard[PickKeys[i]].wasPressedThisFrame || keyboard[PickPadKeys[i]].wasPressedThisFrame)
                {
                    Pick(i);
                    return;
                }
            }

            if (_count > 0)
            {
                if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame)
                {
                    MoveFocus(1);
                }
                else if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame)
                {
                    MoveFocus(-1);
                }
                else if ((keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) && _focusedIndex >= 0 && _focusedIndex < _count)
                {
                    Pick(_focusedIndex);
                }
            }
        }

        private void MoveFocus(int delta)
        {
            if (_count <= 0) return;
            int current = _hoveredIndex >= 0 ? _hoveredIndex : Mathf.Max(0, _focusedIndex);
            _focusedIndex = (current + delta + _count) % _count;
            _hoveredIndex = -1;
            if (EventSystem.current != null && _focusedIndex < _cards.Count)
            {
                EventSystem.current.SetSelectedGameObject(_cards[_focusedIndex].VisualRect.gameObject);
            }
        }

        private void SetHovered(int index, bool entered)
        {
            if (entered)
            {
                _hoveredIndex = index;
                _focusedIndex = index;
                if (EventSystem.current != null && index >= 0 && index < _cards.Count)
                {
                    EventSystem.current.SetSelectedGameObject(_cards[index].VisualRect.gameObject);
                }
            }
            else if (_hoveredIndex == index)
            {
                _hoveredIndex = -1;
            }
        }

        private void Pick(int index)
        {
            if (!IsShown || Time.frameCount == _shownFrame)
            {
                return;
            }
            Action<int> callback = _onPicked;
            _onPicked = null; // one pick per show, even if a key and a click land in the same frame
            callback?.Invoke(index);
        }

        private void UpdateVisuals(float dt)
        {
            // Dim backdrop fade-in
            float bgAlpha = Mathf.Clamp01(_showElapsed / 0.18f);
            if (_dimImage != null)
            {
                Color targetDim = new Color(
                    Mathf.Lerp(_dimColor.r, 0.02f, 0.5f),
                    Mathf.Lerp(_dimColor.g, 0.04f, 0.5f),
                    Mathf.Lerp(_dimColor.b, 0.09f, 0.5f),
                    Mathf.Max(_dimColor.a, 0.84f) * bgAlpha);
                _dimImage.color = targetDim;
            }

            if (_headerGroup != null)
            {
                _headerGroup.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_showElapsed / 0.22f));
            }
            if (_hintGroup != null)
            {
                _hintGroup.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_showElapsed - 0.14f) / 0.22f));
            }

            int activeIndex = _hoveredIndex >= 0 ? _hoveredIndex : _focusedIndex;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.6f);

            for (int i = 0; i < _cards.Count; i++)
            {
                CardSlot slot = _cards[i];
                float revealT = Mathf.Clamp01((_showElapsed - i * 0.055f) / 0.22f);
                float eased = 1f - Mathf.Pow(1f - revealT, 3f);

                bool isFocused = i == activeIndex;
                float targetBlend = isFocused ? 1f : 0f;
                slot.FocusBlend = dt <= 0f ? targetBlend : Mathf.MoveTowards(slot.FocusBlend, targetBlend, dt * 9f);

                float baseScale = Mathf.Lerp(0.86f, 1.0f, eased);
                float hoverScale = Mathf.Lerp(1.0f, 1.065f, slot.FocusBlend);
                slot.VisualRect.localScale = Vector3.one * (baseScale * hoverScale);

                float enterOffsetY = Mathf.Lerp(-38f, 0f, eased);
                float hoverLiftY = Mathf.Lerp(0f, 12f, slot.FocusBlend);
                slot.VisualRect.anchoredPosition = new Vector2(0f, enterOffsetY + hoverLiftY);

                slot.CanvasGroup.alpha = eased;

                // Outer glow & tint animations
                float idleGlow = slot.IsLegendary ? (0.42f + 0.18f * pulse) : 0.22f;
                float glowAlpha = Mathf.Lerp(idleGlow, 0.88f + 0.10f * pulse, slot.FocusBlend);
                slot.OuterGlow.color = WithAlpha(slot.RarityColor, glowAlpha);

                slot.TopGradient.color = WithAlpha(slot.RarityColor, Mathf.Lerp(0.18f, 0.34f, slot.FocusBlend));
                slot.Border.color = Color.Lerp(WithAlpha(slot.RarityColor, 0.85f), Color.Lerp(slot.RarityColor, Color.white, 0.35f), slot.FocusBlend);
                slot.MedallionGlow.color = WithAlpha(slot.RarityColor, Mathf.Lerp(0.28f, 0.55f + 0.12f * pulse, slot.FocusBlend));
                slot.MedallionRing.color = Color.Lerp(WithAlpha(slot.RarityColor, 0.75f), Color.white, slot.FocusBlend * 0.4f);
                slot.IconRect.localScale = Vector3.one * Mathf.Lerp(1.0f, 1.08f, slot.FocusBlend);

                // Bottom button pill lights up when focused
                slot.ActionPillBg.color = Color.Lerp(new Color(0.08f, 0.10f, 0.16f, 0.95f), slot.RarityColor, slot.FocusBlend);
                slot.ActionPillText.color = Color.Lerp(slot.RarityColor, new Color(0.06f, 0.08f, 0.12f, 1f), slot.FocusBlend);
            }
        }

        private void EnsureBuilt()
        {
            if (_root != null)
            {
                return;
            }

            _art = new CardArtAssets();
            _root = UiKit.CreateCanvas("CardPickCanvas", transform, _sortingOrder, _referenceResolution, true);

            // 1. Dark atmospheric dim
            RectTransform dim = UiKit.CreateRect("Dim", _root.transform);
            UiKit.Stretch(dim);
            _dimImage = dim.gameObject.AddComponent<Image>();
            _dimImage.color = _dimColor;

            // 2. Solo Leveling "SYSTEM" Header
            RectTransform header = UiKit.CreateRect("Header", _root.transform);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.anchoredPosition = new Vector2(0f, -44f);
            header.sizeDelta = new Vector2(0f, 165f);
            _headerGroup = header.gameObject.AddComponent<CanvasGroup>();

            TextMeshProUGUI sysTag = UiKit.CreateText("SystemTag", header, "◆ THÔNG BÁO HỆ THỐNG ◆", _boldFont, 22f, SystemCyan, TextAlignmentOptions.Center);
            sysTag.characterSpacing = 6f;
            PlaceAnchoredTop(sysTag.rectTransform, 0f, 32f, 0f);

            TextMeshProUGUI title = UiKit.CreateText("Title", header, _title, _boldFont, 50f, _textColor, TextAlignmentOptions.Center);
            title.characterSpacing = 2f;
            var titleShadow = title.gameObject.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0f, 0.55f, 1f, 0.45f);
            titleShadow.effectDistance = new Vector2(0f, -3f);
            PlaceAnchoredTop(title.rectTransform, 34f, 64f, 0f);

            RectTransform headerLine = UiKit.CreateRect("HeaderDivider", header);
            headerLine.anchorMin = new Vector2(0.5f, 1f);
            headerLine.anchorMax = new Vector2(0.5f, 1f);
            headerLine.pivot = new Vector2(0.5f, 1f);
            headerLine.anchoredPosition = new Vector2(0f, -104f);
            headerLine.sizeDelta = new Vector2(680f, 3f);
            UiKit.AddImage(headerLine, SystemCyan, _art.HorizontalCenterFade);

            TextMeshProUGUI subtitle = UiKit.CreateText("Subtitle", header, "Lựa chọn một kỹ năng để gia tăng sức mạnh Thợ Săn", _font, 22f, new Color(0.68f, 0.76f, 0.88f), TextAlignmentOptions.Center);
            PlaceAnchoredTop(subtitle.rectTransform, 116f, 36f, 0f);

            // 3. Cards Row (fixed layout container; inner CardVisual animates cleanly)
            _row = UiKit.CreateRect("Cards", _root.transform);
            _row.anchorMin = new Vector2(0f, 0.5f);
            _row.anchorMax = new Vector2(1f, 0.5f);
            _row.anchoredPosition = new Vector2(0f, -26f);
            _row.sizeDelta = new Vector2(0f, _cardSize.y);
            var layout = _row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = _cardSpacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            // 4. Footer Key Hints
            RectTransform footer = UiKit.CreateRect("FooterHint", _root.transform);
            footer.anchorMin = new Vector2(0.5f, 0f);
            footer.anchorMax = new Vector2(0.5f, 0f);
            footer.pivot = new Vector2(0.5f, 0f);
            footer.anchoredPosition = new Vector2(0f, 34f);
            footer.sizeDelta = new Vector2(760f, 44f);
            _hintGroup = footer.gameObject.AddComponent<CanvasGroup>();
            Image hintBg = UiKit.AddImage(footer, new Color(0.05f, 0.08f, 0.14f, 0.72f), _art.PillRounded);
            hintBg.type = Image.Type.Sliced;

            RectTransform hintBorderRect = UiKit.CreateRect("HintBorder", footer);
            UiKit.Stretch(hintBorderRect);
            Image hintBorder = UiKit.AddImage(hintBorderRect, new Color(0.32f, 0.84f, 1f, 0.28f), _art.PillBorder);
            hintBorder.type = Image.Type.Sliced;

            TextMeshProUGUI hintText = UiKit.CreateText("HintText", footer,
                "Nhấp chuột  |  Phím [1] [2] [3]  |  Mũi tên + Enter để chọn",
                _font, 20f, new Color(0.75f, 0.82f, 0.92f), TextAlignmentOptions.Center);
            UiKit.Stretch(hintText.rectTransform);

            _root.SetActive(false);
        }

        private CardSlot BuildCard(CardConfig card, int index)
        {
            Color rarityColor = RarityColor(card.Rarity);
            Color baseDark = Color.Lerp(_cardColor, new Color(0.06f, 0.08f, 0.13f, 0.98f), 0.7f);

            // Fixed-size outer slot managed by HorizontalLayoutGroup
            RectTransform slotRect = UiKit.CreateRect($"Card{index + 1}", _row);
            slotRect.sizeDelta = _cardSize;

            // Animated visual container inside the slot
            RectTransform visualRect = UiKit.CreateRect("Visual", slotRect);
            UiKit.Stretch(visualRect);
            var canvasGroup = visualRect.gameObject.AddComponent<CanvasGroup>();

            // Soft outer aura glow
            RectTransform glowRect = UiKit.CreateRect("OuterGlow", visualRect);
            glowRect.anchorMin = Vector2.zero;
            glowRect.anchorMax = Vector2.one;
            glowRect.offsetMin = new Vector2(-18f, -18f);
            glowRect.offsetMax = new Vector2(18f, 18f);
            Image outerGlow = UiKit.AddImage(glowRect, WithAlpha(rarityColor, 0.35f), _art.SoftGlow);
            outerGlow.type = Image.Type.Sliced;

            // Main rounded card body (button raycast target)
            Image bodyImg = visualRect.gameObject.AddComponent<Image>();
            bodyImg.sprite = _art.PanelRounded;
            bodyImg.type = Image.Type.Sliced;
            bodyImg.color = baseDark;

            var button = visualRect.gameObject.AddComponent<Button>();
            button.targetGraphic = bodyImg;
            button.transition = Selectable.Transition.None;
            int captured = index;
            button.onClick.AddListener(() => Pick(captured));
            visualRect.gameObject.AddComponent<CardPointerRelay>().Bind(this, index);

            // Top rarity gradient tint inside card
            RectTransform gradRect = UiKit.CreateRect("TopTint", visualRect);
            gradRect.anchorMin = new Vector2(0f, 0.38f);
            gradRect.anchorMax = Vector2.one;
            gradRect.offsetMin = new Vector2(2f, 0f);
            gradRect.offsetMax = new Vector2(-2f, -2f);
            Image topGrad = UiKit.AddImage(gradRect, WithAlpha(rarityColor, 0.20f), _art.VerticalFade);

            // Rounded crisp border
            RectTransform borderRect = UiKit.CreateRect("Border", visualRect);
            UiKit.Stretch(borderRect);
            Image borderImg = UiKit.AddImage(borderRect, rarityColor, _art.BorderRounded);
            borderImg.type = Image.Type.Sliced;

            // Corner L-brackets for Solo Leveling System panel polish
            AddCornerBrackets(visualRect, rarityColor);

            // 1. Top Rarity Pill Badge
            RectTransform rarityPill = UiKit.CreateRect("RarityPill", visualRect);
            rarityPill.anchorMin = new Vector2(0.5f, 1f);
            rarityPill.anchorMax = new Vector2(0.5f, 1f);
            rarityPill.pivot = new Vector2(0.5f, 1f);
            rarityPill.anchoredPosition = new Vector2(0f, -20f);
            rarityPill.sizeDelta = new Vector2(215f, 34f);
            Image pillBg = UiKit.AddImage(rarityPill, Color.Lerp(baseDark, rarityColor, 0.16f), _art.PillRounded);
            pillBg.type = Image.Type.Sliced;

            RectTransform pillBorderRect = UiKit.CreateRect("Border", rarityPill);
            UiKit.Stretch(pillBorderRect);
            Image pillBorder = UiKit.AddImage(pillBorderRect, WithAlpha(rarityColor, 0.7f), _art.PillBorder);
            pillBorder.type = Image.Type.Sliced;

            TextMeshProUGUI rarityText = UiKit.CreateText("RarityText", rarityPill, RarityFormattedLabel(card.Rarity), _boldFont, 19f, rarityColor, TextAlignmentOptions.Center);
            rarityText.characterSpacing = 1.5f;
            UiKit.Stretch(rarityText.rectTransform);

            // Optional stack badge if card already owned in current run
            int owned = _cardController != null && _cardController.Modifiers != null ? _cardController.Modifiers.StackCount(card.Id) : 0;
            if (owned > 0)
            {
                RectTransform stackPill = UiKit.CreateRect("StackBadge", visualRect);
                stackPill.anchorMin = new Vector2(1f, 1f);
                stackPill.anchorMax = new Vector2(1f, 1f);
                stackPill.pivot = new Vector2(1f, 1f);
                stackPill.anchoredPosition = new Vector2(-16f, -22f);
                stackPill.sizeDelta = new Vector2(82f, 30f);
                Image stackBg = UiKit.AddImage(stackPill, new Color(0.10f, 0.16f, 0.24f, 0.95f), _art.PillRounded);
                stackBg.type = Image.Type.Sliced;
                TextMeshProUGUI stackTxt = UiKit.CreateText("Txt", stackPill, $"CẤP {owned + 1}", _boldFont, 16f, SystemCyan, TextAlignmentOptions.Center);
                UiKit.Stretch(stackTxt.rectTransform);
            }

            // 2. Center Emblem Medallion
            float medY = -128f;
            RectTransform medRoot = UiKit.CreateRect("Medallion", visualRect);
            medRoot.anchorMin = new Vector2(0.5f, 1f);
            medRoot.anchorMax = new Vector2(0.5f, 1f);
            medRoot.pivot = new Vector2(0.5f, 0.5f);
            medRoot.anchoredPosition = new Vector2(0f, medY);
            medRoot.sizeDelta = new Vector2(124f, 124f);

            RectTransform medGlowRect = UiKit.CreateRect("Glow", medRoot);
            medGlowRect.anchorMin = new Vector2(0.5f, 0.5f);
            medGlowRect.anchorMax = new Vector2(0.5f, 0.5f);
            medGlowRect.sizeDelta = new Vector2(148f, 148f);
            Image medGlow = UiKit.AddImage(medGlowRect, WithAlpha(rarityColor, 0.30f), _art.RadialGlow);

            RectTransform medCircle = UiKit.CreateRect("Disc", medRoot);
            medCircle.anchorMin = new Vector2(0.5f, 0.5f);
            medCircle.anchorMax = new Vector2(0.5f, 0.5f);
            medCircle.sizeDelta = new Vector2(100f, 100f);
            Image medDisc = UiKit.AddImage(medCircle, new Color(0.05f, 0.07f, 0.12f, 0.92f), _art.PillRounded);
            medDisc.type = Image.Type.Sliced;

            RectTransform medRingRect = UiKit.CreateRect("Ring", medRoot);
            medRingRect.anchorMin = new Vector2(0.5f, 0.5f);
            medRingRect.anchorMax = new Vector2(0.5f, 0.5f);
            medRingRect.sizeDelta = new Vector2(104f, 104f);
            Image medRing = UiKit.AddImage(medRingRect, WithAlpha(rarityColor, 0.78f), _art.CircleRing);

            RectTransform iconRect = UiKit.CreateRect("Icon", medRoot);
            iconRect.anchorMin = new Vector2(0.5f, 0.5f);
            iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(76f, 76f);
            UiKit.AddImage(iconRect, Color.white, _art.GetEffectIcon(card.Effect));

            // 3. Category Tag + Card Name
            TextMeshProUGUI catText = UiKit.CreateText("Category", visualRect, EffectCategoryLabel(card.Effect), _boldFont, 15f, WithAlpha(rarityColor, 0.9f), TextAlignmentOptions.Center);
            catText.characterSpacing = 3f;
            PlaceAnchoredTop(catText.rectTransform, 198f, 24f, 44f);

            Color titleColor = card.Rarity == CardRarity.Legendary ? new Color(1f, 0.92f, 0.72f) : _textColor;
            TextMeshProUGUI nameText = UiKit.CreateText("Name", visualRect, card.DisplayName, _boldFont, 34f, titleColor, TextAlignmentOptions.Center);
            nameText.enableAutoSizing = true;
            nameText.fontSizeMin = 22f;
            nameText.fontSizeMax = 35f;
            PlaceAnchoredTop(nameText.rectTransform, 224f, 68f, 44f);

            // 4. Tapered Gradient Divider
            RectTransform divider = UiKit.CreateRect("Divider", visualRect);
            divider.anchorMin = new Vector2(0.5f, 1f);
            divider.anchorMax = new Vector2(0.5f, 1f);
            divider.pivot = new Vector2(0.5f, 1f);
            divider.anchoredPosition = new Vector2(0f, -298f);
            divider.sizeDelta = new Vector2(Mathf.Max(180f, _cardSize.x - 96f), 2.5f);
            UiKit.AddImage(divider, WithAlpha(rarityColor, 0.75f), _art.HorizontalCenterFade);

            // 5. Inset Description Panel
            float descTop = 314f;
            float descBottomMargin = 86f;
            float descHeight = Mathf.Max(90f, _cardSize.y - descTop - descBottomMargin);

            RectTransform descBox = UiKit.CreateRect("DescBox", visualRect);
            descBox.anchorMin = new Vector2(0f, 1f);
            descBox.anchorMax = new Vector2(1f, 1f);
            descBox.pivot = new Vector2(0.5f, 1f);
            descBox.anchoredPosition = new Vector2(0f, -descTop);
            descBox.sizeDelta = new Vector2(-48f, descHeight);
            Image descBg = UiKit.AddImage(descBox, new Color(0.03f, 0.04f, 0.08f, 0.56f), _art.PanelRounded);
            descBg.type = Image.Type.Sliced;

            RectTransform descBorderRect = UiKit.CreateRect("DescBorder", descBox);
            UiKit.Stretch(descBorderRect);
            Image descBorder = UiKit.AddImage(descBorderRect, new Color(1f, 1f, 1f, 0.07f), _art.BorderRounded);
            descBorder.type = Image.Type.Sliced;

            TextMeshProUGUI descText = UiKit.CreateText("Description", descBox, card.Description, _font, 23f, new Color(0.86f, 0.90f, 0.96f), TextAlignmentOptions.Center);
            descText.enableAutoSizing = true;
            descText.fontSizeMin = 17f;
            descText.fontSizeMax = 24f;
            descText.lineSpacing = 8f;
            RectTransform dtr = descText.rectTransform;
            dtr.anchorMin = Vector2.zero;
            dtr.anchorMax = Vector2.one;
            dtr.offsetMin = new Vector2(18f, 12f);
            dtr.offsetMax = new Vector2(-18f, -12f);

            // 6. Bottom Keycap Select Pill Button
            RectTransform actionPill = UiKit.CreateRect("SelectPill", visualRect);
            actionPill.anchorMin = new Vector2(0.5f, 0f);
            actionPill.anchorMax = new Vector2(0.5f, 0f);
            actionPill.pivot = new Vector2(0.5f, 0f);
            actionPill.anchoredPosition = new Vector2(0f, 22f);
            actionPill.sizeDelta = new Vector2(210f, 44f);
            Image actionBg = UiKit.AddImage(actionPill, new Color(0.08f, 0.10f, 0.16f, 0.95f), _art.PillRounded);
            actionBg.type = Image.Type.Sliced;

            RectTransform actionBorderRect = UiKit.CreateRect("Border", actionPill);
            UiKit.Stretch(actionBorderRect);
            Image actionBorder = UiKit.AddImage(actionBorderRect, WithAlpha(rarityColor, 0.8f), _art.PillBorder);
            actionBorder.type = Image.Type.Sliced;

            TextMeshProUGUI actionText = UiKit.CreateText("KeyLabel", actionPill, $"[{index + 1}]  CHỌN THẺ", _boldFont, 20f, rarityColor, TextAlignmentOptions.Center);
            actionText.characterSpacing = 1f;
            UiKit.Stretch(actionText.rectTransform);

            return new CardSlot
            {
                SlotObject = slotRect.gameObject,
                VisualRect = visualRect,
                CanvasGroup = canvasGroup,
                OuterGlow = outerGlow,
                TopGradient = topGrad,
                Border = borderImg,
                MedallionRing = medRing,
                MedallionGlow = medGlow,
                IconRect = iconRect,
                ActionPillBg = actionBg,
                ActionPillText = actionText,
                RarityColor = rarityColor,
                IsLegendary = card.Rarity == CardRarity.Legendary,
                FocusBlend = 0f,
            };
        }

        private void AddCornerBrackets(RectTransform parent, Color color)
        {
            Color bracketColor = WithAlpha(color, 0.95f);
            const float len = 18f;
            const float thick = 3f;
            const float pad = 10f;

            // (anchor, signX, signY)
            CreateCorner(parent, new Vector2(0f, 1f), 1f, -1f, pad, len, thick, bracketColor);
            CreateCorner(parent, new Vector2(1f, 1f), -1f, -1f, pad, len, thick, bracketColor);
            CreateCorner(parent, new Vector2(0f, 0f), 1f, 1f, pad, len, thick, bracketColor);
            CreateCorner(parent, new Vector2(1f, 0f), -1f, 1f, pad, len, thick, bracketColor);
        }

        private static void CreateCorner(RectTransform parent, Vector2 anchor, float sx, float sy, float pad, float len, float thick, Color color)
        {
            RectTransform h = UiKit.CreateRect("CornerH", parent);
            h.anchorMin = anchor;
            h.anchorMax = anchor;
            h.pivot = anchor;
            h.anchoredPosition = new Vector2(sx * pad, sy * pad);
            h.sizeDelta = new Vector2(len, thick);
            UiKit.AddImage(h, color);

            RectTransform v = UiKit.CreateRect("CornerV", parent);
            v.anchorMin = anchor;
            v.anchorMax = anchor;
            v.pivot = anchor;
            v.anchoredPosition = new Vector2(sx * pad, sy * pad);
            v.sizeDelta = new Vector2(thick, len);
            UiKit.AddImage(v, color);
        }

        private static void PlaceAnchoredTop(RectTransform r, float top, float height, float sidePadding)
        {
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(1f, 1f);
            r.pivot = new Vector2(0.5f, 1f);
            r.anchoredPosition = new Vector2(0f, -top);
            r.sizeDelta = new Vector2(-sidePadding, height);
        }

        private void ClearCards()
        {
            foreach (CardSlot slot in _cards)
            {
                if (slot.SlotObject != null)
                {
                    Destroy(slot.SlotObject);
                }
            }
            _cards.Clear();
        }

        private string RarityFormattedLabel(CardRarity rarity)
        {
            switch (rarity)
            {
                case CardRarity.Common: return _commonLabel;
                case CardRarity.Rare: return $"◆  {_rareLabel}  ◆";
                default: return $"★  {_legendaryLabel}  ★";
            }
        }

        private Color RarityColor(CardRarity rarity)
        {
            switch (rarity)
            {
                case CardRarity.Common: return _commonColor;
                case CardRarity.Rare: return _rareColor;
                default: return _legendaryColor;
            }
        }

        private static string EffectCategoryLabel(CardEffectKind kind)
        {
            switch (kind)
            {
                case CardEffectKind.DamagePercent: return "CƯỜNG HÓA SÁT THƯƠNG";
                case CardEffectKind.MoveSpeedPercent: return "KỸ NĂNG CƠ ĐỘNG";
                case CardEffectKind.HealAndMaxHealth: return "SINH TỒN & HỒI PHỤC";
                case CardEffectKind.Burn: return "NGUYÊN TỐ HỎA NGỤC";
                case CardEffectKind.ChainLightning: return "NGUYÊN TỐ SÉT";
                case CardEffectKind.Decoy: return "ẢO ẢNH CHIẾN THUẬT";
                case CardEffectKind.BloodVortex: return "HUYẾT THUẬT PHẠM VI";
                case CardEffectKind.Meteor: return "TRIỆU HỒI THIÊN THẠCH";
                case CardEffectKind.VoidRage: return "BẠO KÍCH HƯ VÔ";
                default: return "NÂNG CẤP THỢ SĂN";
            }
        }

        private static Color WithAlpha(Color c, float a)
        {
            c.a = a;
            return c;
        }
    }
}
