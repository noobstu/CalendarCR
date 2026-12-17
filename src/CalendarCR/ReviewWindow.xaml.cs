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
    public DateOnly Monday { get; private set; }

    public ReviewWindow(CalendarStore store, DateOnly monday, ReviewPage page)
    {
        InitializeComponent();
        Transitions.OnOpen(this);
        this.store = store;
        Monday = monday;
        this.page = page;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        foreach (var name in new[] { "本周安排", "待记录", "全部记录", "全部计划", "批量修改" })
        {
            var button = new Button { Content = name, Margin = new Thickness(2,0,2,0), Padding = new Thickness(1) };
            button.Click += (_, _) =>
            {
                var previous = this.page;
                this.page = (ReviewPage)Pages.Children.IndexOf(button);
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
        Selected.Text = goalId == null ? "全部目标" : Data.PathOf(goalId);
        Selected.ToolTip = Selected.Text;
        Period.Text = $"{Monday:yyyy.MM.dd} – {Monday.AddDays(6):MM.dd}";
        Prev.IsEnabled = Monday.DayNumber >= 7;
        Next.IsEnabled = Monday.DayNumber <= DateOnly.MaxValue.DayNumber - 13;
        WeekStats.Text = Data.Stats(goalId, Monday).ToString();
        AllStats.Text = Data.Stats(goalId).ToString();
        var week = Data.Week(Monday);
        var pending = week.Where(s => Data.Under(s.GoalId, goalId) && MainWindow.IsDue(s, Data)).ToArray();
        var pendingTab = (Button)Pages.Children[(int)ReviewPage.Pending];
        pendingTab.Visibility = pending.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        pendingTab.Content = $"待记录 {pending.Length}";
        Pages.Columns = pending.Length > 0 ? 5 : 4;
        if (pending.Length == 0 && page == ReviewPage.Pending) page = ReviewPage.Week;
        for (int i = 0; i < Pages.Children.Count; i++)
            ((Button)Pages.Children[i]).Style = (Style)FindResource(i == (int)page ? "Primary" : "Quiet");
        pendingTab.SetResourceReference(BackgroundProperty, page == ReviewPage.Pending ? "Gold" : "GoldWash");
        pendingTab.SetResourceReference(ForegroundProperty, page == ReviewPage.Pending ? "Surface" : "Gold");
        BatchBar.Visibility = page == ReviewPage.Batch ? Visibility.Visible : Visibility.Collapsed;
        Help.Text = page switch
        {
            ReviewPage.Pending => "本周已结束且未记录的日程。可切换周次补记。",
            ReviewPage.History => "全部日期的实际记录。点击可修改或撤销。",
            ReviewPage.Plans => "包含所有单次安排和重复规则。点击规则可查看生效周。",
            ReviewPage.Batch => "选择独立日程，可跨日期修改。已完成的日程会在预览中跳过。",
            _ => "包含子项目。点击日程可编辑计划、记录实际投入。"
        };
        Rows.Children.Clear();
        ListScroll.ScrollToTop();
        var byId = Data.Items.ToDictionary(x => x.Id);
        IEnumerable<Schedule> rows = page switch
        {
            ReviewPage.History => Data.History(goalId).OrderByDescending(r => r.Date)
                .Select(r => byId[r.TaskId] with { Date = r.Date }),
            ReviewPage.Batch => Data.Items.Where(s => s.SeriesId == null).OrderBy(s => s.Date).ThenBy(s => s.StartMinute),
            ReviewPage.Plans => Data.Items.Select(s => (Item: s, First: s.FirstOccurrence()))
                .Where(x => x.First != null).Select(x => x.Item with { Date = x.First!.Value })
                .OrderByDescending(s => s.Date),
            ReviewPage.Pending => pending,
            _ => week
        };
        foreach (var row in rows.Where(x => Data.Under(x.GoalId, goalId))) AddTask(row);
        if (Rows.Children.Count == 0) Rows.Children.Add(new TextBlock
        {
            Text = page == ReviewPage.Pending ? "本周没有待记录的安排" : "这里还没有日程",
            Foreground = ColorOf("Muted"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,32,0,0)
        });
        UpdateCount();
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
        var panel = new StackPanel();
        string prefix = task.SeriesId != null ? "↻  " : "";
        panel.Children.Add(new TextBlock { Text = $"{prefix}{task.Title}   ·   {task.Date:yyyy-MM-dd}  {task.TimeRange}",
            Foreground = ColorOf("Ink"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        string detail = Data.PathOf(task.GoalId);
        if (page == ReviewPage.Plans && task.Weekdays != 0)
            detail += "   每周" + Change.Days(task.Weekdays) + (task.StopBefore == null ? "" : $"，{task.StopBefore:yyyy-MM-dd} 起停止");
        else if (entry != null) detail += $"   ✓ 实际 {entry.Minutes} 分钟　{entry.Note}";
        else if (MainWindow.IsDue(task, Data)) detail += "   ·   待记录";
        panel.Children.Add(new TextBlock { Text = detail, FontSize = 12, TextWrapping = TextWrapping.Wrap,
            Foreground = ColorOf(entry == null ? "Muted" : "EventEdge"), Margin = new Thickness(0,4,0,0) });
        var line = new DockPanel();
        var action = new Button { Content = page == ReviewPage.Batch ? (selected.Contains(task.Id) ? "已选" : "选择")
            : page is ReviewPage.Pending or ReviewPage.History ? "记录" : "查看", Padding = new Thickness(10,0,10,0),
            Margin = new Thickness(8,0,0,0) };
        DockPanel.SetDock(action, Dock.Right);
        line.Children.Add(action);
        line.Children.Add(panel);
        var card = new Border { Child = line, Background = ColorOf(page == ReviewPage.Batch && selected.Contains(task.Id) ? "Tint" : "Input"), CornerRadius = new CornerRadius(7),
            Cursor = System.Windows.Input.Cursors.Hand, Padding = new Thickness(12,9,12,9), Margin = new Thickness(0,0,4,7) };
        void Open()
        {
            if (page == ReviewPage.Batch)
            {
                if (!selected.Add(task.Id)) selected.Remove(task.Id);
                action.Content = selected.Contains(task.Id) ? "已选" : "选择";
                card.Background = ColorOf(selected.Contains(task.Id) ? "Tint" : "Input");
                UpdateCount();
                return;
            }
            if (page == ReviewPage.Plans && task.Weekdays != 0)
            {
                Monday = Schedule.Monday(task.Date);
                page = ReviewPage.Week;
                Render();
                return;
            }
            var editor = new EditorWindow(store, task.Date, task.StartMinute, task, 1440,
                page is ReviewPage.Pending or ReviewPage.History) { Owner = this };
            if (editor.ShowDialog() == true) Render();
        }
        action.Click += (_, _) => Open();
        panel.MouseLeftButtonUp += (_, _) => Open();
        Rows.Children.Add(card);
    }

    private void ChangeWeek(object sender, RoutedEventArgs e)
    {
        Monday = Monday.AddDays(sender == Prev ? -7 : 7);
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
