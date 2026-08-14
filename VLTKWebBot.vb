Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text.Json
Imports System.Text.Json.Serialization
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Microsoft.Web.WebView2.Core
Imports Microsoft.Web.WebView2.WinForms
Imports Tesseract

' ============================================================================
'  VLTKWebBot - Bot cho webgame VLTK chay trong trinh duyet (HTML5/Canvas)
'  Khac voi VLTK1Bot/VLTK2Bot (attach vao process desktop qua Win32 API),
'  ban nay NHUNG thang WebView2 (Edge/Chromium) truc tiep vao form, nen:
'   - Khong can FindWindow/PostMessage/BitBlt tu cua so ngoai
'   - Chup anh qua CoreWebView2.CapturePreviewAsync (khong can window active)
'   - Click/phim gui qua Chrome DevTools Protocol (CDP) -> tin cay hon SendKeys
'   - Toan bo await chay tren UI thread cua WinForms -> KHONG can Invoke() nhu
'     ban cu (vi khong dung Thread rieng), don gian hoa rat nhieu code.
' ============================================================================

Public Class VLTKWebBotForm
    Inherits Form

#Region "Fields - WebView2 & UI khung"
    Private wv         As WebView2
    Private txtUrl      As TextBox
    Private btnGo       As Button
    Private btnStart    As Button
    Private lblStatus   As Label
    Private txtLog      As TextBox

    Private _running       As Boolean = False
    Private _coreReady     As Boolean = False
    Private _lastFullCap   As Bitmap = Nothing
    Private _ocrEngine     As TesseractEngine = Nothing
#End Region

#Region "Fields - Vung chup (Pick)"
    ' Toa do luon la toa do NOI BO trong WebView2 (0,0 = goc tren-trai cua control)
    ' vi khong con khai niem "cua so game ngoai" nua.
    Private txtHpX As TextBox, txtHpY As TextBox, txtHpW As TextBox, txtHpH As TextBox, btnPickHp As Button
    Private txtVangX As TextBox, txtVangY As TextBox, txtVangW As TextBox, txtVangH As TextBox, btnPickVang As Button
    Private txtVkhoaX As TextBox, txtVkhoaY As TextBox, txtVkhoaW As TextBox, txtVkhoaH As TextBox, btnPickVkhoa As Button
    Private txtBacX As TextBox, txtBacY As TextBox, txtBacW As TextBox, txtBacH As TextBox, btnPickBac As Button
    Private txtExpX As TextBox, txtExpY As TextBox, txtExpW As TextBox, txtExpH As TextBox, btnPickExp As Button
    Private txtCoordX As TextBox, txtCoordY As TextBox, txtCoordW As TextBox, txtCoordH As TextBox, btnPickCoord As Button
    Private txtMapX As TextBox, txtMapY As TextBox, txtMapW As TextBox, txtMapH As TextBox, btnPickMap As Button
    Private btnPickAtk As Button
    Private lblAtkPoint As Label
    Private _atkPoint As System.Drawing.Point = New System.Drawing.Point(400, 300)

    Private _pickMode    As String = ""   ' "hp","mp","exp","coord","map","atk"
    Private _pickOverlay As Panel = Nothing
    Private _pickShot    As Bitmap = Nothing
#End Region

#Region "Fields - Chi so nhan vat"
    Private pbHp As ProgressBar, pbExp As ProgressBar
    Private lblHpVal As Label, lblExpVal As Label
    Private lblHpNum As Label, lblExpNum As Label
    Private lblVangVal As Label, lblVkhoaVal As Label, lblBacVal As Label
    Private lblCoordVal As Label, lblMapVal As Label
    Private _ocrStatCounter As Integer = 0
#End Region

#Region "Fields - Auto Combat"
    Private chkAutoAttack   As CheckBox
    Private chkAutoSkill    As CheckBox
    Private clbSkills       As CheckedListBox
    Private chkUseHpPotion  As CheckBox
    Private numHpPotionPct  As NumericUpDown
    Private txtHpPotionKey  As TextBox
    Private numAtkIntervalMs As NumericUpDown
#End Region

#Region "Fields - Timer"
    Private tmrStat As Timer
    Private tmrAuto As Timer
#End Region

    Public Sub New()
        Me.Text = "VLTK Web Bot (WebView2)"
        Me.Size = New System.Drawing.Size(1340, 1090)
        Me.StartPosition = FormStartPosition.CenterScreen
        Me.FormBorderStyle = FormBorderStyle.Sizable
        BuildUI()
        InitOcr()
        AddHandler Me.Shown, AddressOf OnFormShown
        AddHandler Me.FormClosing, AddressOf OnFormClosingHandler
    End Sub

#Region "UI Layout"
    Private Sub BuildUI()
        Dim y As Integer = 8

        ' ── Thanh dia chi ──────────────────────────────────────────
        Dim lblUrl As New Label() With {.Text = "URL:", .Location = New System.Drawing.Point(8, y + 4), .Size = New System.Drawing.Size(32, 18)}
        txtUrl = New TextBox() With {.Location = New System.Drawing.Point(44, y), .Size = New System.Drawing.Size(760, 24),
                                      .Text = "https://vltkh5.zalogames.me/play-game"}
        btnGo = New Button() With {.Text = "Load", .Location = New System.Drawing.Point(812, y - 1), .Size = New System.Drawing.Size(70, 26)}
        AddHandler btnGo.Click, AddressOf OnGoClick
        btnStart = New Button() With {.Text = "START", .Location = New System.Drawing.Point(890, y - 1), .Size = New System.Drawing.Size(90, 26),
                                       .BackColor = Color.FromArgb(60, 140, 60), .ForeColor = Color.White}
        AddHandler btnStart.Click, AddressOf OnStartStopClick
        Dim btnDebugSave As New Button() With {.Text = "Debug: Luu anh crop", .Location = New System.Drawing.Point(1080, y - 1), .Size = New System.Drawing.Size(150, 26)}
        AddHandler btnDebugSave.Click, AddressOf OnDebugSaveClick
        lblStatus = New Label() With {.Text = "[chua ket noi]", .Location = New System.Drawing.Point(990, y + 4), .Size = New System.Drawing.Size(180, 18)}
        Me.Controls.AddRange({lblUrl, txtUrl, btnGo, btnStart, btnDebugSave, lblStatus})
        y += 32

        ' ── WebView2 control ───────────────────────────────────────
        wv = New WebView2() With {.Location = New System.Drawing.Point(8, y), .Size = New System.Drawing.Size(950, 560)}
        Me.Controls.Add(wv)

        ' ── Panel ben phai: Vung chup (Pick) ──────────────────────
        Dim grpPick As New GroupBox() With {.Text = "Vung chup (X, Y, W, H)  [toa do trong WebView2]",
                                             .Location = New System.Drawing.Point(966, y),
                                             .Size = New System.Drawing.Size(354, 560),
                                             .ForeColor = Color.FromArgb(140, 130, 100)}
        Me.Controls.Add(grpPick)
        Dim py As Integer = 20
        AddPickRow(grpPick, "HP", py, txtHpX, txtHpY, txtHpW, txtHpH, btnPickHp, "hp") : py += 32
        AddPickRow(grpPick, "Vang", py, txtVangX, txtVangY, txtVangW, txtVangH, btnPickVang, "vang") : py += 32
        AddPickRow(grpPick, "V.khoa", py, txtVkhoaX, txtVkhoaY, txtVkhoaW, txtVkhoaH, btnPickVkhoa, "vkhoa") : py += 32
        AddPickRow(grpPick, "Bac", py, txtBacX, txtBacY, txtBacW, txtBacH, btnPickBac, "bac") : py += 32
        AddPickRow(grpPick, "EXP", py, txtExpX, txtExpY, txtExpW, txtExpH, btnPickExp, "exp") : py += 32
        AddPickRow(grpPick, "Toa do", py, txtCoordX, txtCoordY, txtCoordW, txtCoordH, btnPickCoord, "coord") : py += 32
        AddPickRow(grpPick, "Ban do", py, txtMapX, txtMapY, txtMapW, txtMapH, btnPickMap, "map") : py += 32

        Dim lblAtkTitle As New Label() With {.Text = "Diem click Auto-Attack:", .Location = New System.Drawing.Point(10, py + 6), .Size = New System.Drawing.Size(150, 18)}
        lblAtkPoint = New Label() With {.Text = "(400, 300)", .Location = New System.Drawing.Point(162, py + 6), .Size = New System.Drawing.Size(90, 18)}
        btnPickAtk = New Button() With {.Text = "Pick", .Location = New System.Drawing.Point(256, py + 2), .Size = New System.Drawing.Size(80, 24)}
        AddHandler btnPickAtk.Click, Sub() StartPick("atk")
        grpPick.Controls.AddRange({lblAtkTitle, lblAtkPoint, btnPickAtk})
        py += 34

        Dim lblNote As New Label() With {.Text = "* Bam Pick roi keo chon vung (hoac 1 diem cho Auto-Attack) truc tiep tren khung web ben trai.",
                                          .Location = New System.Drawing.Point(10, py + 4), .Size = New System.Drawing.Size(336, 34),
                                          .ForeColor = Color.Gray, .Font = New Font("Segoe UI", 7.5)}
        grpPick.Controls.Add(lblNote)

        y += 568

        ' ── Chi so nhan vat ────────────────────────────────────────
        Dim grpStat As New GroupBox() With {.Text = "Chi so nhan vat",
                                             .Location = New System.Drawing.Point(8, y),
                                             .Size = New System.Drawing.Size(1312, 106),
                                             .ForeColor = Color.FromArgb(140, 130, 100)}
        Me.Controls.Add(grpStat)
        AddStatRow(grpStat, "HP", 8, 16, Color.FromArgb(220, 60, 60), pbHp, lblHpVal, lblHpNum)
        AddStatRow(grpStat, "EXP", 8, 46, Color.FromArgb(220, 180, 40), pbExp, lblExpVal, lblExpNum)
        AddNumRow(grpStat, "Vang:", 300, 18, Color.FromArgb(230, 200, 60), lblVangVal)
        AddNumRow(grpStat, "V.khoa:", 300, 38, Color.FromArgb(230, 200, 60), lblVkhoaVal)
        AddNumRow(grpStat, "Bac:", 300, 58, Color.FromArgb(200, 200, 210), lblBacVal)

        Dim lCoord As New Label() With {.Text = "Toa do:", .Location = New System.Drawing.Point(560, 18), .Size = New System.Drawing.Size(64, 18)}
        lblCoordVal = New Label() With {.Text = "(?, ?)", .Location = New System.Drawing.Point(626, 18),
                                         .Size = New System.Drawing.Size(200, 18), .AutoEllipsis = True,
                                         .ForeColor = Color.FromArgb(180, 220, 255)}
        Dim lMap As New Label() With {.Text = "Ban do:", .Location = New System.Drawing.Point(560, 46), .Size = New System.Drawing.Size(64, 18)}
        lblMapVal = New Label() With {.Text = "---", .Location = New System.Drawing.Point(626, 46),
                                       .Size = New System.Drawing.Size(400, 18), .AutoEllipsis = True,
                                       .ForeColor = Color.FromArgb(255, 220, 120)}
        grpStat.Controls.AddRange({lCoord, lblCoordVal, lMap, lblMapVal})
        y += 116

        ' ── Auto Combat ────────────────────────────────────────────
        Dim grpAuto As New GroupBox() With {.Text = "Auto Combat",
                                             .Location = New System.Drawing.Point(8, y),
                                             .Size = New System.Drawing.Size(1312, 130),
                                             .ForeColor = Color.FromArgb(140, 130, 100)}
        Me.Controls.Add(grpAuto)

        chkAutoAttack = New CheckBox() With {.Text = "Auto-Attack (click vao diem da Pick)", .Location = New System.Drawing.Point(10, 22), .Size = New System.Drawing.Size(280, 20)}
        chkAutoSkill = New CheckBox() With {.Text = "Auto-Skill theo thu tu", .Location = New System.Drawing.Point(10, 48), .Size = New System.Drawing.Size(160, 20)}
        Dim lblInterval As New Label() With {.Text = "Chu ky (ms):", .Location = New System.Drawing.Point(300, 24), .Size = New System.Drawing.Size(80, 18)}
        numAtkIntervalMs = New NumericUpDown() With {.Location = New System.Drawing.Point(384, 22), .Size = New System.Drawing.Size(70, 22),
                                                       .Minimum = 200, .Maximum = 10000, .Value = 800, .Increment = 100}
        grpAuto.Controls.AddRange({chkAutoAttack, chkAutoSkill, lblInterval, numAtkIntervalMs})

        clbSkills = New CheckedListBox() With {.Location = New System.Drawing.Point(180, 46), .Size = New System.Drawing.Size(110, 76), .CheckOnClick = True}
        clbSkills.Items.AddRange({"1 - Skill 1", "2 - Skill 2", "3 - Skill 3", "4 - Skill 4", "5 - Skill 5"})
        grpAuto.Controls.Add(clbSkills)

        chkUseHpPotion = New CheckBox() With {.Text = "Dung dan khi HP <", .Location = New System.Drawing.Point(560, 24), .Size = New System.Drawing.Size(130, 20)}
        numHpPotionPct = New NumericUpDown() With {.Location = New System.Drawing.Point(694, 22), .Size = New System.Drawing.Size(50, 22),
                                                     .Minimum = 1, .Maximum = 99, .Value = 20}
        Dim lblPct As New Label() With {.Text = "%   Phim:", .Location = New System.Drawing.Point(748, 24), .Size = New System.Drawing.Size(50, 18)}
        txtHpPotionKey = New TextBox() With {.Location = New System.Drawing.Point(800, 21), .Size = New System.Drawing.Size(30, 22), .Text = "H", .MaxLength = 1, .TextAlign = HorizontalAlignment.Center}
        grpAuto.Controls.AddRange({chkUseHpPotion, numHpPotionPct, lblPct, txtHpPotionKey})

        y += 138

        ' ── Log ─────────────────────────────────────────────────────
        Dim grpLog As New GroupBox() With {.Text = "Log", .Location = New System.Drawing.Point(8, y), .Size = New System.Drawing.Size(1312, 140),
                                            .ForeColor = Color.FromArgb(140, 130, 100)}
        Me.Controls.Add(grpLog)
        txtLog = New TextBox() With {.Multiline = True, .ScrollBars = ScrollBars.Vertical, .ReadOnly = True,
                                      .Location = New System.Drawing.Point(8, 20), .Size = New System.Drawing.Size(1296, 108),
                                      .BackColor = Color.Black, .ForeColor = Color.FromArgb(180, 220, 180), .Font = New Font("Consolas", 8.5)}
        grpLog.Controls.Add(txtLog)

        ' ── Timers ──────────────────────────────────────────────────
        tmrStat = New Timer() With {.Interval = 600}
        AddHandler tmrStat.Tick, AddressOf OnStatTick
        tmrAuto = New Timer() With {.Interval = 800}
        AddHandler tmrAuto.Tick, AddressOf OnAutoTick
        AddHandler numAtkIntervalMs.ValueChanged, Sub() tmrAuto.Interval = CInt(numAtkIntervalMs.Value)
    End Sub

    Private Sub AddPickRow(parent As Control, label As String, y As Integer,
                            ByRef tx As TextBox, ByRef ty As TextBox, ByRef tw As TextBox, ByRef th As TextBox,
                            ByRef btn As Button, mode As String)
        Dim lbl As New Label() With {.Text = label, .Location = New System.Drawing.Point(10, y + 4), .Size = New System.Drawing.Size(52, 18)}
        tx = New TextBox() With {.Location = New System.Drawing.Point(64, y), .Size = New System.Drawing.Size(50, 22), .Text = "0"}
        ty = New TextBox() With {.Location = New System.Drawing.Point(118, y), .Size = New System.Drawing.Size(50, 22), .Text = "0"}
        tw = New TextBox() With {.Location = New System.Drawing.Point(172, y), .Size = New System.Drawing.Size(50, 22), .Text = "0"}
        th = New TextBox() With {.Location = New System.Drawing.Point(226, y), .Size = New System.Drawing.Size(50, 22), .Text = "0"}
        btn = New Button() With {.Text = "Pick", .Location = New System.Drawing.Point(282, y - 1), .Size = New System.Drawing.Size(60, 24)}
        AddHandler btn.Click, Sub() StartPick(mode)
        parent.Controls.AddRange({lbl, tx, ty, tw, th, btn})
    End Sub

    Private Sub AddStatRow(parent As Control, label As String, x As Integer, y As Integer,
                            barColor As Color, ByRef pb As ProgressBar, ByRef lval As Label, ByRef lnum As Label)
        Dim lbl As New Label() With {.Text = label, .Location = New System.Drawing.Point(x, y + 2), .Size = New System.Drawing.Size(30, 16)}
        lval = New Label() With {.Text = "---", .Location = New System.Drawing.Point(x + 32, y + 2),
                                  .Size = New System.Drawing.Size(40, 16), .ForeColor = barColor}
        lnum = New Label() With {.Text = "", .Location = New System.Drawing.Point(x + 74, y + 2),
                                  .Size = New System.Drawing.Size(90, 16), .ForeColor = Color.FromArgb(170, 170, 170),
                                  .Font = New Font("Consolas", 7.5)}
        pb = New ProgressBar() With {.Location = New System.Drawing.Point(x, y + 20),
                                      .Size = New System.Drawing.Size(270, 12), .Maximum = 100}
        parent.Controls.AddRange({lbl, lval, lnum, pb})
    End Sub

    ' Dong so don gian (khong co thanh %) - dung cho cac chi so kieu dem so nhu
    ' Vang/Vang khoa/Bac, doc bang OCR chu khong phai bang mau thanh.
    Private Sub AddNumRow(parent As Control, label As String, x As Integer, y As Integer,
                           valColor As Color, ByRef lval As Label)
        Dim lbl As New Label() With {.Text = label, .Location = New System.Drawing.Point(x, y + 1), .Size = New System.Drawing.Size(56, 18)}
        lval = New Label() With {.Text = "---", .Location = New System.Drawing.Point(x + 60, y + 1),
                                  .Size = New System.Drawing.Size(160, 18), .ForeColor = valColor,
                                  .Font = New Font("Consolas", 9), .AutoEllipsis = True}
        parent.Controls.AddRange({lbl, lval})
    End Sub
#End Region

#Region "WebView2 Init & Navigate"
    Private Async Sub OnFormShown(s As Object, e As EventArgs)
        Await InitWebView()
    End Sub

    Private Async Function InitWebView() As Task
        Try
            Log("[Init] Dang khoi tao WebView2...")
            Dim userDataDir As String = Path.Combine(Application.StartupPath, "webview2_data")
            Directory.CreateDirectory(userDataDir)
            Dim env As CoreWebView2Environment = Await CoreWebView2Environment.CreateAsync(Nothing, userDataDir)
            Await wv.EnsureCoreWebView2Async(env)
            _coreReady = True
            AddHandler wv.CoreWebView2.NavigationCompleted, AddressOf OnNavCompleted
            lblStatus.Text = "[San sang]"
            Log("[Init] WebView2 san sang. Nhap URL roi bam Load.")
            If Not String.IsNullOrWhiteSpace(txtUrl.Text) Then
                wv.CoreWebView2.Navigate(txtUrl.Text.Trim())
            End If
        Catch ex As Exception
            lblStatus.Text = "[Loi WebView2]"
            Log("[Init] LOI: " & ex.Message)
            MessageBox.Show("Khong khoi tao duoc WebView2." & vbCrLf & vbCrLf &
                             "Ban can cai 'Microsoft Edge WebView2 Runtime' (thuong da co san tren Win10/11)." & vbCrLf &
                             "Tai tai: https://developer.microsoft.com/microsoft-edge/webview2/" & vbCrLf & vbCrLf &
                             ex.Message, "VLTK Web Bot", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Function

    Private Sub OnGoClick(s As Object, e As EventArgs)
        If Not _coreReady OrElse wv.CoreWebView2 Is Nothing Then
            Log("[Load] WebView2 chua san sang, doi vai giay roi thu lai.")
            Return
        End If
        Dim url As String = txtUrl.Text.Trim()
        If url = "" Then Return
        If Not (url.StartsWith("http://") OrElse url.StartsWith("https://")) Then url = "https://" & url
        wv.CoreWebView2.Navigate(url)
    End Sub

    Private Sub OnNavCompleted(s As Object, e As CoreWebView2NavigationCompletedEventArgs)
        If e.IsSuccess Then
            lblStatus.Text = "[Da tai xong]"
            Log("[Nav] Tai xong: " & wv.CoreWebView2.Source)
        Else
            lblStatus.Text = "[Loi tai trang]"
            Log("[Nav] Loi tai trang, ma: " & e.WebErrorStatus.ToString())
        End If
    End Sub
#End Region

#Region "Pick Tool (overlay Panel dat de len WebView2)"
    Private Async Sub StartPick(mode As String)
        If wv.Width < 10 OrElse wv.Height < 10 Then
            Log("[Pick] WebView2 chua co kich thuoc hop le.")
            Return
        End If
        _pickMode = mode
        Dim isPoint As Boolean = (mode = "atk")

        ' Chup 1 anh "dong bang" khung hinh hien tai de lam nen cho overlay - vi Panel
        ' KHONG the "nhin xuyen" de thay noi dung WebView2 ben duoi no (khac voi Form
        ' dung TransparencyKey), neu to mau thang len Panel se che kin hoan toan.
        Dim shot As Bitmap = Await CaptureFull()
        If shot Is Nothing Then
            Log("[Pick] Khong chup duoc anh WebView2 (co the trang chua tai xong).")
        End If
        _pickShot = shot

        Dim over As New Panel() With {.Location = wv.Location, .Size = wv.Size,
                                       .BackColor = Color.Black, .Cursor = Cursors.Cross}
        over.Parent = wv.Parent
        over.BringToFront()
        _pickOverlay = over

        Dim startPt As System.Drawing.Point : Dim dragging As Boolean = False
        Dim selRect As Rectangle

        AddHandler over.Paint, Sub(os, pe)
            If shot IsNot Nothing Then
                pe.Graphics.DrawImage(shot, over.ClientRectangle)
                pe.Graphics.FillRectangle(New SolidBrush(Color.FromArgb(35, 0, 0, 0)), over.ClientRectangle)
            Else
                pe.Graphics.FillRectangle(New SolidBrush(Color.FromArgb(180, 0, 60, 0)), over.ClientRectangle)
            End If
            If dragging AndAlso Not isPoint Then
                pe.Graphics.FillRectangle(New SolidBrush(Color.FromArgb(90, 0, 120, 255)), selRect)
                pe.Graphics.DrawRectangle(New Pen(Color.White, 2), selRect)
            End If
            Dim msg As String = If(isPoint, "Click vao 1 diem de chon vi tri Auto-Attack (Esc de huy)",
                                             "Keo chon vung roi tha chuot (Esc de huy)")
            pe.Graphics.DrawString(msg, New Font("Segoe UI", 10, FontStyle.Bold), Brushes.Yellow, New PointF(12, 12))
        End Sub

        AddHandler over.MouseDown, Sub(os, me2)
            If me2.Button = MouseButtons.Left Then
                startPt = me2.Location : dragging = True
                selRect = New Rectangle(startPt, System.Drawing.Size.Empty)
            End If
        End Sub
        AddHandler over.MouseMove, Sub(os, me2)
            If dragging AndAlso Not isPoint Then
                selRect = MakeRect(startPt, me2.Location)
                over.Invalidate()
            End If
        End Sub
        AddHandler over.MouseUp, Sub(os, me2)
            If me2.Button <> MouseButtons.Left OrElse Not dragging Then Return
            dragging = False

            ' QUAN TRONG: shot (anh chup that) co the co kich thuoc pixel KHAC voi
            ' over.Width/Height (kich thuoc "logic" cua Panel theo % scaling man hinh
            ' Windows, vd 125%/150%). Neu khong quy doi, toa do Pick se lech khoi vung
            ' thuc te dung de crop/OCR trong OnStatTick -> doc ra rong/sai hoan toan
            ' du overlay hien thi dung vi tri luc keo chon.
            Dim scaleX As Double = 1.0R
            Dim scaleY As Double = 1.0R
            If shot IsNot Nothing AndAlso over.Width > 0 AndAlso over.Height > 0 Then
                scaleX = shot.Width / CDbl(over.Width)
                scaleY = shot.Height / CDbl(over.Height)
            End If

            If isPoint Then
                ' Diem click Auto-Attack di qua CDP (Input.dispatchMouseEvent), khong phai
                ' qua CropSafe/OCR, nen giu nguyen toa do "logic" cua khung WebView2
                ' (khong nhan voi scaleX/scaleY) - khac voi vung Pick chi so ben duoi.
                _atkPoint = me2.Location
                lblAtkPoint.Text = "(" & _atkPoint.X & ", " & _atkPoint.Y & ")"
                Log("[Pick] Diem Auto-Attack = " & lblAtkPoint.Text)
                ClosePickOverlay()
            Else
                selRect = MakeRect(startPt, me2.Location)
                Dim scaledRect As New Rectangle(
                    CInt(selRect.X * scaleX), CInt(selRect.Y * scaleY),
                    CInt(selRect.Width * scaleX), CInt(selRect.Height * scaleY))
                ClosePickOverlay()
                If selRect.Width > 4 AndAlso selRect.Height > 4 Then
                    If Math.Abs(scaleX - 1.0R) > 0.01R OrElse Math.Abs(scaleY - 1.0R) > 0.01R Then
                        Log("[Pick] Da quy doi DPI: scaleX=" & scaleX.ToString("0.00") & " scaleY=" & scaleY.ToString("0.00") &
                            " (raw=" & selRect.X & "," & selRect.Y & "," & selRect.Width & "," & selRect.Height & ")")
                    End If
                    ApplyPick(mode, scaledRect)
                End If
            End If
        End Sub
        AddHandler over.KeyDown, Sub(os, ke)
            If ke.KeyCode = Keys.Escape Then ClosePickOverlay()
        End Sub

        over.TabStop = True
        over.Focus()
    End Sub

    Private Sub ClosePickOverlay()
        If _pickOverlay IsNot Nothing Then
            _pickOverlay.Parent?.Controls.Remove(_pickOverlay)
            _pickOverlay.Dispose()
            _pickOverlay = Nothing
        End If
        If _pickShot IsNot Nothing Then
            _pickShot.Dispose()
            _pickShot = Nothing
        End If
    End Sub

    Private Function MakeRect(p1 As System.Drawing.Point, p2 As System.Drawing.Point) As Rectangle
        Dim x As Integer = Math.Min(p1.X, p2.X)
        Dim y As Integer = Math.Min(p1.Y, p2.Y)
        Dim w As Integer = Math.Abs(p2.X - p1.X)
        Dim h As Integer = Math.Abs(p2.Y - p1.Y)
        Return New Rectangle(x, y, w, h)
    End Function

    Private Sub ApplyPick(mode As String, r As Rectangle)
        Select Case mode
            Case "hp" : txtHpX.Text = r.X.ToString() : txtHpY.Text = r.Y.ToString() : txtHpW.Text = r.Width.ToString() : txtHpH.Text = r.Height.ToString()
            Case "vang" : txtVangX.Text = r.X.ToString() : txtVangY.Text = r.Y.ToString() : txtVangW.Text = r.Width.ToString() : txtVangH.Text = r.Height.ToString()
            Case "vkhoa" : txtVkhoaX.Text = r.X.ToString() : txtVkhoaY.Text = r.Y.ToString() : txtVkhoaW.Text = r.Width.ToString() : txtVkhoaH.Text = r.Height.ToString()
            Case "bac" : txtBacX.Text = r.X.ToString() : txtBacY.Text = r.Y.ToString() : txtBacW.Text = r.Width.ToString() : txtBacH.Text = r.Height.ToString()
            Case "exp" : txtExpX.Text = r.X.ToString() : txtExpY.Text = r.Y.ToString() : txtExpW.Text = r.Width.ToString() : txtExpH.Text = r.Height.ToString()
            Case "coord" : txtCoordX.Text = r.X.ToString() : txtCoordY.Text = r.Y.ToString() : txtCoordW.Text = r.Width.ToString() : txtCoordH.Text = r.Height.ToString()
            Case "map" : txtMapX.Text = r.X.ToString() : txtMapY.Text = r.Y.ToString() : txtMapW.Text = r.Width.ToString() : txtMapH.Text = r.Height.ToString()
        End Select
        Log("[Pick] " & mode & " = (" & r.X & "," & r.Y & "," & r.Width & "," & r.Height & ")")
    End Sub
#End Region

#Region "Capture & Crop"
    ' Chup toan bo noi dung dang hien thi trong WebView2 (khong can cua so active).
    Private Async Function CaptureFull() As Task(Of Bitmap)
        If Not _coreReady OrElse wv.CoreWebView2 Is Nothing Then Return Nothing
        Try
            Using ms As New MemoryStream()
                Await wv.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms)
                ms.Position = 0
                Using raw As New Bitmap(ms)
                    Return New Bitmap(raw) ' clone de "tach" khoi MemoryStream truoc khi no bi dispose
                End Using
            End Using
        Catch ex As Exception
            Log("[Capture] Loi: " & ex.Message)
            Return Nothing
        End Try
    End Function

    Private Function CropSafe(src As Bitmap, x As Integer, y As Integer, w As Integer, h As Integer) As Bitmap
        If src Is Nothing Then Return Nothing
        x = Math.Max(0, Math.Min(x, src.Width - 1))
        y = Math.Max(0, Math.Min(y, src.Height - 1))
        w = Math.Max(1, Math.Min(w, src.Width - x))
        h = Math.Max(1, Math.Min(h, src.Height - y))
        Dim dst As New Bitmap(w, h)
        Using g As Graphics = Graphics.FromImage(dst)
            g.DrawImage(src, New Rectangle(0, 0, w, h), New Rectangle(x, y, w, h), GraphicsUnit.Pixel)
        End Using
        Return dst
    End Function

    Private Function ParseInt(s As String) As Integer
        Dim v As Integer
        If Integer.TryParse(s, v) Then Return v
        Return 0
    End Function
#End Region

#Region "Stat Reading (mau tu thich ung, giong VLTK1/VLTK2 sau khi sua)"
    ' Doc % thanh bang cach lay mau mau tai 2 dau (trai = day, phai = nen) roi phan loai
    ' tung pixel gan mau nao hon - tu dong thich ung voi BAT KY mau thanh nao (khong doan
    ' mau co dinh), vi moi server/skin web game co the dung mau khac nhau cho HP/MP/EXP.
    Private Function ReadBarPctFromBmp(bmp As Bitmap) As Integer
        If bmp Is Nothing OrElse bmp.Width < 2 OrElse bmp.Height < 2 Then Return 0
        Try
            Dim midY As Integer = Math.Max(0, bmp.Height \ 2)
            Dim rect As New Rectangle(0, midY, bmp.Width, 1)
            Dim bd As BitmapData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
            Dim rowLen As Integer = bmp.Width * 4
            Dim row(rowLen - 1) As Byte
            Marshal.Copy(bd.Scan0, row, 0, rowLen)
            bmp.UnlockBits(bd)

            ' Lay mau mau lui vao trong vai px thay vi dung sat bien - vi bien thanh
            ' HP/MP thuong co khung/vien toi mau khac, lay dung pixel 0/cuoi de mau
            ' mau bi le ra khung thay vi mau that cua vach day/nen.
            Dim inset As Integer = Math.Min(3, Math.Max(0, (bmp.Width \ 8)))
            Dim fgIdx As Integer = inset * 4
            Dim bgIdx As Integer = rowLen - 4 - (inset * 4)
            If bgIdx <= fgIdx Then fgIdx = 0 : bgIdx = rowLen - 4

            Dim fgB As Integer = row(fgIdx) : Dim fgG As Integer = row(fgIdx + 1) : Dim fgR As Integer = row(fgIdx + 2)
            Dim bgB As Integer = row(bgIdx) : Dim bgG As Integer = row(bgIdx + 1) : Dim bgR As Integer = row(bgIdx + 2)
            Dim fgBrightness As Integer = fgR + fgG + fgB
            Dim fgBgDist As Integer = Math.Abs(fgR - bgR) + Math.Abs(fgG - bgG) + Math.Abs(fgB - bgB)

            If fgBgDist < 30 Then
                Return If(fgBrightness > 90, 100, 0)
            End If

            Dim lit As Integer = 0
            For px As Integer = 0 To bmp.Width - 1
                Dim i As Integer = px * 4
                Dim b As Integer = row(i) : Dim g As Integer = row(i + 1) : Dim r As Integer = row(i + 2)
                Dim distFg As Integer = Math.Abs(r - fgR) + Math.Abs(g - fgG) + Math.Abs(b - fgB)
                Dim distBg As Integer = Math.Abs(r - bgR) + Math.Abs(g - bgG) + Math.Abs(b - bgB)
                If distFg <= distBg Then lit += 1
            Next
            Return CInt(lit * 100 / bmp.Width)
        Catch ex As Exception
            Log("[Bar] Loi: " & ex.Message)
            Return 0
        End Try
    End Function

    Private Sub InitOcr()
        Try
            Dim tessPath As String = Path.Combine(Application.StartupPath, "tessdata")
            If Directory.Exists(tessPath) Then
                _ocrEngine = New TesseractEngine(tessPath, "vie+eng", EngineMode.Default)
                Log("[OCR] Da nap tessdata: " & tessPath)
            Else
                Log("[OCR] Khong tim thay thu muc tessdata - Toa do/Ban do se khong doc duoc. " &
                    "Xem README de tai vie.traineddata/eng.traineddata.")
            End If
        Catch ex As Exception
            Log("[OCR] Khong khoi tao duoc Tesseract: " & ex.Message)
            _ocrEngine = Nothing
        End Try
    End Sub

    Private Function OcrFromBmp(bmp As Bitmap, numbersOnly As Boolean, Optional label As String = "") As String
        If _ocrEngine Is Nothing OrElse bmp Is Nothing Then Return ""
        Try
            ' Vung Pick cho Vang/V.khoa/Bac/HP thuong rat nho (cao 9-18px) nen chu bi
            ' mo/rang cua khi OCR truc tiep. Xu ly qua 3 buoc de tang do chinh xac:
            '  1) Them vien nen quanh anh - Tesseract doc kem han neu chu dinh sat
            '     mep anh (khong co khoang trong xung quanh).
            '  2) Phong to bang noi suy chat luong cao (HighQualityBicubic).
            '  3) Gian tuong phan MEM (khong ep den/trang cung) - giu lai do mo
            '     rang cua (anti-alias) cua chu, vi nhi phan hoa cung de lam MAT
            '     luon net chu manh khi anh qua nho (da thu va bi mat chu).
            Using padded As Bitmap = PadBitmap(bmp, 4)
                Dim scaleFactor As Integer = If(padded.Height < 20, 10, If(padded.Height < 30, 8, 4))
                Dim scaled As New Bitmap(padded.Width * scaleFactor, padded.Height * scaleFactor)
                Using g As Graphics = Graphics.FromImage(scaled)
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality
                    g.DrawImage(padded, New Rectangle(0, 0, scaled.Width, scaled.Height))
                End Using

                StretchContrastInPlace(scaled)

                Using ms As New MemoryStream()
                    scaled.Save(ms, System.Drawing.Imaging.ImageFormat.Png)
                    scaled.Dispose()
                    ms.Position = 0
                    Using pix As Pix = Pix.LoadFromMemory(ms.ToArray())
                        If numbersOnly Then
                            _ocrEngine.SetVariable("tessedit_char_whitelist", "0123456789,./() ")
                        Else
                            _ocrEngine.SetVariable("tessedit_char_whitelist", "")
                        End If
                        ' PSM SingleWord (8) bi crash "Arithmetic operation resulted in an overflow"
                        ' tren nhung anh qua dep/ngang (vd EXP rong 276px cao 14px). Doi sang
                        ' RawLine (13) - bo qua buoc phan tich layout cua Tesseract, on dinh hon
                        ' nhieu cho dai chu so mong bi cat sat nhu the nay.
                        Dim psm As PageSegMode = If(numbersOnly, PageSegMode.RawLine, PageSegMode.SingleLine)
                        Dim raw As String = ""
                        Try
                            Using page As Page = _ocrEngine.Process(pix, psm)
                                raw = page.GetText()
                            End Using
                        Catch exOcr As Exception
                            ' Fallback: neu RawLine van loi voi anh nao do, thu lai bang SingleLine
                            ' truoc khi bo cuoc hoan toan.
                            If label <> "" Then Log("[OCR-debug] " & label & " RawLine loi (" & exOcr.Message & "), thu lai SingleLine")
                            Using page2 As Page = _ocrEngine.Process(pix, PageSegMode.SingleLine)
                                raw = page2.GetText()
                            End Using
                        End Try
                        If raw Is Nothing Then raw = ""
                        raw = raw.Trim()
                        If label <> "" Then
                            Log("[OCR-debug] " & label & " raw='" & raw & "'")
                        End If
                        If Not numbersOnly Then Return raw
                        Dim sb As New System.Text.StringBuilder()
                        For Each c As Char In raw
                            If Char.IsDigit(c) OrElse c = "," OrElse c = "(" OrElse c = ")" OrElse c = " " OrElse c = "/" Then
                                sb.Append(c)
                            End If
                        Next
                        Return sb.ToString().Trim()
                    End Using
                End Using
            End Using
        Catch ex As Exception
            If label <> "" Then Log("[OCR-debug] " & label & " loi: " & ex.Message)
            Return ""
        End Try
    End Function

    ' Them vien nen quanh anh truoc khi OCR - mau nen uoc luong tu trung binh 4 goc
    ' anh goc (thuong la nen, khong phai chu).
    Private Function PadBitmap(src As Bitmap, pad As Integer) As Bitmap
        Dim c1 As Color = src.GetPixel(0, 0)
        Dim c2 As Color = src.GetPixel(src.Width - 1, 0)
        Dim c3 As Color = src.GetPixel(0, src.Height - 1)
        Dim c4 As Color = src.GetPixel(src.Width - 1, src.Height - 1)
        Dim bg As Color = Color.FromArgb(
            CInt((c1.R + c2.R + c3.R + c4.R) / 4),
            CInt((c1.G + c2.G + c3.G + c4.G) / 4),
            CInt((c1.B + c2.B + c3.B + c4.B) / 4))
        Dim dst As New Bitmap(src.Width + pad * 2, src.Height + pad * 2)
        Using g As Graphics = Graphics.FromImage(dst)
            g.Clear(bg)
            g.DrawImageUnscaled(src, pad, pad)
        End Using
        Return dst
    End Function

    ' Gian tuong phan ve grayscale theo min/max do sang thuc te cua vung - KHONG
    ' ep cung ve 0/255 nhu nhi phan hoa, nen van giu duoc net chu mo (anti-alias)
    ' ma OCR (dac biet la mo hinh LSTM) doc tot hon la anh den/trang thuan.
    Private Sub StretchContrastInPlace(bmp As Bitmap)
        Dim rect As New Rectangle(0, 0, bmp.Width, bmp.Height)
        Dim bd As BitmapData = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb)
        Dim len As Integer = bd.Stride * bmp.Height
        Dim buf(len - 1) As Byte
        Marshal.Copy(bd.Scan0, buf, 0, len)

        Dim minLum As Integer = 255
        Dim maxLum As Integer = 0
        For y As Integer = 0 To bmp.Height - 1
            Dim rowStart As Integer = y * bd.Stride
            For x As Integer = 0 To bmp.Width - 1
                Dim i As Integer = rowStart + x * 4
                Dim lum As Integer = (CInt(buf(i)) + CInt(buf(i + 1)) + CInt(buf(i + 2))) \ 3
                If lum < minLum Then minLum = lum
                If lum > maxLum Then maxLum = lum
            Next
        Next

        If maxLum - minLum < 15 Then
            bmp.UnlockBits(bd)
            Return ' anh qua "phang" (khong co tuong phan) - giu nguyen, tranh chia cho so gan 0
        End If

        For y As Integer = 0 To bmp.Height - 1
            Dim rowStart As Integer = y * bd.Stride
            For x As Integer = 0 To bmp.Width - 1
                Dim i As Integer = rowStart + x * 4
                Dim lum As Integer = (CInt(buf(i)) + CInt(buf(i + 1)) + CInt(buf(i + 2))) \ 3
                Dim stretched As Integer = CInt((lum - minLum) * 255.0 / (maxLum - minLum))
                stretched = Math.Max(0, Math.Min(255, stretched))
                Dim v As Byte = CByte(stretched)
                buf(i) = v : buf(i + 1) = v : buf(i + 2) = v
            Next
        Next
        Marshal.Copy(buf, 0, bd.Scan0, len)
        bmp.UnlockBits(bd)
    End Sub
#End Region

#Region "CDP Input Dispatch (click / phim gui vao trang web)"
    ' Dung Chrome DevTools Protocol de gui su kien chuot/phim THAT su vao trang,
    ' dang tin cay hon nhieu so voi JS dispatchEvent thong thuong (nhieu game
    ' canvas/WebGL bo qua synthetic event cua JS nhung van nhan CDP input).
    Private Async Function CdpClickAt(x As Integer, y As Integer) As Task
        If Not _coreReady OrElse wv.CoreWebView2 Is Nothing Then Return
        Try
            Dim down As String = "{""type"":""mousePressed"",""x"":" & x & ",""y"":" & y & ",""button"":""left"",""clickCount"":1}"
            Await wv.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", down)
            Dim up As String = "{""type"":""mouseReleased"",""x"":" & x & ",""y"":" & y & ",""button"":""left"",""clickCount"":1}"
            Await wv.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", up)
        Catch ex As Exception
            Log("[CDP] Loi click: " & ex.Message)
        End Try
    End Function

    Private Async Function CdpPressKey(winVk As Integer, keyText As String) As Task
        If Not _coreReady OrElse wv.CoreWebView2 Is Nothing Then Return
        Try
            Dim down As String = "{""type"":""keyDown"",""windowsVirtualKeyCode"":" & winVk & ",""key"":""" & keyText & """}"
            Await wv.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", down)
            Dim up As String = "{""type"":""keyUp"",""windowsVirtualKeyCode"":" & winVk & ",""key"":""" & keyText & """}"
            Await wv.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", up)
        Catch ex As Exception
            Log("[CDP] Loi phim: " & ex.Message)
        End Try
    End Function
#End Region

#Region "Debug Save (xem truc tiep anh da crop)"
    Private Async Sub OnDebugSaveClick(s As Object, e As EventArgs)
        If Not _coreReady OrElse wv.CoreWebView2 Is Nothing Then
            Log("[Debug] WebView2 chua san sang.")
            Return
        End If
        Dim full As Bitmap = Await CaptureFull()
        If full Is Nothing Then
            Log("[Debug] Khong chup duoc anh.")
            Return
        End If
        Try
            Dim dir As String = Path.Combine(Application.StartupPath, "debug_pick")
            Directory.CreateDirectory(dir)
            full.Save(Path.Combine(dir, "full.png"), System.Drawing.Imaging.ImageFormat.Png)

            SaveCropDebug(dir, "hp", full, txtHpX, txtHpY, txtHpW, txtHpH)
            SaveCropDebug(dir, "vang", full, txtVangX, txtVangY, txtVangW, txtVangH)
            SaveCropDebug(dir, "vkhoa", full, txtVkhoaX, txtVkhoaY, txtVkhoaW, txtVkhoaH)
            SaveCropDebug(dir, "bac", full, txtBacX, txtBacY, txtBacW, txtBacH)
            SaveCropDebug(dir, "exp", full, txtExpX, txtExpY, txtExpW, txtExpH)
            SaveCropDebug(dir, "coord", full, txtCoordX, txtCoordY, txtCoordW, txtCoordH)
            SaveCropDebug(dir, "map", full, txtMapX, txtMapY, txtMapW, txtMapH)

            Log("[Debug] Da luu anh vao: " & dir & "  (full.png + hp/vang/vkhoa/bac/exp/coord/map .png)")
            Log("[Debug] Mo thu muc do de xem tung anh crop co trung dung con so khong.")
        Catch ex As Exception
            Log("[Debug] Loi luu anh: " & ex.Message)
        Finally
            full.Dispose()
        End Try
    End Sub

    Private Sub SaveCropDebug(dir As String, name As String, full As Bitmap,
                               tx As TextBox, ty As TextBox, tw As TextBox, th As TextBox)
        Using crop As Bitmap = CropSafe(full, ParseInt(tx.Text), ParseInt(ty.Text), ParseInt(tw.Text), ParseInt(th.Text))
            If crop IsNot Nothing Then
                crop.Save(Path.Combine(dir, name & ".png"), System.Drawing.Imaging.ImageFormat.Png)
            End If
        End Using
    End Sub
#End Region

#Region "Timers - Stat & Auto Combat"
    Private Async Sub OnStatTick(s As Object, e As EventArgs)
        If Not _running Then Return
        Dim full As Bitmap = Await CaptureFull()
        If full Is Nothing Then Return
        _lastFullCap?.Dispose()
        _lastFullCap = full

        Using hpCrop As Bitmap = CropSafe(full, ParseInt(txtHpX.Text), ParseInt(txtHpY.Text), ParseInt(txtHpW.Text), ParseInt(txtHpH.Text))
            Dim hp As Integer = ReadBarPctFromBmp(hpCrop)
            lblHpVal.Text = hp & "%" : pbHp.Value = Math.Max(0, Math.Min(100, hp))
        End Using
        Using expCrop As Bitmap = CropSafe(full, ParseInt(txtExpX.Text), ParseInt(txtExpY.Text), ParseInt(txtExpW.Text), ParseInt(txtExpH.Text))
            Dim ep As Integer = ReadBarPctFromBmp(expCrop)
            lblExpVal.Text = ep & "%" : pbExp.Value = Math.Max(0, Math.Min(100, ep))
        End Using

        If _ocrEngine IsNot Nothing Then
            Using coordCrop As Bitmap = CropSafe(full, ParseInt(txtCoordX.Text), ParseInt(txtCoordY.Text), ParseInt(txtCoordW.Text), ParseInt(txtCoordH.Text))
                lblCoordVal.Text = OcrFromBmp(coordCrop, True)
            End Using
            Using mapCrop As Bitmap = CropSafe(full, ParseInt(txtMapX.Text), ParseInt(txtMapY.Text), ParseInt(txtMapW.Text), ParseInt(txtMapH.Text))
                lblMapVal.Text = OcrFromBmp(mapCrop, False)
            End Using

            ' Vang / Vang khoa / Bac la so dem tinh (khong phai thanh %) -> chi doc bang OCR,
            ' throttle 1/3 tick vi OCR nang hon nhieu so voi scan mau.
            _ocrStatCounter = (_ocrStatCounter + 1) Mod 3
            If _ocrStatCounter = 0 Then
                Using hpCrop2 As Bitmap = CropSafe(full, ParseInt(txtHpX.Text), ParseInt(txtHpY.Text), ParseInt(txtHpW.Text), ParseInt(txtHpH.Text))
                    lblHpNum.Text = OcrFromBmp(hpCrop2, True, "HP-so")
                End Using
                Using expCrop2 As Bitmap = CropSafe(full, ParseInt(txtExpX.Text), ParseInt(txtExpY.Text), ParseInt(txtExpW.Text), ParseInt(txtExpH.Text))
                    lblExpNum.Text = OcrFromBmp(expCrop2, True, "EXP-so")
                End Using
                Using vangCrop As Bitmap = CropSafe(full, ParseInt(txtVangX.Text), ParseInt(txtVangY.Text), ParseInt(txtVangW.Text), ParseInt(txtVangH.Text))
                    lblVangVal.Text = OcrFromBmp(vangCrop, True, "Vang")
                End Using
                Using vkhoaCrop As Bitmap = CropSafe(full, ParseInt(txtVkhoaX.Text), ParseInt(txtVkhoaY.Text), ParseInt(txtVkhoaW.Text), ParseInt(txtVkhoaH.Text))
                    lblVkhoaVal.Text = OcrFromBmp(vkhoaCrop, True, "Vkhoa")
                End Using
                Using bacCrop As Bitmap = CropSafe(full, ParseInt(txtBacX.Text), ParseInt(txtBacY.Text), ParseInt(txtBacW.Text), ParseInt(txtBacH.Text))
                    lblBacVal.Text = OcrFromBmp(bacCrop, True, "Bac")
                End Using
            End If
        End If

        ' Dung dan khi HP thap
        If chkUseHpPotion.Checked Then
            Dim hpNow As Integer = pbHp.Value
            If hpNow > 0 AndAlso hpNow < CInt(numHpPotionPct.Value) Then
                Dim keyChar As String = If(txtHpPotionKey.Text.Length > 0, txtHpPotionKey.Text.Substring(0, 1).ToUpper(), "H")
                Dim vk As Integer = AscW(keyChar)
                Await CdpPressKey(vk, keyChar)
                Log("[Auto] HP thap (" & hpNow & "%) -> dung dan (phim " & keyChar & ")")
            End If
        End If
    End Sub

    Private Async Sub OnAutoTick(s As Object, e As EventArgs)
        If Not _running Then Return
        Try
            If chkAutoAttack.Checked Then
                Await CdpClickAt(_atkPoint.X, _atkPoint.Y)
                Log("[Auto] Attack click @ (" & _atkPoint.X & "," & _atkPoint.Y & ")")
            End If
            If chkAutoSkill.Checked Then
                For i As Integer = 0 To clbSkills.Items.Count - 1
                    If clbSkills.GetItemChecked(i) Then
                        Dim vk As Integer = Keys.D1 + i ' phim so 1..5
                        Await CdpPressKey(vk, (i + 1).ToString())
                    End If
                Next
            End If
        Catch ex As Exception
            Log("[Auto] Loi: " & ex.Message)
        End Try
    End Sub
#End Region

#Region "Start / Stop"
    Private Sub OnStartStopClick(s As Object, e As EventArgs)
        If Not _coreReady Then
            Log("[Start] WebView2 chua san sang.")
            Return
        End If
        _running = Not _running
        If _running Then
            btnStart.Text = "STOP"
            btnStart.BackColor = Color.FromArgb(180, 60, 60)
            tmrStat.Start()
            tmrAuto.Interval = CInt(numAtkIntervalMs.Value)
            tmrAuto.Start()
            Log(">> Bat dau.")
        Else
            btnStart.Text = "START"
            btnStart.BackColor = Color.FromArgb(60, 140, 60)
            tmrStat.Stop()
            tmrAuto.Stop()
            Log(">> Dung.")
        End If
    End Sub
#End Region

#Region "Log"
    Private Sub Log(msg As String)
        Dim line As String = "[" & DateTime.Now.ToString("HH:mm:ss") & "] " & msg
        If txtLog.Text.Length > 40000 Then txtLog.Text = "" ' tranh phinh to qua muc
        txtLog.AppendText(line & vbCrLf)
    End Sub
#End Region

#Region "Cleanup"
    Private Sub OnFormClosingHandler(s As Object, e As FormClosingEventArgs)
        tmrStat?.Stop()
        tmrAuto?.Stop()
        _lastFullCap?.Dispose()
        _ocrEngine?.Dispose()
        ClosePickOverlay()
    End Sub
#End Region

End Class

Module Program
    <STAThread>
    Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.Run(New VLTKWebBotForm())
    End Sub
End Module
