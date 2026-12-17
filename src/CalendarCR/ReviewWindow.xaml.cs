using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CalendarCR;

public enum ReviewPage { Week, Pending, History, Plans, Batch }

public partial class ReviewWindow : Window
{
    private readonly CalendarStore store;
    private CalendarData Data => store.Data;
    private Guid? goalId;
    private ReviewPage page;
    private readonly HashSet<Guid> selected = [];
    private DateOnly focusDate;
    private bool singleDay;
    public DateOnly Monday => Schedule.Monday(focusDate);
    private bool HasPeriod => page is ReviewPage.Week or ReviewPage.Pending;
    private static readonly DateOnly LastSunday = DateOnly.MaxValue.AddDays(-(int)DateOnly.MaxValue.DayOfWeek);

    public ReviewWindow(CalendarStore store, DateOnly monday, ReviewPage page)
    {
        InitializeComponent();
        Transitions.OnOpen(this);
        this.store = store;
        var today = DateOnly.FromDateTime(DateTime.Today);
        focusDate = monday == Schedule.Monday(today) ? today : monday;
        this.page = page;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        foreach (var name in new[] { "安排", "待记录", "全部记录", "全部计划", "批量修改" })
        {
            var button = new Button { Content = name, Style = (Style)FindResource("SectionTab") };
            button.Click += (_, _) =>
            {
                var previous = this.page;
                this.page = (ReviewPage)Pages.Children.IndexOf(button);
                if (this.page == previous) return;
                selected.Clear();
                Render();
                Transitions.Enter(Rows, Math.Sign(this.page - previous) * 14);
            };
            Pages.Children.Add(button);
        }
        Render();
    }

    private Brush ColorOf(string key) => (Brush)FindResource(key);

    private void Render()
    {
        Tree.Children.Clear();
        AddNode(null, 0);
        var stack = new Stack<(Goal Goal, int Depth)>();
        void PushChildren(Guid? parent, int depth)
        {
            foreach (var goal in Data.Goals.Where(x => x.ParentId == parent).OrderBy(x => x.Archived).Reverse())
                stack.Push((goal, depth));
        }
        PushChildren(null, 0);
        while (stack.TryPop(out var node))
        {
            AddNode(node.Goal, node.Depth);
            if (!node.Goal.Folded) PushChildren(node.Goal.Id, node.Depth + 1);
        }
        var selectedGoal = Data.Goals.FirstOrDefault(x => x.Id == goalId);
        Manage.Visibility = selectedGoal == null ? Visibility.Collapsed : Visibility.Visible;
        Archive.Content = selectedGoal?.Archived == true ? "取消归档" : "归档";
        Selected.Text = selectedGoal?.Name ?? "全部目标";
        Selected.ToolTip = goalId == null ? "包含所有日程和未归类安排" : Data.PathOf(goalId);
        RenderPeriod();
        AllStats.Text = Data.Stats(goalId).ToString();
        var period = singleDay ? Data.On(focusDate).ToArray() : Data.Week(Monday);
        var pending = period.Where(s => Data.Under(s.GoalId, goalId) && MainWindow.IsDue(s, Data)).ToArray();
        var pendingTab = (Button)Pages.Children[(int)ReviewPage.Pending];
        pendingTab.Visibility = pending.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        pendingTab.Content = $"待记录 {pending.Length}";
        Pages.Columns = pending.Length > 0 ? 5 : 4;
        if (pending.Length == 0 && page == ReviewPage.Pending) page = ReviewPage.Week;
        for (int i = 0; i < Pages.Children.Count; i++)
            ((Button)Pages.Children[i]).Tag = i == (int)page ? "Active" : null;
        pendingTab.SetResourceReference(ForegroundProperty, "Gold");
        BatchBar.Visibility = page == ReviewPage.Batch ? Visibility.Visible : Visibility.Collapsed;
        Help.Text = page switch
        {
            ReviewPage.Plans => "点击重复规则可查看首次安排。",
            ReviewPage.Batch => "可跨日期选择独立日程，已完成的安排会跳过。",
            _ => ""
        };
        Help.Visibility = Help.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Rows.Children.Clear();
        ListScroll.ScrollToTop();
        IEnumerable<Schedule> rows = page switch
        {
            ReviewPage.History => HistoryRows(),
            ReviewPage.Batch => Data.Items.Where(s => s.SeriesId == null && s.Course == null).OrderBy(s => s.Date).ThenBy(s => s.StartMinute),
            ReviewPage.Plans => Data.Items.Select(s => (Item: s, First: s.FirstOccurrence()))
                .Where(x => x.First != null).Select(x => x.Item with { Date = x.First!.Value })
                .OrderByDescending(s => s.Date),
            ReviewPage.Pending => pending,
            _ => period
        };
        foreach (var row in rows.Where(x => Data.Under(x.GoalId, goalId))) AddTask(row);
        if (Rows.Children.Count == 0) Rows.Children.Add(new TextBlock
        {
            Text = page switch
            {
                ReviewPage.History => "还没有完成记录",
                ReviewPage.Batch => "没有可选择的独立日程",
                ReviewPage.Week => singleDay ? "当天没有安排" : "本周没有安排",
                _ => "还没有日程"
            },
            Foreground = ColorOf("Muted"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,32,0,0)
        });
        UpdateCount();
    }

    private IEnumerable<Schedule> HistoryRows()
    {
        var byId = Data.Items.ToDictionary(x => x.Id);
        return Data.History(goalId).OrderByDescending(r => r.Date)
            .Select(r => byId[r.TaskId] with { Date = r.Date });
    }

    private static string Weekday(DateOnly date) => "周" + "一二三四五六日"[date.DayNumber % 7];

    private void RenderPeriod()
    {
        PeriodBar.Visibility = PeriodStats.Visibility = HasPeriod ? Visibility.Visible : Visibility.Collapsed;
        if (!HasPeriod) return;
        WeekMode.Tag = singleDay ? null : "Active";
        DayMode.Tag = singleDay ? "Active" : null;
        var sunday = Monday.AddDays(6);
        Period.Text = singleDay ? $"{focusDate:yyyy.MM.dd}   {Weekday(focusDate)}"
            : Monday.Year == sunday.Year ? $"{Monday:yyyy.MM.dd} – {sunday:MM.dd}"
            : $"{Monday:yyyy.MM.dd} – {sunday:yyyy.MM.dd}";
        Prev.ToolTip = singleDay ? "前一天" : "上一周";
        Next.ToolTip = singleDay ? "后一天" : "下一周";
        Prev.IsEnabled = singleDay ? focusDate > DateOnly.MinValue : Monday > DateOnly.MinValue;
        Next.IsEnabled = (singleDay ? focusDate : sunday) < LastSunday;
        PeriodLabel.Text = singleDay ? "当日投入" : "本周投入";
        WeekStats.Text = singleDay ? $"{Data.Stats(goalId, focusDate, singleDay: true).Minutes} 分钟"
            : Data.Stats(goalId, Monday).ToString();
    }

    private void AddNode(Goal? node, int depth)
    {
        var line = new DockPanel { Margin = new Thickness(Math.Min(depth * 12, 72), 1, 0, 1) };
        bool hasChildren = node != null && Data.Goals.Any(x => x.ParentId == node.Id);
        if (node != null && hasChildren)
        {
            var toggle = new Button { Content = node.Folded ? "▸" : "▾", Style = (Style)FindResource("Quiet"),
                Width = 22, Padding = new Thickness(0), ToolTip = "折叠或展开" };
            toggle.Click += (_, _) => SaveGoal(node with { Folded = !node.Folded }, goalId);
            line.Children.Add(toggle);
        }
        var label = (node?.Name ?? "全部目标") + (node?.Archived == true ? " · 已归档" : "");
        var pick = new Button
        {
            Content = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis },
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(hasChildren ? 0 : 22, 0, 0, 0),
            ToolTip = node == null ? "包括未归类日程" : Data.PathOf(node.Id),
            Background = node?.Id == goalId ? ColorOf("Tint") : Brushes.Transparent,
            Foreground = ColorOf(node?.Id == goalId ? "AccentInk" : node?.Archived == true ? "Muted" : "Ink"),
            BorderThickness = new Thickness(0), Padding = new Thickness(5,0,5,0)
        };
        pick.Click += (_, _) => { goalId = node?.Id; selected.Clear(); Render(); Transitions.Enter(Rows, y: 6); };
        line.Children.Add(pick);
        Tree.Children.Add(line);
    }

    private void AddTask(Schedule task)
    {
        var entry = Data.RecordFor(task);
        var details = new List<string>();
        if (task.Course is Lesson lesson)
            details.Add(string.IsNullOrWhiteSpace(lesson.Room) ? "课程" : $"课程　{lesson.Room}");
        if (task.GoalId != null && task.GoalId != goalId) details.Add(Data.PathOf(task.GoalId));
        if (page == ReviewPage.Plans && task.Weekdays != 0)
            details.Add("每周" + Change.Days(task.Weekdays) + (task.StopBefore == null ? "" : $"，{task.StopBefore:yyyy-MM-dd} 起停止"));
        else if (entry != null)
        {
            details.Add($"✓ 实际 {entry.Minutes} 分钟");
            if (entry.Note.Length > 0) details.Add(entry.Note);
        }
        else if (MainWindow.IsDue(task, Data)) details.Add("待记录");

        var color = task.Course?.Color ?? task.BlockColor;
        var row = new
        {
            Time = task.TimeRange,
            Date = !HasPeriod ? $"{task.Date:yyyy.MM.dd}" : singleDay ? "" : $"{task.Date:MM.dd}   {Weekday(task.Date)}",
            Color = color == null ? ColorOf("EventEdge") : new SolidColorBrush(ThemePalette.Parse(color)),
            Name = (task.SeriesId != null ? "↻  " : "") + task.Title,
            Detail = string.Join("   ·   ", details)
        };
        var line = new DockPanel();
        var action = new Button { Content = page == ReviewPage.Batch ? (selected.Contains(task.Id) ? "已选" : "选择")
            : page is ReviewPage.Pending or ReviewPage.History ? "记录" : "查看", Style = (Style)FindResource("Quiet"),
            Margin = new Thickness(8,0,0,0) };
        DockPanel.SetDock(action, Dock.Right);
        line.Children.Add(action);
        line.Children.Add(new ContentPresenter
        {
            Content = row, ContentTemplate = (DataTemplate)FindResource("TaskLine"),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = new TextBlock { Text = $"{row.Name}\n{row.Detail}".TrimEnd(), MaxWidth = 400, TextWrapping = TextWrapping.Wrap }
        });
        var card = new Border
        {
            Child = line, Style = (Style)FindResource("RowCard"),
            Tag = selected.Contains(task.Id) ? "Selected" : null
        };
        void Open()
        {
            if (page == ReviewPage.Batch)
            {
                if (!selected.Add(task.Id)) selected.Remove(task.Id);
                action.Content = selected.Contains(task.Id) ? "已选" : "选择";
                card.Tag = selected.Contains(task.Id) ? "Selected" : null;
                UpdateCount();
                return;
            }
            if (page == ReviewPage.Plans && task.Weekdays != 0)
            {
                focusDate = task.Date;
                page = ReviewPage.Week;
                Render();
                return;
            }
            var editor = new EditorWindow(store, task.Date, task.StartMinute, task, 1440,
                page is ReviewPage.Pending or ReviewPage.History) { Owner = this };
            if (editor.ShowDialog() == true) Render();
        }
        action.Click += (_, _) => Open();
        card.MouseLeftButtonUp += (_, _) => Open();
        Rows.Children.Add(card);
    }

    private void ChangeMode(object sender, RoutedEventArgs e)
    {
        bool byDay = sender == DayMode;
        if (singleDay == byDay) return;
        singleDay = byDay;
        Render();
        Transitions.Enter(Rows, y: 6);
    }

    private void GoToToday(object sender, RoutedEventArgs e)
    {
        singleDay = true;
        focusDate = DateOnly.FromDateTime(DateTime.Today);
        Render();
        Transitions.Enter(Rows, y: 6);
    }

    private void ChangeWeek(object sender, RoutedEventArgs e)
    {
        focusDate = focusDate.AddDays((sender == Prev ? -1 : 1) * (singleDay ? 1 : 7));
        Render();
        Transitions.Enter(Rows, sender == Prev ? -14 : 14);
    }

    private void SaveGoal(Goal node, Guid? select)
    {
        var next = Data.WithGoal(node);
        if (node.ParentId is Guid parent && node.Id == select)
            next = next.WithGoal(next.Goals.First(x => x.Id == parent) with { Folded = false });
        if (store.Commit(next) is string error) { ActionDialog.Info(this, "无法保存目标", error); return; }
        goalId = select;
        selected.Clear();
        Render();
    }

    private void AddRoot(object sender, RoutedEventArgs e) => GoalForm(null, null);
    private void CreateChild(object sender, RoutedEventArgs e) => GoalForm(null, goalId);
    private void EditGoal(object sender, RoutedEventArgs e)
    {
        var node = Data.Goals.Single(g => g.Id == goalId);
        GoalForm(node, node.ParentId);
    }

    private void GoalForm(Goal? node, Guid? parent)
    {
        var input = new TextBox { Text = node?.Name ?? "", MaxLength = 100 };
        var picker = new ComboBox { Margin = new Thickness(0,7,0,0) };
        GoalChoice.Fill(picker, Data, parent, "顶层主题", node?.Id, true);
        var fields = new StackPanel();
        fields.Children.Add(input);
        fields.Children.Add(new TextBlock { Text = "上级目标" });
        fields.Children.Add(picker);
        var dialog = new ActionDialog(node == null ? parent == null ? "新建主题" : "新建子项目" : "编辑目标",
            "名称", "保存", fields: fields) { Owner = this,
            ValidateForm = () => string.IsNullOrWhiteSpace(input.Text) ? "请输入名称。" : null };
        dialog.Loaded += (_, _) => input.Focus();
        if (dialog.ShowDialog() == true)
        {
            var result = node ?? new Goal(Guid.NewGuid(), "", null);
            SaveGoal(result with { Name = input.Text.Trim(), ParentId = (picker.SelectedItem as GoalChoice)?.Id }, result.Id);
        }
    }

    private void ArchiveGoal(object sender, RoutedEventArgs e)
    {
        var node = Data.Goals.Single(x => x.Id == goalId);
        if (!node.Archived && !ActionDialog.Ask(this, "归档目标", "保留所有日程和记录，在新增日程时隐藏此目标和子项目。", "归档")) return;
        SaveGoal(node with { Archived = !node.Archived }, goalId);
    }

    private void UpdateCount()
    {
        BatchAction.Content = $"修改所选（{selected.Count}）";
        BatchAction.IsEnabled = selected.Count > 0;
    }
    private void ClearSelection(object sender, RoutedEventArgs e) { selected.Clear(); Render(); }

    private void BatchEdit(object sender, RoutedEventArgs e)
    {
        var time = new TextBox();
        var minutes = new TextBox();
        var picker = new ComboBox { Margin = new Thickness(0,6,0,0) };
        GoalChoice.Fill(picker, Data, null, "改为未归类");
        var assign = new CheckBox { Content = "统一修改归属" };
        picker.IsEnabled = false;
        assign.Click += (_, _) => picker.IsEnabled = assign.IsChecked == true;
        var fields = new StackPanel();
        fields.Children.Add(time);
        fields.Children.Add(new TextBlock { Text = "持续分钟数（留空不改）" });
        fields.Children.Add(minutes);
        fields.Children.Add(assign);
        fields.Children.Add(picker);
        var dialog = new ActionDialog("批量修改", "开始时间，如 18:30（留空不改）", "查看预览", fields: fields) { Owner = this };
        dialog.ValidateForm = () =>
        {
            int? start = EditorWindow.ParseTime(time.Text);
            if (start == null && !string.IsNullOrWhiteSpace(time.Text)) return "开始时间无效。";
            int? duration = null;
            if (!string.IsNullOrWhiteSpace(minutes.Text))
            {
                if (!int.TryParse(minutes.Text, out int value) || value < 1) return "请输入正整数分钟数。";
                duration = value;
            }
            if (start == null && duration == null && assign.IsChecked != true) return "请至少填写一项修改。";
            var change = Change.Batch(Data, selected, start, duration, assign.IsChecked == true, (picker.SelectedItem as GoalChoice)?.Id);
            if (!ActionDialog.Approve(dialog, change, "预览批量修改", "确认修改")) return "尚未提交，可继续修改。";
            return store.Commit(change.Next);
        };
        if (dialog.ShowDialog() == true) ClearSelection(sender, e);
    }
}
