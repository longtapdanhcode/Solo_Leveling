# Audio credits

Every file under `Assets/Audio/` comes from the sources below. Added 2026-12-14 (production/polish-tasks.md T3).
Folder layout is read by **Tools → MicroArena → Setup Audio (Arena + Main Menu)** (`AudioSceneSetup.cs`).

## Music (`Music/`)

| File | Used for | Source | Author | Licence |
|---|---|---|---|---|
| `Menu.wav` | Main menu | "Singularity" (calm version), https://opengameart.org/content/singularity-0 | vitalezzz | CC0 |
| `Battle.wav` | Waves 1–10 | "Singularity" (action version), same page | vitalezzz | CC0 |
| `Boss.ogg` | First boss | "Fast fight / battle music", https://opengameart.org/content/fast-fight-battle-music | Ville Nousiainen / Xythe / mutkanto | CC0 (per search listing; **owner to confirm on the page**) |
| `FinalBoss.ogg` | Final boss | "Open Warfare (Ruskerdax & DavidKBD)" remix, https://opengameart.org/content/open-warfare-ruskerdax-davidkbd | glitchart; contains "Open Warfare" by Ruskerdax (CC0) and "System Glitch" & "Maximum Blitz" by DavidKBD from "Street Beat, Electronic/Techno Music Pack" (https://davidkbd.itch.io/street-beat-electronictechno-music-pack, CC-BY 4.0) | **CC-BY 4.0** |

**Attribution required (CC-BY 4.0):** `FinalBoss.ogg` must be credited wherever the game is shown or shipped, e.g.
"Open Warfare (Ruskerdax & DavidKBD)" remix by glitchart, includes music by Ruskerdax and DavidKBD — CC-BY 4.0.

`Menu.wav` and `Battle.wav` are the original 24-bit WAVs converted to 16-bit (lossless enough, loop without the MP3 start
gap); Unity compresses them to Vorbis on import. `Boss.ogg` and `FinalBoss.ogg` are the original files.
ffmpeg's built-in Vorbis encoder is experimental and its files failed to import in Unity ("FSBTool ERROR: Failed
decoding audio clip"), so every file edited here is saved as WAV.

## Sound effects (`Sfx/<event>/`)

All by **Kenney** (www.kenney.nl), **CC0** (each pack's `License.txt`: "Creative Commons Zero, CC0").

| Pack | Page | Files used → event folder |
|---|---|---|
| Impact Sounds | https://kenney.nl/assets/impact-sounds | `impactPunch_medium_*` → Hit · `impactPunch_heavy_*` → PlayerHurt · `impactSoft_heavy_*` → EnemyDeath · `impactBell_heavy_*` → BossSpawn |
| Sci-Fi Sounds | https://kenney.nl/assets/sci-fi-sounds | `forceField_000/001` + `explosionCrunch_001/002` + `lowFrequency_explosion_000/001` layered → SoulBurst (`soulBurst_*.wav`) · `spaceEngineLarge_000-002` (trimmed) + `forceField_002-004` (pitched down), −8 dB → BossCast (`bossCast_*.wav`) · `explosionCrunch_002-004` (pitched down) layered on Impact `impactPlate_heavy_000-002` → BossSlam (`bossSlam_*.wav`) · `explosionCrunch_*` → HuskExplode · `laserSmall_*` → CasterShot · `forceField_*` → BossTelegraph · `laserLarge_*` → SkillChain · `laserRetro_*` → SkillMeteorCast · `thrusterFire_000/002/004` trimmed to 0.45 s → SkillBurn (`fireCrackle_*.wav`) · `explosionCrunch_000-002` pitched down 28 % → SkillMeteorImpact (`meteorImpact_*.wav`) · `computerNoise_000-002` trimmed to 0.5 s, −8 dB → SkillDecoy (`hologram_*.wav`) |
| RPG Audio | https://kenney.nl/assets/rpg-audio | `cloth1-4` → Dash |
| Interface Sounds | https://kenney.nl/assets/interface-sounds | `confirmation_002/004` → CardPick · `tick_*` → UiHover · `click_*` → UiClick · `maximize_005` → UiStart · `glass_*` → SkillDrain |
| Music Jingles | https://kenney.nl/assets/music-jingles | `jingles_HIT11` → WaveStart · `jingles_HIT09` → WaveClear · `jingles_HIT15` → Victory · `jingles_HIT03` → Defeat · `jingles_STEEL07` → Revive |

## Made for this project

`Sfx/Slash/whoosh_1-3.wav` (punch swing) were synthesized with ffmpeg from filtered pink noise for this project
(2026-12-14); no third-party material, released with the project.

Choices were made from file names and lengths, not by ear: swap files inside an event folder and re-run the setup
command to change a sound.
