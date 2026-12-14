# Polish T3 — audio + skill VFX, owner listening/viewing record

Date: 2026-12-14 · Branch: polish/post-playtest · Mode: Editor Play Mode (owner's machine)

| Round | What the owner heard / saw | Fix |
|---|---|---|
| 1 | Battle music silent until the first card pick; slash sounded like a knife being sharpened while Kaelen punches; card skills silent; Animator "Parameter 'Hash 1654612129' does not exist" warnings | AudioDirector keeps a track requested before its Start; synthesized punch whoosh; 6 card-skill sounds; EnemyAnimator only fires triggers the controller has |
| 2 | Unity "FSBTool ERROR: Failed decoding audio clip" on ffmpeg-encoded .ogg files | All edited audio saved as WAV |
| 3 | "đã ok rồi"; asked for a Q sound, boss skill sounds, a better rotating trap | Layered Soul Burst sound, BossCast + BossSlam, plasma-blade trap (screenshot `02b-trap-plasma-v1.webp`) |
| 4 | Asked for spinning tip rings, electric arcs, per-skill animations, a faster way to test | Done; F1 playtest panel |
| 5 | "ok rồi" | — |

Volumes: kept at the AudioConfig defaults; the owner asked for no changes.
Not captured: screenshots of the per-skill VFX (owner approved in words only).
