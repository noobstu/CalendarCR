using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace CalendarCR;

public partial class SchoolWindow : Window
{
    private readonly CalendarStore store;
    private CalendarData Data => store.Data;
    private Term? Current => Data.Terms.FirstOrDefault(t => t.Id == Data.SelectedTerm) ?? Data.Terms.LastOrDefault();
    private bool refreshing, batches, reading;
    public DateOnly Monday { get; private set; }
    public SchoolWindow(CalendarStore store, DateOnly monday)
    {
        InitializeComponent();
        this.store = store;
        Monday = monday;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Transitions.OnOpen(this);
        Render();
    }

    private void Render()
    {
        refreshing = true;
        var term = Current;
        Terms.ItemsSource = Data.Terms;
        Terms.SelectedItem = term;
        ShowClasses.IsChecked = Data.ShowCourses;
        EditButton.IsEnabled = MoveButton.IsEnabled = ExportButton.IsEnabled = Jump.IsEnabled = term != null;
        Terms.Visibility = EditButton.Visibility = Jump.Visibility = term == null ? Visibility.Collapsed : Visibility.Visible;
        refreshing = false;

        Schedule[][] courses = term == null ? [] : Data.CoursesFor(term);
        Overview.Text = term == null ? "导入或手动添加第一门课时，可以一起设置学期和作息。" :
            $"{term.Monday:yyyy.MM.dd} – {term.Day(term.Weeks, 7):yyyy.MM.dd}　{term.Weeks} 周　·　{courses.Length} 门课　{courses.Sum(g => g.Length)} 次上课";
        Overview.ToolTip = term == null ? null : !Data.Reminders || term.Lead < 0 ? "课程提醒已关闭" :
            term.Lead == 0 ? "上课时提醒" : $"提前 {term.Lead} 分钟提醒";
        ListTab.Tag = batches ? null : "Active";
        BatchesTab.Tag = batches ? "Active" : null;
        Rows.Children.Clear();
        Scroller.ScrollToTop();
        if (term == null || courses.Length == 0)
        {
            var empty = new StackPanel { Margin = new Thickness(20, 48, 20, 0), HorizontalAlignment = HorizontalAlignment.Center };
            var heading = SchoolForms.Label(batches ? "还没有导入记录" : "把课表文件拖到这里");
            heading.FontSize = 17;
            heading.FontWeight = FontWeights.SemiBold;
            heading.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(heading);
            empty.Children.Add(SchoolForms.Label("支持 Excel、CSV、ICS 和课表截图。也可以手动选择上课周次。", true));
            var help = new Button { Content = "查看模板与 AI 整理提示词", Style = (Style)FindResource("Quiet") };
            help.Click += (_, e) => { if (Tools.Visibility != Visibility.Visible) ShowTools(help, e); };
            empty.Children.Add(help);
            Rows.Children.Add(empty);
            return;
        }
        if (batches)
        {
            foreach (var group in courses.SelectMany(g => g).GroupBy(s => s.Course!.BatchId).OrderByDescending(g => g.First().Course!.Source))
            {
                var set = group.OrderBy(s => s.Date).ToArray();
                AddCard(Rows, set[0].Course!.Source, $"{set.Length} 次　{set.First().Date:yyyy-MM-dd} 至 {set.Last().Date:yyyy-MM-dd}\n" +
                    string.Join("、", set.Select(s => s.Title).Distinct()), null, "整批撤销", () => Remove(set, "撤销整批课程"));
            }
            return;
        }
        foreach (var set in courses.OrderBy(g => g.Min(s => (s.Date.DayNumber % 7, s.StartMinute)))) AddCourse(term, set);
    }

    private void ShowTools(object sender, RoutedEventArgs e)
    {
        bool open = Tools.Visibility != Visibility.Visible;
        Tools.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        ToolButton.Content = open ? "工具  ▴" : "工具  ▾";
        if (open) Transitions.Enter(Tools, y: -5);
    }

    private void AddCourse(Term term, Schedule[] set)
    {
        var first = set[0];
        string title = first.Title;
        int mask = set.Aggregate(0, (days, s) => days | Schedule.DayBit(s.Date));
        string days = Change.Days(mask);
        string weekdays = mask switch
        {
            127 => "每天",
            31 => "周一至周五",
            _ => "周" + (days.Length > 7 ? days : days.Replace("、", "、周"))
        };
        var line = new DockPanel();
        var goal = term.GoalFor(title);
        string path = Data.PathOf(goal);
        string name = Data.Goals.FirstOrDefault(g => g.Id == goal)?.Name ?? "未归类";
        bool inherit = !term.CourseGoals.ContainsKey(Term.CourseKey(title));
        int exceptions = set.Count(Data.HasLessonOverride);
        var targetLabel = new DockPanel();
        var arrow = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M0,0 L4,4 L8,0"), Stroke = (Brush)FindResource("Muted"), StrokeThickness = 1.3,
            Margin = new Thickness(8, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(arrow, Dock.Right);
        targetLabel.Children.Add(arrow);
        targetLabel.Children.Add(new TextBlock
        {
            Text = inherit && goal == null ? "设置目标" : (inherit ? "默认目标  ·  " : "目标  ·  ") + name,
            TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Right
        });
        var target = new Button
        {
            Style = (Style)FindResource("Quiet"), Width = 180, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = targetLabel,
            ToolTip = $"设置整门课目标　{path}\n{exceptions} 次单独指定目标"
        };
        System.Windows.Automation.AutomationProperties.SetName(target, $"设置「{title}」整门课目标");
        if (!inherit) target.SetResourceReference(ForegroundProperty, "AccentInk");
        target.Click += (_, _) => ChooseGoal(term, set, inherit, exceptions);
        DockPanel.SetDock(target, Dock.Right);
        line.Children.Add(target);
        var open = new Button
        {
            Style = (Style)FindResource("Quiet"), Height = 51, Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ContentTemplate = (DataTemplate)FindResource("CourseLine"),
            Content = new
            {
                Name = title, Days = weekdays, Count = $"{set.Length} 次",
                Color = new SolidColorBrush(ThemePalette.Parse(first.Course!.Color))
            },
            ToolTip = $"{title}　展开或收起课次"
        };
        System.Windows.Automation.AutomationProperties.SetName(open, title);
        line.Children.Add(open);
        var details = new StackPanel { Margin = new Thickness(34, 0, 0, 5), Visibility = Visibility.Collapsed };
        open.Click += (_, _) =>
        {
            bool expand = details.Visibility != Visibility.Visible;
            open.Tag = expand ? "Open" : null;
            if (expand && details.Children.Count == 0) AddTimes(details, term, set);
            details.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
            if (expand) Transitions.Enter(details, y: -4);
        };
        var body = new StackPanel();
        body.Children.Add(line);
        body.Children.Add(details);
        Rows.Children.Add(new Border
        {
            Child = body, BorderBrush = (Brush)FindResource("Divider"), BorderThickness = new Thickness(0, 0, 0, 1)
        });
    }

    private void ChooseGoal(Term term, Schedule[] set, bool inherit, int exceptions)
    {
        string title = set[0].Title;
        var fields = new StackPanel();
        var picker = new ComboBox();
        GoalChoice.FillInherited(picker, Data, term.GoalFor(title), "跟随学期  ·  " + Data.PathOf(term.GoalId), inherit);
        fields.Children.Add(picker);
        var reset = new CheckBox { Content = $"同时重置 {exceptions} 次单独指定的目标", Margin = new Thickness(0, 8, 0, 0) };
        if (exceptions > 0) fields.Children.Add(reset);
        if (!term.Track) fields.Children.Add(SchoolForms.Label("可先指定目标，再到「学期设置」开启投入统计。", true));
        var dialog = new ActionDialog("整门课目标", $"「{title}」　共 {set.Length} 次\n适用于本学期同名课程，含已记录和之后新增的课次。",
            "保存", fields: fields) { Owner = this };
        if (dialog.ShowDialog() != true || picker.SelectedItem is not GoalChoice choice) return;
        double offset = Scroller.VerticalOffset;
        Save(Data.WithCourseGoal(term, title, choice.Id, picker.SelectedIndex == 0, reset.IsChecked == true));
        Scroller.ScrollToVerticalOffset(offset);
    }

    private void AddTimes(Panel details, Term term, Schedule[] lessons)
    {
        foreach (var group in lessons.GroupBy(s => new { s.Title, s.Course, s.GoalId, s.StartMinute, s.Duration, Day = s.Date.DayNumber % 7 })
            .OrderBy(g => g.Key.Day).ThenBy(g => g.Key.StartMinute))
        {
            var set = group.ToArray();
            var first = set[0];
            var course = first.Course!;
            bool custom = Data.HasLessonOverride(first);
            string weeks = TeachingWeeks.Format(set.Select(s => term.Week(s.Date)));
            string day = "周" + "一二三四五六日"[group.Key.Day];
            string info = course.Details;
            if (custom) info += "　单独目标 · " + Data.PathOf(first.GoalId);
            AddCard(details, $"{day}　{first.TimeRange}　·　第 {weeks} 周", info, course.Color, "编辑", () =>
            {
                var row = new CourseRow(first.Title, day, weeks, first.TimeRange, "", course.Room, course.Teacher, course.Code,
                    course.ClassName, course.Note, "原课表") { Color = course.Color };
                var edit = SchoolForms.Edit(this, term, row, "编辑这组课次");
                if (edit == null) return;
                var remove = ImportPlan.Remove(Data, set, "调整课次");
                if (remove.Error != null) { Info("无法调整", remove.Error); return; }
                var plan = ImportPlan.Preview(remove.Next, term, [edit], course.Source, false,
                    custom ? first.GoalId : null, course.BatchId, custom);
                if (plan.Errors.Length + plan.Conflicts.Length > 0 || plan.Duplicates > 0)
                { Info("无法调整", plan.Summary + "\n" + string.Join("\n", plan.Errors.Concat(plan.Conflicts))); return; }
                if (ActionDialog.Ask(this, "确认修改", $"原有 {set.Length} 次，将替换为 {plan.Items.Length} 次。\n{edit.Summary}", "确认修改"))
                    Save(plan.Apply(remove.Next, term, false));
            }, () => Remove(set, $"删除这组「{first.Title}」"));
        }
    }

    private void AddCard(Panel parent, string title, string text, string? color, string action, Action clicked, Action? delete = null)
    {
        var dock = new DockPanel();
        void ButtonFor(string name, Action click)
        {
            var button = new Button { Content = name, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(9, 0, 9, 0) };
            DockPanel.SetDock(button, Dock.Right);
            button.Click += (_, _) => click();
            dock.Children.Add(button);
        }
        if (delete != null) ButtonFor("删除", delete);
        ButtonFor(action, clicked);
        var lines = new StackPanel();
        var name = SchoolForms.Label(title);
        name.FontWeight = FontWeights.SemiBold;
        lines.Children.Add(name);
        if (!string.IsNullOrWhiteSpace(text)) lines.Children.Add(SchoolForms.Label(text.Trim(), true));
        dock.Children.Add(lines);
        var panel = new Border
        {
            Child = dock,
            CornerRadius = new CornerRadius(7),
            Margin = new Thickness(0, 0, 4, 8),
            Padding = new Thickness(12, 6, 10, 6),
            BorderThickness = new Thickness(3, 0, 0, 0)
        };
        panel.SetResourceReference(BackgroundProperty, "Input");
        if (color != null) panel.BorderBrush = new SolidColorBrush(ThemePalette.Parse(color));
        parent.Children.Add(panel);
    }

    private void Info(string title, string message) => ActionDialog.Info(this, title, message);
    private void Save(CalendarData next)
    {
        if (store.Commit(next) is string error) Info("保存失败", error);
        Render();
    }

    private void Remove(Schedule[] items, string name)
    {
        var change = ImportPlan.Remove(Data, items, name);
        if (ActionDialog.Approve(this, change, name, "确认移除", true)) Save(change.Next);
    }

    private void View(object sender, RoutedEventArgs e)
    {
        batches = sender == BatchesTab;
        Render();
        Transitions.Enter(Rows, y: 6);
    }

    private void SelectTerm(object sender, SelectionChangedEventArgs e)
    {
        if (refreshing || Terms.SelectedItem is not Term term || term == Current) return;
        Save(Data with { SelectedTerm = term.Id });
        if (Current == term) Monday = term.Monday;
    }

    private void Toggle(object sender, RoutedEventArgs e) => Save(Data with { ShowCourses = ShowClasses.IsChecked == true });
    private void ToWeek(object sender, RoutedEventArgs e)
    {
        if (Current is Term term && !term.Contains(Monday)) Monday = term.Monday;
        Close();
    }

    private void NewTerm(object sender, RoutedEventArgs e)
    {
        if (SchoolForms.Configure(this, Data, null) is not Term term) return;
        Save(Data.WithTerm(term));
        if (Current == term) Monday = term.Monday;
    }

    private void EditTerm(object sender, RoutedEventArgs e)
    {
        if (SchoolForms.Configure(this, Data, Current) is Term term) Save(Data.WithTerm(term));
    }

    private void Adjust(object sender, RoutedEventArgs e)
    {
        if (Current is not Term term) return;
        var fields = new StackPanel();
        var mode = SchoolForms.Choice(fields, "操作", ["移到另一天（原日停课）", "目标日按原日课表上课（替换）", "整日停课"], 0);
        var from = SchoolForms.Input(fields, "原日期　年-月-日", (term.Contains(Monday) ? Monday : term.Monday).ToString("yyyy-MM-dd"));
        var to = SchoolForms.Input(fields, "目标日期　年-月-日", "");
        mode.SelectionChanged += (_, _) => to.IsEnabled = mode.SelectedIndex != 2;
        var dialog = new ActionDialog("调课与停课", "仅调整所选学期的课程。只调整一节课请点击周历中的课程。", "查看预览", fields: fields) { Owner = this };
        dialog.ValidateForm = () =>
        {
            if (!DateOnly.TryParse(from.Text, out var a) || !DateOnly.TryParse(to.IsEnabled ? to.Text : from.Text, out var b))
                return "请填写有效日期。";
            var change = ImportPlan.Adjust(Data, term, a, b, mode.SelectedIndex == 1, mode.SelectedIndex == 2);
            if (!ActionDialog.Approve(dialog, change, "调整预览", "确认调整", true)) return "未提交，可继续修改。";
            return store.Commit(change.Next);
        };
        if (dialog.ShowDialog() == true) Render();
    }

    private void Preview(Term term, string source, CourseSheet[]? sheets = null, List<CourseRow>? entries = null, List<string>? warnings = null)
    {
        var dialog = new ImportWindow(store, term, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}　{source}", sheets ?? [], entries ?? [], warnings ?? []) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var today = DateOnly.FromDateTime(DateTime.Now);
        Monday = Schedule.Monday(term.Contains(today) ? today : dialog.FirstDate!.Value);
        batches = false;
        Render();
        Info("已添加课程", $"已保存到「{term.Name}」。可在「导入记录」中整批撤销。" +
            (Data.ShowCourses ? "" : "\n周历中的课程显示已关闭。"));
    }

    private void Manual(object sender, RoutedEventArgs e)
    {
        var term = Current ?? SchoolForms.Configure(this, Data, null);
        if (term == null) return;
        var row = SchoolForms.Edit(this, term, null);
        if (row != null) Preview(term, "手动添加", entries: [row]);
    }

    private void Pick(object sender, RoutedEventArgs e)
    {
        var file = new OpenFileDialog { Filter = "课表文件|*.xlsx;*.xls;*.csv;*.tsv;*.ics;*.png;*.jpg;*.jpeg;*.bmp|所有文件|*.*" };
        if (file.ShowDialog(this) == true) ReadFile(file.FileName);
    }
    private void DropFile(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0) ReadFile(files[0]);
    }

    private async void ReadFile(string path)
    {
        if (reading) return;
        reading = true;
        IsEnabled = false;
        ImportButton.Content = "正在读取…";
        try
        {
            if (new FileInfo(path).Length > 24 * 1024 * 1024) throw new FormatException("文件超过 24 MB。");
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var image = ext is ".png" or ".jpg" or ".jpeg" or ".bmp";
            CourseSheet[] sheets = image || ext == ".ics" ? [] : await Task.Run(() => CourseFiles.Read(path));
            var first = CourseFiles.FirstMonday(sheets);
            var weeks = 16;
            if (sheets.Length > 0)
            {
                var table = sheets[0];
                var map = CourseFiles.Match(table.Labels);
                if (table.Matrix || map[2] < 0) weeks = 18;
                else weeks = table.Cells.Skip(table.Header + 1).Where(r => r.Length > map[2])
                    .SelectMany(r => System.Text.RegularExpressions.Regex.Matches(r[map[2]], @"\d{1,2}").Select(m => int.Parse(m.Value)))
                    .Where(x => x is >= 1 and <= 53).DefaultIfEmpty(18).Max();
            }
            if (!IsVisible) return;
            IsEnabled = true;
            var term = Current;
            if (term != null && first != null && term.Monday != first)
            {
                if (!ActionDialog.Ask(this, "第一周日期不同", $"文件为 {first:yyyy-MM-dd}，当前学期为 {term.Monday:yyyy-MM-dd}。请为该文件添加学期或切换到已有学期。", "添加学期")) return;
                term = null;
            }
            term ??= SchoolForms.Configure(this, Data, null, first, weeks);
            if (term == null) return;
            var warnings = new List<string>();
            if (image)
            {
                IsEnabled = false;
                var (rows, raw) = await CourseAssistant.Scan(path);
                IsEnabled = true;
                if (!IsVisible) return;
                warnings.Add("截图识别为草稿，请逐项检查星期、节次、课程名和周次。若识别不全，可手动补充或改用 AI 提示词。\n\n" + raw);
                Preview(term, "截图", entries: rows, warnings: warnings);
            }
            else if (ext == ".ics") Preview(term, "ICS", entries: CourseCalendar.Read(File.ReadAllText(path), term, warnings), warnings: warnings);
            else Preview(term, ext.TrimStart('.').ToUpperInvariant(), sheets);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            IsEnabled = true;
            if (IsVisible) Info("课表读取失败", "请检查文件格式或使用标准 CSV。未更改日历。\n" + ex.Message);
        }
        finally { IsEnabled = true; reading = false; ImportButton.Content = "导入课表"; }
    }

    private void Paste(object sender, RoutedEventArgs e)
    {
        var input = new TextBox
        {
            Height = 220,
            AcceptsReturn = true,
            VerticalContentAlignment = VerticalAlignment.Top,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var dialog = new ActionDialog("粘贴课表", "粘贴带表头的 CSV 或从电子表格复制的明细。", "继续", fields: input) { Owner = this };
        CourseSheet? sheet = null;
        dialog.ValidateForm = () =>
        {
            try { sheet = CourseFiles.Delimited(input.Text); return null; }
            catch (Exception ex) when (ex is FormatException or Microsoft.VisualBasic.FileIO.MalformedLineException) { return ex.Message; }
        };
        if (dialog.ShowDialog() != true) return;
        var term = Current ?? SchoolForms.Configure(this, Data, null);
        if (term != null) Preview(term, "粘贴", [sheet!]);
    }

    private void Prompt(object sender, RoutedEventArgs e)
    {
        string prompt = CourseAssistant.Prompt();
        try { Clipboard.SetText(prompt); Info("提示词已复制", "请将提示词与去除个人信息的课表交给你选择的 AI。拿到 CSV 后选择导入或粘贴。CalendarCR 不会上传文件。"); }
        catch (System.Runtime.InteropServices.COMException)
        {
            var box = new TextBox { Text = prompt, IsReadOnly = true, Height = 285, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            new ActionDialog("手动复制提示词", "剪贴板忙，请选中下方文本复制。", "完成", fields: box) { Owner = this }.ShowDialog();
        }
    }

    private void TemplateFile(object sender, RoutedEventArgs e) => SaveFile("CSV", "CalendarCR-标准课表.csv", CourseAssistant.Header + "\r\n");
    private void ExcelTemplate(object sender, RoutedEventArgs e) => SaveFile("XLSX", "CalendarCR-标准课表.xlsx", null);
    private void ExportCalendar(object sender, RoutedEventArgs e)
    {
        if (Current is not Term term) return;
        var fields = new CheckBox { Content = "同时包含学期内的个人日程" };
        if (new ActionDialog("导出 ICS", "按实际日期导出所选学期的课程，包含地点和教师资料。使用本地时间。", "选择位置", fields: fields)
        { Owner = this }.ShowDialog() != true) return;
        var events = Enumerable.Range(1, term.Weeks).SelectMany(i => Data.Week(term.Day(i, 1)))
            .Where(s => s.Course?.TermId == term.Id || fields.IsChecked == true && s.Course == null);
        SaveFile("ICS", "CalendarCR.ics", CourseCalendar.Export(events));
    }

    private void SaveFile(string kind, string name, string? text)
    {
        var picker = new SaveFileDialog { Filter = $"{kind}|*.{kind.ToLowerInvariant()}", FileName = name };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            if (!string.Equals(Path.GetExtension(picker.FileName), "." + kind, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"请选择 .{kind.ToLowerInvariant()} 文件。");
            if (text == null)
            {
                using var template = typeof(CourseAssistant).Assembly.GetManifestResourceStream("CourseTemplate.xlsx")!;
                using var target = File.Create(picker.FileName);
                template.CopyTo(target);
            }
            else File.WriteAllText(picker.FileName, text, new UTF8Encoding(kind == "CSV"));
            Info("已保存", picker.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Info("无法保存", ex.Message); }
    }
}
