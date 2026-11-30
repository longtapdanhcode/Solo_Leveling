using UnityEngine;

namespace MicroArena.Gameplay.Config
{
    /// <summary>
    /// Persistent player settings and Hunter run records stored via PlayerPrefs.
    /// Applies global audio volume on startup and shares toggles across MainMenu and Arena.
    /// </summary>
    public static class GameSettings
    {
        private const string VolumeKey = "SoloLeveling.MasterVolume";
        private const string ShakeKey = "SoloLeveling.ScreenShake";
        private const string BestWaveKey = "SoloLeveling.BestWave";
        private const string VictoriesKey = "SoloLeveling.Victories";
        private const string RunsPlayedKey = "SoloLeveling.RunsPlayed";

        public static float MasterVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 0.85f));
            set
            {
                float clamped = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(VolumeKey, clamped);
                PlayerPrefs.Save();
                AudioListener.volume = clamped;
            }
        }

        public static bool ScreenShakeEnabled
        {
            get => PlayerPrefs.GetInt(ShakeKey, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(ShakeKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public static bool FullscreenEnabled
        {
            get => Screen.fullScreen;
            set => Screen.fullScreen = value;
        }

        public static int BestWave => Mathf.Max(0, PlayerPrefs.GetInt(BestWaveKey, 0));
        public static int TotalVictories => Mathf.Max(0, PlayerPrefs.GetInt(VictoriesKey, 0));
        public static int RunsPlayed => Mathf.Max(0, PlayerPrefs.GetInt(RunsPlayedKey, 0));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyOnBoot()
        {
            AudioListener.volume = MasterVolume;
        }

        public static void RecordRunStarted()
        {
            PlayerPrefs.SetInt(RunsPlayedKey, RunsPlayed + 1);
            PlayerPrefs.Save();
        }

        public static void RecordWave(int waveNumber)
        {
            if (waveNumber > BestWave)
            {
                PlayerPrefs.SetInt(BestWaveKey, waveNumber);
                PlayerPrefs.Save();
            }
        }

        public static void RecordVictory()
        {
            PlayerPrefs.SetInt(VictoriesKey, TotalVictories + 1);
            PlayerPrefs.Save();
        }

        public static void ResetRecords()
        {
            PlayerPrefs.DeleteKey(BestWaveKey);
            PlayerPrefs.DeleteKey(VictoriesKey);
            PlayerPrefs.DeleteKey(RunsPlayedKey);
            PlayerPrefs.Save();
        }
    }
}
