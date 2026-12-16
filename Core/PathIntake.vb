Imports System.IO

''' <summary>ドラッグ&amp;ドロップ / 引数起動で受け取ったパスの分類結果。</summary>
Public Class IntakeResult
    Public Property Folders As New List(Of String)
    Public Property Files As New List(Of String)
    Public Property Missing As New List(Of String)
End Class

''' <summary>
''' エクスプローラー右クリック・ドラッグ&amp;ドロップ・引数起動の取り込み。
''' フォルダとファイルが混ざっていても対象ファイル一覧へ展開できる。
''' </summary>
Public Module PathIntake

    ''' <summary>パス一覧をフォルダ / ファイル / 見つからないものへ分類する(重複除去)。</summary>
    Public Function Classify(paths As IEnumerable(Of String)) As IntakeResult
        Dim result As New IntakeResult()
        If paths Is Nothing Then Return result
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each raw In paths
            If String.IsNullOrWhiteSpace(raw) Then Continue For
            Dim p = raw.Trim().Trim(""""c)
            If p = "" OrElse Not seen.Add(p) Then Continue For
            If Directory.Exists(p) Then
                result.Folders.Add(p)
            ElseIf File.Exists(p) Then
                result.Files.Add(p)
            Else
                result.Missing.Add(p)
            End If
        Next
        Return result
    End Function

    ''' <summary>
    ''' 分類結果を対象ファイル一覧へ展開する。
    ''' ファイルはそのまま、フォルダは中のファイル(名前順)。
    ''' 同じファイルが重なったら1件にまとめる。
    ''' </summary>
    Public Function ExpandFiles(result As IntakeResult, recursive As Boolean) As List(Of String)
        Dim files As New List(Of String)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each f In result.Files
            If seen.Add(f) Then files.Add(f)
        Next
        For Each folder In result.Folders
            For Each f In RenameEngine.ListFiles(folder, recursive)
                If seen.Add(f) Then files.Add(f)
            Next
        Next
        Return files
    End Function

    ''' <summary>
    ''' コマンドライン引数から対象パスだけを取り出す。
    ''' --selftest / --register-shell / --unregister-shell は Program 側で処理済み前提だが、
    ''' ここでも除外して二重に取り込まない。
    ''' </summary>
    Public Function ParseArguments(args As String()) As List(Of String)
        Dim paths As New List(Of String)
        If args Is Nothing Then Return paths
        Dim skipNext = False
        For Each a In args
            If skipNext Then
                skipNext = False
                Continue For
            End If
            Select Case a.ToLowerInvariant()
                Case "--selftest"
                    skipNext = True
                Case "--register-shell", "--unregister-shell"
                    ' Program 側で処理する
                Case Else
                    If Not a.StartsWith("--") Then paths.Add(a)
            End Select
        Next
        Return paths
    End Function
End Module
