Imports System.Globalization
Imports System.IO
Imports System.Text.Json

''' <summary>リネーム規則。適用順は 置換 → 前方/後方追加 → 日付 → 連番。</summary>
Public Class RenameRule
    Public Property ReplaceFrom As String = ""
    Public Property ReplaceTo As String = ""
    Public Property Prefix As String = ""
    Public Property Suffix As String = ""
    Public Property UseSequence As Boolean = False
    Public Property SequenceStart As Integer = 1
    Public Property SequenceStep As Integer = 1
    Public Property SequenceDigits As Integer = 3
    ''' <summary>0=前方、1=後方</summary>
    Public Property SequencePosition As Integer = 1
    Public Property SequenceSeparator As String = "_"
    Public Property UseDate As Boolean = False
    ''' <summary>0=前方、1=後方</summary>
    Public Property DatePosition As Integer = 0
    Public Property DateFormat As String = "yyyyMMdd"
    Public Property DateSeparator As String = "_"
    ''' <summary>False(既定)なら拡張子は変更対象外。</summary>
    Public Property IncludeExtension As Boolean = False

    Public Sub Validate()
        If SequenceDigits < 1 OrElse SequenceDigits > 10 Then
            Throw New ArgumentException("連番の桁数は1から10の範囲で指定してください。")
        End If
        If SequenceStart < 0 Then
            Throw New ArgumentException("連番の開始番号は0以上で指定してください。")
        End If
        If SequenceStep < 1 Then
            Throw New ArgumentException("連番の増分は1以上で指定してください。")
        End If
        If UseDate Then
            If String.IsNullOrWhiteSpace(DateFormat) Then
                Throw New ArgumentException("日付の書式を指定してください。")
            End If
            Try
                Dim unused = New DateTime(2026, 1, 2).ToString(DateFormat, CultureInfo.InvariantCulture)
            Catch ex As FormatException
                Throw New ArgumentException("日付の書式が正しくありません: " & DateFormat)
            End Try
        End If
    End Sub
End Class

Public Class RenameItem
    Public Property OldPath As String = ""
    Public Property NewName As String = ""
    Public ReadOnly Property OldName As String
        Get
            Return Path.GetFileName(OldPath)
        End Get
    End Property
    Public ReadOnly Property NewPath As String
        Get
            Return Path.Combine(Path.GetDirectoryName(OldPath), NewName)
        End Get
    End Property
    ''' <summary>変更 / 変更なし / エラー</summary>
    Public Property Status As String = ""
    Public Property Message As String = ""
    Public ReadOnly Property HasError As Boolean
        Get
            Return Status = "エラー"
        End Get
    End Property
End Class

Public Class JournalEntry
    Public Property OldPath As String = ""
    Public Property NewPath As String = ""
End Class

Public Class JournalData
    Public Property CreatedAt As String = ""
    Public Property Status As String = ""
    '''<summary>実行した規則の要約(履歴表示用。旧ジャーナルでは空)。</summary>
    Public Property Label As String = ""
    Public Property Entries As New List(Of JournalEntry)
End Class

'''<summary>履歴一覧表示用のジャーナル要約。</summary>
Public Class JournalInfo
    Public Property Path As String = ""
    Public Property CreatedAt As String = ""
    Public Property Status As String = ""
    Public Property Label As String = ""
    Public Property Count As Integer = 0
    Public ReadOnly Property CanUndo As Boolean
        Get
            Return Status = "完了" AndAlso Count > 0
        End Get
    End Property
    Public Overrides Function ToString() As String
        Dim text = CreatedAt & " / " & Count.ToString(CultureInfo.InvariantCulture) & "件 / " & Status
        If Label <> "" Then text &= " / " & Label
        Return text
    End Function
End Class

Public Module NameValidation
    Private ReadOnly ReservedNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"}

    ''' <summary>新しいファイル名単体の問題を返す。問題がなければ空リスト。</summary>
    Public Function ValidateNewName(newName As String) As List(Of String)
        Dim problems As New List(Of String)
        If String.IsNullOrEmpty(newName) Then
            problems.Add("新しい名前が空です")
            Return problems
        End If
        If newName = "." OrElse newName = ".." Then
            problems.Add("使用できない名前です")
        End If
        Dim invalid = Path.GetInvalidFileNameChars()
        For Each c In newName
            If invalid.Contains(c) Then
                problems.Add("使用できない文字が含まれています: " & c)
                Exit For
            End If
        Next
        If newName.EndsWith("."c) OrElse newName.EndsWith(" "c) Then
            problems.Add("末尾にピリオドや空白は使えません")
        End If
        If newName.Length > 255 Then
            problems.Add("名前が長すぎます(255文字まで)")
        End If
        Dim head = newName.Split("."c)(0).TrimEnd(" "c, "."c)
        If ReservedNames.Contains(head) Then
            problems.Add("Windowsの予約名です: " & head.ToUpperInvariant())
        End If
        Return problems
    End Function
End Module

Public Module RenameEngine

    ''' <summary>フォルダ内のファイルを名前順に列挙する。</summary>
    Public Function ListFiles(folder As String, recursive As Boolean) As List(Of String)
        If String.IsNullOrWhiteSpace(folder) OrElse Not Directory.Exists(folder) Then
            Throw New ArgumentException("フォルダが見つかりません: " & folder)
        End If
        Dim opt = If(recursive, SearchOption.AllDirectories, SearchOption.TopDirectoryOnly)
        Dim files = Directory.GetFiles(folder, "*", opt).ToList()
        files.Sort(Function(a, b)
                       Dim c = String.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase)
                       If c <> 0 Then Return c
                       Return String.Compare(a, b, StringComparison.OrdinalIgnoreCase)
                   End Function)
        Return files
    End Function

    ''' <summary>
    ''' 規則から変更前後プレビューを作る。
    ''' dateProvider は日付付与に使う日時を返す(省略時はファイルの更新日)。
    ''' </summary>
    Public Function BuildPreview(paths As IList(Of String), rule As RenameRule,
                                 Optional dateProvider As Func(Of String, DateTime?) = Nothing,
                                 Optional baseTransform As Func(Of String, String) = Nothing) As List(Of RenameItem)
        If paths Is Nothing Then Throw New ArgumentNullException(NameOf(paths))
        If rule Is Nothing Then Throw New ArgumentNullException(NameOf(rule))
        rule.Validate()
        Dim newNames As New List(Of String)
        For i = 0 To paths.Count - 1
            newNames.Add(ComputeNewName(paths(i), rule, i, dateProvider, baseTransform))
        Next
        Return CreateItems(paths, newNames)
    End Function

    '''<summary>
    ''' パス依存の変換(メタデータ変数など)を使うプレビュー。
    ''' pathTransform は (旧パス, 拡張子を除いた名前) を受け取り新しい基礎名を返す。
    '''</summary>
    Public Function BuildPreview(paths As IList(Of String), rule As RenameRule,
                                 dateProvider As Func(Of String, DateTime?),
                                 pathTransform As Func(Of String, String, String),
                                 Optional baseTransform As Func(Of String, String) = Nothing) As List(Of RenameItem)
        If paths Is Nothing Then Throw New ArgumentNullException(NameOf(paths))
        If rule Is Nothing Then Throw New ArgumentNullException(NameOf(rule))
        rule.Validate()
        Dim newNames As New List(Of String)
        For i = 0 To paths.Count - 1
            newNames.Add(ComputeNewName(paths(i), rule, i, dateProvider, baseTransform, pathTransform))
        Next
        Return CreateItems(paths, newNames)
    End Function

    Public Function ComputeNewName(path As String, rule As RenameRule, index As Integer,
                                   Optional dateProvider As Func(Of String, DateTime?) = Nothing,
                                   Optional baseTransform As Func(Of String, String) = Nothing,
                                   Optional pathTransform As Func(Of String, String, String) = Nothing) As String
        Dim fileName = IO.Path.GetFileName(path)
        Dim ext = IO.Path.GetExtension(fileName)
        Dim baseName = IO.Path.GetFileNameWithoutExtension(fileName)
        If rule.IncludeExtension OrElse String.IsNullOrEmpty(baseName) Then
            baseName = fileName
            ext = ""
        End If

        Dim name = baseName
        If pathTransform IsNot Nothing Then name = pathTransform(path, name)
        If baseTransform IsNot Nothing Then name = baseTransform(name)
        If Not String.IsNullOrEmpty(rule.ReplaceFrom) Then
            name = name.Replace(rule.ReplaceFrom, If(rule.ReplaceTo, ""))
        End If
        name = If(rule.Prefix, "") & name & If(rule.Suffix, "")

        If rule.UseDate Then
            Dim dt As DateTime? = Nothing
            If dateProvider IsNot Nothing Then dt = dateProvider(path)
            If Not dt.HasValue Then dt = File.GetLastWriteTime(path)
            Dim dateText = dt.Value.ToString(rule.DateFormat, CultureInfo.InvariantCulture)
            If rule.DatePosition = 0 Then
                name = dateText & If(rule.DateSeparator, "") & name
            Else
                name = name & If(rule.DateSeparator, "") & dateText
            End If
        End If

        If rule.UseSequence Then
            Dim number = rule.SequenceStart + index * rule.SequenceStep
            Dim seqText = number.ToString("D" & rule.SequenceDigits.ToString(CultureInfo.InvariantCulture),
                                          CultureInfo.InvariantCulture)
            If rule.SequencePosition = 0 Then
                name = seqText & If(rule.SequenceSeparator, "") & name
            Else
                name = name & If(rule.SequenceSeparator, "") & seqText
            End If
        End If

        Return name & ext
    End Function

    ''' <summary>旧パスと新名の対応からプレビューを作り、衝突・予約名などを検出する。</summary>
    Public Function CreateItems(paths As IList(Of String), newNames As IList(Of String)) As List(Of RenameItem)
        If paths.Count <> newNames.Count Then
            Throw New ArgumentException("対象ファイルと新しい名前の件数が一致しません。")
        End If
        Dim items As New List(Of RenameItem)
        For i = 0 To paths.Count - 1
            items.Add(New RenameItem With {.OldPath = paths(i), .NewName = If(newNames(i), "")})
        Next

        Dim sourceSet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim duplicateSources As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each p In paths
            If Not sourceSet.Add(p) Then duplicateSources.Add(p)
        Next
        Dim newPathCounts As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        For Each item In items
            If Not String.IsNullOrEmpty(item.NewName) Then
                Dim key = item.NewPath
                newPathCounts(key) = If(newPathCounts.ContainsKey(key), newPathCounts(key), 0) + 1
            End If
        Next

        For Each item In items
            Dim problems = NameValidation.ValidateNewName(item.NewName)
            If duplicateSources.Contains(item.OldPath) Then
                problems.Add("対象ファイルが重複しています")
            End If
            If problems.Count = 0 Then
                If newPathCounts(item.NewPath) > 1 Then
                    problems.Add("変更後の名前が重複しています")
                ElseIf Not String.Equals(item.OldPath, item.NewPath, StringComparison.OrdinalIgnoreCase) AndAlso
                       Not sourceSet.Contains(item.NewPath) AndAlso
                       (File.Exists(item.NewPath) OrElse Directory.Exists(item.NewPath)) Then
                    problems.Add("同名のファイルが既にあります")
                End If
            End If
            If problems.Count > 0 Then
                item.Status = "エラー"
                item.Message = String.Join("; ", problems)
            ElseIf String.Equals(item.OldName, item.NewName, StringComparison.Ordinal) Then
                item.Status = "変更なし"
                item.Message = ""
            Else
                item.Status = "変更"
                item.Message = ""
            End If
        Next
        Return items
    End Function

    Public Function DefaultJournalDirectory() As String
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                            "BulkRenameKoubou", "journals")
    End Function

    ''' <summary>
    ''' プレビューを実行する。ジャーナルを記録し、Undoで戻せる。
    ''' エラー項目がある場合は何も実行しない。
    ''' </summary>
    Public Function Execute(items As IList(Of RenameItem), journalDirectory As String,
                            Optional label As String = "") As (Count As Integer, JournalPath As String)
        If items.Any(Function(x) x.HasError) Then
            Throw New InvalidOperationException("エラーのある項目があるため実行できません。プレビューを確認してください。")
        End If
        ' プレビュー後に生じた衝突(同名ファイルの出現など)を実行直前に再検出する。
        Dim rechecked = CreateItems(items.Select(Function(x) x.OldPath).ToList(),
                                    items.Select(Function(x) x.NewName).ToList())
        Dim stale = rechecked.Where(Function(x) x.HasError).ToList()
        If stale.Count > 0 Then
            Throw New InvalidOperationException(
                "プレビュー後に状況が変わったため実行を中止しました: " &
                String.Join("; ", stale.Select(Function(x) x.OldName & " (" & x.Message & ")")))
        End If
        Dim targets = items.Where(Function(x) x.Status = "変更").ToList()
        If targets.Count = 0 Then Return (0, "")
        For Each t In targets
            If Not File.Exists(t.OldPath) Then
                Throw New FileNotFoundException("対象ファイルが見つかりません: " & t.OldPath)
            End If
        Next

        Directory.CreateDirectory(journalDirectory)
        Dim journal As New JournalData With {
            .CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            .Status = "実行中",
            .Label = If(label, "")}
        For Each t In targets
            journal.Entries.Add(New JournalEntry With {.OldPath = t.OldPath, .NewPath = t.NewPath})
        Next
        Dim journalPath = Path.Combine(journalDirectory,
            "journal-" & DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) &
            "-" & Guid.NewGuid().ToString("N").Substring(0, 8) & ".json")
        SaveJournal(journalPath, journal)

        Try
            TwoPhaseMove(targets.Select(Function(t) (t.OldPath, t.NewPath)).ToList())
        Catch
            journal.Status = "失敗(巻き戻し済み)"
            SaveJournal(journalPath, journal)
            Throw
        End Try

        journal.Status = "完了"
        SaveJournal(journalPath, journal)
        Return (targets.Count, journalPath)
    End Function

    ''' <summary>ジャーナルを使って直前の実行を元に戻す。</summary>
    Public Function Undo(journalPath As String) As Integer
        If String.IsNullOrEmpty(journalPath) OrElse Not File.Exists(journalPath) Then
            Throw New FileNotFoundException("ジャーナルが見つかりません。")
        End If
        Dim journal = LoadJournal(journalPath)
        If journal.Status = "元に戻し済み" Then
            Throw New InvalidOperationException("このジャーナルは既に元に戻し済みです。")
        End If
        For Each e In journal.Entries
            If Not File.Exists(e.NewPath) Then
                Throw New FileNotFoundException("戻す対象が見つかりません: " & e.NewPath)
            End If
            If File.Exists(e.OldPath) AndAlso
               Not String.Equals(e.OldPath, e.NewPath, StringComparison.OrdinalIgnoreCase) AndAlso
               Not journal.Entries.Any(Function(x) String.Equals(x.NewPath, e.OldPath, StringComparison.OrdinalIgnoreCase)) Then
                Throw New IOException("元の場所に同名ファイルがあるため戻せません: " & e.OldPath)
            End If
        Next
        TwoPhaseMove(journal.Entries.Select(Function(e) (e.NewPath, e.OldPath)).ToList())
        journal.Status = "元に戻し済み"
        SaveJournal(journalPath, journal)
        Return journal.Entries.Count
    End Function

    Public Function FindLatestJournal(journalDirectory As String) As String
        Dim list = ListJournals(journalDirectory)
        Return If(list.Count = 0, "", list(0).Path)
    End Function

    '''<summary>
    ''' 保存済みジャーナルを新しい順に返す(リネーム履歴)。
    ''' 読み取れないジャーナルは状態「読取不可」として含める。
    '''</summary>
    Public Function ListJournals(journalDirectory As String) As List(Of JournalInfo)
        Dim result As New List(Of JournalInfo)
        If Not Directory.Exists(journalDirectory) Then Return result
        Dim files = Directory.GetFiles(journalDirectory, "journal-*.json")
        Array.Sort(files, StringComparer.OrdinalIgnoreCase)
        Array.Reverse(files)
        For Each f In files
            Try
                Dim journal = LoadJournal(f)
                result.Add(New JournalInfo With {
                    .Path = f,
                    .CreatedAt = journal.CreatedAt,
                    .Status = journal.Status,
                    .Label = If(journal.Label, ""),
                    .Count = If(journal.Entries Is Nothing, 0, journal.Entries.Count)})
            Catch
                result.Add(New JournalInfo With {.Path = f, .Status = "読取不可"})
            End Try
        Next
        Return result
    End Function

    '''<summary>Undoできる最新のジャーナル(完了状態)のパス。なければ空文字。</summary>
    Public Function FindLatestUndoableJournal(journalDirectory As String) As String
        For Each info In ListJournals(journalDirectory)
            If info.CanUndo Then Return info.Path
        Next
        Return ""
    End Function

    Public Sub SaveJournal(path As String, journal As JournalData)
        Dim json = JsonSerializer.Serialize(journal, New JsonSerializerOptions With {.WriteIndented = True})
        File.WriteAllText(path, json, New Text.UTF8Encoding(False))
    End Sub

    Public Function LoadJournal(path As String) As JournalData
        Dim json = File.ReadAllText(path, Text.Encoding.UTF8)
        Dim journal = JsonSerializer.Deserialize(Of JournalData)(json)
        If journal Is Nothing Then Throw New InvalidDataException("ジャーナルを読み取れませんでした。")
        Return journal
    End Function

    ''' <summary>一時名を経由する2段階移動。名前の入れ替えや大小文字だけの変更にも対応する。</summary>
    Private Sub TwoPhaseMove(pairs As List(Of (FromPath As String, ToPath As String)))
        Dim temps As New List(Of String)
        Dim movedToTemp As New List(Of Integer)
        Dim completed As New List(Of Integer)
        Try
            For i = 0 To pairs.Count - 1
                Dim dir = Path.GetDirectoryName(pairs(i).FromPath)
                Dim temp = Path.Combine(dir, ".brk-tmp-" & Guid.NewGuid().ToString("N") & "-" &
                                        i.ToString(CultureInfo.InvariantCulture))
                temps.Add(temp)
                File.Move(pairs(i).FromPath, temp)
                movedToTemp.Add(i)
            Next
            For i = 0 To pairs.Count - 1
                File.Move(temps(i), pairs(i).ToPath)
                completed.Add(i)
            Next
        Catch
            ' 巻き戻し: 完了分は元の場所へ、一時名の分も元の場所へ戻す。
            For Each i In completed
                Try
                    If File.Exists(pairs(i).ToPath) AndAlso Not File.Exists(pairs(i).FromPath) Then
                        File.Move(pairs(i).ToPath, pairs(i).FromPath)
                    End If
                Catch
                End Try
            Next
            For Each i In movedToTemp
                Try
                    If File.Exists(temps(i)) AndAlso Not File.Exists(pairs(i).FromPath) Then
                        File.Move(temps(i), pairs(i).FromPath)
                    End If
                Catch
                End Try
            Next
            Throw
        End Try
    End Sub
End Module
