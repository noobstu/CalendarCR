using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CalendarCR;

public partial class ActionDialog : Window
{
    public Func<string?>? ValidateForm { get; set; }

    public ActionDialog(string title, string summary, string confirm, bool danger = false, UIElement? fields = null)
    {
        InitializeComponent();
        MaxHeight = Math.Max(380, SystemParameters.WorkArea.Height-40);
        Transitions.OnOpen(this);
        Title = Heading.Text = title;
        Summary.Text = summary;
        Confirm.Content = confirm;
        Fields.Content = fields;
        if (danger)
        {
            Confirm.SetResourceReference(BackgroundProperty, "Danger");
            Confirm.SetResourceReference(ForegroundProperty, "Surface");
            Heading.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        }
    }

    private void Accept(object sender, RoutedEventArgs e)
    {
        if (ValidateForm?.Invoke() is string error) { Error.Text = error; return; }
        DialogResult = true;
    }

    public static bool Ask(Window owner, string title, string summary, string confirm, bool danger = false) =>
        new ActionDialog(title, summary, confirm, danger) { Owner = owner }.ShowDialog() == true;

    public static void Info(Window owner, string title, string text)
    {
        var dialog = new ActionDialog(title, text, "知道了") { Owner = owner };
        dialog.Back.Visibility = Visibility.Collapsed;
        dialog.ShowDialog();
    }

    public static bool Approve(Window owner, Change change, string title, string confirm, bool danger = false)
    {
        if (change.Error == null) return Ask(owner, title, change.Preview, confirm, danger);
        Info(owner, "无法提交更改", change.Preview + "\n\n" + change.Error);
        return false;
    }
}

public sealed record GoalChoice(Guid? Id, string Label)
{
    public override string ToString() => Label;
    public static void FillInherited(ComboBox picker, CalendarData data, Guid? selected, string label, bool inherit)
    {
        Fill(picker, data, selected);
        var choice = picker.SelectedItem;
        picker.ItemsSource = picker.Items.Cast<GoalChoice>().Prepend(new GoalChoice(null, label)).ToArray();
        if (inherit) picker.SelectedIndex = 0;
        else picker.SelectedItem = choice;
    }

    public static void Fill(ComboBox picker, CalendarData data, Guid? selected, string empty = "未归类",
        Guid? exclude = null, bool allowArchived = false)
    {
        var nodes = data.Goals.Where(g => (exclude == null || !data.Under(g.Id, exclude)) &&
            (allowArchived || g.Id == selected || !data.Goals.Any(a => a.Archived && data.Under(g.Id, a.Id))));
        var choices = nodes.Select(g => new GoalChoice(g.Id, data.PathOf(g.Id))).OrderBy(g => g.Label).ToList();
        choices.Insert(0, new GoalChoice(null, empty));
        picker.ItemsSource = choices;
        picker.SelectedItem = choices.FirstOrDefault(c => c.Id == selected) ?? choices[0];
    }
}
