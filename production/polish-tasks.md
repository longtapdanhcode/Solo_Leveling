# Polish Tasks — Micro Arena Survivor

> **Quy tắc:** đọc lại file này trước mỗi lần làm. Task xong thì tick `[x]` và ghi `— DONE (YYYY-MM-DD, commit)`.
> Demo chạy bằng Play Mode trong Editor, không cần build. Mỗi thay đổi nhìn thấy được phải có ảnh chụp trong
> `production/qa/evidence/polish/`.

**Tạo:** 2026-12-14 · **Nguồn:** owner playtest trong Editor (logic gameplay OK)

---

## T1. Tiêu đề menu chính bị chồng chữ

**Hiện trạng:** "SOLO-LEVELING" (88pt, giãn chữ 2.5) không vừa khung 720px, TMP ngắt dòng ở dấu "-" thành 2 dòng
và tràn lên badge "HỆ THỐNG THỢ SĂN" và xuống subtitle "ĐẤU TRƯỜNG NGẦM...".
Code: `Assets/Scripts/UI/MainMenuController.cs` → `BuildHeader()` (~dòng 343–377); `UiKit.CreateText` bật wrapping + overflow.

- [x] 1.1 Title và TitleShadow: tắt ngắt dòng, tự co cỡ chữ (auto-size, tối đa 88) để luôn nằm trên 1 dòng trong khung
      — DONE (2026-12-14, chưa commit): `UiKit.FitOneLine`; nguyên nhân là căn giữa dọc nên 2 dòng tràn cả lên lẫn xuống
- [x] 1.1b Cùng lỗi ở chỗ khác: footer "KỶ LỤC… LƯỢT CHƠI: 1" rớt số xuống dòng, badge, subtitle, tiêu đề các ô menu
      → cũng dùng `FitOneLine` — DONE (2026-12-14, chưa commit)
- [x] 1.2 Kiểm tra khoảng cách badge → title → divider → subtitle không đè nhau ở 16:9 và cửa sổ Game "Free Aspect"
      — DONE (2026-12-14): Free Aspect ở cửa sổ nhỏ và phóng to, title 1 dòng, footer 1 dòng
- [x] 1.3 Play Mode, chụp ảnh menu → `production/qa/evidence/polish/01-menu-title.png`
      (+ `01-menu-title-small-window.png`) — DONE (2026-12-14, owner chụp)

## T2. Sàn đấu chưa tự nhiên (vòng tròn răng cưa, lộ ô vuông)

**Hiện trạng:** `GenerateArenaFloorTexture` vẽ 1024px cho 40m (~4cm/pixel), mỗi đường neon là điều kiện đúng/sai
(không khử răng cưa) nên vòng tròn có bậc thang; texture bị nén DXT nên emission vỡ khối; bloom làm rõ thêm.
Code: `Assets/Scripts/Gameplay/Editor/ArenaEnvironmentBuilder.cs` → `GenerateArenaFloorTexture`, `SaveTexture`.

- [x] 2.1 Vẽ đường neon bằng khoảng cách mềm (smoothstep) → viền tròn mượt: vòng 1.85/6/14m, bát giác, nan hoa, vạch chia, viền ngoài
      — DONE (2026-12-14, chưa commit): `GenerateArenaFloorTextures` + helper `Line/Band/Stripe/BoxCoverage`; thêm quầng sáng nhẹ quanh vòng sáng nhất
- [x] 2.2 Tăng texture sàn lên 2048, import không nén (hoặc chất lượng cao), lọc trilinear cho albedo + emission
      — DONE (2026-12-14, chưa commit): `SaveTexture(highQuality)` = CompressedHQ + Trilinear
- [x] 2.3 Thêm chi tiết: tấm sàn 2m có sắc độ hơi khác nhau, khe nối có vát, vết xước/mòn nhẹ, độ bóng ướt (smoothness map)
      — DONE (2026-12-14, chưa commit): smoothness nằm ở alpha của albedo (`UseAlbedoAlphaSmoothness`), vũng ướt bóng 0.88
- [x] 2.4 Chạy lại Tools → MicroArena → Build Night City Arena Map, chụp ảnh trong Play Mode → `production/qa/evidence/polish/02-arena-floor.png`
      — DONE (2026-12-14, owner chụp): build không lỗi (`02-arena-floor-build-log.png`), viền tròn mượt, lộ tấm sàn 2 m và vết loang

## T3. Nhạc nền và âm thanh hiệu ứng

**Hiện trạng:** chưa có file âm thanh nào trong project. Chỉ menu có vài tiếng "bíp" sinh bằng code
(`MainMenuController.CreateToneClip`). Trong trận hoàn toàn im lặng. Thanh âm lượng dùng `GameSettings.MasterVolume`.

- [x] 3.0 **Chốt nguồn âm thanh**: file miễn phí giấy phép CC0 (Kenney, OpenGameArt…); hỏi owner trước khi tải từng gói,
      ghi nguồn + giấy phép vào `Assets/Audio/CREDITS.md` — DONE (2026-12-14, owner chọn)
- [x] 3.0b Owner tải file về `~/Downloads/ck-audio/` (5 gói Kenney CC0; nhạc OpenGameArt). Owner quyết "sài hết":
      nhận cả bản remix CC-BY 4.0 (`FinalBoss.ogg`, cần ghi tên tác giả). `fight.ogg` chưa xác nhận giấy phép.
      — DONE (2026-12-14)
- [x] 3.1 `AudioConfig` (ScriptableObject trong `Assets/Data/`): clip, âm lượng nhạc/SFX, độ lệch pitch ngẫu nhiên
      — DONE code (2026-12-14, chưa commit, chưa biên dịch trong Unity): `Gameplay/Config/AudioConfig.cs`
- [x] 3.2 Bộ phát âm thanh: nhạc có crossfade + pool SFX, tôn trọng `GameSettings.MasterVolume`, không singleton tĩnh
      — DONE code: `Gameplay/Audio/AudioDirector.cs` + `SfxLimiter.cs` (chặn 1 tiếng phát chồng nhiều lần cùng lúc)
- [x] 3.3 Nhạc nền: menu, trong trận, boss (chuyển khi boss xuất hiện) — code xong (`ArenaAudio`, menu `SetAudio`), chờ file
- [x] 3.4 SFX người chơi: chém, trúng đòn, dash, Soul Burst, bị thương, hồi sinh — DONE (2026-12-14, owner nghe và duyệt)
- [x] 3.5 SFX quái/boss: quái chết, VolatileHusk nổ, đạn VoidCaster, cảnh báo đòn boss — code xong (`WaveDirector.OnEnemySpawned`), chờ file
- [x] 3.6 SFX tiến trình: bắt đầu wave, hết wave, chọn thẻ, thắng, thua — DONE (2026-12-14, owner nghe và duyệt)
- [x] 3.6b Chép file vào `Assets/Audio/Music/{Menu,Battle,Boss,FinalBoss}.ogg` và `Assets/Audio/Sfx/<SfxId>/` (19/19 sự kiện),
      ghi `Assets/Audio/CREDITS.md` — DONE (2026-12-14, chưa commit). Thêm track `FinalBoss` cho boss thứ 2 của run.
- [x] 3.6d Sửa sau lần nghe đầu (2026-12-14, owner báo): nhạc trận không phát tới lần chọn thẻ đầu (AudioDirector.Start ghi đè
      nhạc wave 1 → giữ track đã yêu cầu); tiếng chém kiểu mài dao trong khi Kaelen đấm tay → tiếng vụt quấn tự tổng hợp;
      thêm tiếng 6 chiêu thẻ (`CardEffectRunner.OnSkillTriggered`: thiêu đốt, sét lan, hút máu, gọi/rơi thiên thạch, hologram);
      cảnh báo Animator "Parameter 'Hash 1654612129' does not exist" (trigger Hit thiếu trong controller quái) → chỉ gọi trigger có thật
      — DONE code, chưa commit
- [x] 3.6e Unity báo "FSBTool ERROR: Failed decoding audio clip" cho các file .ogg do ffmpeg mã hóa (bộ Vorbis thử nghiệm)
      → đổi sang WAV: nhạc Menu/Battle (36 MB mỗi file), 12 SFX tự chỉnh; FinalBoss dùng file ogg gốc — DONE (2026-12-14)
- [x] 3.6f Owner nghe ván 2 (2026-12-14): "đã ok", xin thêm — Q nghe không rõ (tiếng nổ quá trầm cho loa laptop) → tiếng
      ghép 3 lớp; boss: thêm tiếng niệm chiêu (BossCast) và tiếng đòn rơi trúng (BossSlam, `BossBase.OnTelegraphLanded`)
      — DONE code, chưa commit
- [x] 2.5 Thanh quét xoay (RotatingTrap, wave 8+) nhìn đẹp và ngầu hơn → `RotatingTrapVisual`: lưỡi plasma phát sáng,
      vệt quét trên sàn, trục kim loại + vòng neon quay ngược, tia lửa ở hai đầu. Va chạm/sát thương giữ nguyên.
      — v1 owner duyệt (ảnh `production/qa/evidence/polish/02b-trap-plasma-v1.webp`). v2 (2026-12-14): bánh răng hai đầu
      quay như trục giữa, sét giật chạy dọc lưỡi — DONE, owner duyệt "ok rồi" (2026-12-14), chưa commit
- [x] 2.6 Hiệu ứng chiêu thẻ có chuyển động riêng (owner: "chỉ khác màu, đơn điệu") → `CardSkillVfx.Signatures.cs`:
      lửa bốc lên + tàn lửa (Thiêu Đốt), máu văng rơi + xoáy máu (Huyết Xoáy), sét giật trên vệt chém (Lôi Chấn),
      mảnh vàng + sóng sàn (Sức Mạnh), hư vô hút vào (Cuồng Nộ), mảnh đá + sóng bụi + vết cháy + lửa sàn (Thiên Thạch),
      ô vuông hologram nhiễu (Phân Thân); hiệu ứng chọn thẻ riêng cho từng thẻ — DONE, owner duyệt "ok rồi" (2026-12-14, chưa có ảnh evidence), chưa commit
- [x] 3.6c Owner chạy **Tools → MicroArena → Setup Audio (Arena + Main Menu)** (Console phải báo 4/4 music, 27/27 SFX)
- [x] 3.7 Play Mode nghe thử một ván, cân lại âm lượng; ghi kết quả → `production/qa/evidence/polish/03-audio.md` — DONE (2026-12-14)

### Công cụ test nhanh (owner yêu cầu 2026-12-14: "chơi từng màn lâu quá")
- [x] PlaytestPanel (`Gameplay/Waves/PlaytestPanel.cs`): trong Play Mode ở scene Arena bấm **F1** → nhảy tới wave bất kỳ
      (wave boss có đánh dấu), thêm thẻ bất kỳ ngay lập tức, bật/tắt bất tử. Chỉ chạy trong Editor và bản dev
      (`Debug.isDebugBuild`), tự gắn khi scene load, không sửa scene — DONE code, chưa commit


## T4. Chơi thử tổng thể

- [ ] 4.1 Một ván đầy đủ trong Play Mode sau T1–T3: menu → wave 1–10 → boss → màn kết; ghi lỗi mới vào cuối file này

---

## Lỗi / ghi chú phát sinh

_(trống)_
