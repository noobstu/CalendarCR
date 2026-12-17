using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CalendarCR;

public partial class ImportWindow : Window
{
    private readonly CalendarStore store;
    private readonly Term term;
    private readonly string source;
    private CourseSheet? table;
    private int[] map = [];
    private List<CourseRow> rows;
    private readonly List<string> warnings;
    private ImportPlan plan = null!;
    private bool modified;
    public DateOnly? FirstDate { get; private set; }

    public ImportWindow(CalendarStore store, Term term, string source, CourseSheet[] sheets,
        List<CourseRow> rows, List<string> warnings)
    {
        InitializeComponent();
        Transitions.OnOpen(this);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        this.store = store; this.term = term; this.source = source; this.rows = rows; this.warnings = warnings;
        TermTitle.Text = term.Name;
        TermDetail.Text = $"{term.Monday:yyyy.MM.dd} 起　共 {term.Weeks} 周\n{source}";
        GoalChoice.FillInherited(GoalInput, store.Data, null, "跟随整门课或学期设置", true);
        WeekChoice.ItemsSource = Enumerable.Range(1, term.Weeks).Select(i => $"第 {i} 教学周　{term.Day(i, 1):MM.dd} – {term.Day(i, 7):MM.dd}");
        WeekChoice.SelectedIndex = 0;
        WeekChoice.SelectionChanged += (_, _) => DrawWeek();
        GoalInput.SelectionChanged += (_, _) => Refresh();
        Combine.Click += (_, _) => Refresh();
        Skip.Click += (_, _) => CheckReady();
        Verified.Click += (_, _) => CheckReady();
        if (sheets.Length > 0)
        {
            Sheet.ItemsSource = sheets;
            Sheet.SelectedIndex = 0;
            Sheet.SelectionChanged += (_, _) =>
            {
                if (Sheet.SelectedItem is not CourseSheet picked || picked.Cells == table?.Cells) return;
                if (!MayReset()) { Sheet.SelectedItem = sheets.First(s => s.Cells == table!.Cells); return; }
                SelectSheet(picked);
            };
            SelectSheet(sheets[0]);
        }
        else
        {
            SheetOptions.Visibility = Visibility.Collapsed;
            Refresh();
        }
    }

    private bool MayReset() => !modified || ActionDialog.Ask(this, "重新读取工作表", "这将放弃预览中手动编辑的条目，文件和已保存的课表不变。", "重新读取");

    private void SelectSheet(CourseSheet selected)
    {
        table = selected;
        if (!selected.Matrix && !store.Data.ColumnMaps.ContainsKey(selected.Key))
        {
            int remembered = Array.FindIndex(selected.Cells, 0, Math.Min(selected.Cells.Length, 40),
                row => store.Data.ColumnMaps.ContainsKey(string.Join("\u001f", row)));
            if (remembered >= 0) table = selected with { Header = remembered };
        }
        map = store.Data.ColumnMaps.TryGetValue(table.Key, out var known) && known.Length == CourseFiles.Fields.Length &&
            known.All(x => x >= -1 && x < table.Labels.Length) ? known : CourseFiles.Match(table.Labels);
        ReadSheet();
    }

    private void ReadSheet()
    {
        if (table == null) return;
        Mapping.Visibility = Remember.Visibility = table.Matrix ? Visibility.Collapsed : Visibility.Visible;
        warnings.Clear();
        modified = false;
        try { rows = CourseFiles.Extract(table, map, warnings); }
        catch (FormatException ex) { rows = []; warnings.Add(ex.Message); }
        if (table.Matrix || rows.Any(x => x.Time.Length == 0))
            warnings.Insert(0, "请核对学校作息。\n" + string.Join("　", term.Periods.Select((p, i) => $"第{i + 1}节 {p}")));
        Refresh();
    }

    private void MapColumns(object sender, RoutedEventArgs e)
    {
        if (table == null) return;
        var fields = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        var header = SchoolForms.Choice(fields, "表头所在行", table.Cells.Take(Math.Max(40, table.Header + 1))
            .Select((row, i) => $"第 {i + 1} 行　" + string.Join("　", row.Where(v => v.Length > 0).Take(4))), table.Header);
        var picks = new List<ComboBox>();
        var headers = table.Labels.Select((s, i) => $"第 {i + 1} 列　{s}").Prepend("未使用").ToArray();
        for (int i = 0; i < map.Length; i++) picks.Add(SchoolForms.Choice(fields, CourseFiles.Fields[i], headers, map[i] + 1));
        header.SelectionChanged += (_, _) =>
        {
            var row = table.Cells[header.SelectedIndex];
            var labels = row.Select((s, i) => $"第 {i + 1} 列　{s}").Prepend("未使用").ToArray();
            var matches = CourseFiles.Match(row);
            for (int i = 0; i < picks.Count; i++)
            {
                picks[i].ItemsSource = labels;
                picks[i].SelectedIndex = matches[i] + 1;
            }
        };
        var dialog = new ActionDialog("字段匹配", "课程、星期、周次必选。时间可用时段、起止钟点或节次。", "重新预览", fields: fields)
        { Owner = this };
        if (dialog.ShowDialog() != true || !MayReset()) return;
        map = picks.Select(p => p.SelectedIndex - 1).ToArray();
        table = table with { Header = header.SelectedIndex };
        ReadSheet();
    }

    private void Refresh()
    {
        plan = ImportPlan.Preview(store.Data, term, rows, source, Combine.IsChecked == true,
            (GoalInput.SelectedItem as GoalChoice)?.Id, overrideGoal: GoalInput.SelectedIndex > 0);
        Summary.Text = plan.Summary;
        Skip.Visibility = plan.Conflicts.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Verified.Visibility = warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Skip.IsChecked = Verified.IsChecked = false;
        Issues.Text = string.Join("\n\n", plan.Errors.Concat(plan.Conflicts).Concat(warnings));
        if (Issues.Text == "") Issues.Text = "没有需要核对的内容。";
        ListTab.Content = $"课程明细  {rows.Count}";
        IssuesTab.Content = $"核对  {plan.Errors.Length + plan.Conflicts.Length + warnings.Count}";
        Rows.Children.Clear();
        for (int i = 0; i < rows.Count; i++)
        {
            int index = i;
            var row = rows[i];
            var line = new DockPanel { Margin = new Thickness(0, 0, 4, 7) };
            var edit = new Button { Content = "编辑", Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(5, 0, 0, 0) };
            var remove = new Button { Content = "移除", Style = (Style)FindResource("Quiet") };
            edit.Click += (_, _) =>
            {
                var updated = SchoolForms.Edit(this, term, row, "修改导入项");
                if (updated == null) return;
                rows[index] = updated;
                modified = true; Refresh();
            };
            remove.Click += (_, _) => { rows.RemoveAt(index); modified = true; Refresh(); };
            DockPanel.SetDock(remove, Dock.Right); DockPanel.SetDock(edit, Dock.Right);
            line.Children.Add(remove); line.Children.Add(edit);
            var detail = new StackPanel();
            var title = SchoolForms.Label(row.Summary);
            title.FontWeight = FontWeights.SemiBold;
            if (plan.Errors.Any(x => x.StartsWith(row.Origin + "　"))) title.SetResourceReference(ForegroundProperty, "Danger");
            detail.Children.Add(title);
            detail.Children.Add(SchoolForms.Label(string.Join("　", new[] { row.Room, row.Teacher, row.Note, row.Origin }.Where(s => s != "")), true));
            line.Children.Add(detail);
            var card = new Border { Child = line, Padding = new Thickness(11, 7, 4, 0), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 3, 7) };
            card.SetResourceReference(BackgroundProperty, "Input");
            Rows.Children.Add(card);
        }
        if (rows.Count == 0) Rows.Children.Add(SchoolForms.Label("暂无可导入的课程。检查字段匹配、核对页或手动添加。"));
        if (plan.Items.Length > 0)
        {
            var today=DateOnly.FromDateTime(DateTime.Now);
            WeekChoice.SelectedIndex = term.Week(term.Contains(today) ? today : plan.Items[0].Date) - 1;
        }
        DrawWeek();
        CheckReady();
        Page(rows.Count == 0 ? IssuesTab : ListTab);
    }

    private void CheckReady()
    {
        Alert.Text = plan.Errors.Length > 0 ? "有未识别的条目，请在明细中修改或移除。" :
            plan.Items.Length == 0 ? "没有可新增的课次，请核对表头、重复项与冲突。" :
            plan.Conflicts.Length > 0 && Skip.IsChecked != true ? "请先处理冲突或勾选跳过。" :
            warnings.Count > 0 && Verified.IsChecked != true ? "请查看「核对」并确认。" : "";
        Confirm.IsEnabled = Alert.Text == "";
    }

    private void DrawWeek()
    {
        if (plan == null || WeekChoice.SelectedIndex < 0) return;
        DayColumns.Children.Clear();
        for (int i = 1; i <= 7; i++)
        {
            var day = term.Day(WeekChoice.SelectedIndex + 1, i);
            var column = new StackPanel { Margin = new Thickness(2) };
            column.Children.Add(SchoolForms.Label($"周{"一二三四五六日"[i - 1]}\n{day:MM.dd}", true));
            foreach (var item in plan.Items.Where(x => x.Date == day))
            {
                var color = ThemePalette.Parse(item.Course!.Color);
                var text = SchoolForms.Label($"{item.TimeRange.Replace("–", "\n")}\n{item.Title}\n{item.Course.Room}");
                text.FontSize = 12;
                column.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(40, color.R, color.G, color.B)),
                    BorderBrush = new SolidColorBrush(color),
                    BorderThickness = new Thickness(0, 3, 0, 0),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(5),
                    Margin = new Thickness(0, 0, 0, 7),
                    Child = text
                });
            }
            DayColumns.Children.Add(column);
        }
    }

    private void Switch(object sender, RoutedEventArgs e) => Page((Button)sender);
    private void Page(Button button)
    {
        Button[] tabs = [ListTab, WeekTab, IssuesTab];
        FrameworkElement[] panels = [ListPane, WeekPane, Issues];
        for (int i = 0; i < 3; i++)
        {
            tabs[i].Style = (Style)FindResource(tabs[i] == button ? "Primary" : "Quiet");
            panels[i].Visibility = tabs[i] == button ? Visibility.Visible : Visibility.Collapsed;
        }
        Transitions.Enter(panels[Array.IndexOf(tabs, button)], y: 5);
    }

    private void AddRow(object sender, RoutedEventArgs e)
    {
        var row = SchoolForms.Edit(this, term, null);
        if (row != null) { rows.Add(row); modified = true; Refresh(); }
    }

    private void Accept(object sender, RoutedEventArgs e)
    {
        CheckReady();
        if (!Confirm.IsEnabled) return;
        var next = plan.Apply(store.Data, term, Skip.IsChecked == true);
        if (table is { Matrix: false } && Remember.IsChecked == true)
            next = next with { ColumnMaps = new(store.Data.ColumnMaps) { [table.Key] = map } };
        if (store.Commit(next) is string error) { ActionDialog.Info(this, "无法导入", error); return; }
        FirstDate = plan.Items.First().Date;
        DialogResult = true;
    }
}
