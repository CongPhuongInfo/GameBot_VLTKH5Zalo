# VLTK Web Bot - cho webgame chay trong trinh duyet (WebView2)

Khac voi VLTK1Bot/VLTK2Bot (attach vao 1 cua so process desktop qua Win32 API:
FindWindow/PostMessage/BitBlt), ban nay **nhung thang WebView2** (dung engine
Edge/Chromium) truc tiep vao form cua bot, roi tu load URL webgame vao do.

## Vi sao lam khac VLTK1/VLTK2?
Webgame (canvas HTML5 nhu VLTK H5 tren zalogames.me) khong phai la 1 cua so
Win32 rieng biet ma la 1 trang web chay trong trinh duyet -> khong attach process
kieu cu duoc. WebView2 giai quyet viec nay:
- **Chup anh**: dung `CoreWebView2.CapturePreviewAsync` - chup dung noi dung dang
  render, KHONG can cua so o foreground/active (khac voi BitBlt truoc day).
- **Click / nhan phim**: gui qua Chrome DevTools Protocol (`Input.dispatchMouseEvent`,
  `Input.dispatchKeyEvent`) - dang tin cay hon SendKeys/PostMessage vi day la
  duong dan input "that" ma Chromium xu ly nhu chuot/ban phim那 那那t, nhieu game
  canvas/WebGL se nhan duoc thay vi bo qua nhu synthetic JS event thong thuong.
- **Khong can Thread + Invoke()**: moi thao tac async (`Await ...Async()`) tu dong
  quay ve UI thread cua WinForms, nen KHONG con gap loi kieu "cross-thread
  operation not valid" hay phai boc `Invoke()` khap noi nhu ban VLTK1/VLTK2 cu.

## Yeu cau
1. **.NET 9 SDK** — https://dotnet.microsoft.com/download/dotnet/9.0
2. **WebView2 Runtime** — thuong da co san tren Windows 10/11 (di kem Edge).
   Neu chua co, tai tai: https://developer.microsoft.com/microsoft-edge/webview2/
3. **tessdata** (OCR toa do/ten ban do) — giong VLTK1/VLTK2, can 2 file trong
   `libs\tessdata\`:
   - `eng.traineddata`
   - `vie.traineddata` — tai tai: https://github.com/tesseract-ocr/tessdata/raw/main/vie.traineddata

## Build
```
build_VLTKWebBot.bat
```

## Cach dung
1. Mo app, nhap URL webgame (vd `https://vltkh5.zalogames.me/play-game`) roi bam **Load**.
2. Dang nhap / vao nhan vat nhu binh thuong ngay trong khung WebView2 do.
3. Bam cac nut **Pick** o khung "Vung chup" (HP/MP/EXP/Toa do/Ban do) roi **keo chon
   vung truc tiep tren khung web ben trai** - toa do la toa do NOI BO trong
   WebView2 (khong phai toa do man hinh), nen se on dinh du ban di chuyen/resize
   cua so app.
4. Bam **Pick** o "Diem click Auto-Attack" roi **click 1 phat** vao vi tri muon
   bot bam khi Auto-Attack (vd giua man hinh nhan vat, hoac vao mob).
5. Tick **Auto-Attack** / **Auto-Skill** / **Dung dan khi HP thap** theo nhu cau,
   chinh chu ky (ms) va cac skill 1-5 muon dung.
6. Bam **START** de bot bat dau chay, **STOP** de dung.

## Han che / Chua lam trong ban dau nay (MVP)
So voi VLTK1Bot/VLTK2Bot, ban WebView2 nay **CHUA co**:
- OpenCV Detect (nhan dien Mob/Item/NPC qua template PNG)
- Record / Replay farming route
- Luu/tai Profile (JSON) cho cac vung da Pick

Day la ban khung (skeleton) de kiem chung kien truc WebView2 hoat dong dung
truoc (capture anh, click that vao game, doc HP/MP/EXP, OCR toa do/ban do) -
neu on dinh minh se bo sung tiep cac phan con thieu o tren giong nhu da lam
voi VLTK1/VLTK2.

## Luu y ve toa do Pick
Toa do trong "Vung chup" la toa do **tuong doi voi khung WebView2** (goc tren-
trai = 0,0), KHONG phai toa do man hinh. Neu ban resize cua so app hoac WebView2,
can Pick lai vi noi dung trang web co the render lai voi vi tri khac (tuy trang
co responsive hay khong).
