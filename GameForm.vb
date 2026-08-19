Imports System
Imports System.Drawing
Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Microsoft.Web.WebView2.Core
Imports Microsoft.Web.WebView2.WinForms

' ============================================================================
'  GameForm - CUA SO RIENG chi chua khung WebView2 (game).
'  Tach khoi ControlForm de nguoi dung co the phong to/resize thoai mai,
'  giup viec "Pick" vung chup (HP/EXP/Vang/Toa do/Ban do...) de va chinh xac
'  hon nhieu so voi truoc day (khung game bi ep nho lai de chia cho panel
'  cau hinh ben canh).
'
'  ControlForm (VLTKWebBotForm) se giu 1 tham chieu toi GameForm nay va goi
'  cac ham cong khai (CaptureFullAsync, CdpClickAt, CdpPressKey,
'  PickRegionAsync, PickPointAsync) - moi thao tac lien quan truc tiep den
'  WebView2 deu nam o day, ControlForm khong con dong nao dung wv truc tiep.
' ============================================================================
Public Class GameForm
    Inherits Form

    Public wv As WebView2
    Private txtUrl As TextBox
    Private btnGo As Button
    Private lblStatus As Label

    Private _coreReady As Boolean = False
    Public ReadOnly Property CoreReady As Boolean
        Get
            Return _coreReady
        End Get
    End Property

    ' Su kien de ControlForm cap nhat log/trang thai cua no ma khong can biet
    ' chi tiet ben trong GameForm nay.
    Public Event LogMessage(msg As String)
    Public Event StatusChanged(status As String)
    Public Event CoreReadyChanged(ready As Boolean)

    Private _pickOverlay As Panel = Nothing
    Private _pickShot As Bitmap = Nothing

    Public Sub New()
        Me.Text = "VLTK Web Bot - Man hinh Game"
        Me.Size = New System.Drawing.Size(1200, 900)
        Me.StartPosition = FormStartPosition.Manual
        Me.Location = New System.Drawing.Point(20, 20)
        Me.FormBorderStyle = FormBorderStyle.Sizable
        Me.MaximizeBox = True
        BuildUI()
        AddHandler Me.Shown, AddressOf OnFormShown
    End Sub

    Private Sub BuildUI()
        Dim y As Integer = 8
        Dim lblUrl As New Label() With {.Text = "URL:", .Location = New System.Drawing.Point(8, y + 4), .Size = New System.Drawing.Size(32, 18)}
        txtUrl = New TextBox() With {.Location = New System.Drawing.Point(44, y), .Size = New System.Drawing.Size(700, 24),
                                      .Text = "https://vltkh5.zalogames.me/play-game",
                                      .Anchor = AnchorStyles.Top Or AnchorStyles.Left Or AnchorStyles.Right}
        btnGo = New Button() With {.Text = "Load", .Location = New System.Drawing.Point(752, y - 1), .Size = New System.Drawing.Size(70, 26),
                                    .Anchor = AnchorStyles.Top Or AnchorStyles.Right}
        AddHandler btnGo.Click, AddressOf OnGoClick
        lblStatus = New Label() With {.Text = "[chua ket noi]", .Location = New System.Drawing.Point(830, y + 4), .Size = New System.Drawing.Size(340, 18),
                                       .Anchor = AnchorStyles.Top Or AnchorStyles.Right}
        Me.Controls.AddRange({lblUrl, txtUrl, btnGo, lblStatus})
        y += 32

        wv = New WebView2() With {.Location = New System.Drawing.Point(8, y), .Dock = DockStyle.Fill}
        ' Dung mot Panel chua wv de tru lai khoang trang tren cung cho thanh URL,
        ' vi Dock=Fill se de len ca thanh URL neu them thang vao Form.
        Dim hostPanel As New Panel() With {.Location = New System.Drawing.Point(0, y), .Size = New System.Drawing.Size(Me.ClientSize.Width, Me.ClientSize.Height - y),
                                            .Anchor = AnchorStyles.Top Or AnchorStyles.Bottom Or AnchorStyles.Left Or AnchorStyles.Right}
        wv.Dock = DockStyle.Fill
        hostPanel.Controls.Add(wv)
        Me.Controls.Add(hostPanel)
    End Sub

    Private Async Sub OnFormShown(s As Object, e As EventArgs)
        Await InitWebView()
    End Sub

    Private Async Function InitWebView() As Task
        Try
            RaiseEvent LogMessage("[Init] Dang khoi tao WebView2...")
            Dim userDataDir As String = Path.Combine(Application.StartupPath, "webview2_data")
            Directory.CreateDirectory(userDataDir)
            Dim env As CoreWebView2Environment = Await CoreWebView2Environment.CreateAsync(Nothing, userDataDir)
            Await wv.EnsureCoreWebView2Async(env)
            _coreReady = True
            RaiseEvent CoreReadyChanged(True)
            AddHandler wv.CoreWebView2.NavigationCompleted, AddressOf OnNavCompleted
            lblStatus.Text = "[San sang]"
            RaiseEvent StatusChanged("[San sang]")
            RaiseEvent LogMessage("[Init] WebView2 san sang. Nhap URL roi bam Load.")
            If Not String.IsNullOrWhiteSpace(txtUrl.Text) Then
                wv.CoreWebView2.Navigate(txtUrl.Text.Trim())
            End If
        Catch ex As Exception
            lblStatus.Text = "[Loi WebView2]"
            RaiseEvent StatusChanged("[Loi WebView2]")
            RaiseEvent LogMessage("[Init] LOI: " & ex.Message)
            MessageBox.Show("Khong khoi tao duoc WebView2." & vbCrLf & vbCrLf &
                             "Ban can cai 'Microsoft Edge WebView2 Runtime' (thuong da co san tren Win10/11)." & vbCrLf &
                             "Tai tai: https://developer.microsoft.com/microsoft-edge/webview2/" & vbCrLf & vbCrLf &
                             ex.Message, "VLTK Web Bot", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Function

    Private Sub OnGoClick(s As Object, e As EventArgs)
        Navigate(txtUrl.Text)
    End Sub

    Public Sub Navigate(url As String)
        If Not _coreReady OrElse wv.CoreWebView2 Is Nothing Then
            RaiseEvent LogMessage("[Load] WebView2 chua san sang, doi vai giay roi thu lai.")
            Return
        End If
        url = url.Trim()
        If url = "" Then Return
        If Not (url.StartsWith("http://") OrElse url.StartsWith("https://")) Then url = "https://" & url
        wv.CoreWebView2.Navigate(url)
    End Sub

    Private Sub OnNavCompleted(s As Object, e As CoreWebView2NavigationCompletedEventArgs)
        If e.IsSuccess Then
            lblStatus.Text = "[Da tai xong]"
            RaiseEvent StatusChanged("[Da tai xong]")
            RaiseEvent LogMessage("[Nav] Tai xong: " & wv.CoreWebView2.Source)
        Else
            lblStatus.Text = "[Loi tai trang]"
            RaiseEvent StatusChanged("[Loi tai trang]")
            RaiseEvent LogMessage("[Nav] Loi tai trang, ma: " & e.WebErrorStatus.ToString())
        End If
    End Sub

#Region "Capture"
    Public Async Function CaptureFullAsync() As Task(Of Bitmap)
        If Not _coreReady OrElse wv.CoreWebView2 Is Nothing Then Return Nothing
        Try
            Using ms As New MemoryStream()
                Await wv.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms)
                ms.Position = 0
                Using raw As New Bitmap(ms)
                    Return New Bitmap(raw)
                End Using
            End Using
        Catch ex As Exception
            RaiseEvent LogMessage("[Capture] Loi: " & ex.Message)
            Return Nothing
        End Try
    End Function
#End Region

#Region "CDP Input Dispatch"
    Public Async Function CdpClickAt(x As Integer, y As Integer) As Task
        If Not _coreReady OrElse wv.CoreWebView2 Is Nothing Then Return
        Try
            Dim down As String = "{""type"":""mousePressed"",""x"":" & x & ",""y"":" & y & ",""button"":""left"",""clickCount"":1}"
            Await wv.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", down)
            Dim up As String = "{""type"":""mouseReleased"",""x"":" & x & ",""y"":" & y & ",""button"":""left"",""clickCount"":1}"
            Await wv.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", up)
        Catch ex As Exception
            RaiseEvent LogMessage("[CDP] Loi click: " & ex.Message)
        End Try
    End Function

    Public Async Function CdpPressKey(winVk As Integer, keyText As String) As Task
        If Not _coreReady OrElse wv.CoreWebView2 Is Nothing Then Return
        Try
            Dim down As String = "{""type"":""keyDown"",""windowsVirtualKeyCode"":" & winVk & ",""key"":""" & keyText & """}"
            Await wv.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", down)
            Dim up As String = "{""type"":""keyUp"",""windowsVirtualKeyCode"":" & winVk & ",""key"":""" & keyText & """}"
            Await wv.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", up)
        Catch ex As Exception
            RaiseEvent LogMessage("[CDP] Loi phim: " & ex.Message)
        End Try
    End Function
#End Region

#Region "Pick Tool (overlay dat de len WebView2 cua chinh Form nay)"
    ' Tra ve Nothing neu nguoi dung bam Esc / huy. Vi form nay gio co the phong
    ' to toan man hinh, viec keo-chon vung se de va chinh xac hon nhieu.
    Public Async Function PickRegionAsync() As Task(Of Rectangle?)
        Dim result As Rectangle? = Await RunPick(False)
        Return result
    End Function

    Public Async Function PickPointAsync() As Task(Of System.Drawing.Point?)
        Dim r As Rectangle? = Await RunPick(True)
        If r Is Nothing Then Return Nothing
        Return New System.Drawing.Point(r.Value.X, r.Value.Y)
    End Function

    Private Async Function RunPick(isPoint As Boolean) As Task(Of Rectangle?)
        If wv.Width < 10 OrElse wv.Height < 10 Then
            RaiseEvent LogMessage("[Pick] WebView2 chua co kich thuoc hop le.")
            Return Nothing
        End If

        Dim shot As Bitmap = Await CaptureFullAsync()
        If shot Is Nothing Then
            RaiseEvent LogMessage("[Pick] Khong chup duoc anh WebView2 (co the trang chua tai xong).")
        End If
        _pickShot = shot

        Dim tcs As New TaskCompletionSource(Of Rectangle?)()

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

            Dim scaleX As Double = 1.0R
            Dim scaleY As Double = 1.0R
            If shot IsNot Nothing AndAlso over.Width > 0 AndAlso over.Height > 0 Then
                scaleX = shot.Width / CDbl(over.Width)
                scaleY = shot.Height / CDbl(over.Height)
            End If
            RaiseEvent LogMessage("[Pick-debug] shot=" & If(shot Is Nothing, "null", shot.Width & "x" & shot.Height) &
                " overlay=" & over.Width & "x" & over.Height & " scale=" & scaleX.ToString("0.000") & "," & scaleY.ToString("0.000"))

            If isPoint Then
                ' TRUOC DAY: dung thang me2.Location (toa do logic cua overlay)
                ' ma KHONG quy doi ve toa do thuc trong anh chup (co the khac
                ' nhau neu man hinh dang DPI scale != 100%, hoac cua so Game
                ' vua bi resize) - khien diem Auto-Attack bi LECH so voi noi
                ' nguoi dung thuc su bam. Ap dung scaleX/scaleY giong nhu
                ' nhanh chon vung ben duoi de dong bo.
                Dim rawP As System.Drawing.Point = me2.Location
                Dim p As New System.Drawing.Point(CInt(rawP.X * scaleX), CInt(rawP.Y * scaleY))
                ClosePickOverlay()
                If Math.Abs(scaleX - 1.0R) > 0.01R OrElse Math.Abs(scaleY - 1.0R) > 0.01R Then
                    RaiseEvent LogMessage("[Pick] Da quy doi DPI diem: scaleX=" & scaleX.ToString("0.00") & " scaleY=" & scaleY.ToString("0.00") &
                        " (raw=" & rawP.X & "," & rawP.Y & " -> " & p.X & "," & p.Y & ")")
                End If
                tcs.TrySetResult(New Rectangle(p.X, p.Y, 0, 0))
            Else
                selRect = MakeRect(startPt, me2.Location)
                Dim scaledRect As New Rectangle(
                    CInt(selRect.X * scaleX), CInt(selRect.Y * scaleY),
                    CInt(selRect.Width * scaleX), CInt(selRect.Height * scaleY))
                ClosePickOverlay()
                If selRect.Width > 4 AndAlso selRect.Height > 4 Then
                    If Math.Abs(scaleX - 1.0R) > 0.01R OrElse Math.Abs(scaleY - 1.0R) > 0.01R Then
                        RaiseEvent LogMessage("[Pick] Da quy doi DPI: scaleX=" & scaleX.ToString("0.00") & " scaleY=" & scaleY.ToString("0.00") &
                            " (raw=" & selRect.X & "," & selRect.Y & "," & selRect.Width & "," & selRect.Height & ")")
                    End If
                    tcs.TrySetResult(scaledRect)
                Else
                    RaiseEvent LogMessage("[Pick] Vung chon qua nho (< 4px), huy. Hay keo chon 1 vung ro rang hon.")
                    tcs.TrySetResult(Nothing)
                End If
            End If
        End Sub
        AddHandler over.KeyDown, Sub(os, ke)
            If ke.KeyCode = Keys.Escape Then
                ClosePickOverlay()
                tcs.TrySetResult(Nothing)
            End If
        End Sub

        over.TabStop = True
        over.Focus()

        Return Await tcs.Task
    End Function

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
#End Region

End Class
