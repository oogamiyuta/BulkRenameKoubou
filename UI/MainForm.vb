Imports System.IO
Imports System.Windows.Forms

Public Class MainForm
    Inherits Form

    Protected ReadOnly FolderBox As New TextBox()
    Protected ReadOnly Grid As New DataGridView()
    Protected ReadOnly StatusLabel As New Label()
    Protected ReadOnly ReplaceFromBox As New TextBox()
    Protected ReadOnly ReplaceToBox As New TextBox()
    Protected ReadOnly PrefixBox As New TextBox()
    Protected ReadOnly SuffixBox As New TextBox()
    Protected ReadOnly UseSeqCheck As New CheckBox()
    Protected ReadOnly SeqStartNum As New NumericUpDown()
    Protected ReadOnly SeqDigitsNum As New NumericUpDown()
    Protected ReadOnly SeqStepNum As New NumericUpDown()
    Protected ReadOnly SeqPosCombo As New ComboBox()
    Protected ReadOnly UseDateCheck As New CheckBox()
    Protected ReadOnly DatePosCombo As New ComboBox()
    Protected ReadOnly DateFormatCombo As New ComboBox()
    Protected ReadOnly IncludeExtCheck As New CheckBox()
    Protected ReadOnly UndoButton As New Button()
    Protected ReadOnly JournalCombo As New ComboBox()
    Protected ReadOnly ShellButton As New Button()

    Protected CurrentItems As New List(Of RenameItem)
    Protected LastJournalPath As String = ""
    ''' <summary>ドロップ/引数で取り込んだ明示的な対象ファイル。空ならフォルダ基準。</summary>
    Protected IntakeFiles As New List(Of String)
    Private JournalEntries As New List(Of JournalInfo)
    Private InitialPaths As String() = Nothing
    Private SettingFolderText As Boolean = False

    Protected Overridable ReadOnly Property EditionTitle As String
        Get
            Return "一括リネーム工房 (無料版)"
        End Get
    End Property

    Protected Overridable ReadOnly Property JournalDirectory As String
        Get
            Return RenameEngine.DefaultJournalDirectory()
        End Get
    End Property

    Public Sub New(Optional initialPaths As String() = Nothing)
        Me.InitialPaths = initialPaths
        Text = EditionTitle
        Width = 980
        Height = 680
        MinimumSize = New Drawing.Size(820, 560)
        StartPosition = FormStartPosition.CenterScreen
        Font = New Drawing.Font("Yu Gothic UI", 9.5F)
        BuildLayout()
        AllowDrop = True
        AddHandler DragEnter, AddressOf HandleDragEnter
        AddHandler DragDrop, AddressOf HandleDragDrop
        Grid.AllowDrop = True
        AddHandler Grid.DragEnter, AddressOf HandleDragEnter
        AddHandler Grid.DragDrop, AddressOf HandleDragDrop
        FolderBox.AllowDrop = True
        AddHandler FolderBox.DragEnter, AddressOf HandleDragEnter
        AddHandler FolderBox.DragDrop, AddressOf HandleDragDrop
        AddHandler FolderBox.TextChanged, Sub(sender, e)
                                              If Not SettingFolderText Then IntakeFiles.Clear()
                                          End Sub
        RefreshJournalHistory()
        RefreshShellButton()
        AddHandler Shown, Sub(sender, e)
                              If InitialPaths IsNot Nothing AndAlso InitialPaths.Length > 0 Then
                                  ApplyIntake(InitialPaths)
                              End If
                          End Sub
    End Sub

    '''<summary>フォルダ欄をプログラムから設定する(取り込み対象は消さない)。</summary>
    Protected Sub SetFolderText(folder As String)
        SettingFolderText = True
        Try
            FolderBox.Text = folder
        Finally
            SettingFolderText = False
        End Try
    End Sub

    Private Sub HandleDragEnter(sender As Object, e As DragEventArgs)
        If e.Data IsNot Nothing AndAlso e.Data.GetDataPresent(DataFormats.FileDrop) Then
            e.Effect = DragDropEffects.Copy
        Else
            e.Effect = DragDropEffects.None
        End If
    End Sub

    Private Sub HandleDragDrop(sender As Object, e As DragEventArgs)
        If e.Data Is Nothing OrElse Not e.Data.GetDataPresent(DataFormats.FileDrop) Then Return
        Dim dropped = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
        If dropped IsNot Nothing AndAlso dropped.Length > 0 Then ApplyIntake(dropped)
    End Sub

    '''<summary>ドロップ/引数のパスを取り込んでプレビューする。</summary>
    Protected Sub ApplyIntake(paths As IEnumerable(Of String))
        Dim result = PathIntake.Classify(paths)
        If result.Folders.Count = 0 AndAlso result.Files.Count = 0 Then
            StatusLabel.Text = "取り込めるファイル/フォルダがありませんでした。"
            Return
        End If
        If result.Files.Count = 0 AndAlso HandleDroppedFolders(result.Folders) Then
            RefreshPreview()
            Return
        End If
        IntakeFiles = PathIntake.ExpandFiles(result, RecursiveForIntake())
        If result.Folders.Count > 0 Then
            SetFolderText(result.Folders(0))
        ElseIf result.Files.Count > 0 Then
            SetFolderText(Path.GetDirectoryName(result.Files(0)))
        End If
        RefreshPreview()
        If result.Missing.Count > 0 Then
            StatusLabel.Text &= $" (見つからない {result.Missing.Count} 件を除く)"
        End If
    End Sub

    '''<summary>
    ''' フォルダだけの取り込みを版固有に処理したら True。
    ''' 無料版はフォルダ欄へ入れる(複数フォルダは全ファイルを対象にする)。
    '''</summary>
    Protected Overridable Function HandleDroppedFolders(folders As List(Of String)) As Boolean
        If folders.Count = 1 Then
            IntakeFiles.Clear()
            SetFolderText(folders(0))
            OnFolderChosen(folders(0))
            Return True
        End If
        Return False
    End Function

    '''<summary>取り込み展開時にサブフォルダを含めるか(有料版の再帰設定)。</summary>
    Protected Overridable Function RecursiveForIntake() As Boolean
        Return False
    End Function

    Private Function MakeLabel(text As String) As Label
        Return New Label With {.Text = text, .AutoSize = True, .Margin = New Padding(3, 6, 3, 3)}
    End Function

    Private Sub BuildLayout()
        Dim root As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 4}
        root.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        root.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        root.RowStyles.Add(New RowStyle(SizeType.AutoSize))

        ' フォルダ行
        Dim folderRow As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = False}
        FolderBox.Width = 560
        Dim browseBtn As New Button With {.Text = "フォルダを選ぶ...", .AutoSize = True}
        AddHandler browseBtn.Click, AddressOf OnBrowse
        Dim previewBtn As New Button With {.Text = "プレビュー", .AutoSize = True}
        AddHandler previewBtn.Click, Sub(s, e) RefreshPreview()
        folderRow.Controls.Add(MakeLabel("対象フォルダ:"))
        folderRow.Controls.Add(FolderBox)
        folderRow.Controls.Add(browseBtn)
        folderRow.Controls.Add(previewBtn)
        AddExtraFolderControls(folderRow)
        root.Controls.Add(folderRow, 0, 0)

        ' 規則行
        Dim rulePanel As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True}
        ReplaceFromBox.Width = 110
        ReplaceToBox.Width = 110
        PrefixBox.Width = 100
        SuffixBox.Width = 100
        rulePanel.Controls.Add(MakeLabel("置換:"))
        rulePanel.Controls.Add(ReplaceFromBox)
        rulePanel.Controls.Add(MakeLabel("→"))
        rulePanel.Controls.Add(ReplaceToBox)
        rulePanel.Controls.Add(MakeLabel("前方追加:"))
        rulePanel.Controls.Add(PrefixBox)
        rulePanel.Controls.Add(MakeLabel("後方追加:"))
        rulePanel.Controls.Add(SuffixBox)

        UseSeqCheck.Text = "連番"
        UseSeqCheck.AutoSize = True
        SeqStartNum.Minimum = 0 : SeqStartNum.Maximum = 999999 : SeqStartNum.Value = 1 : SeqStartNum.Width = 70
        SeqDigitsNum.Minimum = 1 : SeqDigitsNum.Maximum = 10 : SeqDigitsNum.Value = 3 : SeqDigitsNum.Width = 50
        SeqStepNum.Minimum = 1 : SeqStepNum.Maximum = 9999 : SeqStepNum.Value = 1 : SeqStepNum.Width = 60
        SeqPosCombo.DropDownStyle = ComboBoxStyle.DropDownList
        SeqPosCombo.Items.AddRange({"後方", "前方"})
        SeqPosCombo.SelectedIndex = 0
        SeqPosCombo.Width = 70
        rulePanel.Controls.Add(UseSeqCheck)
        rulePanel.Controls.Add(MakeLabel("開始"))
        rulePanel.Controls.Add(SeqStartNum)
        rulePanel.Controls.Add(MakeLabel("桁数"))
        rulePanel.Controls.Add(SeqDigitsNum)
        rulePanel.Controls.Add(MakeLabel("増分"))
        rulePanel.Controls.Add(SeqStepNum)
        rulePanel.Controls.Add(SeqPosCombo)

        UseDateCheck.Text = DateCheckText
        UseDateCheck.AutoSize = True
        DatePosCombo.DropDownStyle = ComboBoxStyle.DropDownList
        DatePosCombo.Items.AddRange({"前方", "後方"})
        DatePosCombo.SelectedIndex = 0
        DatePosCombo.Width = 70
        DateFormatCombo.DropDownStyle = ComboBoxStyle.DropDown
        DateFormatCombo.Items.AddRange({"yyyyMMdd", "yyyy-MM-dd", "yyyyMMdd_HHmmss", "yyyyMM"})
        DateFormatCombo.Text = "yyyyMMdd"
        DateFormatCombo.Width = 130
        rulePanel.Controls.Add(UseDateCheck)
        rulePanel.Controls.Add(DatePosCombo)
        rulePanel.Controls.Add(DateFormatCombo)

        IncludeExtCheck.Text = "拡張子も対象にする"
        IncludeExtCheck.AutoSize = True
        rulePanel.Controls.Add(IncludeExtCheck)
        AddExtraRuleControls(rulePanel)
        root.Controls.Add(rulePanel, 0, 1)

        ' プレビュー表
        Grid.Dock = DockStyle.Fill
        Grid.ReadOnly = True
        Grid.AllowUserToAddRows = False
        Grid.RowHeadersVisible = False
        Grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        Grid.Columns.Add("old", "変更前")
        Grid.Columns.Add("new", "変更後")
        Grid.Columns.Add("status", "状態")
        Grid.Columns.Add("message", "警告")
        Grid.Columns("old").FillWeight = 35
        Grid.Columns("new").FillWeight = 35
        Grid.Columns("status").FillWeight = 10
        Grid.Columns("message").FillWeight = 20
        root.Controls.Add(Grid, 0, 2)

        ' 下部
        Dim bottom As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True}
        Dim executeBtn As New Button With {.Text = "実行する", .AutoSize = True, .Height = 32}
        AddHandler executeBtn.Click, AddressOf OnExecute
        UndoButton.Text = "元に戻す (Undo)"
        UndoButton.AutoSize = True
        UndoButton.Height = 32
        AddHandler UndoButton.Click, AddressOf OnUndo
        StatusLabel.AutoSize = True
        StatusLabel.Margin = New Padding(10, 8, 3, 3)
        StatusLabel.Text = "フォルダを選ぶか、フォルダ/ファイルをドラッグ&ドロップしてください。実行前に必ず変更前後を確認できます。"
        bottom.Controls.Add(executeBtn)
        bottom.Controls.Add(MakeLabel("履歴:"))
        JournalCombo.Width = 300
        JournalCombo.DropDownStyle = ComboBoxStyle.DropDownList
        AddHandler JournalCombo.SelectedIndexChanged, Sub(sender, e) RefreshUndoButton()
        bottom.Controls.Add(JournalCombo)
        bottom.Controls.Add(UndoButton)
        ShellButton.AutoSize = True
        ShellButton.Height = 32
        AddHandler ShellButton.Click, AddressOf OnToggleShell
        bottom.Controls.Add(ShellButton)
        bottom.Controls.Add(StatusLabel)
        AddExtraBottomControls(bottom)
        root.Controls.Add(bottom, 0, 3)

        Controls.Add(root)
    End Sub

    Protected Overridable ReadOnly Property DateCheckText As String
        Get
            Return "日付付与 (更新日)"
        End Get
    End Property

    Protected Overridable Sub AddExtraFolderControls(panel As FlowLayoutPanel)
    End Sub

    Protected Overridable Sub AddExtraRuleControls(panel As FlowLayoutPanel)
    End Sub

    Protected Overridable Sub AddExtraBottomControls(panel As FlowLayoutPanel)
    End Sub

    Private Sub OnBrowse(sender As Object, e As EventArgs)
        Using dlg As New FolderBrowserDialog()
            dlg.Description = "リネーム対象のフォルダを選んでください"
            If dlg.ShowDialog(Me) = DialogResult.OK Then
                IntakeFiles.Clear()
                SetFolderText(dlg.SelectedPath)
                OnFolderChosen(dlg.SelectedPath)
                RefreshPreview()
            End If
        End Using
    End Sub

    Protected Overridable Sub OnFolderChosen(folder As String)
    End Sub

    Protected Overridable Function CollectPaths() As List(Of String)
        If IntakeFiles.Count > 0 Then Return New List(Of String)(IntakeFiles)
        Return RenameEngine.ListFiles(FolderBox.Text.Trim(), False)
    End Function

    Protected Function BuildRuleFromUi() As RenameRule
        Return New RenameRule With {
            .ReplaceFrom = ReplaceFromBox.Text,
            .ReplaceTo = ReplaceToBox.Text,
            .Prefix = PrefixBox.Text,
            .Suffix = SuffixBox.Text,
            .UseSequence = UseSeqCheck.Checked,
            .SequenceStart = CInt(SeqStartNum.Value),
            .SequenceDigits = CInt(SeqDigitsNum.Value),
            .SequenceStep = CInt(SeqStepNum.Value),
            .SequencePosition = If(SeqPosCombo.SelectedIndex = 1, 0, 1),
            .UseDate = UseDateCheck.Checked,
            .DatePosition = If(DatePosCombo.SelectedIndex = 1, 1, 0),
            .DateFormat = DateFormatCombo.Text.Trim(),
            .IncludeExtension = IncludeExtCheck.Checked}
    End Function

    ''' <summary>規則をUIへ反映する(履歴の再適用用)。</summary>
    Protected Sub ApplyRuleToUi(rule As RenameRule)
        ReplaceFromBox.Text = rule.ReplaceFrom
        ReplaceToBox.Text = rule.ReplaceTo
        PrefixBox.Text = rule.Prefix
        SuffixBox.Text = rule.Suffix
        UseSeqCheck.Checked = rule.UseSequence
        SeqStartNum.Value = Math.Max(SeqStartNum.Minimum, Math.Min(SeqStartNum.Maximum, rule.SequenceStart))
        SeqDigitsNum.Value = Math.Max(1, Math.Min(10, rule.SequenceDigits))
        SeqStepNum.Value = Math.Max(1, Math.Min(SeqStepNum.Maximum, rule.SequenceStep))
        SeqPosCombo.SelectedIndex = If(rule.SequencePosition = 0, 1, 0)
        UseDateCheck.Checked = rule.UseDate
        DatePosCombo.SelectedIndex = If(rule.DatePosition = 1, 1, 0)
        DateFormatCombo.Text = rule.DateFormat
        IncludeExtCheck.Checked = rule.IncludeExtension
    End Sub

    ''' <summary>プレビュー生成。Pro版は正規表現などの追加処理をここで差し替える。</summary>
    Protected Overridable Function BuildItems(paths As List(Of String), rule As RenameRule) As List(Of RenameItem)
        Return RenameEngine.BuildPreview(paths, rule)
    End Function

    Protected Sub RefreshPreview()
        Try
            Dim paths = CollectPaths()
            Dim rule = BuildRuleFromUi()
            CurrentItems = BuildItems(paths, rule)
            ShowItems(CurrentItems)
        Catch ex As Exception
            StatusLabel.Text = "エラー: " & ex.Message
        End Try
    End Sub

    Protected Sub ShowItems(items As List(Of RenameItem))
        CurrentItems = items
        Grid.Rows.Clear()
        For Each item In items
            Dim rowIndex = Grid.Rows.Add(item.OldName, item.NewName, item.Status, item.Message)
            If item.HasError Then
                Grid.Rows(rowIndex).DefaultCellStyle.BackColor = Drawing.Color.MistyRose
            ElseIf item.Status = "変更なし" Then
                Grid.Rows(rowIndex).DefaultCellStyle.ForeColor = Drawing.Color.Gray
            End If
        Next
        Dim changeCount = items.Where(Function(x) x.Status = "変更").Count()
        Dim errorCount = items.Where(Function(x) x.HasError).Count()
        StatusLabel.Text = $"対象 {items.Count} 件 / 変更 {changeCount} 件 / エラー {errorCount} 件" &
            If(errorCount > 0, " (エラーがある間は実行できません)", "")
    End Sub

    Private Sub OnExecute(sender As Object, e As EventArgs)
        If CurrentItems.Count = 0 Then
            MessageBox.Show("先にプレビューを表示してください。", "確認", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Dim changeCount = CurrentItems.Where(Function(x) x.Status = "変更").Count()
        If changeCount = 0 Then
            MessageBox.Show("変更対象がありません。", "確認", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Dim answer = MessageBox.Show(
            $"{changeCount} 件のファイル名を変更します。実行後は「元に戻す (Undo)」で戻せます。よろしいですか?",
            "実行の確認", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
        If answer <> DialogResult.Yes Then Return
        Try
            Dim result = RenameEngine.Execute(CurrentItems, JournalDirectory, DescribeCurrentRule())
            LastJournalPath = result.JournalPath
            RefreshJournalHistory()
            OnExecuted(BuildRuleFromUi())
            StatusLabel.Text = $"{result.Count} 件を変更しました。ジャーナル: {result.JournalPath}"
            RefreshPreview()
        Catch ex As Exception
            MessageBox.Show(ex.Message, "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Protected Overridable Sub OnExecuted(rule As RenameRule)
    End Sub

    '''<summary>履歴表示用の規則要約。有料版は正規表現なども含めて上書きする。</summary>
    Protected Overridable Function DescribeCurrentRule() As String
        Dim rule = BuildRuleFromUi()
        Dim parts As New List(Of String)
        If rule.ReplaceFrom <> "" Then parts.Add($"置換 {rule.ReplaceFrom} → {rule.ReplaceTo}")
        If rule.Prefix <> "" Then parts.Add("前方 " & rule.Prefix)
        If rule.Suffix <> "" Then parts.Add("後方 " & rule.Suffix)
        If rule.UseSequence Then parts.Add($"連番 {rule.SequenceStart}から{rule.SequenceDigits}桁")
        If rule.UseDate Then parts.Add("日付 " & rule.DateFormat)
        If parts.Count = 0 Then parts.Add("(規則なし)")
        Return String.Join(" / ", parts)
    End Function

    Private Function SelectedJournal() As JournalInfo
        Dim index = JournalCombo.SelectedIndex
        If index >= 0 AndAlso index < JournalEntries.Count Then Return JournalEntries(index)
        Return Nothing
    End Function

    Private Sub OnUndo(sender As Object, e As EventArgs)
        Dim selected = SelectedJournal()
        Dim journalPath = If(selected IsNot Nothing AndAlso selected.CanUndo,
                             selected.Path, LastJournalPath)
        If String.IsNullOrEmpty(journalPath) Then Return
        Dim answer = MessageBox.Show("選択した履歴の変更を元に戻しますか?", "確認",
                                     MessageBoxButtons.YesNo, MessageBoxIcon.Question)
        If answer <> DialogResult.Yes Then Return
        Try
            Dim count = RenameEngine.Undo(journalPath)
            StatusLabel.Text = $"{count} 件を元に戻しました。"
            RefreshJournalHistory()
            RefreshPreview()
        Catch ex As Exception
            MessageBox.Show(ex.Message, "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    '''<summary>保存済み履歴(ジャーナル)を一覧へ読み直し、Undoできる最新を選ぶ。</summary>
    Protected Sub RefreshJournalHistory()
        JournalEntries = RenameEngine.ListJournals(JournalDirectory)
        JournalCombo.Items.Clear()
        For Each entry In JournalEntries
            JournalCombo.Items.Add(entry.ToString())
        Next
        Dim selectIndex = JournalEntries.FindIndex(Function(x) x.CanUndo)
        If selectIndex < 0 AndAlso JournalEntries.Count > 0 Then selectIndex = 0
        If selectIndex >= 0 Then JournalCombo.SelectedIndex = selectIndex
        LastJournalPath = RenameEngine.FindLatestUndoableJournal(JournalDirectory)
        RefreshUndoButton()
    End Sub

    Private Sub RefreshUndoButton()
        Dim selected = SelectedJournal()
        UndoButton.Enabled = (selected IsNot Nothing AndAlso selected.CanUndo) OrElse
                             Not String.IsNullOrEmpty(LastJournalPath)
    End Sub

    Private Sub RefreshShellButton()
        Try
            Dim registered = ShellIntegration.IsRegistered(
                New WindowsRegistryStore(), EditionInfo.ShellMenuKey, Environment.ProcessPath)
            ShellButton.Text = If(registered, "右クリックメニューを解除", "右クリックメニューに登録")
        Catch
            ShellButton.Text = "右クリックメニューに登録"
        End Try
    End Sub

    Private Sub OnToggleShell(sender As Object, e As EventArgs)
        Try
            Dim store As IRegistryStore = New WindowsRegistryStore()
            If ShellIntegration.IsRegistered(store, EditionInfo.ShellMenuKey, Environment.ProcessPath) Then
                ShellIntegration.Unregister(store, EditionInfo.ShellMenuKey)
                StatusLabel.Text = "エクスプローラーの右クリックメニューから解除しました。"
            Else
                ShellIntegration.Register(store, EditionInfo.ShellMenuKey,
                                          EditionInfo.ShellMenuLabel, Environment.ProcessPath)
                StatusLabel.Text = "エクスプローラーの右クリックメニューに登録しました(ファイル/フォルダ/フォルダ背景)。"
            End If
            RefreshShellButton()
        Catch ex As Exception
            MessageBox.Show(ex.Message, "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub
End Class
