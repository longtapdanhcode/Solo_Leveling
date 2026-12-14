// Implements: production/polish-tasks.md (owner request 2026-12-14: "a quick way to test, playing every wave takes too
// long"). Editor and development builds only: Debug.isDebugBuild is false in a release player, so nothing is created there.
//
// Press F1 in Play Mode (Arena scene) to open the panel:
//   - jump to any wave (boss waves marked), which starts a fresh run there
//   - add any card instantly (no card pick screen), as many times as its stack cap allows
//   - invulnerable on / off
// Created at run time by a scene-load hook, so the scenes need no change.

using MicroArena.Gameplay.Cards;
using MicroArena.Gameplay.Config;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MicroArena.Gameplay.Waves
{
    /// <summary>Playtest shortcut panel: wave jump, instant cards, invulnerability. Toggle with F1.</summary>
    public sealed class PlaytestPanel : MonoBehaviour
    {
        private const float Scale = 1.6f; // IMGUI is tiny on a Retina Game view

        private WaveDirector _director;
        private CardController _cards;
        private bool _open;
        private bool _invulnerable;
        private Vector2 _scroll;
        private string _message = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!Debug.isDebugBuild) return;
            AttachTo(SceneManager.GetActiveScene());
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => AttachTo(scene);

        private static void AttachTo(Scene scene)
        {
            WaveDirector director = Object.FindAnyObjectByType<WaveDirector>();
            if (director == null || director.GetComponent<PlaytestPanel>() != null) return; // not the arena
            var panel = director.gameObject.AddComponent<PlaytestPanel>();
            panel._director = director;
            panel._cards = Object.FindAnyObjectByType<CardController>();
            Debug.Log("[PlaytestPanel] Press F1 in the Game view for wave jump, instant cards and invulnerability.");
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f1Key.wasPressedThisFrame) _open = !_open;
        }

        private void OnGUI()
        {
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            float height = Screen.height / Scale;

            if (!_open)
            {
                GUI.Label(new Rect(8f, height - 26f, 260f, 22f), "F1: bảng test nhanh");
                GUI.matrix = previous;
                return;
            }

            GUILayout.BeginArea(new Rect(8f, 8f, 330f, height - 16f), GUI.skin.box);
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label("<b>BẢNG TEST NHANH</b>  (F1 đóng)", Rich());

            DrawWaves();
            GUILayout.Space(8f);
            DrawCards();
            GUILayout.Space(8f);

            bool invulnerable = GUILayout.Toggle(_invulnerable, " Bất tử (không mất máu)");
            if (invulnerable != _invulnerable)
            {
                _invulnerable = invulnerable;
                _director.DebugSetInvulnerable(invulnerable);
            }
            if (_message.Length > 0) GUILayout.Label(_message);

            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.matrix = previous;
        }

        private void DrawWaves()
        {
            GUILayout.Label("Nhảy tới wave (bắt đầu lại, xoá thẻ):");
            int perRow = 5;
            for (int start = 1; start <= _director.WaveCount; start += perRow)
            {
                GUILayout.BeginHorizontal();
                for (int wave = start; wave < start + perRow && wave <= _director.WaveCount; wave++)
                {
                    string label = _director.IsBossWave(wave) ? $"{wave} BOSS" : wave.ToString();
                    if (GUILayout.Button(label, GUILayout.Height(26f)))
                    {
                        _director.DebugRestartAtWave(wave);
                        if (_invulnerable) _director.DebugSetInvulnerable(true);
                        _message = $"Đã nhảy tới wave {wave}.";
                    }
                }
                GUILayout.EndHorizontal();
            }
        }

        private void DrawCards()
        {
            if (_cards == null || _cards.Pool == null)
            {
                GUILayout.Label("Không tìm thấy CardController.");
                return;
            }
            GUILayout.Label("Thêm thẻ ngay (bấm nhiều lần để cộng dồn):");
            foreach (CardConfig card in _cards.Pool.Cards)
            {
                if (card == null) continue;
                int count = _cards.Modifiers != null ? _cards.Modifiers.StackCount(card.Id) : 0;
                string label = count > 0 ? $"{card.DisplayName}  ×{count}" : card.DisplayName;
                if (GUILayout.Button($"{label}   [{card.Effect}]", GUILayout.Height(24f)))
                {
                    if (_cards.DebugGrant(card))
                    {
                        _message = $"Đã thêm: {card.DisplayName}";
                    }
                    else
                    {
                        _message = $"{card.DisplayName}: đã đạt giới hạn cộng dồn.";
                    }
                }
            }
        }

        private static GUIStyle Rich() => new GUIStyle(GUI.skin.label) { richText = true };
    }
}
