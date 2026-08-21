# VLTK Web Bot – Bot cho webgame chạy trong trình duyệt (WebView2)

<p align="center">
  <img src="GameBot_VLTKH5Zalo-logo.png" width="800">
</p>



Khác với VLTK1Bot/VLTK2Bot (attach vào 1 cửa sổ process desktop qua Win32 API:
FindWindow/PostMessage/BitBlt), bản này **nhúng thẳng WebView2** (dùng engine
Edge/Chromium) trực tiếp vào form của bot, rồi tự load URL webgame vào đó.

## Vì sao làm khác VLTK1/VLTK2?

Webgame (canvas HTML5 như VLTK H5 trên zalogames.me) không phải là 1 cửa sổ
Win32 riêng biệt mà là 1 trang web chạy trong trình duyệt → không attach
process kiểu cũ được. WebView2 giải quyết việc này:

- **Chụp ảnh**: dùng `CoreWebView2.CapturePreviewAsync` – chụp đúng nội dung
  đang render, KHÔNG cần cửa sổ ở foreground/active (khác với BitBlt trước đây).
- **Click / nhấn phím**: gửi qua Chrome DevTools Protocol
  (`Input.dispatchMouseEvent`, `Input.dispatchKeyEvent`) – đáng tin cậy hơn
  SendKeys/PostMessage vì đây là đường input "thật" mà Chromium xử lý như
  chuột/bàn phím thật, nhiều game canvas/WebGL sẽ nhận được thay vì bỏ qua
  như synthetic JS event thông thường.
- **Không cần Thread + Invoke()**: mọi thao tác async (`Await ...Async()`) tự
  động quay về UI thread của WinForms, nên KHÔNG còn gặp lỗi kiểu
  "cross-thread operation not valid" hay phải bọc `Invoke()` khắp nơi như bản
  VLTK1/VLTK2 cũ.

## Yêu cầu

1. **.NET 9 SDK** — https://dotnet.microsoft.com/download/dotnet/9.0
2. **WebView2 Runtime** — thường đã có sẵn trên Windows 10/11 (đi kèm Edge).
   Nếu chưa có, tải tại: https://developer.microsoft.com/microsoft-edge/webview2/
3. **tessdata** (OCR tọa độ/tên bản đồ) — cần 2 file trong `libs\tessdata\`:
   - `eng.traineddata`
   - `vie.traineddata` — tải tại: https://github.com/tesseract-ocr/tessdata/raw/main/vie.traineddata

## Cấu trúc thư mục & chức năng từng tệp

```
GameBot_VLTKH5Zalo/
├── VLTKWebBot.vb          Cửa sổ điều khiển chính (UI cấu hình + logic bot)
├── GameForm.vb            Cửa sổ riêng chỉ chứa khung WebView2 (màn hình game)
├── VLTKWebBot.vbproj      File project .NET 9 (SDK-style)
├── build_VLTKWebBot.bat   Script build 1 lệnh (restore + build Release)
├── libs/tessdata/         Dữ liệu ngôn ngữ cho Tesseract OCR (eng, vie)
├── LICENSE                Giấy phép sử dụng mã nguồn
└── .gitattributes         Cấu hình Git (line-ending, v.v.)
```

### `VLTKWebBot.vb`
Toàn bộ **cửa sổ điều khiển** (`VLTKWebBotForm`) và logic của bot. File này
**không đụng trực tiếp WebView2** — mọi thao tác liên quan màn hình game đều
gọi qua các hàm công khai của `GameForm`
(`CaptureFullAsync`/`CdpClickAt`/`CdpPressKey`/`PickRegionAsync`...).
Nội dung chính gồm:

- **`BotProfile`**: class lưu toàn bộ cấu hình (các vùng đã Pick, cài đặt
  Auto Combat, hồi chiêu skill...) ra file JSON để không mất khi tắt/mở lại app.
- **Panel "Vùng chụp (Pick)"**: cấu hình tọa độ X/Y/W/H cho HP, Vàng, V.khóa,
  Bạc, EXP, Tọa độ, Bản đồ và vùng Auto-Attack; mỗi dòng có nút **Pick** (kéo
  chọn vùng trên khung game) và nút **"..."** (lấy mẫu màu chữ để lọc nền khi OCR).
- **Panel "Chỉ số nhân vật"**: hiển thị HP/EXP (thanh bar + số %), Vàng,
  V.khóa, Bạc, Tọa độ, Bản đồ — đọc bằng OCR (Tesseract) mỗi 600ms.
- **Panel "Auto Combat"**: bật/tắt Auto-Attack, Auto-Skill, tự uống thuốc khi
  HP thấp, chỉnh chu kỳ đánh (ms).
- **Panel "Kỹ năng – Hồi chiêu + Nhận diện icon"**: khai báo hồi chiêu (giây)
  cho 5 skill (phím 1–5), tùy chọn Pick thêm vùng icon từng skill + lấy mẫu
  màu "Sẵn sàng" để bot so màu thực tế trước khi bấm (xem mục *Auto-Skill*
  bên dưới).
- **OCR**: đọc số liệu (HP/EXP dạng "hiện tại/tối đa", Vàng, Bạc, Tọa độ, Bản
  đồ) từ ảnh chụp, có lọc theo màu chữ (`ColorKeyContrastInPlace`) để tăng độ
  chính xác khi nền có nhiễu.
- **`ColorSamplerDialog`**: dialog "hút mẫu màu" (eyedropper) — phóng to ảnh
  crop, người dùng bấm đúng pixel cần lấy màu.
- **`Module Program`**: điểm khởi chạy (`Main`) — tạo `GameForm` +
  `VLTKWebBotForm`, đóng 1 trong 2 cửa sổ thì đóng luôn cửa sổ còn lại.

### `GameForm.vb`
Cửa sổ **riêng biệt** chỉ chứa khung WebView2 (màn hình game), tách khỏi cửa
sổ điều khiển để có thể phóng to/resize thoải mái, giúp Pick vùng dễ và chính
xác hơn. Cung cấp các hàm công khai cho `VLTKWebBot.vb` gọi vào:

- `CaptureFullAsync()` — chụp ảnh hiện tại của WebView2.
- `CdpClickAt(x, y)` / `CdpPressKey(vk, key)` — gửi click/phím qua CDP.
- `PickRegionAsync()` / `PickPointAsync()` — mở overlay để người dùng kéo
  chọn vùng (hoặc click 1 điểm), tự quy đổi tỉ lệ nếu cửa sổ đang bị scale
  theo DPI khác 100%.
- Tự khởi tạo WebView2 (`InitWebView`), điều hướng URL, bắn sự kiện
  `LogMessage`/`StatusChanged`/`CoreReadyChanged` để `VLTKWebBotForm` cập nhật
  log/trạng thái mà không cần biết chi tiết bên trong.

### `VLTKWebBot.vbproj`
Project .NET 9 (`net9.0-windows`, WinForms), tham chiếu 2 package:
`Microsoft.Web.WebView2` và `Tesseract`. Có target `CopyAssets` để tự copy
`libs\tessdata` và tạo thư mục `profiles` vào thư mục build sau khi build xong.

### `build_VLTKWebBot.bat`
Script build nhanh: kiểm tra `dotnet` CLI → `dotnet restore` →
`dotnet build -c Release` → copy tessdata vào `build\Release\`.

## Build

```
build_VLTKWebBot.bat
```

## Cách dùng

1. Mở app, nhập URL webgame (vd `https://vltkh5.zalogames.me/play-game`) rồi
   bấm **Load**.
2. Đăng nhập / vào nhân vật như bình thường ngay trong khung WebView2 đó.
3. Bấm các nút **Pick** ở khung "Vùng chụp" (HP/Vàng/V.khóa/Bạc/EXP/Tọa
   độ/Bản đồ) rồi **kéo chọn vùng trực tiếp trên khung web** — tọa độ là tọa
   độ NỘI BỘ trong WebView2 (không phải tọa độ màn hình), nên sẽ ổn định dù
   bạn di chuyển/resize cửa sổ app.
4. Bấm **Pick** ở dòng **"Atk"** rồi **kéo chọn 1 vùng** quanh khu vực nhân
   vật/mob thường đứng — mỗi lượt Auto-Attack bot sẽ click **ngẫu nhiên 1
   điểm trong vùng này** (kéo vùng càng rộng thì càng dễ "dò trúng" nếu mục
   tiêu bị lệch, kéo hẹp lại gần như 1 điểm thì hoạt động như click cố định).
5. (Tuỳ chọn, để Auto-Skill chính xác hơn) Ở khung "Kỹ năng", với mỗi skill:
   bấm **Pick** cạnh "Icon" để chọn đúng vùng icon skill đó trên UI game, sau
   đó bấm **"..."** **đúng lúc icon đang sáng (dùng được)** để lấy mẫu màu
   "Sẵn sàng". Từ lúc đó bot sẽ chụp ảnh thật và so màu icon trước khi bấm,
   thay vì chỉ mù theo số giây hồi chiêu khai tay. Skill nào **không** Pick
   icon thì vẫn chạy thuần theo timer như cũ.
6. Tick **Auto-Attack** / **Auto-Skill** / **Dùng đạn khi HP thấp** theo nhu
   cầu, chỉnh chu kỳ đánh (ms) và các skill 1–5 muốn dùng.
7. Bấm **START** để bot bắt đầu chạy, **STOP** để dừng.
8. Bấm **Lưu Profile** / **Tải Profile** để lưu lại (hoặc nạp lại) toàn bộ
   các vùng đã Pick + cài đặt — profile được tự lưu cả khi đóng app.

## Lưu ý về tọa độ Pick

Tọa độ trong "Vùng chụp" là tọa độ **tương đối với khung WebView2** (góc
trên-trái = 0,0), KHÔNG phải tọa độ màn hình. Nếu bạn resize cửa sổ app hoặc
WebView2, cần Pick lại vì nội dung trang web có thể render lại với vị trí
khác (tùy trang có responsive hay không).

## Hạn chế / chưa làm

So với VLTK1Bot/VLTK2Bot, bản WebView2 này **chưa có**:

- OpenCV Detect (nhận diện Mob/Item/NPC qua template PNG) — Auto-Skill hiện
  chỉ nhận diện "sẵn sàng hay không" qua màu icon, chưa nhận diện mob/mục tiêu.
- Record / Replay farming route.

## Nhật ký phát triển

- **Khung xương ban đầu (MVP)**: dựng kiến trúc 2 cửa sổ (GameForm +
  VLTKWebBotForm), chụp ảnh qua `CapturePreviewAsync`, click/phím qua CDP,
  đọc HP/EXP/Vàng/Bạc/Tọa độ/Bản đồ bằng OCR, Auto-Attack theo 1 điểm cố
  định, Auto-Skill theo hồi chiêu khai tay.
- **Lưu/tải Profile (JSON)**: thêm `BotProfile` + Lưu/Tải để không bị mất
  toàn bộ vùng Pick và cài đặt mỗi lần mở lại app (trước đó Auto-Attack luôn
  reset về điểm mặc định (400,300) không liên quan gì đến nhân vật).
- **Sửa lỗi quy đổi DPI khi Pick vùng**: `PickRegionAsync`/`PickPointAsync`
  tự tính `scaleX`/`scaleY` giữa kích thước overlay hiển thị và kích thước
  ảnh chụp thật, tránh vùng Pick bị lệch khi Windows đang scale màn hình khác
  100%.
- **Cải thiện OCR**: thêm lọc theo màu chữ (`ColorKeyContrastInPlace`) thay
  cho stretch-contrast cũ, thêm `ColorSamplerDialog` để lấy mẫu màu chữ tay,
  thêm chức năng **Debug: Lưu ảnh crop** để xem trực tiếp vùng đã Pick + ảnh
  đã qua xử lý khi OCR đọc sai.
- **Tách HP/EXP thành phân số chính xác**: đọc chuỗi dạng "hiện tại/tối đa"
  rồi tính % bằng `Double` (thay vì đoán qua màu pixel của thanh bar), tránh
  sai lệch khi bar có viền/bóng/gradient.
- **(Bản này) Auto-Attack theo vùng thay vì 1 điểm cố định**: đổi Pick từ
  "1 điểm" sang "kéo chọn 1 vùng"; mỗi lượt đánh bot click ngẫu nhiên 1 điểm
  trong vùng đó để tăng khả năng trúng mục tiêu bị lệch khỏi vị trí cũ.
- **(Bản này) Auto-Skill nhận diện icon theo màu**: thêm Pick vùng icon +
  lấy mẫu màu "Sẵn sàng" cho từng skill; nếu đã Pick, bot chụp ảnh thật và so
  màu icon trước khi bấm thay vì chỉ dựa vào bộ đếm giờ hồi chiêu khai tay
  (vốn dễ bị lệch nếu hồi chiêu thật đổi do lag/mất mana/bị khống chế). Có
  thêm "Độ nhạy màu" để chỉnh ngưỡng so màu. Tương thích ngược hoàn toàn với
  profile cũ (chưa Pick icon → chạy đúng như bản trước).
