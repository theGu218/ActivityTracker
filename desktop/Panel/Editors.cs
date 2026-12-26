using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ActivityTracker;

internal static class Editors
{
    public static Period? Dates(Window owner, Period selected)
    {
        DatePicker Picker(DateOnly day) => new()
        {
            SelectedDate = day.ToDateTime(TimeOnly.MinValue), DisplayDateEnd = DateTime.Today,
            Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN")
        };
        var first = Picker(selected.First);
        var last = Picker(selected.Last);
        Period? result = null;
        Show(owner, "选择日期", [("开始日期", first), ("结束日期（含当天）", last)], () =>
        {
            if (first.SelectedDate is not DateTime a || last.SelectedDate is not DateTime b ||
                a > b || b > DateTime.Today) return "请选择有效的起止日期，结束日期最晚为今天。";
            result = new(DateOnly.FromDateTime(a), DateOnly.FromDateTime(b));
            return null;
        });
        return result;
    }

    public static DisplayOptions? Label(Window owner, Overview model, string? key)
    {
        var current = model.Data.Display;
        var keys = model.Rows.Concat(model.Companions).Select(x => x.Key).Concat(current.Labels.Keys)
            .Distinct().OrderBy(x => x).ToArray();
        if (keys.Length == 0)
        {
            MessageBox.Show(owner, "这段时间还没有应用记录。可先切换到累计范围。", "应用管理");
            return null;
        }
        var apps = new ComboBox { ItemsSource = keys };
        var name = new TextBox { MaxLength = 60 };
        var category = new TextBox { MaxLength = 24 };
        apps.SelectionChanged += (_, _) =>
        {
            if (apps.SelectedItem is not string id) return;
            var label = Overview.Describe(id, current);
            name.Text = label.Name;
            category.Text = label.Category;
        };
        apps.SelectedItem = key ?? keys[0];
        DisplayOptions? result = null;
        Show(owner, "应用管理", [("应用标识", apps), ("显示名称（留空恢复默认）", name),
            ("分类（留空恢复默认）", category)], () =>
        {
            if (apps.SelectedItem is not string id) return "请先选择应用。";
            var original = Overview.Describe(id, new());
            var value = new AppLabel(name.Text.Trim(), category.Text.Trim());
            var labels = new Dictionary<string, AppLabel>(current.Labels);
            if (value.Name == original.Name) value = value with { Name = "" };
            if (value.Category == original.Category) value = value with { Category = "" };
            if (value == new AppLabel("", "")) labels.Remove(id);
            else labels[id] = value;
            if (labels.Count > 256) return "最多自定义 256 个应用，请先恢复其他应用的默认设置。";
            result = current with { Labels = labels };
            return null;
        });
        return result;
    }

    private static void Show(Window owner, string title, (string Label, Control Input)[] fields,
        Func<string?> save)
    {
        var body = new StackPanel { Margin = new Thickness(25, 12, 25, 24) };
        var dialog = new Window
        {
            Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 425, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            Title = title, Content = body, Background = owner.Background, Foreground = owner.Foreground,
            FontSize = 14, FontFamily = owner.FontFamily, ShowInTaskbar = false
        };
        foreach (var (label, input) in fields)
        {
            body.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 12, 0, 6) });
            input.Padding = new Thickness(7);
            body.Children.Add(input);
        }
        var error = new TextBlock { Foreground = (Brush)owner.Resources["Error"], TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 9, 0, 9) };
        body.Children.Add(error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "取消", IsCancel = true, Width = 84, Height = 34 };
        var confirm = new Button { Content = "确定", IsDefault = true, Width = 84, Height = 34,
            Margin = new Thickness(10, 0, 0, 0), Background = (Brush)owner.Resources["Active"], Foreground = (Brush)owner.Resources["OnAccent"] };
        confirm.Click += (_, _) =>
        {
            if (save() is { } message) error.Text = message;
            else dialog.DialogResult = true;
        };
        actions.Children.Add(cancel);
        actions.Children.Add(confirm);
        body.Children.Add(actions);
        dialog.ShowDialog();
    }
}
