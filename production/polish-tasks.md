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
- [ ] 3.1 `AudioConfig` (ScriptableObject trong `Assets/Data/`): clip, âm lượng nhạc/SFX, độ lệch pitch ngẫu nhiên
- [ ] 3.2 Bộ phát âm thanh: nhạc có crossfade + pool SFX, tôn trọng `GameSettings.MasterVolume`, không singleton tĩnh
- [ ] 3.3 Nhạc nền: menu, trong trận, boss (chuyển khi boss xuất hiện)
- [ ] 3.4 SFX người chơi: chém, trúng đòn, dash, Soul Burst, bị thương
- [ ] 3.5 SFX quái/boss: quái chết, VolatileHusk nổ, đạn VoidCaster, cảnh báo đòn boss
- [ ] 3.6 SFX tiến trình: bắt đầu wave, hết wave, chọn thẻ, thắng, thua
- [ ] 3.7 Play Mode nghe thử một ván, cân lại âm lượng; ghi kết quả → `production/qa/evidence/polish/03-audio.md`

## T4. Chơi thử tổng thể

- [ ] 4.1 Một ván đầy đủ trong Play Mode sau T1–T3: menu → wave 1–10 → boss → màn kết; ghi lỗi mới vào cuối file này

---

## Lỗi / ghi chú phát sinh

_(trống)_
