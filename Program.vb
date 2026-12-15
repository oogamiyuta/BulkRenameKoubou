Imports System.Windows.Forms

Public Module Program

    ''' <summary>
    ''' 通常起動: GUIを表示。
    ''' --selftest [出力フォルダ]: 自動検証を実行し、合否で終了コードを返す(0=全合格)。
    ''' </summary>
    <STAThread>
    Public Function Main(args As String()) As Integer
        Dim selfTestDir As String = Nothing
        Dim i As Integer = 0
        While i < args.Length
            If args(i).ToLowerInvariant() = "--selftest" Then
                selfTestDir = If(i + 1 < args.Length AndAlso Not args(i + 1).StartsWith("--"),
                                 args(i + 1), "selftest-output")
                i += 1
            End If
            i += 1
        End While

        If selfTestDir IsNot Nothing Then
            Return SelfTestRunner.Run(selfTestDir)
        End If

        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.Run(CreateMainForm())
        Return 0
    End Function

    Private Function CreateMainForm() As Form
        Return New MainForm()
    End Function
End Module
