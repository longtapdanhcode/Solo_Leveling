// Implements: production/polish-tasks.md T3.2 (music cross-fade + pooled sound effects).
//
// One per scene, injected with Configure by the scene builders (no static instance). The master volume from Settings is
// AudioListener.volume (GameSettings.MasterVolume), so it applies to everything here without extra code.

using MicroArena.Gameplay.Config;
using UnityEngine;

namespace MicroArena.Gameplay.Audio
{
    /// <summary>Plays the scene's background music (cross-faded) and one-shot sound effects from a small voice pool.</summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        [SerializeField] private AudioConfig _config;
        [Tooltip("Track started when the scene starts (Menu in the main menu, None in the arena: it starts with wave 1).")]
        [SerializeField] private MusicTrack _startTrack = MusicTrack.None;

        private readonly SfxLimiter _limiter = new SfxLimiter();
        private AudioSource[] _music;
        private AudioSource[] _voices;
        private int _activeMusic;
        private int _nextVoice;
        private MusicTrack _currentTrack = MusicTrack.None;
        private bool _musicRequested;
        private float _fadeElapsed;
        private float _fadeDuration;
        private bool _fading;

        /// <summary>The track playing (or fading in) now.</summary>
        public MusicTrack CurrentTrack => _currentTrack;

        /// <summary>Injects the config when building the scene. Call before the object is activated.</summary>
        public void Configure(AudioConfig config, MusicTrack startTrack)
        {
            _config = config;
            _startTrack = startTrack;
        }

        private void Awake()
        {
            _music = new[] { CreateSource("Music A", loop: true), CreateSource("Music B", loop: true) };
            int voices = _config != null ? _config.SfxVoices : 8;
            _voices = new AudioSource[voices];
            for (int i = 0; i < voices; i++)
            {
                _voices[i] = CreateSource($"Sfx {i}", loop: false);
            }
        }

        private void Start()
        {
            // Another Start (WaveDirector begins wave 1 there) may already have asked for a track: keep it.
            if (!_musicRequested) PlayMusic(_startTrack);
        }

        private AudioSource CreateSource(string name, bool loop)
        {
            var child = new GameObject(name);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f; // top-down arena: every sound is heard the same wherever the camera is
            return source;
        }

        /// <summary>Cross-fades to <paramref name="track"/>; does nothing if it is already playing. None fades out.</summary>
        public void PlayMusic(MusicTrack track)
        {
            if (_music == null || track == _currentTrack) return;
            _musicRequested = true;
            _currentTrack = track;

            AudioSource from = _music[_activeMusic];
            _activeMusic = 1 - _activeMusic;
            AudioSource to = _music[_activeMusic];

            AudioClip clip = _config != null ? _config.MusicFor(track) : null;
            to.Stop();
            to.clip = clip;
            to.volume = 0f;
            if (clip != null) to.Play();

            _fadeDuration = _config != null ? _config.CrossfadeSeconds : 0f;
            _fadeElapsed = 0f;
            _fading = true;
            if (from.clip == null) from.Stop();
            UpdateFade(0f);
        }

        private void Update()
        {
            if (_fading) UpdateFade(Time.unscaledDeltaTime); // unscaled: music keeps fading while the game is paused
        }

        private void UpdateFade(float deltaTime)
        {
            _fadeElapsed += deltaTime;
            float t = _fadeDuration > 0f ? Mathf.Clamp01(_fadeElapsed / _fadeDuration) : 1f;
            float target = _config != null ? _config.MusicVolume : 0f;
            AudioSource to = _music[_activeMusic];
            AudioSource from = _music[1 - _activeMusic];
            to.volume = target * t;
            from.volume = target * (1f - t);
            if (t >= 1f)
            {
                from.Stop();
                _fading = false;
            }
        }

        /// <summary>True if <paramref name="id"/> has at least one clip assigned.</summary>
        public bool HasSfx(SfxId id)
        {
            AudioConfig.SfxEntry entry = _config != null ? _config.Find(id) : null;
            return entry != null && entry.Clips != null && entry.Clips.Length > 0;
        }

        /// <summary>
        /// Plays a random clip of <paramref name="id"/> unless it played less than its minimum interval ago.
        /// <paramref name="pitchScale"/> multiplies the pitch (the menu raises it per tile). Returns false if nothing played.
        /// </summary>
        public bool PlaySfx(SfxId id, float pitchScale = 1f)
        {
            if (_voices == null || _voices.Length == 0 || _config == null) return false;
            AudioConfig.SfxEntry entry = _config.Find(id);
            if (entry == null || entry.Clips == null || entry.Clips.Length == 0) return false;
            if (!_limiter.TryConsume(id, Time.unscaledTime, entry.MinInterval)) return false;

            AudioClip clip = entry.Clips[Random.Range(0, entry.Clips.Length)];
            if (clip == null) return false;

            AudioSource voice = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % _voices.Length;
            voice.Stop();
            voice.clip = clip;
            voice.volume = entry.Volume * _config.SfxVolume;
            voice.pitch = pitchScale * (1f + Random.Range(-entry.PitchJitter, entry.PitchJitter));
            voice.Play();
            return true;
        }

        /// <summary>Stops every sound effect and forgets their intervals (new run).</summary>
        public void ResetSfx()
        {
            _limiter.Clear();
            if (_voices == null) return;
            foreach (AudioSource voice in _voices) voice.Stop();
        }
    }
}
