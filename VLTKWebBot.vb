Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Tesseract

' ============================================================================
'  VLTKWebBot - Bot cho webgame VLTK chay trong trinh duyet (HTML5/Canvas)
'
'  Ban nay TACH LAM 2 CUA SO:
'   - GameForm (GameForm.vb): chi chua khung WebView2, co the resize/phong to
'     thoai mai -> Pick vung chup de va chinh xac hon nhieu.
'   - VLTKWebBotForm (file nay): panel cau hinh Pick / chi so nhan vat /
'     Auto Combat / Log. KHONG con dong nao dung truc tiep WebView2 - moi
'     thao tac (chup anh, click CDP, Pick vung) deu goi qua ham cong khai
'     cua GameForm (_game.CaptureFullAsync/_game.CdpClickAt/_game.PickRegionAsync...).
'
'  Ngoai ra bo sung ham loc theo MAU CHU (ColorKeyContrastInPlace) thay cho
'  StretchContrastInPlace cu - xem chi tiet trong Region "OCR".
' ============================================================================
Public Class VLTKWebBotForm
    Inherits Form

    Private _game As GameForm
    Private _running As Boolean = False
    Private _lastFullCap As Bitmap = Nothing
    Private _ocrEngine As TesseractEngine = Nothing

    Private btnStart As Button
    Private lblStatus As Label
    Private txtLog As TextBox

#Region "Fields - Vung chup (Pick)"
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

    ' Mau chu muc tieu cho tung vung OCR (dung cho ColorKeyContrastInPlace) +
    ' o mau xem truoc canh nut Pick. Mac dinh doan theo mau thuong gap trong
    ' game (co the doi lai bang nut "..." canh moi dong).
    Private _colorHp As Color = Color.White
    Private _colorExp As Color = Color.White
    Private _colorVang As Color = Color.FromArgb(255, 220, 90)
    Private _colorVkhoa As Color = Color.FromArgb(255, 220, 90)
    Private _colorBac As Color = Color.FromArgb(225, 225, 235)
    Private _colorCoord As Color = Color.White
    Private _colorMap As Color = Color.FromArgb(255, 215, 130)
    Private _swatches As New Dictionary(Of String, Panel)
#End Region

#Region "Fields - Chi so nhan vat"
    Private pbHp As ProgressBar, pbExp As ProgressBar
    Private lblHpVal As Label, lblExpVal As Label
    Private lblHpNum As Label, lblExpNum As Label
    Private lblVangVal As Label, lblVkhoaVal As Label, lblBacVal As Label
    Private lblCoordVal As Label, lblMapVal As Label
    Private _ocrStatCounter As Integer = 0
    ' Luu % HP/EXP CHINH XAC tinh tu OCR (hien tai/toi da) lan gan nhat, de
    ' giu nguyen hien thi giua cac tick - tranh bi tick-pixel (chay moi
    ' 600ms, kem chinh xac hon) ghi de lai truoc khi den luot OCR ke tiep.
    Private _hpPctExact As Integer? = Nothing
    Private _expPctExact As Integer? = Nothing
#End Region

#Region "Fields - Auto Combat"
    Private chkAutoAttack As CheckBox
    Private chkAutoSkill As CheckBox
    Private clbSkills As CheckedListBox
    Private chkUseHpPotion As CheckBox
    Private numHpPotionPct As NumericUpDown
    Private txtHpPotionKey As TextBox
    Private numAtkIntervalMs As NumericUpDown
#End Region

#Region "Fields - Timer"
    Private tmrStat As Timer
    Private tmrAuto As Timer
#End Region

    Public Sub New(game As GameForm)
        _game = game
        AddHandler _game.LogMessage, Sub(msg) Log(msg)
        AddHandler _game.StatusChanged, Sub(st) lblStatus.Text = st

        Me.Text = "VLTK Web Bot - Dieu khien / Chi so"
        Me.Size = New System.Drawing.Size(1000, 900)
        Me.StartPosition = FormStartPosition.Manual
        Me.Location = New System.Drawing.Point(1240, 20)
        Me.FormBorderStyle = FormBorderStyle.Sizable
        BuildUI()
        InitOcr()
        AddHandler Me.FormClosing, AddressOf OnFormClosingHandler
    End Sub

#Region "UI Layout"
    Private Sub BuildUI()
        Dim y As Integer = 8

        Dim lblTitle As New Label() With {.Text = "Dang dieu khien man hinh Game rieng (cua so khac).",
                                           .Location = New System.Drawing.Point(8, y + 4), .Size = New System.Drawing.Size(420, 18),
                                           .ForeColor = Color.Gray}
        btnStart = New Button() With {.Text = "START", .Location = New System.Drawing.Point(700, y - 1), .Size = New System.Drawing.Size(90, 26),
                                       .BackColor = Color.FromArgb(60, 140, 60), .ForeColor = Color.White}
        AddHandler btnStart.Click, AddressOf OnStartStopClick
        Dim btnDebugSave As New Button() With {.Text = "Debug: Luu anh crop", .Location = New System.Drawing.Point(500, y - 1), .Size = New System.Drawing.Size(150, 26)}
        AddHandler btnDebugSave.Click, AddressOf OnDebugSaveClick
        lblStatus = New Label() With {.Text = "[chua ket noi]", .Location = New System.Drawing.Point(8, y + 26), .Size = New System.Drawing.Size(400, 18)}
        Me.Controls.AddRange({lblTitle, btnStart, btnDebugSave, lblStatus})
        y += 52

        ' ── Panel: Vung chup (Pick) ───────────────────────────────
        Dim grpPick As New GroupBox() With {.Text = "Vung chup (X, Y, W, H)  [toa do trong WebView2 o cua so Game]",
                                             .Location = New System.Drawing.Point(8, y),
                                             .Size = New System.Drawing.Size(966, 292),
                                             .ForeColor = Color.FromArgb(140, 130, 100)}
        Me.Controls.Add(grpPick)
        Dim py As Integer = 20
        AddPickRow(grpPick, "HP", py, txtHpX, txtHpY, txtHpW, txtHpH, btnPickHp, "hp", _colorHp) : py += 32
        AddPickRow(grpPick, "Vang", py, txtVangX, txtVangY, txtVangW, txtVangH, btnPickVang, "vang", _colorVang) : py += 32
        AddPickRow(grpPick, "V.khoa", py, txtVkhoaX, txtVkhoaY, txtVkhoaW, txtVkhoaH, btnPickVkhoa, "vkhoa", _colorVkhoa) : py += 32
        AddPickRow(grpPick, "Bac", py, txtBacX, txtBacY, txtBacW, txtBacH, btnPickBac, "bac", _colorBac) : py += 32
        AddPickRow(grpPick, "EXP", py, txtExpX, txtExpY, txtExpW, txtExpH, btnPickExp, "exp", _colorExp) : py += 32
        AddPickRow(grpPick, "Toa do", py, txtCoordX, txtCoordY, txtCoordW, txtCoordH, btnPickCoord, "coord", _colorCoord) : py += 32
        AddPickRow(grpPick, "Ban do", py, txtMapX, txtMapY, txtMapW, txtMapH, btnPickMap, "map", _colorMap) : py += 32

        Dim lblAtkTitle As New Label() With {.Text = "Diem click Auto-Attack:", .Location = New System.Drawing.Point(10, py + 6), .Size = New System.Drawing.Size(150, 18)}
        lblAtkPoint = New Label() With {.Text = "(400, 300)", .Location = New System.Drawing.Point(162, py + 6), .Size = New System.Drawing.Size(90, 18)}
        btnPickAtk = New Button() With {.Text = "Pick", .Location = New System.Drawing.Point(256, py + 2), .Size = New System.Drawing.Size(80, 24)}
        AddHandler btnPickAtk.Click, AddressOf OnPickAtkClick
        grpPick.Controls.AddRange({lblAtkTitle, lblAtkPoint, btnPickAtk})

        Dim lblNote As New Label() With {.Text = "* Bam Pick roi sang cua so Game de keo chon vung (hoac 1 diem cho Auto-Attack)." & vbCrLf &
                                          "* Nut ""..."" canh moi dong: lay mau MAU CHU tu anh vua chup, dung de loc nen nhieu khi OCR.",
                                          .Location = New System.Drawing.Point(340, py - 26), .Size = New System.Drawing.Size(600, 40),
                                          .ForeColor = Color.Gray, .Font = New Font("Segoe UI", 8)}
        grpPick.Controls.Add(lblNote)

        y += 300

        ' ── Chi so nhan vat ────────────────────────────────────────
        Dim grpStat As New GroupBox() With {.Text = "Chi so nhan vat",
                                             .Location = New System.Drawing.Point(8, y),
                                             .Size = New System.Drawing.Size(966, 106),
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
                                       .Size = New System.Drawing.Size(320, 18), .AutoEllipsis = True,
                                       .ForeColor = Color.FromArgb(255, 220, 120)}
        grpStat.Controls.AddRange({lCoord, lblCoordVal, lMap, lblMapVal})
        y += 116

        ' ── Auto Combat ────────────────────────────────────────────
        Dim grpAuto As New GroupBox() With {.Text = "Auto Combat",
                                             .Location = New System.Drawing.Point(8, y),
                                             .Size = New System.Drawing.Size(966, 130),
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
        Dim grpLog As New GroupBox() With {.Text = "Log", .Location = New System.Drawing.Point(8, y), .Size = New System.Drawing.Size(966, 140),
                                            .ForeColor = Color.FromArgb(140, 130, 100)}
        Me.Controls.Add(grpLog)
        txtLog = New TextBox() With {.Multiline = True, .ScrollBars = ScrollBars.Vertical, .ReadOnly = True,
                                      .Location = New System.Drawing.Point(8, 20), .Size = New System.Drawing.Size(950, 108),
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
                            ByRef btn As Button, mode As String, initColor As Color)
        Dim lbl As New Label() With {.Text = label, .Location = New System.Drawing.Point(10, y + 4), .Size = New System.Drawing.Size(52, 18)}
        tx = New TextBox() With {.Location = New System.Drawing.Point(64, y), .Size = New System.Drawing.Size(50, 22), .Text = "0"}
        ty = New TextBox() With {.Location = New System.Drawing.Point(118, y), .Size = New System.Drawing.Size(50, 22), .Text = "0"}
        tw = New TextBox() With {.Location = New System.Drawing.Point(172, y), .Size = New System.Drawing.Size(50, 22), .Text = "0"}
        th = New TextBox() With {.Location = New System.Drawing.Point(226, y), .Size = New System.Drawing.Size(50, 22), .Text = "0"}
        btn = New Button() With {.Text = "Pick", .Location = New System.Drawing.Point(282, y - 1), .Size = New System.Drawing.Size(60, 24)}

        ' Loi BC36639: khong the dung tham so ByRef (tx, ty, tw, th) truc tiep trong lambda.
        ' Copy sang bien local truoc de lambda "capture" duoc.
        Dim localTx As TextBox = tx
        Dim localTy As TextBox = ty
        Dim localTw As TextBox = tw
        Dim localTh As TextBox = th

        AddHandler btn.Click, Sub() OnPickRegionClick(mode, localTx, localTy, localTw, localTh)

        Dim swatch As New Panel() With {.Location = New System.Drawing.Point(348, y + 1), .Size = New System.Drawing.Size(20, 20),
                                         .BackColor = initColor, .BorderStyle = BorderStyle.FixedSingle}
        _swatches(mode) = swatch
        Dim btnColor As New Button() With {.Text = "...", .Location = New System.Drawing.Point(372, y - 1), .Size = New System.Drawing.Size(28, 24)}
        AddHandler btnColor.Click, Sub() OnPickColorClick(mode, localTx, localTy, localTw, localTh, swatch)

        parent.Controls.AddRange({lbl, tx, ty, tw, th, btn, swatch, btnColor})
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

    Private Sub AddNumRow(parent As Control, label As String, x As Integer, y As Integer,
                           valColor As Color, ByRef lval As Label)
        Dim lbl As New Label() With {.Text = label, .Location = New System.Drawing.Point(x, y + 1), .Size = New System.Drawing.Size(56, 18)}
        lval = New Label() With {.Text = "---", .Location = New System.Drawing.Point(x + 60, y + 1),
                                  .Size = New System.Drawing.Size(160, 18), .ForeColor = valColor,
                                  .Font = New Font("Consolas", 9), .AutoEllipsis = True}
        parent.Controls.AddRange({lbl, lval})
    End Sub
#End Region

#Region "Pick (goi qua GameForm)"
    Private Async Sub OnPickRegionClick(mode As String, tx As TextBox, ty As TextBox, tw As TextBox, th As TextBox)
        Log("[Pick] Sang cua so Game va keo chon vung cho '" & mode & "'...")
        _game.Activate()
        Dim r As Rectangle? = Await _game.PickRegionAsync()
        If r Is Nothing Then
            Log("[Pick] Da huy.")
            Return
        End If
        tx.Text = r.Value.X.ToString() : ty.Text = r.Value.Y.ToString()
        tw.Text = r.Value.Width.ToString() : th.Text = r.Value.Height.ToString()
        Log("[Pick] " & mode & " = (" & r.Value.X & "," & r.Value.Y & "," & r.Value.Width & "," & r.Value.Height & ")")
    End Sub

    Private Async Sub OnPickAtkClick(s As Object, e As EventArgs)
        Log("[Pick] Sang cua so Game va click vao diem Auto-Attack...")
        _game.Activate()
        Dim p As System.Drawing.Point? = Await _game.PickPointAsync()
        If p Is Nothing Then
            Log("[Pick] Da huy.")
            Return
        End If
        _atkPoint = p.Value
        lblAtkPoint.Text = "(" & _atkPoint.X & ", " & _atkPoint.Y & ")"
        Log("[Pick] Diem Auto-Attack = " & lblAtkPoint.Text)
    End Sub

    ' Lay mau MAU CHU: chup lai anh hien tai, crop dung vung X/Y/W/H da Pick,
    ' phong to len va cho nguoi dung bam vao dung pixel chu can lay mau.
    Private Async Sub OnPickColorClick(mode As String, tx As TextBox, ty As TextBox, tw As TextBox, th As TextBox, swatch As Panel)
        Dim full As Bitmap = Await _game.CaptureFullAsync()
        If full Is Nothing Then
            Log("[Mau chu] Khong chup duoc anh tu cua so Game.")
            Return
        End If
        Using full
            Using crop As Bitmap = CropSafe(full, ParseInt(tx.Text), ParseInt(ty.Text), ParseInt(tw.Text), ParseInt(th.Text))
                If crop Is Nothing OrElse crop.Width < 1 OrElse crop.Height < 1 Then
                    Log("[Mau chu] Vung '" & mode & "' chua Pick hop le, hay Pick vung truoc.")
                    Return
                End If
                Dim picked As Color? = ColorSamplerDialog.PickColor(crop)
                If picked IsNot Nothing Then
                    SetColorForMode(mode, picked.Value)
                    swatch.BackColor = picked.Value
                    Log("[Mau chu] " & mode & " = R" & picked.Value.R & " G" & picked.Value.G & " B" & picked.Value.B)
                End If
            End Using
        End Using
    End Sub

    Private Sub SetColorForMode(mode As String, c As Color)
        Select Case mode
            Case "hp" : _colorHp = c
            Case "exp" : _colorExp = c
            Case "vang" : _colorVang = c
            Case "vkhoa" : _colorVkhoa = c
            Case "bac" : _colorBac = c
            Case "coord" : _colorCoord = c
            Case "map" : _colorMap = c
        End Select
    End Sub

    Private Function GetColorForMode(mode As String) As Color
        Select Case mode
            Case "hp" : Return _colorHp
            Case "exp" : Return _colorExp
            Case "vang" : Return _colorVang
            Case "vkhoa" : Return _colorVkhoa
            Case "bac" : Return _colorBac
            Case "coord" : Return _colorCoord
            Case "map" : Return _colorMap
            Case Else : Return Color.White
        End Select
    End Function
#End Region

#Region "Capture & Crop (chup qua GameForm, crop tai day)"
    Private Function CropSafe(src As Bitmap, x As Integer, y As Integer, w As Integer, h As Integer) As Bitmap
        If src Is Nothing Then Return Nothing
        Dim rect As New Rectangle(Math.Max(0, x), Math.Max(0, y),
                                   Math.Max(0, Math.Min(w, src.Width - Math.Max(0, x))),
                                   Math.Max(0, Math.Min(h, src.Height - Math.Max(0, y))))
        If rect.Width <= 0 OrElse rect.Height <= 0 Then Return New Bitmap(1, 1)
        Dim dst As New Bitmap(rect.Width, rect.Height)
        Using g As Graphics = Graphics.FromImage(dst)
            g.DrawImage(src, New Rectangle(0, 0, rect.Width, rect.Height), rect, GraphicsUnit.Pixel)
        End Using
        Return dst
    End Function

    Private Function ParseInt(s As String) As Integer
        Dim v As Integer
        If Integer.TryParse(s, v) Then Return v
        Return 0
    End Function

    ' HP va EXP tren thanh trang thai thuong hien dang "hien tai / toi da"
    ' (VD "2748691348 / 5800000000"). Tach 2 so nay ra de tinh % CHINH XAC,
    ' thay vi doan qua mau pixel (ReadBarPctFromBmp) de bi sai khi thanh bar
    ' co vien/bong/gradient lam lech nguong mau.
    ' Dung Double (khong phai Integer) vi so toi da co the rat lon
    ' (vuot qua gioi han Int32 ~2.1 ty, VD EXP toi da 5,800,000,000).
    Private Function TryParseCurrentMax(raw As String, ByRef curVal As Double, ByRef maxVal As Double) As Boolean
        curVal = 0.0R : maxVal = 0.0R
        If String.IsNullOrWhiteSpace(raw) Then Return False
        Dim slashIdx As Integer = raw.IndexOf("/"c)
        If slashIdx < 0 Then Return False
        Dim leftPart As String = raw.Substring(0, slashIdx)
        Dim rightPart As String = raw.Substring(slashIdx + 1)

        Dim curStr As New System.Text.StringBuilder()
        For Each ch As Char In leftPart
            If Char.IsDigit(ch) Then curStr.Append(ch)
        Next
        Dim maxStr As New System.Text.StringBuilder()
        For Each ch As Char In rightPart
            If Char.IsDigit(ch) Then maxStr.Append(ch)
        Next

        If curStr.Length = 0 OrElse maxStr.Length = 0 Then Return False
        If Not Double.TryParse(curStr.ToString(), curVal) Then Return False
        If Not Double.TryParse(maxStr.ToString(), maxVal) Then Return False
        If maxVal <= 0.0R Then Return False
        Return True
    End Function

    Private Function ReadBarPctFromBmp(bmp As Bitmap) As Integer
        If bmp Is Nothing OrElse bmp.Width < 2 Then Return 0
        Try
            Dim filled As Integer = 0
            Dim total As Integer = 0
            Dim midY As Integer = bmp.Height \ 2
            For x As Integer = 0 To bmp.Width - 1
                Dim c As Color = bmp.GetPixel(x, midY)
                total += 1
                ' Coi la "da to mau" neu khong phai mau nen toi/xam (nguong don gian
                ' dua tren do bao hoa mau - thanh HP/EXP thuong co mau ro net).
                Dim maxc As Integer = Math.Max(c.R, Math.Max(c.G, c.B))
                Dim minc As Integer = Math.Min(c.R, Math.Min(c.G, c.B))
                If maxc - minc > 25 OrElse maxc > 150 Then filled += 1
            Next
            If total = 0 Then Return 0
            Return CInt(filled * 100.0 / total)
        Catch ex As Exception
            Log("[Bar] Loi: " & ex.Message)
            Return 0
        End Try
    End Function
#End Region

#Region "OCR"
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

    Private Function OcrFromBmp(bmp As Bitmap, numbersOnly As Boolean, mode As String, Optional label As String = "") As String
        If _ocrEngine Is Nothing OrElse bmp Is Nothing OrElse bmp.Width <= 1 OrElse bmp.Height <= 1 Then Return ""

        ' Buoc 1: Pad (them vien mau nen quanh anh)
        Dim padded As Bitmap = Nothing
        Try
            padded = PadBitmap(bmp, 4)
        Catch exPad As Exception
            If label <> "" Then Log("[OCR-debug] " & label & " Pad loi (" & exPad.GetType().Name & ": " & exPad.Message & ")")
            Return ""
        End Try

        Try
            Using padded
                ' Buoc 2: Scale (phong to anh de Tesseract de doc hon)
                Dim scaled As Bitmap = Nothing
                Try
                    Dim scaleFactor As Integer = If(padded.Height < 20, 10, If(padded.Height < 30, 8, 4))
                    scaled = New Bitmap(padded.Width * scaleFactor, padded.Height * scaleFactor)
                    Using g As Graphics = Graphics.FromImage(scaled)
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality
                        g.DrawImage(padded, New Rectangle(0, 0, scaled.Width, scaled.Height))
                    End Using
                Catch exScale As Exception
                    If label <> "" Then Log("[OCR-debug] " & label & " Scale loi (" & exScale.GetType().Name & ": " & exScale.Message & ")")
                    scaled?.Dispose()
                    Return ""
                End Try

                ' Buoc 3: Loc theo MAU CHU thay vi giai tuong phan chung chung: chi giu
                ' lai pixel gan voi mau chu da chon (GetColorForMode), moi thu khac (nen
                ' texture, icon, thanh mau gradient...) bi day ve trang. Neu buoc nay loi
                ' (du lieu pixel bat thuong), CHI bo qua loc mau (dung anh scale tho) thay
                ' vi huy toan bo lan doc OCR nay.
                Try
                    ColorKeyContrastInPlace(scaled, GetColorForMode(mode))
                Catch exCk As Exception
                    If label <> "" Then Log("[OCR-debug] " & label & " ColorKey loi (" & exCk.GetType().Name & ": " & exCk.Message & ") - dung anh chua loc")
                End Try

                ' Buoc 4: Luu ra PNG trong bo nho de nap vao Tesseract (Pix)
                Dim pngBytes As Byte()
                Try
                    Using ms As New MemoryStream()
                        scaled.Save(ms, System.Drawing.Imaging.ImageFormat.Png)
                        pngBytes = ms.ToArray()
                    End Using
                Catch exSave As Exception
                    If label <> "" Then Log("[OCR-debug] " & label & " SavePng loi (" & exSave.GetType().Name & ": " & exSave.Message & ")")
                    Return ""
                Finally
                    scaled.Dispose()
                End Try

                ' Buoc 5: Nap anh vao Tesseract va OCR
                Using pix As Pix = Pix.LoadFromMemory(pngBytes)
                    If numbersOnly Then
                        _ocrEngine.SetVariable("tessedit_char_whitelist", "0123456789,./() ")
                    Else
                        _ocrEngine.SetVariable("tessedit_char_whitelist", "")
                    End If
                    Dim psm As PageSegMode = If(numbersOnly, PageSegMode.RawLine, PageSegMode.SingleLine)
                    Dim raw As String = ""
                    Try
                        Using page As Page = _ocrEngine.Process(pix, psm)
                            raw = page.GetText()
                        End Using
                    Catch exOcr As Exception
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
        Catch ex As Exception
            ' Bat du phong cho bat ky buoc nao chua duoc boc rieng o tren.
            If label <> "" Then Log("[OCR-debug] " & label & " loi khac: " & ex.GetType().Name & ": " & ex.Message)
            Return ""
        End Try
    End Function

    Private Function PadBitmap(src As Bitmap, pad As Integer) As Bitmap
        Dim c1 As Color = src.GetPixel(0, 0)
        Dim c2 As Color = src.GetPixel(src.Width - 1, 0)
        Dim c3 As Color = src.GetPixel(0, src.Height - 1)
        Dim c4 As Color = src.GetPixel(src.Width - 1, src.Height - 1)
        Dim bg As Color = Color.FromArgb(
            SafeByte((c1.R + c2.R + c3.R + c4.R) / 4.0R),
            SafeByte((c1.G + c2.G + c3.G + c4.G) / 4.0R),
            SafeByte((c1.B + c2.B + c3.B + c4.B) / 4.0R))
        Dim dst As New Bitmap(src.Width + pad * 2, src.Height + pad * 2)
        Using g As Graphics = Graphics.FromImage(dst)
            g.Clear(bg)
            g.DrawImageUnscaled(src, pad, pad)
        End Using
        Return dst
    End Function

    ' ------------------------------------------------------------------
    '  LOC THEO MAU CHU (thay the StretchContrastInPlace cu):
    '  Voi moi pixel, tinh khoang cach mau (Euclid trong khong gian RGB) toi
    '  targetColor (mau chu da chon bang nut "..."). Pixel CANG GIONG mau
    '  chu -> CANG DEN (gia tri gray thap), pixel CANG KHAC -> CANG TRANG.
    '  Nho vay du nen phia sau co nhieu chi tiet (texture da/la cay o Ban do,
    '  hinh nen hong o EXP...) hay co icon do/bac o canh Vang/Vkhoa/Bac, thi
    '  cac pixel do van bi day ve trang (vi mau cua chung khac mau chu), chi
    '  con lai net chu duoc giu lai ro net cho Tesseract - khac han voi
    '  StretchContrastInPlace cu (chi giai tuong phan SANG/TOI toan cuc, nen
    '  khong phan biet duoc "vung nhieu chi tiet" voi "vung la chu").
    '
    '  maxDist duoc uoc luong DONG theo do lech mau lon nhat thuc te trong
    '  anh (thay vi hang so co dinh) de tu thich nghi voi tung game/theme
    '  mau khac nhau ma khong can chinh tay.
    ' ------------------------------------------------------------------
    ' Convert an toan Double -> Byte, luon clamp ve [0,255] va xu ly ca truong hop
    ' NaN/Infinity (neu co, tra ve 0) - tranh hoan toan OverflowException ma
    ' CByte(CInt(...)) truoc day co the nem ra khi gia tri vuot bien do lam tron
    ' so thuc hoac du lieu pixel bat thuong.
    Private Function SafeByte(v As Double) As Byte
        If Double.IsNaN(v) OrElse Double.IsInfinity(v) Then Return 0
        If v <= 0.0R Then Return 0
        If v >= 255.0R Then Return 255
        Return CByte(v)
    End Function

    Private Sub ColorKeyContrastInPlace(bmp As Bitmap, targetColor As Color)
        Dim rect As New Rectangle(0, 0, bmp.Width, bmp.Height)
        Dim bd As BitmapData = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb)
        Try
            Dim len As Integer = bd.Stride * bmp.Height
            Dim buf(len - 1) As Byte
            Marshal.Copy(bd.Scan0, buf, 0, len)

            Dim tr As Integer = targetColor.R, tg As Integer = targetColor.G, tb As Integer = targetColor.B

            ' Buoc 1: tinh khoang cach mau tung pixel toi targetColor, luu lai va
            ' tim max de dong bo thang do tu 0..maxDist ve 0..255.
            Dim npix As Integer = bmp.Width * bmp.Height
            Dim dist(npix - 1) As Double
            Dim maxDist As Double = 1.0R ' tranh chia 0
            Dim idx As Integer = 0
            For y As Integer = 0 To bmp.Height - 1
                Dim rowStart As Integer = y * bd.Stride
                For x As Integer = 0 To bmp.Width - 1
                    Dim i As Integer = rowStart + x * 4
                    Dim dr As Double = CInt(buf(i + 2)) - tr   ' BGRA trong bo nho GDI+
                    Dim dg As Double = CInt(buf(i + 1)) - tg
                    Dim db As Double = CInt(buf(i)) - tb
                    Dim d As Double = Math.Sqrt(dr * dr + dg * dg + db * db)
                    dist(idx) = d
                    If d > maxDist Then maxDist = d
                    idx += 1
                Next
            Next

            ' Buoc 2: dung phan vi 85% (thay vi max tuyet doi, de tranh 1-2 pixel
            ' nhieu/outlier keo gian toan bo thang do) lam moc "khac mau chu hoan
            ' toan" -> gray = 255 (trang).
            Dim sorted(npix - 1) As Double
            Array.Copy(dist, sorted, npix)
            Array.Sort(sorted)
            Dim p85idx As Integer = CInt(npix * 0.85)
            If p85idx >= npix Then p85idx = npix - 1
            Dim distCeil As Double = Math.Max(sorted(p85idx), 30.0R) ' toi thieu 30 de khong qua nhay

            idx = 0
            For y As Integer = 0 To bmp.Height - 1
                Dim rowStart As Integer = y * bd.Stride
                For x As Integer = 0 To bmp.Width - 1
                    Dim i As Integer = rowStart + x * 4
                    Dim ratio As Double = Math.Min(1.0R, dist(idx) / distCeil)
                    Dim gray As Byte = SafeByte(ratio * 255.0R)
                    buf(i) = gray : buf(i + 1) = gray : buf(i + 2) = gray
                    idx += 1
                Next
            Next

            Marshal.Copy(buf, 0, bd.Scan0, len)
        Finally
            bmp.UnlockBits(bd)
        End Try
    End Sub
#End Region

#Region "Debug Save"
    Private Async Sub OnDebugSaveClick(s As Object, e As EventArgs)
        Dim full As Bitmap = Await _game.CaptureFullAsync()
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
        Dim full As Bitmap = Await _game.CaptureFullAsync()
        If full Is Nothing Then Return
        _lastFullCap?.Dispose()
        _lastFullCap = full

        Using hpCrop As Bitmap = CropSafe(full, ParseInt(txtHpX.Text), ParseInt(txtHpY.Text), ParseInt(txtHpW.Text), ParseInt(txtHpH.Text))
            If _hpPctExact.HasValue Then
                lblHpVal.Text = _hpPctExact.Value & "%" : pbHp.Value = _hpPctExact.Value
            Else
                Dim hp As Integer = ReadBarPctFromBmp(hpCrop)
                lblHpVal.Text = hp & "%" : pbHp.Value = Math.Max(0, Math.Min(100, hp))
            End If
        End Using
        Using expCrop As Bitmap = CropSafe(full, ParseInt(txtExpX.Text), ParseInt(txtExpY.Text), ParseInt(txtExpW.Text), ParseInt(txtExpH.Text))
            If _expPctExact.HasValue Then
                lblExpVal.Text = _expPctExact.Value & "%" : pbExp.Value = _expPctExact.Value
            Else
                Dim ep As Integer = ReadBarPctFromBmp(expCrop)
                lblExpVal.Text = ep & "%" : pbExp.Value = Math.Max(0, Math.Min(100, ep))
            End If
        End Using

        If _ocrEngine IsNot Nothing Then
            Using coordCrop As Bitmap = CropSafe(full, ParseInt(txtCoordX.Text), ParseInt(txtCoordY.Text), ParseInt(txtCoordW.Text), ParseInt(txtCoordH.Text))
                lblCoordVal.Text = OcrFromBmp(coordCrop, True, "coord")
            End Using
            Using mapCrop As Bitmap = CropSafe(full, ParseInt(txtMapX.Text), ParseInt(txtMapY.Text), ParseInt(txtMapW.Text), ParseInt(txtMapH.Text))
                lblMapVal.Text = OcrFromBmp(mapCrop, False, "map")
            End Using

            _ocrStatCounter = (_ocrStatCounter + 1) Mod 3
            If _ocrStatCounter = 0 Then
                Using hpCrop2 As Bitmap = CropSafe(full, ParseInt(txtHpX.Text), ParseInt(txtHpY.Text), ParseInt(txtHpW.Text), ParseInt(txtHpH.Text))
                    lblHpNum.Text = OcrFromBmp(hpCrop2, True, "hp", "HP-so")
                End Using
                Using expCrop2 As Bitmap = CropSafe(full, ParseInt(txtExpX.Text), ParseInt(txtExpY.Text), ParseInt(txtExpW.Text), ParseInt(txtExpH.Text))
                    lblExpNum.Text = OcrFromBmp(expCrop2, True, "exp", "EXP-so")
                End Using

                ' HP/EXP thuong hien dang "hien tai / toi da" - neu doc duoc ca 2 so,
                ' dung chung de tinh % CHINH XAC thay cho uoc luong theo mau pixel
                ' (uoc luong pixel de bi lech vi vien/bong/gradient cua thanh bar).
                Dim hpCur As Double, hpMax As Double
                If TryParseCurrentMax(lblHpNum.Text, hpCur, hpMax) Then
                    Dim hpPct As Integer = CInt(Math.Max(0.0R, Math.Min(100.0R, hpCur * 100.0R / hpMax)))
                    _hpPctExact = hpPct
                    lblHpVal.Text = hpPct & "%" : pbHp.Value = hpPct
                    Log("[Stat] HP chinh xac: " & hpCur & " / " & hpMax & " = " & hpPct & "%")
                End If
                Dim epCur As Double, epMax As Double
                If TryParseCurrentMax(lblExpNum.Text, epCur, epMax) Then
                    Dim epPct As Integer = CInt(Math.Max(0.0R, Math.Min(100.0R, epCur * 100.0R / epMax)))
                    _expPctExact = epPct
                    lblExpVal.Text = epPct & "%" : pbExp.Value = epPct
                    Log("[Stat] EXP chinh xac: " & epCur & " / " & epMax & " = " & epPct & "%")
                End If

                Using vangCrop As Bitmap = CropSafe(full, ParseInt(txtVangX.Text), ParseInt(txtVangY.Text), ParseInt(txtVangW.Text), ParseInt(txtVangH.Text))
                    lblVangVal.Text = OcrFromBmp(vangCrop, True, "vang", "Vang")
                End Using
                Using vkhoaCrop As Bitmap = CropSafe(full, ParseInt(txtVkhoaX.Text), ParseInt(txtVkhoaY.Text), ParseInt(txtVkhoaW.Text), ParseInt(txtVkhoaH.Text))
                    lblVkhoaVal.Text = OcrFromBmp(vkhoaCrop, True, "vkhoa", "Vkhoa")
                End Using
                Using bacCrop As Bitmap = CropSafe(full, ParseInt(txtBacX.Text), ParseInt(txtBacY.Text), ParseInt(txtBacW.Text), ParseInt(txtBacH.Text))
                    lblBacVal.Text = OcrFromBmp(bacCrop, True, "bac", "Bac")
                End Using
            End If
        End If

        If chkUseHpPotion.Checked Then
            Dim hpNow As Integer = pbHp.Value
            If hpNow > 0 AndAlso hpNow < CInt(numHpPotionPct.Value) Then
                Dim keyChar As String = If(txtHpPotionKey.Text.Length > 0, txtHpPotionKey.Text.Substring(0, 1).ToUpper(), "H")
                Dim vk As Integer = AscW(keyChar)
                Await _game.CdpPressKey(vk, keyChar)
                Log("[Auto] HP thap (" & hpNow & "%) -> dung dan (phim " & keyChar & ")")
            End If
        End If
    End Sub

    Private Async Sub OnAutoTick(s As Object, e As EventArgs)
        If Not _running Then Return
        Try
            If chkAutoAttack.Checked Then
                Await _game.CdpClickAt(_atkPoint.X, _atkPoint.Y)
                Log("[Auto] Attack click @ (" & _atkPoint.X & "," & _atkPoint.Y & ")")
            End If
            If chkAutoSkill.Checked Then
                For i As Integer = 0 To clbSkills.Items.Count - 1
                    If clbSkills.GetItemChecked(i) Then
                        Dim vk As Integer = Keys.D1 + i
                        Await _game.CdpPressKey(vk, (i + 1).ToString())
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
        If Not _game.CoreReady Then
            Log("[Start] WebView2 (cua so Game) chua san sang.")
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
        If txtLog.InvokeRequired Then
            txtLog.Invoke(Sub() Log(msg))
            Return
        End If
        Dim line As String = "[" & DateTime.Now.ToString("HH:mm:ss") & "] " & msg
        If txtLog.Text.Length > 40000 Then txtLog.Text = ""
        txtLog.AppendText(line & vbCrLf)
    End Sub
#End Region

#Region "Cleanup"
    Private Sub OnFormClosingHandler(s As Object, e As FormClosingEventArgs)
        tmrStat?.Stop()
        tmrAuto?.Stop()
        _lastFullCap?.Dispose()
        _ocrEngine?.Dispose()
        _game?.Close()
    End Sub
#End Region

End Class

' ============================================================================
'  Dialog nho de "hut mau" (eyedropper): hien anh crop da phong to, nguoi
'  dung bam vao dung pixel chu can lay mau chu.
' ============================================================================
Public Class ColorSamplerDialog
    Inherits Form

    Private _pic As PictureBox
    Private _scale As Integer
    Private _result As Color? = Nothing

    Private Sub New(src As Bitmap)
        Me.Text = "Bam vao mau chu can lay (Esc de huy)"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False : Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterScreen
        Me.KeyPreview = True

        _scale = Math.Max(4, Math.Min(20, 400 \ Math.Max(1, src.Width)))
        Dim big As New Bitmap(src.Width * _scale, src.Height * _scale)
        Using g As Graphics = Graphics.FromImage(big)
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor
            g.DrawImage(src, New Rectangle(0, 0, big.Width, big.Height))
        End Using

        _pic = New PictureBox() With {.Image = big, .SizeMode = PictureBoxSizeMode.AutoSize,
                                       .Location = New System.Drawing.Point(8, 8), .Cursor = Cursors.Cross}
        AddHandler _pic.MouseClick, AddressOf OnPicClick
        Me.Controls.Add(_pic)
        Me.ClientSize = New System.Drawing.Size(big.Width + 16, big.Height + 16)
        AddHandler Me.KeyDown, Sub(s2, e2)
                                    If e2.KeyCode = Keys.Escape Then
                                        _result = Nothing
                                        Me.DialogResult = DialogResult.Cancel
                                        Me.Close()
                                    End If
                                End Sub
    End Sub

    Private Sub OnPicClick(s As Object, e As MouseEventArgs)
        Dim bmp As Bitmap = TryCast(_pic.Image, Bitmap)
        If bmp Is Nothing Then Return
        Dim px As Integer = Math.Max(0, Math.Min(bmp.Width - 1, e.X))
        Dim py As Integer = Math.Max(0, Math.Min(bmp.Height - 1, e.Y))
        _result = bmp.GetPixel(px, py)
        Me.DialogResult = DialogResult.OK
        Me.Close()
    End Sub

    Public Shared Function PickColor(crop As Bitmap) As Color?
        Using dlg As New ColorSamplerDialog(crop)
            dlg.ShowDialog()
            Return dlg._result
        End Using
    End Function
End Class

Module Program
    <STAThread>
    Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.SetHighDpiMode(HighDpiMode.SystemAware)

        Dim gameForm As New GameForm()
        Dim ctrlForm As New VLTKWebBotForm(gameForm)

        gameForm.Show()
        ctrlForm.Show()

        ' Dong 1 trong 2 cua so thi dong ca cai con lai.
        AddHandler gameForm.FormClosed, Sub() If Not ctrlForm.IsDisposed Then ctrlForm.Close()
        AddHandler ctrlForm.FormClosed, Sub() If Not gameForm.IsDisposed Then gameForm.Close()

        Application.Run(ctrlForm)
    End Sub
End Module
