Imports System.IO

''' <summary>--selftest 用の自動検証。結果を selftest-report.txt に書き、合否を終了コードで返す。</summary>
Public Partial Module SelfTestRunner
    Private ReadOnly Lines As New List(Of String)
    Private PassCount As Integer = 0
    Private FailCount As Integer = 0

    Private Sub Check(name As String, condition As Boolean, Optional detail As String = "")
        If condition Then
            PassCount += 1
            Lines.Add("[PASS] " & name)
        Else
            FailCount += 1
            Lines.Add("[FAIL] " & name & If(detail = "", "", " -- " & detail))
        End If
    End Sub

    Private Sub CheckThrows(name As String, action As Action)
        Try
            action()
            Check(name, False, "例外が発生しませんでした")
        Catch
            Check(name, True)
        End Try
    End Sub

    Public Function Run(outputDir As String) As Integer
        Lines.Clear() : PassCount = 0 : FailCount = 0
        Directory.CreateDirectory(outputDir)
        Dim work = Path.Combine(outputDir, "work-" & Guid.NewGuid().ToString("N").Substring(0, 8))
        Directory.CreateDirectory(work)
        Try
            RunChecks(work, outputDir)
        Catch ex As Exception
            Check("selftest全体が例外なく完了", False, ex.ToString())
        End Try

        Lines.Add("")
        Lines.Add($"合計: {PassCount + FailCount} 件 / 合格 {PassCount} 件 / 不合格 {FailCount} 件")
        Dim report = Path.Combine(outputDir, "selftest-report.txt")
        File.WriteAllLines(report, Lines, New Text.UTF8Encoding(False))
        Console.WriteLine(String.Join(vbLf, Lines))
        Return If(FailCount = 0, 0, 1)
    End Function

    Private Function MakeFiles(dir As String, ParamArray names As String()) As List(Of String)
        Directory.CreateDirectory(dir)
        Dim paths As New List(Of String)
        For Each n In names
            Dim p = Path.Combine(dir, n)
            File.WriteAllText(p, "sample " & n)
            paths.Add(p)
        Next
        Return paths
    End Function

    Private Sub RunChecks(work As String, outputDir As String)
        ' --- 連番 ---
        Dim dir1 = Path.Combine(work, "seq")
        Dim paths1 = MakeFiles(dir1, "a.txt", "b.txt", "c.txt")
        Dim ruleSeq As New RenameRule With {.UseSequence = True, .SequenceStart = 1, .SequenceDigits = 3}
        Dim items = RenameEngine.BuildPreview(paths1, ruleSeq)
        Check("連番 後方 3桁", items(0).NewName = "a_001.txt" AndAlso items(2).NewName = "c_003.txt",
              String.Join(",", items.Select(Function(x) x.NewName)))
        Dim ruleSeqFront As New RenameRule With {.UseSequence = True, .SequenceStart = 10, .SequenceDigits = 2,
                                                 .SequenceStep = 5, .SequencePosition = 0, .SequenceSeparator = "-"}
        items = RenameEngine.BuildPreview(paths1, ruleSeqFront)
        Check("連番 前方 開始10 増分5", items(0).NewName = "10-a.txt" AndAlso items(1).NewName = "15-b.txt",
              String.Join(",", items.Select(Function(x) x.NewName)))

        ' --- 置換・前方/後方追加 ---
        Dim ruleReplace As New RenameRule With {.ReplaceFrom = "IMG", .ReplaceTo = "写真",
                                                .Prefix = "2026_", .Suffix = "_済"}
        Dim paths2 = MakeFiles(Path.Combine(work, "rep"), "IMG_0001.jpg")
        items = RenameEngine.BuildPreview(paths2, ruleReplace)
        Check("置換+前方/後方追加", items(0).NewName = "2026_写真_0001_済.jpg", items(0).NewName)
        Check("拡張子は既定で対象外", items(0).NewName.EndsWith(".jpg"))

        Dim ruleExt As New RenameRule With {.ReplaceFrom = "txt", .ReplaceTo = "md", .IncludeExtension = True}
        items = RenameEngine.BuildPreview(paths1.Take(1).ToList(), ruleExt)
        Check("拡張子も対象オプション", items(0).NewName = "a.md", items(0).NewName)

        ' --- 日付付与 (更新日) ---
        Dim dir3 = Path.Combine(work, "date")
        Dim paths3 = MakeFiles(dir3, "memo.txt")
        File.SetLastWriteTime(paths3(0), New DateTime(2026, 12, 15, 10, 30, 0))
        Dim ruleDate As New RenameRule With {.UseDate = True, .DatePosition = 0, .DateFormat = "yyyyMMdd"}
        items = RenameEngine.BuildPreview(paths3, ruleDate)
        Check("日付付与 前方 yyyyMMdd", items(0).NewName = "20261215_memo.txt", items(0).NewName)
        ruleDate.DatePosition = 1 : ruleDate.DateFormat = "yyyy-MM-dd"
        items = RenameEngine.BuildPreview(paths3, ruleDate)
        Check("日付付与 後方 yyyy-MM-dd", items(0).NewName = "memo_2026-12-15.txt", items(0).NewName)

        ' --- 衝突検出 ---
        Dim dir4 = Path.Combine(work, "collision")
        Dim paths4 = MakeFiles(dir4, "x1.txt", "x2.txt")
        Dim ruleCollide As New RenameRule With {.ReplaceFrom = "x1", .ReplaceTo = "x2"}
        items = RenameEngine.BuildPreview(paths4, ruleCollide)
        Check("既存ファイルとの衝突検出", items(0).HasError, items(0).Status & " " & items(0).Message)

        Dim paths5 = MakeFiles(Path.Combine(work, "dup"), "p_a.txt", "q_a.txt")
        items = RenameEngine.CreateItems(paths5, New List(Of String) From {"same.txt", "same.txt"})
        Check("変更後同士の重複検出", items.All(Function(x) x.HasError))

        ' --- 予約名・使用不可文字 ---
        Check("予約名 CON 検出", NameValidation.ValidateNewName("CON.txt").Count > 0)
        Check("予約名 nul 検出 (小文字)", NameValidation.ValidateNewName("nul").Count > 0)
        Check("予約名 COM1 検出", NameValidation.ValidateNewName("COM1.log").Count > 0)
        Check("通常名は問題なし", NameValidation.ValidateNewName("console.txt").Count = 0)
        Check("使用不可文字 検出", NameValidation.ValidateNewName("a/b.txt").Count > 0)
        Check("使用不可文字 ? 検出", NameValidation.ValidateNewName("a?.txt").Count > 0)
        Check("末尾ピリオド 検出", NameValidation.ValidateNewName("abc.").Count > 0)
        Check("空名 検出", NameValidation.ValidateNewName("").Count > 0)
        Dim pathsBad2 = MakeFiles(Path.Combine(work, "bad2"), "report.txt")
        items = RenameEngine.BuildPreview(pathsBad2, New RenameRule With {.ReplaceFrom = "report", .ReplaceTo = "PRN"})
        Check("プレビューで予約名を警告", items(0).HasError AndAlso items(0).Message.Contains("予約名"), items(0).Message)

        ' --- 実行 + Undo復元 ---
        Dim dir6 = Path.Combine(work, "exec")
        Dim paths6 = MakeFiles(dir6, "one.txt", "two.txt")
        Dim journalDir = Path.Combine(work, "journals")
        items = RenameEngine.BuildPreview(paths6, New RenameRule With {.Prefix = "new_"})
        Dim result = RenameEngine.Execute(items, journalDir)
        Check("実行 件数", result.Count = 2)
        Check("実行後のファイル存在", File.Exists(Path.Combine(dir6, "new_one.txt")) AndAlso
              File.Exists(Path.Combine(dir6, "new_two.txt")) AndAlso Not File.Exists(paths6(0)))
        Check("ジャーナル記録", File.Exists(result.JournalPath) AndAlso
              RenameEngine.LoadJournal(result.JournalPath).Status = "完了")
        Dim undone = RenameEngine.Undo(result.JournalPath)
        Check("Undo 件数", undone = 2)
        Check("Undoで元の名前に復元", File.Exists(paths6(0)) AndAlso File.Exists(paths6(1)) AndAlso
              Not File.Exists(Path.Combine(dir6, "new_one.txt")))
        CheckThrows("Undo二重実行はエラー", Sub() RenameEngine.Undo(result.JournalPath))

        ' --- 名前の入れ替え (2段階移動) ---
        Dim dir7 = Path.Combine(work, "swap")
        Dim paths7 = MakeFiles(dir7, "alpha.txt", "beta.txt")
        File.WriteAllText(paths7(0), "ALPHA")
        File.WriteAllText(paths7(1), "BETA")
        items = RenameEngine.CreateItems(paths7, New List(Of String) From {"beta.txt", "alpha.txt"})
        Check("入れ替えプレビューはエラーなし", items.All(Function(x) Not x.HasError),
              String.Join(",", items.Select(Function(x) x.Status & ":" & x.Message)))
        result = RenameEngine.Execute(items, journalDir)
        Check("入れ替え実行", File.ReadAllText(paths7(0)) = "BETA" AndAlso File.ReadAllText(paths7(1)) = "ALPHA")
        RenameEngine.Undo(result.JournalPath)
        Check("入れ替えUndo", File.ReadAllText(paths7(0)) = "ALPHA" AndAlso File.ReadAllText(paths7(1)) = "BETA")

        ' --- エラー項目があると実行しない ---
        Dim dir8 = Path.Combine(work, "noexec")
        Dim paths8 = MakeFiles(dir8, "keep.txt")
        items = RenameEngine.CreateItems(paths8, New List(Of String) From {"CON.txt"})
        CheckThrows("エラー項目ありで実行拒否", Sub() RenameEngine.Execute(items, journalDir))
        Check("拒否時はファイル無変更", File.Exists(paths8(0)))

        ' --- 異常入力 ---
        CheckThrows("桁数0はエラー", Sub() RenameEngine.BuildPreview(paths1,
                    New RenameRule With {.UseSequence = True, .SequenceDigits = 0}))
        CheckThrows("開始番号が負はエラー", Sub() RenameEngine.BuildPreview(paths1,
                    New RenameRule With {.UseSequence = True, .SequenceStart = -1}))
        CheckThrows("増分0はエラー", Sub() RenameEngine.BuildPreview(paths1,
                    New RenameRule With {.UseSequence = True, .SequenceStep = 0}))
        CheckThrows("不正な日付書式はエラー", Sub() RenameEngine.BuildPreview(paths1,
                    New RenameRule With {.UseDate = True, .DateFormat = "yyyy'"}))
        CheckThrows("存在しないフォルダはエラー", Sub() RenameEngine.ListFiles(Path.Combine(work, "ない"), False))
        CheckThrows("件数不一致はエラー", Sub() RenameEngine.CreateItems(paths1, New List(Of String) From {"a.txt"}))
        CheckThrows("存在しないジャーナルのUndoはエラー",
                    Sub() RenameEngine.Undo(Path.Combine(work, "nope.json")))

        ' --- 変更なし判定 ---
        items = RenameEngine.BuildPreview(paths1, New RenameRule())
        Check("規則なしは変更なし", items.All(Function(x) x.Status = "変更なし"))

        ExtraChecks(work)
    End Sub

    ''' <summary>Pro版で追加検証を差し込むためのフック(無料版では何もしない)。</summary>
    Partial Private Sub ExtraChecks(work As String)
    End Sub
End Module
