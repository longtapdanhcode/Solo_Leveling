using System;
using System.Collections;
using System.Collections.Generic;
using MicroArena.Gameplay.Audio;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MicroArena.UI
{
    /// <summary>
    /// Solo-Leveling styled Main Menu HUD controller.
    /// Renders the left-side title ("SOLO-LEVELING"), navigation menu tiles, interactive Hunter Profile /
    /// Controls / Settings System modals, responsive keyboard navigation, procedural synth UI feedback,
    /// and smooth transition into the Arena scene.
    /// </summary>
    public sealed class MainMenuController : MonoBehaviour
    {
        private enum ModalKind
        {
            None,
            HunterProfile,
            Controls,
            Settings
        }

        private sealed class MenuTile
        {
            public Button Button;
            public RectTransform Rect;
            public RectTransform ContentShift;
            public Image Bg;
            public Image Border;
            public Image Glow;
            public Image AccentBar;
            public TextMeshProUGUI Title;
            public TextMeshProUGUI Subtitle;
            public TextMeshProUGUI Tag;
            public Color AccentColor;
            public bool IsPrimary;
            public float HoverBlend;
        }

        private sealed class TilePointerRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            private MainMenuController _owner;
            private int _index;

            public void Bind(MainMenuController owner, int index)
            {
                _owner = owner;
                _index = index;
            }

            public void OnPointerEnter(PointerEventData eventData) => _owner?.OnTileHover(_index, true);
            public void OnPointerExit(PointerEventData eventData) => _owner?.OnTileHover(_index, false);
        }

        [Header("Fonts & Configs")]
        [SerializeField] private TMP_FontAsset _font;
        [SerializeField] private TMP_FontAsset _boldFont;
        [SerializeField] private PlayerConfig _playerConfig;
        [SerializeField] private SoulBurstConfig _soulBurstConfig;
        [SerializeField] private MainMenuShowcase _showcase;
        [SerializeField] private string _arenaSceneName = "Arena";
        [SerializeField] private Vector2 _referenceResolution = new Vector2(1920f, 1080f);

        private static readonly Color BgDarkPanel = new Color(0.055f, 0.072f, 0.135f, 0.88f);
        private static readonly Color TileDarkBg = new Color(0.065f, 0.088f, 0.165f, 0.90f);
        private static readonly Color TilePrimaryBg = new Color(0.07f, 0.14f, 0.25f, 0.96f);
        private static readonly Color CyanNeon = new Color(0.24f, 0.86f, 1.0f);
        private static readonly Color VioletNeon = new Color(0.68f, 0.36f, 1.0f);
        private static readonly Color GoldAccent = new Color(1.0f, 0.78f, 0.24f);
        private static readonly Color RoseDanger = new Color(0.98f, 0.36f, 0.44f);
        private static readonly Color TextPrimary = new Color(0.95f, 0.97f, 1.0f);
        private static readonly Color TextMuted = new Color(0.64f, 0.74f, 0.88f);

        private CardArtAssets _art;
        private readonly List<MenuTile> _tiles = new List<MenuTile>();
        private readonly List<UnityEngine.Object> _ownedObjects = new List<UnityEngine.Object>();

        private int _hoveredIndex = -1;
        private int _selectedIndex = 0;
        private ModalKind _activeModal = ModalKind.None;
        private bool _launching;

        private GameObject _modalBackdrop;
        private GameObject _profileModal;
        private GameObject _controlsModal;
        private GameObject _settingsModal;
        private Image _fadeOverlay;
        private TextMeshProUGUI _recordSummaryText;
        private TextMeshProUGUI _profileRecordText;

        // Live controls in Settings modal
        private Slider _volumeSlider;
        private TextMeshProUGUI _volumeValueText;
        private TextMeshProUGUI _shakeToggleText;
        private Image _shakeToggleBg;
        private TextMeshProUGUI _fullscreenToggleText;
        private Image _fullscreenToggleBg;

        // Procedural UI SFX
        private AudioSource _sfxSource;
        private AudioClip _hoverClip;
        private AudioClip _clickClip;
        private AudioClip _startClip;
        [SerializeField] private AudioDirector _audio;

        /// <summary>Gives the menu the scene's audio director (menu music, UI sounds). Optional: without it the tones play.</summary>
        public void SetAudio(AudioDirector audio) => _audio = audio;

        public void Configure(TMP_FontAsset font, TMP_FontAsset boldFont, PlayerConfig playerConfig,
            SoulBurstConfig soulBurstConfig, MainMenuShowcase showcase)
        {
            _font = font;
            _boldFont = boldFont;
            _playerConfig = playerConfig;
            _soulBurstConfig = soulBurstConfig;
            _showcase = showcase;
        }

        private void Awake()
        {
            GamePause.Reset();
            AudioListener.volume = GameSettings.MasterVolume;
            UiKit.EnsureEventSystem();
            BuildAudio();
            BuildUi();
            RefreshRecordLabels();
            SelectTile(0, playSound: false);
        }

        private void OnDestroy()
        {
            _art?.Dispose();
            for (int i = _ownedObjects.Count - 1; i >= 0; i--)
            {
                if (_ownedObjects[i] != null) Destroy(_ownedObjects[i]);
            }
            _ownedObjects.Clear();
        }

        private void Update()
        {
            UpdateTileVisuals();
            HandleKeyboardNavigation();
            HandleCameraAspectSafety();
        }

        private void HandleCameraAspectSafety()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1.777f;
            // Slightly widen FOV on very narrow Game view tabs so Kaelen stays clearly visible inside the right frame
            float targetFov = aspect < 1.55f ? Mathf.Lerp(42f, 34f, Mathf.InverseLerp(1.1f, 1.55f, aspect)) : 34f;
            if (Mathf.Abs(cam.fieldOfView - targetFov) > 0.05f)
            {
                cam.fieldOfView = targetFov;
            }
        }

        private void HandleKeyboardNavigation()
        {
            if (_launching) return;
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (_activeModal != ModalKind.None)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    CloseModal();
                }
                return;
            }

            if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)
            {
                SelectTile((_selectedIndex + 1) % _tiles.Count, playSound: true);
            }
            else if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)
            {
                SelectTile((_selectedIndex - 1 + _tiles.Count) % _tiles.Count, playSound: true);
            }
            else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            {
                if (_selectedIndex >= 0 && _selectedIndex < _tiles.Count)
                {
                    _tiles[_selectedIndex].Button.onClick.Invoke();
                }
            }
        }

        private void BuildAudio()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 0f;

            _hoverClip = TrackClip(CreateToneClip("UiHover", 720f, 960f, 0.055f, 0.14f));
            _clickClip = TrackClip(CreateToneClip("UiClick", 540f, 880f, 0.09f, 0.22f));
            _startClip = TrackClip(CreateStartChordClip());
        }

        private AudioClip TrackClip(AudioClip clip)
        {
            if (clip != null) _ownedObjects.Add(clip);
            return clip;
        }

        private static AudioClip CreateToneClip(string name, float f0, float f1, float duration, float gain)
        {
            const int sampleRate = 44100;
            int samples = Mathf.Max(64, Mathf.RoundToInt(sampleRate * duration));
            var data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float freq = Mathf.Lerp(f0, f1, t);
                phase += 2f * Mathf.PI * freq / sampleRate;
                float env = Mathf.Sin(Mathf.PI * t) * (1f - t * 0.4f);
                data[i] = Mathf.Sin(phase) * env * gain;
            }
            var clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateStartChordClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.42f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float sec = i / (float)sampleRate;
                float env = Mathf.Pow(1f - t, 1.35f) * Mathf.Clamp01(t * 16f);
                float tone = Mathf.Sin(2f * Mathf.PI * 220f * sec) * 0.45f
                           + Mathf.Sin(2f * Mathf.PI * 330f * sec) * 0.32f
                           + Mathf.Sin(2f * Mathf.PI * 440f * sec) * 0.25f
                           + Mathf.Sin(2f * Mathf.PI * 660f * sec) * 0.18f;
                data[i] = tone * env * 0.28f;
            }
            var clip = AudioClip.Create("UiStartGate", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // The scene's AudioDirector plays the CC0 clip when one is assigned to the id; otherwise the procedural tone plays.
        private void PlaySfx(SfxId id, AudioClip clip, float pitch = 1f)
        {
            if (_audio != null && _audio.PlaySfx(id, pitch)) return;
            if (_sfxSource == null || clip == null) return;
            _sfxSource.pitch = pitch;
            _sfxSource.PlayOneShot(clip);
        }

        private void BuildUi()
        {
            _art = new CardArtAssets();
            GameObject canvasGo = UiKit.CreateCanvas("MainMenuCanvas", transform, 50, _referenceResolution, true);
            Transform root = canvasGo.transform;

            // Left smooth dark gradient curtain so text has razor-sharp contrast while right 55% reveals 3D stage
            RectTransform leftCurtain = UiKit.CreateRect("LeftAtmosphereCurtain", root);
            leftCurtain.anchorMin = new Vector2(0f, 0f);
            leftCurtain.anchorMax = new Vector2(0.56f, 1f);
            leftCurtain.offsetMin = Vector2.zero;
            leftCurtain.offsetMax = Vector2.zero;
            Image curtainImg = UiKit.AddImage(leftCurtain, new Color(0.025f, 0.035f, 0.08f, 0.86f), _art.HorizontalCenterFade);
            // Replace with custom left-to-right fade sprite built inline
            Sprite lrFade = CreateLeftFadeSprite();
            if (lrFade != null) curtainImg.sprite = lrFade;

            // Top-left System Status Tag & Game Title Header
            RectTransform leftColumn = UiKit.CreateRect("LeftMenuColumn", root);
            leftColumn.anchorMin = new Vector2(0f, 0.5f);
            leftColumn.anchorMax = new Vector2(0f, 0.5f);
            leftColumn.pivot = new Vector2(0f, 0.5f);
            leftColumn.anchoredPosition = new Vector2(92f, 12f);
            leftColumn.sizeDelta = new Vector2(720f, 920f);

            BuildHeader(leftColumn);
            BuildMenuButtons(leftColumn);
            BuildFooter(leftColumn);
            BuildRightHint(root);
            BuildModals(root);

            // Transition black fade overlay (hidden until Start Game clicked)
            RectTransform fadeRect = UiKit.CreateRect("SceneTransitionFade", root);
            UiKit.Stretch(fadeRect);
            _fadeOverlay = UiKit.AddImage(fadeRect, new Color(0.01f, 0.015f, 0.035f, 0f));
            _fadeOverlay.raycastTarget = false;
        }

        private Sprite CreateLeftFadeSprite()
        {
            const int w = 64;
            var tex = new Texture2D(w, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * 2];
            for (int x = 0; x < w; x++)
            {
                float t = x / (float)(w - 1);
                float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.32f, 1.0f, t));
                byte ab = (byte)(a * 255f);
                px[x] = new Color32(255, 255, 255, ab);
                px[w + x] = new Color32(255, 255, 255, ab);
            }
            tex.SetPixels32(px);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0f, 0f, w, 2f), new Vector2(0.5f, 0.5f));
            _ownedObjects.Add(tex);
            _ownedObjects.Add(sp);
            return sp;
        }

        private void BuildHeader(RectTransform parent)
        {
            // System pill badge
            RectTransform badgeRect = UiKit.Place("SystemBadge", parent, new Vector2(0f, 1f), new Vector2(0f, -12f), new Vector2(440f, 36f));
            Image badgeBg = UiKit.AddImage(badgeRect, new Color(0.10f, 0.24f, 0.36f, 0.75f), _art.PillRounded);
            badgeBg.type = Image.Type.Sliced;

            RectTransform badgeBorderRect = UiKit.CreateRect("BadgeBorder", badgeRect);
            UiKit.Stretch(badgeBorderRect);
            Image badgeBorder = UiKit.AddImage(badgeBorderRect, new Color(CyanNeon.r, CyanNeon.g, CyanNeon.b, 0.65f), _art.PillBorder);
            badgeBorder.type = Image.Type.Sliced;

            RectTransform dot = UiKit.Place("Dot", badgeRect, new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(10f, 10f));
            UiKit.AddImage(dot, CyanNeon, _art.CircleRing);

            TextMeshProUGUI badgeText = UiKit.CreateText("BadgeLabel", badgeRect,
                "HỆ THỐNG THỢ SĂN  •  CỔNG HẠNG S", _boldFont, 17f, CyanNeon, TextAlignmentOptions.Left);
            badgeText.rectTransform.anchorMin = new Vector2(0f, 0f);
            badgeText.rectTransform.anchorMax = new Vector2(1f, 1f);
            badgeText.rectTransform.offsetMin = new Vector2(38f, 0f);
            badgeText.rectTransform.offsetMax = new Vector2(-14f, 0f);
            badgeText.characterSpacing = 1.6f;
            UiKit.FitOneLine(badgeText, 12f);

            // Main Game Title glow + text: "SOLO-LEVELING"
            RectTransform titleGlowRect = UiKit.Place("TitleGlow", parent, new Vector2(0f, 1f), new Vector2(-28f, -46f), new Vector2(700f, 148f));
            UiKit.AddImage(titleGlowRect, new Color(0.16f, 0.62f, 1f, 0.22f), _art.RadialGlow);

            TextMeshProUGUI shadow = UiKit.CreateText("TitleShadow", parent, "SOLO-LEVELING", _boldFont, 88f,
                new Color(0.05f, 0.36f, 0.65f, 0.85f), TextAlignmentOptions.Left);
            shadow.rectTransform.anchorMin = new Vector2(0f, 1f);
            shadow.rectTransform.anchorMax = new Vector2(0f, 1f);
            shadow.rectTransform.pivot = new Vector2(0f, 1f);
            shadow.rectTransform.anchoredPosition = new Vector2(4f, -66f);
            shadow.rectTransform.sizeDelta = new Vector2(720f, 110f);
            shadow.characterSpacing = 2.5f;
            // At 88pt "SOLO-LEVELING" is wider than 720px: wrapped at the hyphen, the two middle-aligned lines spilled
            // over the badge and the subtitle. One line, shrinking to fit; shadow and title get the same size.
            UiKit.FitOneLine(shadow, 56f);

            TextMeshProUGUI title = UiKit.CreateText("GameTitle", parent, "SOLO-LEVELING", _boldFont, 88f,
                TextPrimary, TextAlignmentOptions.Left);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(0f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -62f);
            title.rectTransform.sizeDelta = new Vector2(720f, 110f);
            title.characterSpacing = 2.5f;
            UiKit.FitOneLine(title, 56f);

            // Accent divider bar
            RectTransform divider = UiKit.Place("TitleDivider", parent, new Vector2(0f, 1f), new Vector2(0f, -172f), new Vector2(560f, 3f));
            UiKit.AddImage(divider, new Color(CyanNeon.r, CyanNeon.g, CyanNeon.b, 0.8f), _art.HorizontalCenterFade);

            TextMeshProUGUI subtitle = UiKit.CreateText("Subtitle", parent,
                "ĐẤU TRƯỜNG NGẦM ĐÔ THỊ  //  CHIẾN BINH KAELEN", _font, 22f, TextMuted, TextAlignmentOptions.Left);
            subtitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            subtitle.rectTransform.anchorMax = new Vector2(0f, 1f);
            subtitle.rectTransform.pivot = new Vector2(0f, 1f);
            subtitle.rectTransform.anchoredPosition = new Vector2(2f, -184f);
            subtitle.rectTransform.sizeDelta = new Vector2(680f, 34f);
            subtitle.characterSpacing = 1.4f;
            UiKit.FitOneLine(subtitle, 15f);
        }

        private void BuildMenuButtons(RectTransform parent)
        {
            float startY = -256f;
            float rowStep = 104f;

            AddMenuTile(parent, 0, "BẮT ĐẦU CHƠI", "Tiến vào đấu trường ngầm • 10 Đợt Quái & 2 Boss",
                "ENTER", CyanNeon, isPrimary: true, yOffset: startY - rowStep * 0f, OnClickPlay);

            AddMenuTile(parent, 1, "HỒ SƠ THỢ SĂN", "Xem chỉ số Kaelen, kỹ năng & kỷ lục chiến đấu",
                "PROFILE", new Color(0.42f, 0.72f, 1f), isPrimary: false, yOffset: startY - rowStep * 1f, () => OpenModal(ModalKind.HunterProfile));

            AddMenuTile(parent, 2, "HƯỚNG DẪN & PHÍM TẮT", "Cách di chuyển, lướt né đòn, Soul Burst & thẻ nâng cấp",
                "GUIDE", VioletNeon, isPrimary: false, yOffset: startY - rowStep * 2f, () => OpenModal(ModalKind.Controls));

            AddMenuTile(parent, 3, "CÀI ĐẶT", "Âm lượng hệ thống, rung camera & chế độ toàn màn hình",
                "SYSTEM", GoldAccent, isPrimary: false, yOffset: startY - rowStep * 3f, () => OpenModal(ModalKind.Settings));

            AddMenuTile(parent, 4, "THOÁT GAME", "Đóng phiên chiến đấu hiện tại",
                "EXIT", RoseDanger, isPrimary: false, yOffset: startY - rowStep * 4f, OnClickExit);
        }

        private void AddMenuTile(RectTransform parent, int index, string titleText, string subText, string tagText,
            Color accent, bool isPrimary, float yOffset, UnityEngine.Events.UnityAction onClick)
        {
            float width = isPrimary ? 590f : 560f;
            float height = isPrimary ? 90f : 84f;

            RectTransform rect = UiKit.Place($"MenuTile_{index}", parent, new Vector2(0f, 1f), new Vector2(0f, yOffset), new Vector2(width, height));

            // Raycast hitbox
            Image hitbox = rect.gameObject.AddComponent<Image>();
            hitbox.color = new Color(0f, 0f, 0f, 0f);
            hitbox.raycastTarget = true;

            Button btn = rect.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() =>
            {
                if (index != 0) PlaySfx(SfxId.UiClick, _clickClip, 1f);
                onClick?.Invoke();
            });

            var relay = rect.gameObject.AddComponent<TilePointerRelay>();
            relay.Bind(this, index);

            // Animated inner shift container
            RectTransform inner = UiKit.CreateRect("Inner", rect);
            UiKit.Stretch(inner);

            // Soft glow behind tile
            RectTransform glowRect = UiKit.CreateRect("Glow", inner);
            glowRect.anchorMin = Vector2.zero;
            glowRect.anchorMax = Vector2.one;
            glowRect.offsetMin = new Vector2(-12f, -10f);
            glowRect.offsetMax = new Vector2(12f, 10f);
            Image glowImg = UiKit.AddImage(glowRect, new Color(accent.r, accent.g, accent.b, isPrimary ? 0.24f : 0f), _art.SoftGlow);
            glowImg.type = Image.Type.Sliced;

            // Main rounded tile background
            RectTransform bgRect = UiKit.CreateRect("Bg", inner);
            UiKit.Stretch(bgRect);
            Image bgImg = UiKit.AddImage(bgRect, isPrimary ? TilePrimaryBg : TileDarkBg, _art.PanelRounded);
            bgImg.type = Image.Type.Sliced;

            // Border frame
            RectTransform borderRect = UiKit.CreateRect("Border", inner);
            UiKit.Stretch(borderRect);
            Image borderImg = UiKit.AddImage(borderRect, new Color(accent.r, accent.g, accent.b, isPrimary ? 0.85f : 0.28f), _art.BorderRounded);
            borderImg.type = Image.Type.Sliced;

            // Left accent stripe
            RectTransform stripe = UiKit.Place("AccentStripe", inner, new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(5f, height - 26f));
            Image stripeImg = UiKit.AddImage(stripe, accent, _art.PillRounded);
            stripeImg.type = Image.Type.Sliced;

            // Title & subtitle
            TextMeshProUGUI title = UiKit.CreateText("Title", inner, titleText, _boldFont, isPrimary ? 30f : 26f, TextPrimary, TextAlignmentOptions.Left);
            title.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(34f, 2f);
            title.rectTransform.offsetMax = new Vector2(-126f, -10f);
            title.characterSpacing = 1f;
            UiKit.FitOneLine(title, 18f);

            TextMeshProUGUI sub = UiKit.CreateText("Subtitle", inner, subText, _font, 16.5f, TextMuted, TextAlignmentOptions.Left);
            sub.rectTransform.anchorMin = new Vector2(0f, 0f);
            sub.rectTransform.anchorMax = new Vector2(1f, 0.52f);
            sub.rectTransform.offsetMin = new Vector2(34f, 10f);
            sub.rectTransform.offsetMax = new Vector2(-126f, -2f);

            // Right pill badge
            RectTransform tagRect = UiKit.Place("TagPill", inner, new Vector2(1f, 0.5f), new Vector2(-18f, 0f), new Vector2(96f, 34f));
            Image tagBg = UiKit.AddImage(tagRect, new Color(accent.r, accent.g, accent.b, isPrimary ? 0.24f : 0.12f), _art.PillRounded);
            tagBg.type = Image.Type.Sliced;
            RectTransform tagBdr = UiKit.CreateRect("TagBorder", tagRect);
            UiKit.Stretch(tagBdr);
            Image tagBdrImg = UiKit.AddImage(tagBdr, new Color(accent.r, accent.g, accent.b, 0.55f), _art.PillBorder);
            tagBdrImg.type = Image.Type.Sliced;

            TextMeshProUGUI tagLabel = UiKit.CreateText("TagLabel", tagRect, tagText, _boldFont, 15f, accent, TextAlignmentOptions.Center);
            UiKit.Stretch(tagLabel.rectTransform);
            tagLabel.characterSpacing = 1f;

            _tiles.Add(new MenuTile
            {
                Button = btn,
                Rect = rect,
                ContentShift = inner,
                Bg = bgImg,
                Border = borderImg,
                Glow = glowImg,
                AccentBar = stripeImg,
                Title = title,
                Subtitle = sub,
                Tag = tagLabel,
                AccentColor = accent,
                IsPrimary = isPrimary,
                HoverBlend = isPrimary ? 0.5f : 0f
            });
        }

        private void BuildFooter(RectTransform parent)
        {
            RectTransform pill = UiKit.Place("RecordFooter", parent, new Vector2(0f, 0f), new Vector2(0f, 24f), new Vector2(560f, 54f));
            Image bg = UiKit.AddImage(pill, new Color(0.05f, 0.07f, 0.14f, 0.78f), _art.PanelRounded);
            bg.type = Image.Type.Sliced;
            RectTransform bdr = UiKit.CreateRect("Border", pill);
            UiKit.Stretch(bdr);
            Image bdrImg = UiKit.AddImage(bdr, new Color(0.32f, 0.84f, 1f, 0.22f), _art.BorderRounded);
            bdrImg.type = Image.Type.Sliced;

            _recordSummaryText = UiKit.CreateText("RecordSummary", pill, "", _font, 18f, TextMuted, TextAlignmentOptions.Left);
            _recordSummaryText.rectTransform.anchorMin = Vector2.zero;
            _recordSummaryText.rectTransform.anchorMax = Vector2.one;
            _recordSummaryText.rectTransform.offsetMin = new Vector2(22f, 0f);
            _recordSummaryText.rectTransform.offsetMax = new Vector2(-22f, 0f);
            // The record line wrapped its last number ("LƯỢT CHƠI: 1") onto a second line past the pill.
            UiKit.FitOneLine(_recordSummaryText, 12f);
        }

        private void BuildRightHint(Transform root)
        {
            RectTransform hintPill = UiKit.Place("ShowcaseHint", root, new Vector2(1f, 0f), new Vector2(-48f, 36f), new Vector2(510f, 42f));
            Image bg = UiKit.AddImage(hintPill, new Color(0.04f, 0.06f, 0.12f, 0.70f), _art.PillRounded);
            bg.type = Image.Type.Sliced;
            RectTransform bdr = UiKit.CreateRect("Border", hintPill);
            UiKit.Stretch(bdr);
            Image bdrImg = UiKit.AddImage(bdr, new Color(CyanNeon.r, CyanNeon.g, CyanNeon.b, 0.30f), _art.PillBorder);
            bdrImg.type = Image.Type.Sliced;

            TextMeshProUGUI txt = UiKit.CreateText("HintText", hintPill,
                "Kéo chuột để xoay Kaelen  •  Bấm vào nhân vật để tạo dáng", _font, 17f, TextMuted, TextAlignmentOptions.Center);
            UiKit.Stretch(txt.rectTransform);
        }

        private void OnTileHover(int index, bool entered)
        {
            if (entered)
            {
                _hoveredIndex = index;
                SelectTile(index, playSound: true);
            }
            else if (_hoveredIndex == index)
            {
                _hoveredIndex = -1;
            }
        }

        private void SelectTile(int index, bool playSound)
        {
            if (index < 0 || index >= _tiles.Count) return;
            bool changed = _selectedIndex != index;
            _selectedIndex = index;
            if (playSound && changed)
            {
                PlaySfx(SfxId.UiHover, _hoverClip, 1f + index * 0.04f);
            }
        }

        private void UpdateTileVisuals()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < _tiles.Count; i++)
            {
                MenuTile tile = _tiles[i];
                bool active = (_activeModal == ModalKind.None) && (_hoveredIndex == i || _selectedIndex == i);
                float target = active ? 1f : 0f;
                tile.HoverBlend = Mathf.MoveTowards(tile.HoverBlend, target, dt * 8f);

                float b = tile.HoverBlend;
                tile.ContentShift.anchoredPosition = new Vector2(b * 18f, 0f);
                tile.ContentShift.localScale = Vector3.one * (1f + b * 0.022f);

                Color baseBg = tile.IsPrimary ? TilePrimaryBg : TileDarkBg;
                Color activeBg = Color.Lerp(baseBg, new Color(tile.AccentColor.r * 0.24f + 0.06f,
                    tile.AccentColor.g * 0.24f + 0.08f, tile.AccentColor.b * 0.26f + 0.14f, 0.96f), b);
                tile.Bg.color = activeBg;

                float pulse = tile.IsPrimary ? 0.08f * Mathf.Sin(Time.unscaledTime * 3.2f) : 0f;
                tile.Border.color = new Color(tile.AccentColor.r, tile.AccentColor.g, tile.AccentColor.b,
                    Mathf.Lerp(tile.IsPrimary ? 0.55f : 0.24f, 1.0f, b) + pulse);
                tile.Glow.color = new Color(tile.AccentColor.r, tile.AccentColor.g, tile.AccentColor.b,
                    Mathf.Lerp(tile.IsPrimary ? 0.14f : 0f, 0.42f, b) + Mathf.Max(0f, pulse));
                tile.Title.color = Color.Lerp(new Color(0.86f, 0.90f, 0.96f), Color.white, b);
            }
        }

        #region System Modals (Profile, Controls, Settings)

        private void BuildModals(Transform root)
        {
            RectTransform backdrop = UiKit.CreateRect("ModalBackdrop", root);
            UiKit.Stretch(backdrop);
            Image dim = backdrop.gameObject.AddComponent<Image>();
            dim.color = new Color(0.01f, 0.015f, 0.04f, 0.72f);
            dim.raycastTarget = true;
            var bgBtn = backdrop.gameObject.AddComponent<Button>();
            bgBtn.transition = Selectable.Transition.None;
            bgBtn.onClick.AddListener(CloseModal);

            _modalBackdrop = backdrop.gameObject;
            _profileModal = CreateModalShell(backdrop, "HunterProfileModal", "HỒ SƠ THỢ SĂN // KAELEN", CyanNeon, new Vector2(820f, 640f), BuildProfileBody);
            _controlsModal = CreateModalShell(backdrop, "ControlsModal", "HƯỚNG DẪN & ĐIỀU KHIỂN", VioletNeon, new Vector2(820f, 620f), BuildControlsBody);
            _settingsModal = CreateModalShell(backdrop, "SettingsModal", "CÀI ĐẶT HỆ THỐNG", GoldAccent, new Vector2(780f, 540f), BuildSettingsBody);

            _modalBackdrop.SetActive(false);
        }

        private GameObject CreateModalShell(RectTransform parent, string name, string heading, Color accent, Vector2 size, Action<RectTransform> buildBody)
        {
            RectTransform panel = UiKit.Place(name, parent, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            Image blocker = panel.gameObject.AddComponent<Image>();
            blocker.color = new Color(0f, 0f, 0f, 0f);
            blocker.raycastTarget = true; // consume clicks inside panel

            RectTransform glow = UiKit.CreateRect("Glow", panel);
            glow.anchorMin = Vector2.zero;
            glow.anchorMax = Vector2.one;
            glow.offsetMin = new Vector2(-22f, -22f);
            glow.offsetMax = new Vector2(22f, 22f);
            Image glowImg = UiKit.AddImage(glow, new Color(accent.r, accent.g, accent.b, 0.28f), _art.SoftGlow);
            glowImg.type = Image.Type.Sliced;

            RectTransform bgRect = UiKit.CreateRect("Bg", panel);
            UiKit.Stretch(bgRect);
            Image bgImg = UiKit.AddImage(bgRect, BgDarkPanel, _art.PanelRounded);
            bgImg.type = Image.Type.Sliced;

            RectTransform bdrRect = UiKit.CreateRect("Border", panel);
            UiKit.Stretch(bdrRect);
            Image bdrImg = UiKit.AddImage(bdrRect, new Color(accent.r, accent.g, accent.b, 0.85f), _art.BorderRounded);
            bdrImg.type = Image.Type.Sliced;

            TextMeshProUGUI title = UiKit.CreateText("ModalHeading", panel, heading, _boldFont, 32f, accent, TextAlignmentOptions.Left);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -28f);
            title.rectTransform.sizeDelta = new Vector2(-76f, 44f);
            title.characterSpacing = 1.5f;

            // Close button top-right
            RectTransform closeRect = UiKit.Place("CloseBtn", panel, new Vector2(1f, 1f), new Vector2(-26f, -26f), new Vector2(106f, 40f));
            Image closeBg = UiKit.AddImage(closeRect, new Color(accent.r, accent.g, accent.b, 0.16f), _art.PillRounded);
            closeBg.type = Image.Type.Sliced;
            closeBg.raycastTarget = true;
            RectTransform closeBdr = UiKit.CreateRect("CloseBdr", closeRect);
            UiKit.Stretch(closeBdr);
            Image closeBdrImg = UiKit.AddImage(closeBdr, new Color(accent.r, accent.g, accent.b, 0.65f), _art.PillBorder);
            closeBdrImg.type = Image.Type.Sliced;
            Button closeBtn = closeRect.gameObject.AddComponent<Button>();
            closeBtn.targetGraphic = closeBg;
            closeBtn.onClick.AddListener(CloseModal);
            TextMeshProUGUI closeTxt = UiKit.CreateText("CloseTxt", closeRect, "ĐÓNG [ESC]", _boldFont, 15f, TextPrimary, TextAlignmentOptions.Center);
            UiKit.Stretch(closeTxt.rectTransform);

            RectTransform div = UiKit.Place("HeaderLine", panel, new Vector2(0.5f, 1f), new Vector2(0f, -82f), new Vector2(size.x - 72f, 2f));
            UiKit.AddImage(div, new Color(accent.r, accent.g, accent.b, 0.55f), _art.HorizontalCenterFade);

            RectTransform body = UiKit.CreateRect("Body", panel);
            body.anchorMin = Vector2.zero;
            body.anchorMax = Vector2.one;
            body.offsetMin = new Vector2(36f, 32f);
            body.offsetMax = new Vector2(-36f, -98f);

            buildBody?.Invoke(body);
            panel.gameObject.SetActive(false);
            return panel.gameObject;
        }

        private void BuildProfileBody(RectTransform body)
        {
            float hp = _playerConfig != null ? _playerConfig.MaxHealth : 100f;
            float speed = _playerConfig != null ? _playerConfig.MoveSpeed : 7f;
            float dashDist = _playerConfig != null ? _playerConfig.DashDistance : 5f;
            float burstDmg = _soulBurstConfig != null ? _soulBurstConfig.Damage : 120f;
            float burstRad = _soulBurstConfig != null ? _soulBurstConfig.ShockwaveRadius : 6f;

            AddInfoRow(body, 0f, "TÊN CHIẾN BINH", "Kaelen  (Thợ Săn Độc Hành)", CyanNeon);
            AddInfoRow(body, 62f, "SINH LỰC CƠ BẢN", $"{hp:0} HP  •  Tự động hồi sinh 1 lần/trận (50% HP)", new Color(0.32f, 0.92f, 0.45f));
            AddInfoRow(body, 124f, "TỐC ĐỘ & LƯỚT", $"Chạy {speed:0.#} m/s  •  Dash {dashDist:0.#}m (miễn thương khoảnh khắc)", CyanNeon);
            AddInfoRow(body, 186f, "COMBO TỰ ĐỘNG", "3 nhát chém liên hoàn (20 / 25 / 40 DMG + Đẩy 4m & Choáng)", new Color(1f, 0.78f, 0.25f));
            AddInfoRow(body, 248f, "KỸ NĂNG [Q] SOUL BURST", $"Bùng nổ Nộ gây {burstDmg:0} DMG diện rộng bán kính {burstRad:0.#}m", VioletNeon);

            RectTransform recPanel = UiKit.Place("ProfileRecords", body, new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(748f, 126f));
            Image rBg = UiKit.AddImage(recPanel, new Color(0.08f, 0.14f, 0.25f, 0.85f), _art.PanelRounded);
            rBg.type = Image.Type.Sliced;
            RectTransform rBdr = UiKit.CreateRect("Bdr", recPanel);
            UiKit.Stretch(rBdr);
            Image rBdrImg = UiKit.AddImage(rBdr, new Color(CyanNeon.r, CyanNeon.g, CyanNeon.b, 0.45f), _art.BorderRounded);
            rBdrImg.type = Image.Type.Sliced;

            _profileRecordText = UiKit.CreateText("RecText", recPanel, "", _boldFont, 22f, TextPrimary, TextAlignmentOptions.Center);
            UiKit.Stretch(_profileRecordText.rectTransform);
        }

        private void BuildControlsBody(RectTransform body)
        {
            AddInfoRow(body, 0f, "W A S D  /  MŨI TÊN", "Di chuyển Kaelen và né tránh quái vật + đòn của Boss", CyanNeon);
            AddInfoRow(body, 74f, "TỰ ĐỘNG TẤN CÔNG", "Tự nhắm và chém quái gần nhất trong tầm (không cần click)", new Color(1f, 0.78f, 0.25f));
            AddInfoRow(body, 148f, "PHÍM  [ SPACE ]", "Lướt (Dash) theo hướng đang chạy / hướng mặt để thoát vòng vây", CyanNeon);
            AddInfoRow(body, 222f, "PHÍM  [ Q ]", "Tung Soul Burst quét sạch quái xung quanh khi thanh Nộ đầy", VioletNeon);
            AddInfoRow(body, 296f, "PHÍM  [ 1 / 2 / 3 ]", "Chọn 1 trong 3 Thẻ Nâng Cấp sau mỗi đợt quái", GoldAccent);
            AddInfoRow(body, 370f, "MỤC TIÊU SINH TỒN", "Vượt 10 Wave: hạ Gargoyle Tyrant (Wave 5) & Void Warden (Wave 10)", RoseDanger);
        }

        private void BuildSettingsBody(RectTransform body)
        {
            // Row 1: Volume slider
            RectTransform volRow = UiKit.Place("VolumeRow", body, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(708f, 84f));
            Image volBg = UiKit.AddImage(volRow, new Color(0.08f, 0.11f, 0.20f, 0.85f), _art.PanelRounded);
            volBg.type = Image.Type.Sliced;

            TextMeshProUGUI volLbl = UiKit.CreateText("VolLbl", volRow, "ÂM LƯỢNG HỆ THỐNG", _boldFont, 21f, TextPrimary, TextAlignmentOptions.Left);
            volLbl.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            volLbl.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            volLbl.rectTransform.pivot = new Vector2(0f, 0.5f);
            volLbl.rectTransform.anchoredPosition = new Vector2(24f, 0f);
            volLbl.rectTransform.sizeDelta = new Vector2(260f, 40f);

            _volumeSlider = BuildCustomSlider(volRow, new Vector2(36f, 0f), new Vector2(280f, 28f), GameSettings.MasterVolume, v =>
            {
                GameSettings.MasterVolume = v;
                if (_volumeValueText != null) _volumeValueText.text = $"{Mathf.RoundToInt(v * 100f)}%";
            });

            _volumeValueText = UiKit.CreateText("VolVal", volRow, $"{Mathf.RoundToInt(GameSettings.MasterVolume * 100f)}%",
                _boldFont, 22f, GoldAccent, TextAlignmentOptions.Right);
            _volumeValueText.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            _volumeValueText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            _volumeValueText.rectTransform.pivot = new Vector2(1f, 0.5f);
            _volumeValueText.rectTransform.anchoredPosition = new Vector2(-24f, 0f);
            _volumeValueText.rectTransform.sizeDelta = new Vector2(90f, 40f);

            // Row 2: Screen Shake Toggle
            CreateToggleRow(body, -124f, "RUNG MÀN HÌNH KHI CHIẾN ĐẤU", GameSettings.ScreenShakeEnabled,
                out _shakeToggleBg, out _shakeToggleText, () =>
                {
                    bool next = !GameSettings.ScreenShakeEnabled;
                    GameSettings.ScreenShakeEnabled = next;
                    PlaySfx(SfxId.UiClick, _clickClip, next ? 1.1f : 0.85f);
                    RefreshSettingsUi();
                });

            // Row 3: Fullscreen Toggle
            CreateToggleRow(body, -220f, "CHẾ ĐỘ TOÀN MÀN HÌNH (FULLSCREEN)", GameSettings.FullscreenEnabled,
                out _fullscreenToggleBg, out _fullscreenToggleText, () =>
                {
                    bool next = !GameSettings.FullscreenEnabled;
                    GameSettings.FullscreenEnabled = next;
                    PlaySfx(SfxId.UiClick, _clickClip, next ? 1.1f : 0.85f);
                    RefreshSettingsUi();
                });

            // Row 4: Reset Record button
            RectTransform rstRect = UiKit.Place("ResetRecordBtn", body, new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(360f, 54f));
            Image rstBg = UiKit.AddImage(rstRect, new Color(0.28f, 0.10f, 0.16f, 0.9f), _art.PillRounded);
            rstBg.type = Image.Type.Sliced;
            rstBg.raycastTarget = true;
            RectTransform rstBdr = UiKit.CreateRect("Bdr", rstRect);
            UiKit.Stretch(rstBdr);
            Image rstBdrImg = UiKit.AddImage(rstBdr, new Color(RoseDanger.r, RoseDanger.g, RoseDanger.b, 0.7f), _art.PillBorder);
            rstBdrImg.type = Image.Type.Sliced;
            Button rstBtn = rstRect.gameObject.AddComponent<Button>();
            rstBtn.targetGraphic = rstBg;
            rstBtn.onClick.AddListener(() =>
            {
                GameSettings.ResetRecords();
                PlaySfx(SfxId.UiClick, _clickClip, 0.8f);
                RefreshRecordLabels();
            });
            TextMeshProUGUI rstTxt = UiKit.CreateText("Txt", rstRect, "ĐẶT LẠI KỶ LỤC CHIẾN ĐẤU", _boldFont, 18f, RoseDanger, TextAlignmentOptions.Center);
            UiKit.Stretch(rstTxt.rectTransform);
        }

        private void AddInfoRow(RectTransform body, float yFromTop, string title, string value, Color accent)
        {
            RectTransform row = UiKit.Place($"Row_{yFromTop}", body, new Vector2(0.5f, 1f), new Vector2(0f, -yFromTop), new Vector2(748f, 56f));
            Image bg = UiKit.AddImage(row, new Color(0.08f, 0.11f, 0.20f, 0.78f), _art.PanelRounded);
            bg.type = Image.Type.Sliced;

            RectTransform bar = UiKit.Place("Bar", row, new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(4f, 32f));
            Image barImg = UiKit.AddImage(bar, accent, _art.PillRounded);
            barImg.type = Image.Type.Sliced;

            TextMeshProUGUI keyTxt = UiKit.CreateText("Key", row, title, _boldFont, 18f, accent, TextAlignmentOptions.Left);
            keyTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            keyTxt.rectTransform.anchorMax = new Vector2(0f, 1f);
            keyTxt.rectTransform.pivot = new Vector2(0f, 0.5f);
            keyTxt.rectTransform.anchoredPosition = new Vector2(28f, 0f);
            keyTxt.rectTransform.sizeDelta = new Vector2(245f, 0f);

            TextMeshProUGUI valTxt = UiKit.CreateText("Val", row, value, _font, 18f, TextPrimary, TextAlignmentOptions.Left);
            valTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            valTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            valTxt.rectTransform.offsetMin = new Vector2(284f, 0f);
            valTxt.rectTransform.offsetMax = new Vector2(-18f, 0f);
        }

        private Slider BuildCustomSlider(RectTransform parent, Vector2 pos, Vector2 size, float initialValue, UnityEngine.Events.UnityAction<float> onChanged)
        {
            RectTransform root = UiKit.Place("VolumeSlider", parent, new Vector2(0.5f, 0.5f), pos, size);
            Image trackBg = UiKit.AddImage(root, new Color(0.14f, 0.18f, 0.28f, 1f), _art.PillRounded);
            trackBg.type = Image.Type.Sliced;
            trackBg.raycastTarget = true;

            RectTransform fillArea = UiKit.CreateRect("FillArea", root);
            UiKit.Stretch(fillArea);
            RectTransform fillRect = UiKit.CreateRect("Fill", fillArea);
            UiKit.Stretch(fillRect);
            Image fillImg = UiKit.AddImage(fillRect, GoldAccent, _art.PillRounded);
            fillImg.type = Image.Type.Sliced;

            RectTransform handleArea = UiKit.CreateRect("HandleArea", root);
            UiKit.Stretch(handleArea);
            RectTransform handleRect = UiKit.Place("Handle", handleArea, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26f, 26f));
            Image handleImg = UiKit.AddImage(handleRect, Color.white, _art.CircleRing);
            handleImg.raycastTarget = true;

            Slider slider = root.gameObject.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = initialValue;
            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImg;
            slider.onValueChanged.AddListener(onChanged);
            return slider;
        }

        private void CreateToggleRow(RectTransform body, float yOffset, string label, bool initial,
            out Image pillBg, out TextMeshProUGUI stateLabel, UnityEngine.Events.UnityAction onToggle)
        {
            RectTransform row = UiKit.Place($"ToggleRow_{yOffset}", body, new Vector2(0.5f, 1f), new Vector2(0f, yOffset), new Vector2(708f, 78f));
            Image bg = UiKit.AddImage(row, new Color(0.08f, 0.11f, 0.20f, 0.85f), _art.PanelRounded);
            bg.type = Image.Type.Sliced;

            TextMeshProUGUI lbl = UiKit.CreateText("Label", row, label, _boldFont, 21f, TextPrimary, TextAlignmentOptions.Left);
            lbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            lbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            lbl.rectTransform.offsetMin = new Vector2(24f, 0f);
            lbl.rectTransform.offsetMax = new Vector2(-180f, 0f);

            RectTransform btnRect = UiKit.Place("ToggleBtn", row, new Vector2(1f, 0.5f), new Vector2(-24f, 0f), new Vector2(138f, 44f));
            pillBg = UiKit.AddImage(btnRect, initial ? new Color(0.18f, 0.64f, 0.42f, 0.9f) : new Color(0.24f, 0.26f, 0.34f, 0.9f), _art.PillRounded);
            pillBg.type = Image.Type.Sliced;
            pillBg.raycastTarget = true;

            Button btn = btnRect.gameObject.AddComponent<Button>();
            btn.targetGraphic = pillBg;
            btn.onClick.AddListener(onToggle);

            stateLabel = UiKit.CreateText("State", btnRect, initial ? "ĐANG BẬT" : "ĐANG TẮT", _boldFont, 17f, Color.white, TextAlignmentOptions.Center);
            UiKit.Stretch(stateLabel.rectTransform);
        }

        private void OpenModal(ModalKind kind)
        {
            _activeModal = kind;
            _modalBackdrop.SetActive(true);
            _profileModal.SetActive(kind == ModalKind.HunterProfile);
            _controlsModal.SetActive(kind == ModalKind.Controls);
            _settingsModal.SetActive(kind == ModalKind.Settings);
            RefreshRecordLabels();
            RefreshSettingsUi();
        }

        private void CloseModal()
        {
            if (_activeModal == ModalKind.None) return;
            _activeModal = ModalKind.None;
            _modalBackdrop.SetActive(false);
            PlaySfx(SfxId.UiClick, _clickClip, 0.9f);
        }

        private void RefreshSettingsUi()
        {
            if (_volumeSlider != null) _volumeSlider.SetValueWithoutNotify(GameSettings.MasterVolume);
            if (_volumeValueText != null) _volumeValueText.text = $"{Mathf.RoundToInt(GameSettings.MasterVolume * 100f)}%";

            bool shake = GameSettings.ScreenShakeEnabled;
            if (_shakeToggleBg != null) _shakeToggleBg.color = shake ? new Color(0.16f, 0.62f, 0.44f, 0.95f) : new Color(0.22f, 0.25f, 0.34f, 0.95f);
            if (_shakeToggleText != null) _shakeToggleText.text = shake ? "ĐANG BẬT" : "ĐANG TẮT";

            bool full = GameSettings.FullscreenEnabled;
            if (_fullscreenToggleBg != null) _fullscreenToggleBg.color = full ? new Color(0.16f, 0.62f, 0.44f, 0.95f) : new Color(0.22f, 0.25f, 0.34f, 0.95f);
            if (_fullscreenToggleText != null) _fullscreenToggleText.text = full ? "ĐANG BẬT" : "ĐANG TẮT";
        }

        private void RefreshRecordLabels()
        {
            int bestWave = GameSettings.BestWave;
            int wins = GameSettings.TotalVictories;
            int runs = GameSettings.RunsPlayed;

            if (_recordSummaryText != null)
            {
                _recordSummaryText.text = bestWave > 0
                    ? $"KỶ LỤC: WAVE {bestWave:00}/10   •   CHIẾN THẮNG: {wins}   •   LƯỢT CHƠI: {runs}"
                    : "CHƯA CÓ KỶ LỤC  •  SẴN SÀNG TIẾN VÀO ĐẤU TRƯỜNG";
            }

            if (_profileRecordText != null)
            {
                _profileRecordText.text =
                    $"KỶ LỤC WAVE CAO NHẤT: {bestWave}/10     •     SỐ LẦN PHÁ ĐẢO: {wins}     •     TỔNG LƯỢT: {runs}";
            }
        }

        #endregion

        #region Launch & Exit

        private void OnClickPlay()
        {
            if (_launching) return;
            _launching = true;
            PlaySfx(SfxId.UiStart, _startClip, 1f);
            GameSettings.RecordRunStarted();
            _showcase?.TriggerRandomAction();
            StartCoroutine(TransitionToArenaRoutine());
        }

        private IEnumerator TransitionToArenaRoutine()
        {
            if (_fadeOverlay != null) _fadeOverlay.raycastTarget = true;
            const float fadeTime = 0.32f;
            float elapsed = 0f;
            while (elapsed < fadeTime)
            {
                elapsed += Time.unscaledDeltaTime;
                float a = Mathf.Clamp01(elapsed / fadeTime);
                if (_fadeOverlay != null) _fadeOverlay.color = new Color(0.01f, 0.015f, 0.035f, a);
                yield return null;
            }
            GamePause.Reset();
            SceneManager.LoadScene(_arenaSceneName);
        }

        private void OnClickExit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        #endregion
    }
}
