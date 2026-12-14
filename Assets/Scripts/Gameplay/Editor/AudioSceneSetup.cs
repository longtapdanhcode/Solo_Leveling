// Implements: production/polish-tasks.md T3 (wires music and sound effects into Arena.unity and MainMenu.unity).
//
// Clips are found by folder, so adding a sound needs no code:
//   Assets/Audio/Music/Menu.*, Battle.*, Boss.*, FinalBoss.*  -> the music tracks
//   Assets/Audio/Sfx/<SfxId>/*.ogg|wav|mp3              -> every clip in the folder plays at random for that SfxId
// Re-running keeps the volumes already tuned on Assets/Data/AudioConfig.asset and only refreshes the clips.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MicroArena.Gameplay.Audio;
using MicroArena.Gameplay.Cards;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Waves;
using MicroArena.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MicroArena.Gameplay.Editor
{
    /// <summary>Builds Assets/Data/AudioConfig.asset from Assets/Audio and adds the audio objects to both scenes.</summary>
    public static class AudioSceneSetup
    {
        private const string ConfigPath = "Assets/Data/AudioConfig.asset";
        private const string MusicFolder = "Assets/Audio/Music";
        private const string SfxFolder = "Assets/Audio/Sfx";
        private const string ArenaScenePath = "Assets/Scenes/Arena.unity";
        private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
        private const string AudioObjectName = "Audio";
        private static readonly string[] AudioExtensions = { ".ogg", ".wav", ".mp3" };

        // [PLACEHOLDER] starting volume per sound for entries created the first time; tuned on the asset afterwards.
        private static readonly Dictionary<SfxId, (float volume, float jitter, float minInterval)> Defaults =
            new Dictionary<SfxId, (float, float, float)>
            {
                { SfxId.Slash, (0.55f, 0.06f, 0.05f) },
                { SfxId.Hit, (0.6f, 0.08f, 0.05f) },
                { SfxId.Dash, (0.6f, 0.05f, 0.1f) },
                { SfxId.SoulBurst, (0.9f, 0.02f, 0.3f) },
                { SfxId.PlayerHurt, (0.75f, 0.05f, 0.25f) },
                { SfxId.EnemyDeath, (0.5f, 0.1f, 0.06f) },
                { SfxId.HuskExplode, (0.85f, 0.06f, 0.1f) },
                { SfxId.CasterShot, (0.4f, 0.08f, 0.08f) },
                { SfxId.BossTelegraph, (0.8f, 0.03f, 0.3f) },
                { SfxId.BossSpawn, (0.9f, 0f, 1f) },
                { SfxId.WaveStart, (0.7f, 0f, 0.5f) },
                { SfxId.WaveClear, (0.75f, 0f, 0.5f) },
                { SfxId.CardPick, (0.7f, 0.03f, 0.2f) },
                { SfxId.Victory, (0.9f, 0f, 1f) },
                { SfxId.Defeat, (0.9f, 0f, 1f) },
                { SfxId.UiHover, (0.35f, 0f, 0.03f) },
                { SfxId.UiClick, (0.6f, 0f, 0.03f) },
                { SfxId.UiStart, (0.8f, 0f, 0.3f) },
                { SfxId.Revive, (0.9f, 0f, 1f) },
                { SfxId.SkillBurn, (0.35f, 0.1f, 0.15f) },
                { SfxId.SkillChain, (0.7f, 0.06f, 0.1f) },
                { SfxId.SkillDrain, (0.45f, 0.08f, 0.12f) },
                { SfxId.SkillMeteorCast, (0.6f, 0.04f, 0.2f) },
                { SfxId.SkillMeteorImpact, (0.9f, 0.05f, 0.1f) },
                { SfxId.SkillDecoy, (0.55f, 0.04f, 0.2f) },
                { SfxId.BossCast, (0.85f, 0.03f, 0.3f) },
                { SfxId.BossSlam, (0.95f, 0.05f, 0.12f) },
            };

        /// <summary>Menu command: refresh the config from Assets/Audio and add audio to Arena and MainMenu.</summary>
        [MenuItem("Tools/MicroArena/Setup Audio (Arena + Main Menu)")]
        public static void SetupBothScenes()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[AudioSceneSetup] Leave Play Mode first.");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string previous = SceneManager.GetActiveScene().path;

            AudioConfig config = EnsureConfig();

            Scene arena = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            ApplyToArena(arena, config);
            EditorSceneManager.SaveScene(arena);

            Scene menu = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
            ApplyToMainMenu(menu, config);
            EditorSceneManager.SaveScene(menu);

            if (!string.IsNullOrEmpty(previous) && previous != MainMenuScenePath)
            {
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
            }
            Debug.Log($"[AudioSceneSetup] Audio set up: {Describe(config)}");
        }

        /// <summary>Loads or creates the audio config and refreshes its clips from Assets/Audio (volumes kept).</summary>
        public static AudioConfig EnsureConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<AudioConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<AudioConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            config.SetMusic(FindMusic("Menu"), FindMusic("Battle"), FindMusic("Boss"), FindMusic("FinalBoss"));

            var existing = config.Effects.Where(e => e != null).ToDictionary(e => e.Id);
            var effects = new List<AudioConfig.SfxEntry>();
            foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
            {
                if (!existing.TryGetValue(id, out AudioConfig.SfxEntry entry))
                {
                    (float volume, float jitter, float minInterval) d = Defaults.TryGetValue(id, out var v) ? v : (0.8f, 0.05f, 0.05f);
                    entry = new AudioConfig.SfxEntry { Id = id, Volume = d.volume, PitchJitter = d.jitter, MinInterval = d.minInterval };
                }
                entry.Clips = FindClips($"{SfxFolder}/{id}");
                effects.Add(entry);
            }
            config.SetEffects(effects.ToArray());
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            return config;
        }

        /// <summary>Adds (or refreshes) the Audio object of the arena scene, wired to the arena's gameplay events.</summary>
        public static void ApplyToArena(Scene scene, AudioConfig config)
        {
            WaveDirector director = Find<WaveDirector>(scene);
            RunState runState = Find<RunState>(scene);
            Health health = Find<Health>(scene);
            AutoAttack attack = Find<AutoAttack>(scene);
            Dash dash = Find<Dash>(scene);
            SoulBurst soulBurst = Find<SoulBurst>(scene);
            CardEffectRunner cards = Find<CardEffectRunner>(scene);
            ApplyToArena(scene, config, director, runState, health, attack, dash, soulBurst, cards);
        }

        /// <summary>Same as <see cref="ApplyToArena(Scene, AudioConfig)"/> with the references already known (scene builder).</summary>
        public static void ApplyToArena(Scene scene, AudioConfig config, WaveDirector director, RunState runState, Health health,
            AutoAttack attack, Dash dash, SoulBurst soulBurst, CardEffectRunner cards)
        {
            GameObject audioObject = RecreateAudioObject(scene);
            var audio = audioObject.AddComponent<AudioDirector>();
            audio.Configure(config, MusicTrack.None); // the first wave starts the battle music
            audioObject.AddComponent<ArenaAudio>().Configure(audio, director, runState, health, attack, dash, soulBurst, cards);
            EditorSceneManager.MarkSceneDirty(scene);
        }

        /// <summary>Adds (or refreshes) the Audio object of the main menu and hands it to the menu controller.</summary>
        public static void ApplyToMainMenu(Scene scene, AudioConfig config)
        {
            GameObject audioObject = RecreateAudioObject(scene);
            var audio = audioObject.AddComponent<AudioDirector>();
            audio.Configure(config, MusicTrack.Menu);
            MainMenuController menu = Find<MainMenuController>(scene);
            if (menu != null)
            {
                menu.SetAudio(audio);
                EditorUtility.SetDirty(menu);
            }
            EditorSceneManager.MarkSceneDirty(scene);
        }

        private static GameObject RecreateAudioObject(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == AudioObjectName) Object.DestroyImmediate(root);
            }
            var audioObject = new GameObject(AudioObjectName);
            SceneManager.MoveGameObjectToScene(audioObject, scene);
            return audioObject;
        }

        private static T Find<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }

        private static AudioClip FindMusic(string name)
        {
            foreach (string ext in AudioExtensions)
            {
                string path = $"{MusicFolder}/{name}{ext}";
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) continue;
                SetImport(path, streaming: true);
                return clip;
            }
            return null;
        }

        private static AudioClip[] FindClips(string folder)
        {
            if (!AssetDatabase.IsValidFolder(folder)) return Array.Empty<AudioClip>();
            var clips = new List<AudioClip>();
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!AudioExtensions.Contains(Path.GetExtension(path).ToLowerInvariant())) continue;
                SetImport(path, streaming: false);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null) clips.Add(clip);
            }
            clips.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return clips.ToArray();
        }

        // Music streams from disk (long files); effects are decompressed on load so they start without delay.
        private static void SetImport(string path, bool streaming)
        {
            if (AssetImporter.GetAtPath(path) is not AudioImporter importer) return;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            AudioClipLoadType loadType = streaming ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            if (settings.loadType == loadType && importer.forceToMono == !streaming) return;
            settings.loadType = loadType;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            importer.defaultSampleSettings = settings;
            importer.forceToMono = !streaming;
            importer.SaveAndReimport();
        }

        private static string Describe(AudioConfig config)
        {
            int music = new[] { MusicTrack.Menu, MusicTrack.Battle, MusicTrack.Boss, MusicTrack.FinalBoss }.Count(t => config.MusicFor(t) != null);
            int sounds = config.Effects.Count(e => e.Clips.Length > 0);
            var missing = config.Effects.Where(e => e.Clips.Length == 0).Select(e => e.Id.ToString());
            return $"{music}/4 music tracks, {sounds}/{config.Effects.Length} sound effects. Silent: {string.Join(", ", missing)}";
        }
    }
}
