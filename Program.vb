Imports System.Windows.Forms

''' <summary>版固有の識別情報(右クリックメニュー登録キーなど)。</summary>
Public Module EditionInfo
    Public Const ShellMenuKey As String = "BulkRenameKoubou"
    Public Const ShellMenuLabel As String = "一括リネーム工房(無料版)で開く"
End Module

Public Module Program

    ''' <summary>
    ''' 通常起動: GUIを表示。引数にファイル/フォルダを渡すと取り込んで開く
    ''' (エクスプローラー右クリック・「送る」からの起動)。
    ''' --register-shell / --unregister-shell: 右クリックメニューの登録/解除だけ行う。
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

        Dim registerShell As Boolean
        If ShellIntegration.TryParseShellCommand(args, registerShell) Then
            Dim store As IRegistryStore = New WindowsRegistryStore()
            If registerShell Then
                ShellIntegration.Register(store, EditionInfo.ShellMenuKey,
                                          EditionInfo.ShellMenuLabel, Environment.ProcessPath)
            Else
                ShellIntegration.Unregister(store, EditionInfo.ShellMenuKey)
            End If
            Return 0
        End If

        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.Run(CreateMainForm(PathIntake.ParseArguments(args).ToArray()))
        Return 0
    End Function

    Private Function CreateMainForm(initialPaths As String()) As Form
        Return New MainForm(initialPaths)
    End Function
End Module
