// Implements: production/polish-tasks.md T3.3-T3.6 (arena music and sound effects).
//
// Listens to the gameplay events that already exist (the same ones the HUD, screen shake and card systems use) and turns
// them into music changes and sound effects. It never changes game state.

using MicroArena.Gameplay.Bosses;
using MicroArena.Gameplay.Cards;
using MicroArena.Gameplay.Combat;
using MicroArena.Gameplay.Config;
using MicroArena.Gameplay.Enemies;
using MicroArena.Gameplay.Player;
using MicroArena.Gameplay.Waves;
using UnityEngine;

namespace MicroArena.Gameplay.Audio
{
    /// <summary>Arena event-to-sound bridge: battle and boss music, combat, enemy and progress sound effects.</summary>
    public sealed class ArenaAudio : MonoBehaviour
    {
        [SerializeField] private AudioDirector _audio;
        [SerializeField] private WaveDirector _director;
        [SerializeField] private RunState _runState;
        [SerializeField] private Health _health;
        [SerializeField] private AutoAttack _autoAttack;
        [SerializeField] private Dash _dash;
        [SerializeField] private SoulBurst _soulBurst;
        [SerializeField] private CardEffectRunner _cards;
        [Tooltip("[PLACEHOLDER] Pitch added per combo step, so the third slash sounds higher than the first.")]
        [SerializeField, Range(0f, 0.2f)] private float _comboPitchStep = 0.06f;

        private float _lastHealth = float.NaN;
        private bool _bossAlive;
        private int _bossesThisRun;

        /// <summary>Injects dependencies when building the scene. Call before the object is activated.</summary>
        public void Configure(AudioDirector audio, WaveDirector director, RunState runState, Health health,
            AutoAttack autoAttack, Dash dash, SoulBurst soulBurst, CardEffectRunner cards)
        {
            _cards = cards;
            _audio = audio;
            _director = director;
            _runState = runState;
            _health = health;
            _autoAttack = autoAttack;
            _dash = dash;
            _soulBurst = soulBurst;
        }

        private void OnEnable()
        {
            if (_director != null)
            {
                _director.OnWaveStarted += HandleWaveStarted;
                _director.OnWaveEnded += HandleWaveEnded;
                _director.OnEnemyKilled += HandleEnemyKilled;
                _director.OnEnemyExploded += HandleEnemyExploded;
                _director.OnBossSpawned += HandleBossSpawned;
                _director.OnBossCleared += HandleBossCleared;
                _director.OnEnemySpawned += HandleEnemySpawned;
                _director.OnRunReset += HandleRunReset;
            }
            if (_runState != null) _runState.OnPhaseChanged += HandlePhaseChanged;
            if (_health != null)
            {
                _health.OnHealthChanged += HandleHealthChanged;
                _health.OnRevived += HandleRevived;
            }
            if (_autoAttack != null)
            {
                _autoAttack.OnSwingStarted += HandleSwingStarted;
                _autoAttack.OnHitLanded += HandleHitLanded;
            }
            if (_dash != null) _dash.OnDashStarted += HandleDashStarted;
            if (_soulBurst != null) _soulBurst.OnBurst += HandleBurst;
            if (_cards != null) _cards.OnSkillTriggered += HandleSkill;
        }

        private void OnDisable()
        {
            if (_director != null)
            {
                _director.OnWaveStarted -= HandleWaveStarted;
                _director.OnWaveEnded -= HandleWaveEnded;
                _director.OnEnemyKilled -= HandleEnemyKilled;
                _director.OnEnemyExploded -= HandleEnemyExploded;
                _director.OnBossSpawned -= HandleBossSpawned;
                _director.OnBossCleared -= HandleBossCleared;
                _director.OnEnemySpawned -= HandleEnemySpawned;
                _director.OnRunReset -= HandleRunReset;
            }
            if (_runState != null) _runState.OnPhaseChanged -= HandlePhaseChanged;
            if (_health != null)
            {
                _health.OnHealthChanged -= HandleHealthChanged;
                _health.OnRevived -= HandleRevived;
            }
            if (_autoAttack != null)
            {
                _autoAttack.OnSwingStarted -= HandleSwingStarted;
                _autoAttack.OnHitLanded -= HandleHitLanded;
            }
            if (_dash != null) _dash.OnDashStarted -= HandleDashStarted;
            if (_soulBurst != null) _soulBurst.OnBurst -= HandleBurst;
            if (_cards != null) _cards.OnSkillTriggered -= HandleSkill;
        }

        private void Play(SfxId id, float pitchScale = 1f)
        {
            if (_audio != null) _audio.PlaySfx(id, pitchScale);
        }

        // --- Progress and music ---

        private void HandleWaveStarted(int wave)
        {
            Play(SfxId.WaveStart);
            if (_audio != null && !_bossAlive) _audio.PlayMusic(MusicTrack.Battle);
        }

        private void HandleWaveEnded(int wave) => Play(SfxId.WaveClear);

        private void HandleBossSpawned(string name, float current, float max)
        {
            _bossAlive = true;
            _bossesThisRun++;
            Play(SfxId.BossSpawn);
            if (_audio != null) _audio.PlayMusic(_bossesThisRun >= 2 ? MusicTrack.FinalBoss : MusicTrack.Boss);
        }

        private void HandleBossCleared()
        {
            _bossAlive = false;
            bool runOver = _runState != null && (_runState.Phase == RunPhase.Victory || _runState.Phase == RunPhase.Defeat);
            if (_audio != null && !runOver) _audio.PlayMusic(MusicTrack.Battle);
        }

        private void HandlePhaseChanged(RunPhase from, RunPhase to)
        {
            switch (to)
            {
                case RunPhase.Victory:
                    Play(SfxId.Victory);
                    if (_audio != null) _audio.PlayMusic(MusicTrack.None);
                    break;
                case RunPhase.Defeat:
                    Play(SfxId.Defeat);
                    if (_audio != null) _audio.PlayMusic(MusicTrack.None);
                    break;
                case RunPhase.Playing when from == RunPhase.CardPick:
                    Play(SfxId.CardPick);
                    break;
            }
        }

        private void HandleRunReset()
        {
            _bossAlive = false;
            _bossesThisRun = 0;
            _lastHealth = float.NaN;
            if (_audio != null) _audio.ResetSfx();
        }

        // --- Kaelen ---

        private void HandleSwingStarted(int step) => Play(SfxId.Slash, 1f + (step - 1) * _comboPitchStep);

        private void HandleHitLanded(IDamageable target, DamageInfo info) => Play(SfxId.Hit);

        private void HandleDashStarted(Vector3 position) => Play(SfxId.Dash);

        private void HandleBurst(int hits) => Play(SfxId.SoulBurst);

        private void HandleSkill(CardSkillEvent skill)
        {
            switch (skill)
            {
                case CardSkillEvent.BurnApplied: Play(SfxId.SkillBurn); break;
                case CardSkillEvent.ChainLightning: Play(SfxId.SkillChain); break;
                case CardSkillEvent.BloodDrain: Play(SfxId.SkillDrain); break;
                case CardSkillEvent.MeteorCast: Play(SfxId.SkillMeteorCast); break;
                case CardSkillEvent.MeteorImpact: Play(SfxId.SkillMeteorImpact); break;
                case CardSkillEvent.DecoyPlaced: Play(SfxId.SkillDecoy); break;
            }
        }

        private void HandleHealthChanged(float current, float max)
        {
            if (!float.IsNaN(_lastHealth) && current < _lastHealth && current > 0f) Play(SfxId.PlayerHurt);
            _lastHealth = current;
        }

        private void HandleRevived() => Play(SfxId.Revive);

        // --- Enemies and bosses ---

        private void HandleEnemyKilled(EnemyDied died) => Play(SfxId.EnemyDeath);

        private void HandleEnemyExploded(Vector3 position) => Play(SfxId.HuskExplode);

        private void HandleEnemySpawned(EnemyBase enemy)
        {
            // Subscriptions die with the enemy object, so nothing needs removing later.
            switch (enemy)
            {
                case VoidCaster caster:
                    caster.OnFired += _ => Play(SfxId.CasterShot);
                    break;
                case BossBase boss:
                    boss.OnAttackStarted += () => Play(SfxId.BossTelegraph);
                    boss.OnCastStarted += () => Play(SfxId.BossCast);
                    boss.OnTelegraphLanded += _ => Play(SfxId.BossSlam);
                    break;
            }
        }
    }
}
