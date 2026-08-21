Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text.Json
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
' Luu lai toan bo cac vung/diem da Pick + cai dat Auto Combat + hoi chieu
' skill, de KHONG BI MAT khi dong/mo lai app (truoc day moi lan mo lai app
' la tat ca ve 0, kem ca diem Auto-Attack -> bam trung diem mac dinh
' (400,300) khong lien quan gi den nhan vat, khien nhan vat "chay lung tung"
' thay vi danh quanh cho da chon).
Public Class BotProfile
    Public Property HpX As Integer
    Public Property HpY As Integer
    Public Property HpW As Integer
    Public Property HpH As Integer
    Public Property VangX As Integer
    Public Property VangY As Integer
    Public Property VangW As Integer
    Public Property VangH As Integer
    Public Property VkhoaX As Integer
    Public Property VkhoaY As Integer
    Public Property VkhoaW As Integer
    Public Property VkhoaH As Integer
    Public Property BacX As Integer
    Public Property BacY As Integer
    Public Property BacW As Integer
    Public Property BacH As Integer
    Public Property ExpX As Integer
    Public Property ExpY As Integer
    Public Property ExpW As Integer
    Public Property ExpH As Integer
    Public Property ToaDoX As Integer
    Public Property ToaDoY As Integer
    Public Property ToaDoW As Integer
    Public Property ToaDoH As Integer
    Public Property BanDoX As Integer
    Public Property BanDoY As Integer
    Public Property BanDoW As Integer
    Public Property BanDoH As Integer
    ' AtkPointX/Y: GIU LAI de tuong thich nguoc voi profile cu (chi 1 diem).
    ' AtkX/Y/W/H: vung Auto-Attack moi - neu W/H >= 2 thi bot se click NGAU
    ' NHIEN 1 diem trong vung nay moi luot, thay vi luon dung 1 toa do co dinh
    ' (giup "do tim" quanh khu vuc dat quai thay vi bam trung 1 diem).
    Public Property AtkPointX As Integer
    Public Property AtkPointY As Integer
    Public Property AtkX As Integer
    Public Property AtkY As Integer
    Public Property AtkW As Integer
    Public Property AtkH As Integer
    Public Property AtkIntervalMs As Integer
    Public Property AutoAttack As Boolean
    Public Property AutoSkill As Boolean
    Public Property UseHpPotion As Boolean
    Public Property HpPotionPct As Integer
    Public Property HpPotionKey As String
    Public Property SkillOn As Boolean()
    Public Property SkillCdSec As Double()
    ' Vung icon Skill (de nhan dien "san sang"/"hoi chieu" qua mau thuc te,
    ' thay vi chi mu theo bo dem thoi gian nguoi dung khai tay).
    Public Property SkillX As Integer()
    Public Property SkillY As Integer()
    Public Property SkillW As Integer()
    Public Property SkillH As Integer()
    Public Property SkillReadyColorArgb As Integer()
    Public Property SkillColorTolerance As Integer
End Class

Public Class VLTKWebBotForm
    Inherits Form

    Private _game As GameForm
    Private _running As Boolean = False
    Private _lastFullCap As Bitmap = Nothing
    Private ReadOnly ProfilePath As String = IO.Path.Combine(AppContext.BaseDirectory, "vltkwebbot_profile.json")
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
    ' Vung Auto-Attack: neu W/H >= 2 thi moi luot Attack se click 1 diem
    ' NGAU NHIEN trong vung nay (thay vi luon 1 toa do co dinh) - giup "do
    ' tim" quanh khu vuc dat quai neu muc tieu bi lech ra khoi 1 diem duy nhat.
    Private txtAtkX As TextBox, txtAtkY As TextBox, txtAtkW As TextBox, txtAtkH As TextBox, btnPickAtk As Button
    Private ReadOnly _rndAtk As New Random()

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
    Private chkUseHpPotion As CheckBox
    Private numHpPotionPct As NumericUpDown
    Private txtHpPotionKey As TextBox
    Private numAtkIntervalMs As NumericUpDown
#End Region

#Region "Fields - Ky nang / Hoi chieu (Cooldown)"
    Private Const SKILL_COUNT As Integer = 5
    Private chkSkillOn(SKILL_COUNT - 1) As CheckBox
    Private numSkillCd(SKILL_COUNT - 1) As NumericUpDown ' hoi chieu do nguoi dung khai (giay)
    Private lblSkillCd(SKILL_COUNT - 1) As Label          ' hien "San sang" hoac so giay con lai
    Private btnSkillUse(SKILL_COUNT - 1) As Button
    ' DateTime.MinValue = dang san sang (chua tung dung hoac da het han)
    Private _skillNextReady(SKILL_COUNT - 1) As DateTime
    Private tmrSkillCd As Timer

    ' Vung icon Skill (Pick) + mau "San sang" mau chup mau khi icon dang
    ' dung duoc, dung de SO SANH voi anh thuc te truoc khi bam - neu chua
    ' Pick vung nay thi Auto-Skill se rot ve hanh vi cu (chi theo timer).
    Private txtSkillX(SKILL_COUNT - 1) As TextBox
    Private txtSkillY(SKILL_COUNT - 1) As TextBox
    Private txtSkillW(SKILL_COUNT - 1) As TextBox
    Private txtSkillH(SKILL_COUNT - 1) As TextBox
    Private btnPickSkill(SKILL_COUNT - 1) As Button
    Private btnSkillColor(SKILL_COUNT - 1) As Button
    Private skillSwatch(SKILL_COUNT - 1) As Panel
    Private lblSkillDetect(SKILL_COUNT - 1) As Label
    Private _colorSkillReady(SKILL_COUNT - 1) As Color
    Private numSkillColorTol As NumericUpDown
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
        Me.Size = New System.Drawing.Size(1000, 1120)
        Me.StartPosition = FormStartPosition.Manual
        Me.Location = New System.Drawing.Point(1240, 20)
        Me.FormBorderStyle = FormBorderStyle.Sizable
        Me.AutoScroll = True ' phong ngua noi dung dai hon man hinh (them dong Pick icon Skill / vung Atk)
        BuildUI()
        InitOcr()
        LoadProfile(False)
        AddHandler Me.FormClosing, AddressOf OnFormClosingHandler
    End Sub

#Region "UI Layout"
    Private Sub BuildUI()
        Dim y As Integer = 8

        Dim lblTitle As New Label() With {.Text = "Dang dieu khien man hinh Game rieng (cua so khac).",
                                           .Location = New System.Drawing.Point(8, y + 4), .Size = New System.Drawing.Size(420, 18),
                                           .ForeColor = Color.Gray}
        btnStart = New Button() With {.Text = "START", .Location = New System.Drawing.Point(800, y - 1), .Size = New System.Drawing.Size(90, 26),
                                       .BackColor = Color.FromArgb(60, 140, 60), .ForeColor = Color.White}
        AddHandler btnStart.Click, AddressOf OnStartStopClick
        Dim btnDebugSave As New Button() With {.Text = "Debug: Luu anh crop", .Location = New System.Drawing.Point(460, y - 1), .Size = New System.Drawing.Size(140, 26)}
        AddHandler btnDebugSave.Click, AddressOf OnDebugSaveClick
        Dim btnSaveProfile As New Button() With {.Text = "Luu Profile", .Location = New System.Drawing.Point(606, y - 1), .Size = New System.Drawing.Size(90, 26)}
        AddHandler btnSaveProfile.Click, Sub() SaveProfile(True)
        Dim btnLoadProfile As New Button() With {.Text = "Tai Profile", .Location = New System.Drawing.Point(702, y - 1), .Size = New System.Drawing.Size(90, 26)}
        AddHandler btnLoadProfile.Click, Sub() LoadProfile(True)
        lblStatus = New Label() With {.Text = "[chua ket noi]", .Location = New System.Drawing.Point(8, y + 26), .Size = New System.Drawing.Size(400, 18)}
        Me.Controls.AddRange({lblTitle, btnStart, btnDebugSave, btnSaveProfile, btnLoadProfile, lblStatus})
        y += 52

        ' ── Panel: Vung chup (Pick) ───────────────────────────────
        Dim grpPick As New GroupBox() With {.Text = "Vung chup (X, Y, W, H)  [toa do trong WebView2 o cua so Game]",
                                             .Location = New System.Drawing.Point(8, y),
                                             .Size = New System.Drawing.Size(966, 340),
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
        ' Vung Auto-Attack: keo chon 1 VUNG (khong con chi 1 diem) - moi luot
        ' danh bot se click ngau nhien 1 diem trong vung nay.
        AddPickRow(grpPick, "Atk", py, txtAtkX, txtAtkY, txtAtkW, txtAtkH, btnPickAtk, "atk", Color.FromArgb(255, 90, 90)) : py += 32

        Dim lblNote As New Label() With {.Text = "* Bam Pick roi sang cua so Game de keo chon vung." & vbCrLf &
                                          "* Nut ""..."" canh moi dong: lay mau MAU CHU tu anh vua chup, dung de loc nen nhieu khi OCR." & vbCrLf &
                                          "* Vung ""Atk"": khu vuc de bot click ngau nhien khi Auto-Attack (keo cang rong thi cang de 'do trung' quai bi lech).",
                                          .Location = New System.Drawing.Point(10, py + 4), .Size = New System.Drawing.Size(940, 44),
                                          .ForeColor = Color.Gray, .Font = New Font("Segoe UI", 8)}
        grpPick.Controls.Add(lblNote)
        py += 48

        y += Math.Max(300, py + 20)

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
                                             .Size = New System.Drawing.Size(966, 80),
                                             .ForeColor = Color.FromArgb(140, 130, 100)}
        Me.Controls.Add(grpAuto)

        chkAutoAttack = New CheckBox() With {.Text = "Auto-Attack (click ngau nhien trong vung da Pick)", .Location = New System.Drawing.Point(10, 22), .Size = New System.Drawing.Size(280, 20)}
        chkAutoSkill = New CheckBox() With {.Text = "Auto-Skill (theo hoi chieu o duoi)", .Location = New System.Drawing.Point(10, 48), .Size = New System.Drawing.Size(220, 20)}
        Dim lblInterval As New Label() With {.Text = "Chu ky Attack (ms):", .Location = New System.Drawing.Point(300, 24), .Size = New System.Drawing.Size(110, 18)}
        numAtkIntervalMs = New NumericUpDown() With {.Location = New System.Drawing.Point(414, 22), .Size = New System.Drawing.Size(70, 22),
                                                       .Minimum = 200, .Maximum = 10000, .Value = 800, .Increment = 100}
        grpAuto.Controls.AddRange({chkAutoAttack, chkAutoSkill, lblInterval, numAtkIntervalMs})

        chkUseHpPotion = New CheckBox() With {.Text = "Dung dan khi HP <", .Location = New System.Drawing.Point(560, 24), .Size = New System.Drawing.Size(130, 20)}
        numHpPotionPct = New NumericUpDown() With {.Location = New System.Drawing.Point(694, 22), .Size = New System.Drawing.Size(50, 22),
                                                     .Minimum = 1, .Maximum = 99, .Value = 20}
        Dim lblPct As New Label() With {.Text = "%   Phim:", .Location = New System.Drawing.Point(748, 24), .Size = New System.Drawing.Size(50, 18)}
        txtHpPotionKey = New TextBox() With {.Location = New System.Drawing.Point(800, 21), .Size = New System.Drawing.Size(30, 22), .Text = "H", .MaxLength = 1, .TextAlign = HorizontalAlignment.Center}
        grpAuto.Controls.AddRange({chkUseHpPotion, numHpPotionPct, lblPct, txtHpPotionKey})

        y += 88

        ' ── Ky nang / Hoi chieu (Cooldown) ─────────────────────────
        Dim grpSkillCd As New GroupBox() With {.Text = "Ky nang - Hoi chieu + Nhan dien icon (theo mau, tuy chon)",
                                                 .Location = New System.Drawing.Point(8, y),
                                                 .Size = New System.Drawing.Size(966, 254),
                                                 .ForeColor = Color.FromArgb(140, 130, 100)}
        Me.Controls.Add(grpSkillCd)
        For i As Integer = 0 To SKILL_COUNT - 1
            Dim ry As Integer = 24 + i * 34
            Dim idxCap As Integer = i ' capture cho lambda
            chkSkillOn(i) = New CheckBox() With {.Text = "Skill " & (i + 1), .Location = New System.Drawing.Point(10, ry), .Size = New System.Drawing.Size(80, 20)}
            Dim lblCdTitle As New Label() With {.Text = "Hoi chieu (s):", .Location = New System.Drawing.Point(100, ry + 2), .Size = New System.Drawing.Size(90, 18)}
            numSkillCd(i) = New NumericUpDown() With {.Location = New System.Drawing.Point(192, ry), .Size = New System.Drawing.Size(60, 22),
                                                        .DecimalPlaces = 1, .Increment = 0.5D, .Minimum = 0.5D, .Maximum = 600D, .Value = 3D}
            lblSkillCd(i) = New Label() With {.Text = "San sang", .Location = New System.Drawing.Point(266, ry + 2), .Size = New System.Drawing.Size(90, 18),
                                               .ForeColor = Color.FromArgb(120, 200, 120), .Font = New Font("Segoe UI", 9, FontStyle.Bold)}
            btnSkillUse(i) = New Button() With {.Text = "Dung ngay", .Location = New System.Drawing.Point(366, ry - 2), .Size = New System.Drawing.Size(84, 24)}
            AddHandler btnSkillUse(i).Click, Sub() PressSkillManual(idxCap)

            ' ── Pick vung icon skill + lay mau "San sang" (tuy chon) ──
            Dim lblIcon As New Label() With {.Text = "Icon:", .Location = New System.Drawing.Point(458, ry + 2), .Size = New System.Drawing.Size(32, 18)}
            txtSkillX(i) = New TextBox() With {.Location = New System.Drawing.Point(492, ry), .Size = New System.Drawing.Size(38, 22), .Text = "0"}
            txtSkillY(i) = New TextBox() With {.Location = New System.Drawing.Point(532, ry), .Size = New System.Drawing.Size(38, 22), .Text = "0"}
            txtSkillW(i) = New TextBox() With {.Location = New System.Drawing.Point(572, ry), .Size = New System.Drawing.Size(38, 22), .Text = "0"}
            txtSkillH(i) = New TextBox() With {.Location = New System.Drawing.Point(612, ry), .Size = New System.Drawing.Size(38, 22), .Text = "0"}
            btnPickSkill(i) = New Button() With {.Text = "Pick", .Location = New System.Drawing.Point(654, ry - 1), .Size = New System.Drawing.Size(50, 24)}
            AddHandler btnPickSkill(i).Click, Sub() OnPickSkillRegionClick(idxCap)
            skillSwatch(i) = New Panel() With {.Location = New System.Drawing.Point(710, ry + 1), .Size = New System.Drawing.Size(20, 20),
                                                .BackColor = Color.DimGray, .BorderStyle = BorderStyle.FixedSingle}
            btnSkillColor(i) = New Button() With {.Text = "...", .Location = New System.Drawing.Point(734, ry - 1), .Size = New System.Drawing.Size(26, 24)}
            AddHandler btnSkillColor(i).Click, Sub() OnPickSkillColorClick(idxCap)
            lblSkillDetect(i) = New Label() With {.Text = "(chua Pick icon)", .Location = New System.Drawing.Point(766, ry + 2), .Size = New System.Drawing.Size(190, 18),
                                                    .ForeColor = Color.Gray, .Font = New Font("Segoe UI", 8)}
            _colorSkillReady(i) = Color.FromArgb(230, 230, 230)

            grpSkillCd.Controls.AddRange({chkSkillOn(i), lblCdTitle, numSkillCd(i), lblSkillCd(i), btnSkillUse(i),
                                           lblIcon, txtSkillX(i), txtSkillY(i), txtSkillW(i), txtSkillH(i), btnPickSkill(i),
                                           skillSwatch(i), btnSkillColor(i), lblSkillDetect(i)})
        Next
        Dim lblTolTitle As New Label() With {.Text = "Do nhay mau:", .Location = New System.Drawing.Point(10, 24 + SKILL_COUNT * 34 + 2), .Size = New System.Drawing.Size(84, 18), .ForeColor = Color.Gray}
        numSkillColorTol = New NumericUpDown() With {.Location = New System.Drawing.Point(96, 24 + SKILL_COUNT * 34), .Size = New System.Drawing.Size(56, 22),
                                                       .Minimum = 5, .Maximum = 200, .Value = 60}
        grpSkillCd.Controls.AddRange({lblTolTitle, numSkillColorTol})

        Dim lblSkillNote As New Label() With {.Text = "* Hoi chieu (s): van la timer du phong. Neu Pick them vung ""Icon"" + bam ""..."" luc icon DANG SAN SANG de lay mau, Auto-Skill se" & vbCrLf &
                                               "  CHUP ANH THUC TE va CHI bam khi mau icon con giong mau ""San sang"" đa luu (khong con mu theo timer neu hoi chieu that bi lech). ""Do nhay mau"" cang LON cang de cho la San sang.",
                                               .Location = New System.Drawing.Point(160, 24 + SKILL_COUNT * 34 + 2), .Size = New System.Drawing.Size(790, 36), .ForeColor = Color.Gray}
        grpSkillCd.Controls.Add(lblSkillNote)

        y += 262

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

        ' Timer rieng cho hien thi dem nguoc hoi chieu - chay doc lap, KHONG
        ' phu thuoc "Chu ky Attack" (co the cham toi 10s) va KHONG phu thuoc
        ' trang thai Start/Stop, de nguoi dung xem duoc dem nguoc ngay ca khi
        ' vua bam "Dung ngay" thu truoc khi Start bot.
        tmrSkillCd = New Timer() With {.Interval = 100}
        AddHandler tmrSkillCd.Tick, AddressOf OnSkillCdTick
        tmrSkillCd.Start()
        For i As Integer = 0 To SKILL_COUNT - 1
            _skillNextReady(i) = DateTime.MinValue
        Next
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

#Region "Profile (Luu/Tai cac vung Pick + cai dat)"
    Private Sub SaveProfile(showLog As Boolean)
        Try
            Dim p As New BotProfile()
            p.HpX = ParseInt(txtHpX.Text) : p.HpY = ParseInt(txtHpY.Text) : p.HpW = ParseInt(txtHpW.Text) : p.HpH = ParseInt(txtHpH.Text)
            p.VangX = ParseInt(txtVangX.Text) : p.VangY = ParseInt(txtVangY.Text) : p.VangW = ParseInt(txtVangW.Text) : p.VangH = ParseInt(txtVangH.Text)
            p.VkhoaX = ParseInt(txtVkhoaX.Text) : p.VkhoaY = ParseInt(txtVkhoaY.Text) : p.VkhoaW = ParseInt(txtVkhoaW.Text) : p.VkhoaH = ParseInt(txtVkhoaH.Text)
            p.BacX = ParseInt(txtBacX.Text) : p.BacY = ParseInt(txtBacY.Text) : p.BacW = ParseInt(txtBacW.Text) : p.BacH = ParseInt(txtBacH.Text)
            p.ExpX = ParseInt(txtExpX.Text) : p.ExpY = ParseInt(txtExpY.Text) : p.ExpW = ParseInt(txtExpW.Text) : p.ExpH = ParseInt(txtExpH.Text)
            p.ToaDoX = ParseInt(txtCoordX.Text) : p.ToaDoY = ParseInt(txtCoordY.Text) : p.ToaDoW = ParseInt(txtCoordW.Text) : p.ToaDoH = ParseInt(txtCoordH.Text)
            p.BanDoX = ParseInt(txtMapX.Text) : p.BanDoY = ParseInt(txtMapY.Text) : p.BanDoW = ParseInt(txtMapW.Text) : p.BanDoH = ParseInt(txtMapH.Text)
            p.AtkX = ParseInt(txtAtkX.Text) : p.AtkY = ParseInt(txtAtkY.Text) : p.AtkW = ParseInt(txtAtkW.Text) : p.AtkH = ParseInt(txtAtkH.Text)
            p.AtkPointX = p.AtkX : p.AtkPointY = p.AtkY ' tuong thich nguoc voi ban cu chi doc AtkPointX/Y
            p.AtkIntervalMs = CInt(numAtkIntervalMs.Value)
            p.AutoAttack = chkAutoAttack.Checked
            p.AutoSkill = chkAutoSkill.Checked
            p.UseHpPotion = chkUseHpPotion.Checked
            p.HpPotionPct = CInt(numHpPotionPct.Value)
            p.HpPotionKey = txtHpPotionKey.Text
            Dim skOn(SKILL_COUNT - 1) As Boolean
            Dim skCd(SKILL_COUNT - 1) As Double
            Dim skX(SKILL_COUNT - 1) As Integer, skY(SKILL_COUNT - 1) As Integer
            Dim skW(SKILL_COUNT - 1) As Integer, skH(SKILL_COUNT - 1) As Integer
            Dim skColor(SKILL_COUNT - 1) As Integer
            For i As Integer = 0 To SKILL_COUNT - 1
                skOn(i) = chkSkillOn(i).Checked
                skCd(i) = CDbl(numSkillCd(i).Value)
                skX(i) = ParseInt(txtSkillX(i).Text) : skY(i) = ParseInt(txtSkillY(i).Text)
                skW(i) = ParseInt(txtSkillW(i).Text) : skH(i) = ParseInt(txtSkillH(i).Text)
                skColor(i) = _colorSkillReady(i).ToArgb()
            Next
            p.SkillOn = skOn
            p.SkillCdSec = skCd
            p.SkillX = skX : p.SkillY = skY : p.SkillW = skW : p.SkillH = skH
            p.SkillReadyColorArgb = skColor
            p.SkillColorTolerance = CInt(numSkillColorTol.Value)

            Dim json As String = JsonSerializer.Serialize(p, New JsonSerializerOptions With {.WriteIndented = True})
            File.WriteAllText(ProfilePath, json)
            If showLog Then Log("[Profile] Da luu: " & ProfilePath)
        Catch ex As Exception
            If showLog Then Log("[Profile] Loi luu: " & ex.Message)
        End Try
    End Sub

    Private Sub LoadProfile(showLog As Boolean)
        Try
            If Not File.Exists(ProfilePath) Then
                If showLog Then Log("[Profile] Chua co file profile de tai (" & ProfilePath & ")")
                Return
            End If
            Dim json As String = File.ReadAllText(ProfilePath)
            Dim p As BotProfile = JsonSerializer.Deserialize(Of BotProfile)(json)
            If p Is Nothing Then Return

            txtHpX.Text = p.HpX.ToString() : txtHpY.Text = p.HpY.ToString() : txtHpW.Text = p.HpW.ToString() : txtHpH.Text = p.HpH.ToString()
            txtVangX.Text = p.VangX.ToString() : txtVangY.Text = p.VangY.ToString() : txtVangW.Text = p.VangW.ToString() : txtVangH.Text = p.VangH.ToString()
            txtVkhoaX.Text = p.VkhoaX.ToString() : txtVkhoaY.Text = p.VkhoaY.ToString() : txtVkhoaW.Text = p.VkhoaW.ToString() : txtVkhoaH.Text = p.VkhoaH.ToString()
            txtBacX.Text = p.BacX.ToString() : txtBacY.Text = p.BacY.ToString() : txtBacW.Text = p.BacW.ToString() : txtBacH.Text = p.BacH.ToString()
            txtExpX.Text = p.ExpX.ToString() : txtExpY.Text = p.ExpY.ToString() : txtExpW.Text = p.ExpW.ToString() : txtExpH.Text = p.ExpH.ToString()
            txtCoordX.Text = p.ToaDoX.ToString() : txtCoordY.Text = p.ToaDoY.ToString() : txtCoordW.Text = p.ToaDoW.ToString() : txtCoordH.Text = p.ToaDoH.ToString()
            txtMapX.Text = p.BanDoX.ToString() : txtMapY.Text = p.BanDoY.ToString() : txtMapW.Text = p.BanDoW.ToString() : txtMapH.Text = p.BanDoH.ToString()

            ' Tuong thich nguoc: profile cu chi co AtkPointX/Y (1 diem, W/H=0
            ' vi khong ton tai). Profile moi co them AtkW/AtkH -> uu tien dung
            ' neu co (>0), khong thi rot ve diem cu.
            If p.AtkW > 0 OrElse p.AtkH > 0 Then
                txtAtkX.Text = p.AtkX.ToString() : txtAtkY.Text = p.AtkY.ToString()
                txtAtkW.Text = p.AtkW.ToString() : txtAtkH.Text = p.AtkH.ToString()
            Else
                txtAtkX.Text = p.AtkPointX.ToString() : txtAtkY.Text = p.AtkPointY.ToString()
                txtAtkW.Text = "0" : txtAtkH.Text = "0"
            End If

            If p.AtkIntervalMs >= CInt(numAtkIntervalMs.Minimum) AndAlso p.AtkIntervalMs <= CInt(numAtkIntervalMs.Maximum) Then
                numAtkIntervalMs.Value = p.AtkIntervalMs
            End If
            chkAutoAttack.Checked = p.AutoAttack
            chkAutoSkill.Checked = p.AutoSkill
            chkUseHpPotion.Checked = p.UseHpPotion
            If p.HpPotionPct >= CInt(numHpPotionPct.Minimum) AndAlso p.HpPotionPct <= CInt(numHpPotionPct.Maximum) Then
                numHpPotionPct.Value = p.HpPotionPct
            End If
            If Not String.IsNullOrEmpty(p.HpPotionKey) Then txtHpPotionKey.Text = p.HpPotionKey.Substring(0, 1)

            If p.SkillOn IsNot Nothing Then
                For i As Integer = 0 To Math.Min(SKILL_COUNT, p.SkillOn.Length) - 1
                    chkSkillOn(i).Checked = p.SkillOn(i)
                Next
            End If
            If p.SkillCdSec IsNot Nothing Then
                For i As Integer = 0 To Math.Min(SKILL_COUNT, p.SkillCdSec.Length) - 1
                    Dim v As Decimal = CDec(p.SkillCdSec(i))
                    v = Math.Max(numSkillCd(i).Minimum, Math.Min(numSkillCd(i).Maximum, v))
                    numSkillCd(i).Value = v
                Next
            End If
            If p.SkillX IsNot Nothing AndAlso p.SkillY IsNot Nothing AndAlso p.SkillW IsNot Nothing AndAlso p.SkillH IsNot Nothing Then
                Dim n As Integer = SKILL_COUNT
                n = Math.Min(n, p.SkillX.Length) : n = Math.Min(n, p.SkillY.Length)
                n = Math.Min(n, p.SkillW.Length) : n = Math.Min(n, p.SkillH.Length)
                For i As Integer = 0 To n - 1
                    txtSkillX(i).Text = p.SkillX(i).ToString() : txtSkillY(i).Text = p.SkillY(i).ToString()
                    txtSkillW(i).Text = p.SkillW(i).ToString() : txtSkillH(i).Text = p.SkillH(i).ToString()
                Next
            End If
            If p.SkillReadyColorArgb IsNot Nothing Then
                For i As Integer = 0 To Math.Min(SKILL_COUNT, p.SkillReadyColorArgb.Length) - 1
                    _colorSkillReady(i) = Color.FromArgb(p.SkillReadyColorArgb(i))
                    skillSwatch(i).BackColor = _colorSkillReady(i)
                Next
            End If
            If p.SkillColorTolerance >= CInt(numSkillColorTol.Minimum) AndAlso p.SkillColorTolerance <= CInt(numSkillColorTol.Maximum) Then
                numSkillColorTol.Value = p.SkillColorTolerance
            End If

            If showLog Then Log("[Profile] Da tai: " & ProfilePath)
        Catch ex As Exception
            If showLog Then Log("[Profile] Loi tai: " & ex.Message)
        End Try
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
        SaveProfile(False)
    End Sub

    ' Pick vung ICON cho 1 skill cu the (mang txtSkillX/Y/W/H theo index i).
    Private Async Sub OnPickSkillRegionClick(i As Integer)
        Log("[Pick] Sang cua so Game va keo chon vung ICON cho Skill " & (i + 1) & "...")
        _game.Activate()
        Dim r As Rectangle? = Await _game.PickRegionAsync()
        If r Is Nothing Then
            Log("[Pick] Da huy.")
            Return
        End If
        txtSkillX(i).Text = r.Value.X.ToString() : txtSkillY(i).Text = r.Value.Y.ToString()
        txtSkillW(i).Text = r.Value.Width.ToString() : txtSkillH(i).Text = r.Value.Height.ToString()
        lblSkillDetect(i).Text = "(chua lay mau)"
        Log("[Pick] Icon Skill " & (i + 1) & " = (" & r.Value.X & "," & r.Value.Y & "," & r.Value.Width & "," & r.Value.Height & ")")
        SaveProfile(False)
    End Sub

    ' Lay mau "San sang" cho 1 skill: chup lai anh hien tai, crop dung vung
    ' icon da Pick, cho nguoi dung bam vao dung pixel dai dien luc skill
    ' DANG DUNG DUOC (khong bi xam/toi vi hoi chieu).
    Private Async Sub OnPickSkillColorClick(i As Integer)
        Dim w As Integer = ParseInt(txtSkillW(i).Text)
        Dim h As Integer = ParseInt(txtSkillH(i).Text)
        If w < 2 OrElse h < 2 Then
            Log("[Mau Skill] Hay Pick vung Icon cho Skill " & (i + 1) & " truoc.")
            Return
        End If
        Dim full As Bitmap = Await _game.CaptureFullAsync()
        If full Is Nothing Then
            Log("[Mau Skill] Khong chup duoc anh tu cua so Game.")
            Return
        End If
        Using full
            Using crop As Bitmap = CropSafe(full, ParseInt(txtSkillX(i).Text), ParseInt(txtSkillY(i).Text), w, h)
                If crop Is Nothing OrElse crop.Width < 1 OrElse crop.Height < 1 Then
                    Log("[Mau Skill] Vung icon Skill " & (i + 1) & " chua hop le.")
                    Return
                End If
                Dim picked As Color? = ColorSamplerDialog.PickColor(crop)
                If picked IsNot Nothing Then
                    _colorSkillReady(i) = picked.Value
                    skillSwatch(i).BackColor = picked.Value
                    lblSkillDetect(i).Text = "(da lay mau San sang)"
                    Log("[Mau Skill] Skill " & (i + 1) & " mau San sang = R" & picked.Value.R & " G" & picked.Value.G & " B" & picked.Value.B)
                    SaveProfile(False)
                End If
            End Using
        End Using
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

        Dim curStr As String = FirstDigitRun(leftPart)
        Dim maxStr As String = FirstDigitRun(rightPart)

        If curStr.Length = 0 OrElse maxStr.Length = 0 Then Return False
        If Not Double.TryParse(curStr, curVal) Then Return False
        If Not Double.TryParse(maxStr, maxVal) Then Return False
        If maxVal <= 0.0R Then Return False
        Return True
    End Function

    ' Lay CHUOI SO LIEN TUC DAU TIEN trong s (bo qua khoang trang dau), dung
    ' cho ca chu OCR bi dinh rac phia sau (VD "5800000000 . 3 2" -> chi lay
    ' "5800000000", KHONG noi them "3","2" vao lam so bi sai lech hang chuc
    ' lan nhu truoc).
    Private Function FirstDigitRun(s As String) As String
        Dim i As Integer = 0
        While i < s.Length AndAlso Not Char.IsDigit(s(i))
            i += 1
        End While
        Dim sb As New System.Text.StringBuilder()
        While i < s.Length AndAlso Char.IsDigit(s(i))
            sb.Append(s(i))
            i += 1
        End While
        Return sb.ToString()
    End Function

    ' Mau trung binh (RGB) cua toan bo vung icon skill - dung de so sanh voi
    ' mau "San sang" da luu, nham nhan biet icon dang sang (dung duoc) hay
    ' dang bi xam/toi (con hoi chieu) ma khong can OCR.
    Private Function AverageColor(bmp As Bitmap) As Color
        Dim sr As Long = 0, sg As Long = 0, sb As Long = 0, cnt As Long = 0
        Dim rect As New Rectangle(0, 0, bmp.Width, bmp.Height)
        Dim bd As BitmapData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Try
            Dim buf(3) As Byte
            For yy As Integer = 0 To bmp.Height - 1
                Dim rowStart As Integer = yy * bd.Stride
                For xx As Integer = 0 To bmp.Width - 1
                    Marshal.Copy(bd.Scan0 + rowStart + xx * 4, buf, 0, 4)
                    sb += buf(0) : sg += buf(1) : sr += buf(2) ' BGRA
                    cnt += 1
                Next
            Next
        Finally
            bmp.UnlockBits(bd)
        End Try
        If cnt = 0 Then Return Color.Black
        Return Color.FromArgb(CInt(sr \ cnt), CInt(sg \ cnt), CInt(sb \ cnt))
    End Function

    Private Function ColorDistance(a As Color, b As Color) As Double
        Dim dr As Double = a.R - b.R
        Dim dg As Double = a.G - b.G
        Dim db As Double = a.B - b.B
        Return Math.Sqrt(dr * dr + dg * dg + db * db)
    End Function

    ' Tra ve Nothing neu skill i CHUA duoc Pick vung Icon (khong the nhan
    ' dien, phai rot ve timer). Tra ve True/False neu da Pick + da lay mau.
    Private Function IsSkillReadyByColor(i As Integer, full As Bitmap) As Boolean?
        Dim w As Integer = ParseInt(txtSkillW(i).Text)
        Dim h As Integer = ParseInt(txtSkillH(i).Text)
        If w < 2 OrElse h < 2 Then Return Nothing
        Using crop As Bitmap = CropSafe(full, ParseInt(txtSkillX(i).Text), ParseInt(txtSkillY(i).Text), w, h)
            If crop Is Nothing OrElse crop.Width < 2 OrElse crop.Height < 2 Then Return Nothing
            Dim avg As Color = AverageColor(crop)
            Dim dist As Double = ColorDistance(avg, _colorSkillReady(i))
            Return dist < CDbl(numSkillColorTol.Value)
        End Using
    End Function

    Private Function ReadBarPctFromBmp(bmp As Bitmap) As Integer
        If bmp Is Nothing OrElse bmp.Width < 2 Then Return 0
        Try
            Dim filled As Integer = 0
            Dim total As Integer = 0
            Dim midY As Integer = bmp.Height \ 2
            Dim rect As New Rectangle(0, 0, bmp.Width, bmp.Height)
            Dim bd As BitmapData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
            Try
                Dim rowStart As Integer = midY * bd.Stride
                Dim buf(3) As Byte
                For x As Integer = 0 To bmp.Width - 1
                    Marshal.Copy(bd.Scan0 + rowStart + x * 4, buf, 0, 4)
                    Dim r As Integer = buf(2), g As Integer = buf(1), b As Integer = buf(0) ' BGRA
                    total += 1
                    ' Coi la "da to mau" neu khong phai mau nen toi/xam (nguong don gian
                    ' dua tren do bao hoa mau - thanh HP/EXP thuong co mau ro net).
                    Dim maxc As Integer = Math.Max(r, Math.Max(g, b))
                    Dim minc As Integer = Math.Min(r, Math.Min(g, b))
                    If maxc - minc > 25 OrElse maxc > 150 Then filled += 1
                Next
            Finally
                bmp.UnlockBits(bd)
            End Try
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
        ' Lay mau nen tu 4 goc anh de vien pad dong bo voi nen that, giup OCR
        ' de doc hon. Boc rieng buoc lay mau nay: neu vi ly do gi do that bai
        ' (bat ke nguyen nhan), CHI dung mau trang mac dinh thay vi huy ca lan
        ' doc OCR nay - tranh mat trang du lieu HP/EXP/... vi 1 buoc phu.
        Dim bg As Color = Color.White
        Try
            Dim c1 As Color, c2 As Color, c3 As Color, c4 As Color
            Dim rect As New Rectangle(0, 0, src.Width, src.Height)
            Dim bd As BitmapData = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
            Try
                Dim buf(3) As Byte
                Dim w As Integer = src.Width, h As Integer = src.Height
                Dim GetPx = Function(x As Integer, y As Integer) As Color
                                Dim off As Integer = y * bd.Stride + x * 4
                                Marshal.Copy(bd.Scan0 + off, buf, 0, 4)
                                Return Color.FromArgb(buf(3), buf(2), buf(1), buf(0)) ' A,R,G,B (BGRA trong bo nho)
                            End Function
                c1 = GetPx(0, 0)
                c2 = GetPx(w - 1, 0)
                c3 = GetPx(0, h - 1)
                c4 = GetPx(w - 1, h - 1)
            Finally
                src.UnlockBits(bd)
            End Try
            bg = Color.FromArgb(
                SafeByte((c1.R + c2.R + c3.R + c4.R) / 4.0R),
                SafeByte((c1.G + c2.G + c3.G + c4.G) / 4.0R),
                SafeByte((c1.B + c2.B + c3.B + c4.B) / 4.0R))
        Catch
            bg = Color.White ' fallback an toan, khong lam hong ca lan doc
        End Try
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
    Private _statTickBusy As Boolean = False

    Private Async Sub OnStatTick(s As Object, e As EventArgs)
        If Not _running Then Return
        ' Neu tick truoc (OCR/xu ly anh co the mat >600ms) chua xong ma tick
        ' moi da toi, BO QUA tick nay - tranh chong lan 2 tick cung luc, vi
        ' 2 tick se cung tranh nhau dispose/dung chung "_lastFullCap" (1 tick
        ' dispose bitmap trong luc tick kia dang doc no giua chung -> gay loi
        ' la nhu OverflowException khi thao tac tren bitmap da bi huy).
        If _statTickBusy Then Return
        _statTickBusy = True
        Try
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
        Finally
            _statTickBusy = False
        End Try
    End Sub

    Private Async Sub OnAutoTick(s As Object, e As EventArgs)
        If Not _running Then Return
        Try
            If chkAutoAttack.Checked Then
                Dim ax As Integer = ParseInt(txtAtkX.Text)
                Dim ay As Integer = ParseInt(txtAtkY.Text)
                Dim aw As Integer = ParseInt(txtAtkW.Text)
                Dim ah As Integer = ParseInt(txtAtkH.Text)
                Dim cx As Integer, cy As Integer
                If aw > 2 AndAlso ah > 2 Then
                    cx = ax + _rndAtk.Next(0, aw)
                    cy = ay + _rndAtk.Next(0, ah)
                Else
                    cx = ax : cy = ay
                End If
                Await _game.CdpClickAt(cx, cy)
                Log("[Auto] Attack click @ (" & cx & "," & cy & ")" & If(aw > 2 AndAlso ah > 2, " [trong vung " & aw & "x" & ah & "]", ""))
            End If

            If chkAutoSkill.Checked Then
                ' Chi chup 1 lan anh full (dung chung cho ca 5 skill) neu co
                ' it nhat 1 skill da Pick vung Icon - tranh chup thua khi
                ' khong ai dung tinh nang nhan dien mau.
                Dim needShot As Boolean = False
                For i As Integer = 0 To SKILL_COUNT - 1
                    If chkSkillOn(i).Checked AndAlso ParseInt(txtSkillW(i).Text) >= 2 AndAlso ParseInt(txtSkillH(i).Text) >= 2 Then
                        needShot = True : Exit For
                    End If
                Next
                Dim shot As Bitmap = Nothing
                Try
                    If needShot Then shot = Await _game.CaptureFullAsync()

                    For i As Integer = 0 To SKILL_COUNT - 1
                        If Not chkSkillOn(i).Checked Then Continue For
                        If DateTime.Now < _skillNextReady(i) Then Continue For ' con hoi chieu theo timer khai tay

                        Dim readyByColor As Boolean? = If(shot IsNot Nothing, IsSkillReadyByColor(i, shot), Nothing)
                        If readyByColor Is Nothing Then
                            ' Chua Pick vung Icon cho skill nay -> giu hanh vi
                            ' cu, chi dua vao timer khai tay.
                            Await PressSkillAsync(i)
                        ElseIf readyByColor.Value Then
                            Await PressSkillAsync(i)
                            lblSkillDetect(i).Text = "Mau: San sang -> da bam"
                            lblSkillDetect(i).ForeColor = Color.FromArgb(120, 200, 120)
                        Else
                            lblSkillDetect(i).Text = "Mau: con hoi chieu (bo qua)"
                            lblSkillDetect(i).ForeColor = Color.FromArgb(230, 140, 60)
                        End If
                    Next
                Finally
                    shot?.Dispose()
                End Try
            End If
        Catch ex As Exception
            Log("[Auto] Loi: " & ex.Message)
        End Try
    End Sub

    ' Bam 1 skill (phim so 1..5) va bat dau dem hoi chieu theo gia tri
    ' numSkillCd(i) (giay) nguoi dung da khai. Dung chung cho ca Auto-Skill
    ' va nut "Dung ngay" bam tay.
    Private Async Function PressSkillAsync(i As Integer) As Task
        Dim vk As Integer = Keys.D1 + i
        Await _game.CdpPressKey(vk, (i + 1).ToString())
        Dim cdSec As Double = CDbl(numSkillCd(i).Value)
        _skillNextReady(i) = DateTime.Now.AddSeconds(cdSec)
        Log("[Auto] Dung Skill " & (i + 1) & " - hoi chieu " & cdSec.ToString("0.0") & "s")
    End Function

    ' Nut "Dung ngay" - bam tay 1 skill de test/dung ngoai luc Auto-Skill,
    ' hoat dong ngay ca khi bot chua Start, mien la WebView2 da san sang.
    Private Async Sub PressSkillManual(i As Integer)
        If Not _game.CoreReady Then
            Log("[Skill] WebView2 (cua so Game) chua san sang.")
            Return
        End If
        Try
            Await PressSkillAsync(i)
        Catch ex As Exception
            Log("[Skill] Loi khi dung Skill " & (i + 1) & ": " & ex.Message)
        End Try
    End Sub

    ' Cap nhat nhan dem nguoc hoi chieu cho ca 5 skill, chay doc lap moi
    ' 100ms - khong lien quan Start/Stop hay Chu ky Attack.
    Private Sub OnSkillCdTick(s As Object, e As EventArgs)
        For i As Integer = 0 To SKILL_COUNT - 1
            Dim remain As Double = (_skillNextReady(i) - DateTime.Now).TotalSeconds
            If remain <= 0 Then
                lblSkillCd(i).Text = "San sang"
                lblSkillCd(i).ForeColor = Color.FromArgb(120, 200, 120)
            Else
                lblSkillCd(i).Text = remain.ToString("0.0") & "s"
                lblSkillCd(i).ForeColor = Color.FromArgb(230, 140, 60)
            End If
        Next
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
        SaveProfile(False)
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
