// Implements: production/polish-tasks.md T3 (music and sound effects), post-playtest polish.
//
// Single source of every clip, volume and variation the game plays. Clips are CC0 files under Assets/Audio (sources and
// licences in Assets/Audio/CREDITS.md). The volumes are [PLACEHOLDER] starting values, tuned on the asset
// (Assets/Data/AudioConfig.asset) after listening in Play Mode, never in code. A missing clip plays nothing.

using System;
using UnityEngine;

namespace MicroArena.Gameplay.Config
{
    /// <summary>Background music tracks; one plays at a time, cross-faded.</summary>
    public enum MusicTrack
    {
        /// <summary>No music.</summary>
        None,
        /// <summary>Main menu loop.</summary>
        Menu,
        /// <summary>Waves 1-10 loop.</summary>
        Battle,
        /// <summary>Loop while the first boss of the run is alive.</summary>
        Boss,
        /// <summary>Loop while the second (final) boss of the run is alive; falls back to Boss if not assigned.</summary>
        FinalBoss,
    }

    /// <summary>Every one-shot sound the game can play.</summary>
    public enum SfxId
    {
        /// <summary>Kaelen starts a slash.</summary>
        Slash,
        /// <summary>A slash lands on an enemy.</summary>
        Hit,
        /// <summary>Kaelen dashes.</summary>
        Dash,
        /// <summary>Soul Burst fires.</summary>
        SoulBurst,
        /// <summary>Kaelen loses health.</summary>
        PlayerHurt,
        /// <summary>An enemy dies.</summary>
        EnemyDeath,
        /// <summary>A Volatile Husk explodes.</summary>
        HuskExplode,
        /// <summary>A Void Caster fires a projectile.</summary>
        CasterShot,
        /// <summary>A boss starts an attack or a cast (its telegraph appears).</summary>
        BossTelegraph,
        /// <summary>A boss enters the arena.</summary>
        BossSpawn,
        /// <summary>A wave starts.</summary>
        WaveStart,
        /// <summary>A wave is cleared.</summary>
        WaveClear,
        /// <summary>A card is picked.</summary>
        CardPick,
        /// <summary>Wave 10 cleared.</summary>
        Victory,
        /// <summary>Kaelen died with the revive spent.</summary>
        Defeat,
        /// <summary>Menu: pointer moves onto a tile.</summary>
        UiHover,
        /// <summary>Menu: a button is pressed.</summary>
        UiClick,
        /// <summary>Menu: Start Game is pressed.</summary>
        UiStart,
        /// <summary>Kaelen is revived.</summary>
        Revive,
        /// <summary>Card skill: burn stacks applied by a slash.</summary>
        SkillBurn,
        /// <summary>Card skill: chain lightning released.</summary>
        SkillChain,
        /// <summary>Card skill: kill heal (blood drain).</summary>
        SkillDrain,
        /// <summary>Card skill: meteor called (falling whistle).</summary>
        SkillMeteorCast,
        /// <summary>Card skill: meteor landed.</summary>
        SkillMeteorImpact,
        /// <summary>Card skill: hologram decoy placed.</summary>
        SkillDecoy,
        /// <summary>Boss: a cast telegraph (pull, burst, meteor) is placed.</summary>
        BossCast,
        /// <summary>Boss: a telegraphed attack lands.</summary>
        BossSlam,
    }

    /// <summary>Clips, volumes and variation for the game's music and sound effects.</summary>
    [CreateAssetMenu(fileName = "AudioConfig", menuName = "Micro Arena Survivor/Audio Config")]
    public sealed class AudioConfig : ScriptableObject
    {
        /// <summary>One sound effect: a few interchangeable clips and how loud and varied they play.</summary>
        [Serializable]
        public sealed class SfxEntry
        {
            [Tooltip("Which game event plays this sound.")]
            public SfxId Id;
            [Tooltip("Played at random so repeats do not sound identical. Empty = silent.")]
            public AudioClip[] Clips = Array.Empty<AudioClip>();
            [Tooltip("[PLACEHOLDER] Volume of this sound (multiplied by the SFX volume).")]
            [Range(0f, 1f)] public float Volume = 0.8f;
            [Tooltip("[PLACEHOLDER] Random pitch offset, +/- this amount around 1.")]
            [Range(0f, 0.5f)] public float PitchJitter = 0.05f;
            [Tooltip("[PLACEHOLDER] Seconds before the same sound may play again (stops a 10-enemy hit from stacking 10 clips).")]
            [Min(0f)] public float MinInterval = 0.04f;
        }

        [Header("Music")]
        [SerializeField] private AudioClip _menuMusic;
        [SerializeField] private AudioClip _battleMusic;
        [SerializeField] private AudioClip _bossMusic;
        [SerializeField] private AudioClip _finalBossMusic;
        [Tooltip("[PLACEHOLDER] Music volume (the master volume from Settings applies on top).")]
        [SerializeField, Range(0f, 1f)] private float _musicVolume = 0.45f;
        [Tooltip("[PLACEHOLDER] Seconds to cross-fade from one track to the next.")]
        [SerializeField, Min(0f)] private float _crossfadeSeconds = 1.2f;

        [Header("Sound effects")]
        [Tooltip("[PLACEHOLDER] Volume of all sound effects (the master volume from Settings applies on top).")]
        [SerializeField, Range(0f, 1f)] private float _sfxVolume = 0.9f;
        [Tooltip("How many effects can sound at once; the oldest is cut when all are busy.")]
        [SerializeField, Min(1)] private int _sfxVoices = 12;
        [SerializeField] private SfxEntry[] _effects = Array.Empty<SfxEntry>();

        /// <summary>Music volume, 0..1.</summary>
        public float MusicVolume => _musicVolume;
        /// <summary>Seconds of the cross-fade between tracks.</summary>
        public float CrossfadeSeconds => _crossfadeSeconds;
        /// <summary>Sound effect volume, 0..1.</summary>
        public float SfxVolume => _sfxVolume;
        /// <summary>Number of pooled sound effect voices.</summary>
        public int SfxVoices => _sfxVoices;
        /// <summary>All sound effect entries.</summary>
        public SfxEntry[] Effects => _effects;

        /// <summary>The clip for <paramref name="track"/>, or null (None or not assigned).</summary>
        public AudioClip MusicFor(MusicTrack track) => track switch
        {
            MusicTrack.Menu => _menuMusic,
            MusicTrack.Battle => _battleMusic,
            MusicTrack.Boss => _bossMusic,
            MusicTrack.FinalBoss => _finalBossMusic != null ? _finalBossMusic : _bossMusic,
            _ => null,
        };

        /// <summary>The entry for <paramref name="id"/>, or null if none is configured.</summary>
        public SfxEntry Find(SfxId id)
        {
            foreach (SfxEntry entry in _effects)
            {
                if (entry != null && entry.Id == id) return entry;
            }
            return null;
        }

        /// <summary>Editor setup only: assigns the music tracks.</summary>
        public void SetMusic(AudioClip menu, AudioClip battle, AudioClip boss, AudioClip finalBoss)
        {
            _menuMusic = menu;
            _battleMusic = battle;
            _bossMusic = boss;
            _finalBossMusic = finalBoss;
        }

        /// <summary>Editor setup only: replaces the sound effect table.</summary>
        public void SetEffects(SfxEntry[] effects) => _effects = effects ?? Array.Empty<SfxEntry>();
    }
}
