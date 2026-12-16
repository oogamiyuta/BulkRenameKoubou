Imports Microsoft.Win32

''' <summary>レジストリ操作の抽象(自己検証ではインメモリ実装で確認し、実レジストリを変えない)。</summary>
Public Interface IRegistryStore
    Sub SetValue(keyPath As String, valueName As String, value As String)
    Function GetValue(keyPath As String, valueName As String) As String
    Sub DeleteKeyTree(keyPath As String)
End Interface

''' <summary>HKCU 配下だけを触る実レジストリ実装(管理者権限不要)。</summary>
Public Class WindowsRegistryStore
    Implements IRegistryStore

    Public Sub SetValue(keyPath As String, valueName As String,
                        value As String) Implements IRegistryStore.SetValue
        Using key = Registry.CurrentUser.CreateSubKey(keyPath)
            key.SetValue(valueName, value, RegistryValueKind.String)
        End Using
    End Sub

    Public Function GetValue(keyPath As String,
                             valueName As String) As String Implements IRegistryStore.GetValue
        Using key = Registry.CurrentUser.OpenSubKey(keyPath)
            If key Is Nothing Then Return Nothing
            Return TryCast(key.GetValue(valueName), String)
        End Using
    End Function

    Public Sub DeleteKeyTree(keyPath As String) Implements IRegistryStore.DeleteKeyTree
        Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey:=False)
    End Sub
End Class

''' <summary>検証用インメモリ実装。実レジストリには触れない。</summary>
Public Class InMemoryRegistryStore
    Implements IRegistryStore

    Private ReadOnly Values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

    Private Shared Function Slot(keyPath As String, valueName As String) As String
        Return keyPath & "|" & valueName
    End Function

    Public Sub SetValue(keyPath As String, valueName As String,
                        value As String) Implements IRegistryStore.SetValue
        Values(Slot(keyPath, valueName)) = value
    End Sub

    Public Function GetValue(keyPath As String,
                             valueName As String) As String Implements IRegistryStore.GetValue
        Dim value As String = Nothing
        If Values.TryGetValue(Slot(keyPath, valueName), value) Then Return value
        Return Nothing
    End Function

    Public Sub DeleteKeyTree(keyPath As String) Implements IRegistryStore.DeleteKeyTree
        Dim prefix = keyPath & "|"
        Dim subPrefix = keyPath & "\"
        For Each key In Values.Keys.Where(
            Function(k) k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) OrElse
                        k.StartsWith(subPrefix, StringComparison.OrdinalIgnoreCase)).ToList()
            Values.Remove(key)
        Next
    End Sub

    Public ReadOnly Property Count As Integer
        Get
            Return Values.Count
        End Get
    End Property
End Class

''' <summary>
''' エクスプローラーの右クリックメニュー登録。
''' ファイル・フォルダ・フォルダ背景の3か所に、引数起動で開く項目を付ける。
''' 登録先は HKCU\Software\Classes 配下のみで、解除で丸ごと消える。
''' 無料版と有料版は menuKey / menuLabel を変えて別々に登録できる。
''' </summary>
Public Module ShellIntegration

    Private Function Targets(menuKey As String) As (KeyPath As String, Placeholder As String)()
        ValidateMenuKey(menuKey)
        Return {
            ("Software\Classes\*\shell\" & menuKey, "%1"),
            ("Software\Classes\Directory\shell\" & menuKey, "%1"),
            ("Software\Classes\Directory\Background\shell\" & menuKey, "%V")}
    End Function

    Private Sub ValidateMenuKey(menuKey As String)
        If String.IsNullOrWhiteSpace(menuKey) OrElse
           menuKey.Any(Function(c) Not (Char.IsLetterOrDigit(c) OrElse c = "_"c OrElse c = "-"c)) Then
            Throw New ArgumentException("メニューキーが正しくありません: " & menuKey)
        End If
    End Sub

    Public Function CommandFor(exePath As String, placeholder As String) As String
        Return $"""{exePath}"" ""{placeholder}"""
    End Function

    Public Sub Register(store As IRegistryStore, menuKey As String, menuLabel As String, exePath As String)
        If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
        If String.IsNullOrWhiteSpace(menuLabel) Then
            Throw New ArgumentException("メニュー表示名が空です")
        End If
        If String.IsNullOrWhiteSpace(exePath) Then
            Throw New ArgumentException("実行ファイルのパスが空です")
        End If
        For Each target In Targets(menuKey)
            store.SetValue(target.KeyPath, "", menuLabel)
            store.SetValue(target.KeyPath, "Icon", exePath)
            store.SetValue(target.KeyPath & "\command", "",
                           CommandFor(exePath, target.Placeholder))
        Next
    End Sub

    Public Sub Unregister(store As IRegistryStore, menuKey As String)
        If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
        For Each target In Targets(menuKey)
            store.DeleteKeyTree(target.KeyPath)
        Next
    End Sub

    Public Function IsRegistered(store As IRegistryStore, menuKey As String, exePath As String) As Boolean
        If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
        For Each target In Targets(menuKey)
            Dim command = store.GetValue(target.KeyPath & "\command", "")
            If Not String.Equals(command, CommandFor(exePath, target.Placeholder),
                                 StringComparison.OrdinalIgnoreCase) Then
                Return False
            End If
        Next
        Return True
    End Function

    ''' <summary>
    ''' --register-shell / --unregister-shell の判定。
    ''' 該当すれば True を返し、register に登録(True)/解除(False)が入る。
    ''' </summary>
    Public Function TryParseShellCommand(args As String(),
                                         ByRef register As Boolean) As Boolean
        register = False
        If args Is Nothing Then Return False
        For Each a In args
            Select Case a.ToLowerInvariant()
                Case "--register-shell"
                    register = True
                    Return True
                Case "--unregister-shell"
                    register = False
                    Return True
            End Select
        Next
        Return False
    End Function
End Module
