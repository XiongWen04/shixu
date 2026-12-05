using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DeskTodo
{
    static class Ui
    {
        public static TextBlock Text(string text, double size = 13, string color = "Text", bool bold = false)
        {
            var t = new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
            if (bold && size >= 18) t.FontFamily = new FontFamily("SimSun");
            t.SetResourceReference(TextBlock.ForegroundProperty, color); return t;
        }
        public static Button Button(string text, Action action, string style = null)
        {
            var b = new Button { Content = text };
            if (style != null) b.SetResourceReference(FrameworkElement.StyleProperty, style);
            b.Click += (s, e) => action(); AutomationProperties.SetName(b, text); return b;
        }
        public static Border Card(UIElement content, Thickness padding)
        {
            var border = new Border { Child = content, Padding = padding, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) };
            border.SetResourceReference(Border.BackgroundProperty, "Panel"); border.SetResourceReference(Border.BorderBrushProperty, "Line"); return border;
        }
        public static ScrollViewer Scroll(UIElement content) { var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }; scroll.SetResourceReference(FrameworkElement.StyleProperty, "FormScroll"); return scroll; }
        public static void Icon(Window window)
        {
            window.SetResourceReference(FrameworkElement.StyleProperty, typeof(Window));
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("App.ico"))
                window.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(stream, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        }
        public static FrameworkElement TaskRow(AppController app, TodoItem item, bool compact, bool flat = false)
        {
            var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) }); row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            if (!compact) { row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(flat ? 0 : 34) }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(flat ? 0 : 34) }); }
            var check = new CheckBox { IsChecked = item.Done, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0), ToolTip = "标记完成 / 恢复待办" };
            AutomationProperties.SetName(check, "完成 " + item.Title);
            check.Click += (s, e) => app.Toggle(item.Id, check.IsChecked == true); row.Children.Add(check);
            var content = new StackPanel { Margin = new Thickness(2, 0, 6, 0) };
            var title = Text(item.Title, compact ? 14 : 16, item.Done ? "Muted" : "Text", true);
            if (!compact) title.FontFamily = new FontFamily("SimSun");
            title.MaxHeight = compact ? 44 : 62;
            if (item.Done) title.TextDecorations = TextDecorations.Strikethrough;
            content.Children.Add(title);
            if (flat) { title.TextWrapping = TextWrapping.NoWrap; title.TextTrimming = TextTrimming.CharacterEllipsis; title.ToolTip = item.Title; }
            string note = item.Note ?? "";
            if (!flat && !String.IsNullOrWhiteSpace(note)) { var n = Text(note, compact ? 11 : 12, "Muted"); n.MaxHeight = 34; n.Margin = new Thickness(0, 5, 0, 0); content.Children.Add(n); }
            string date = item.Date == null ? "未设日期" : DateTime.ParseExact(item.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("M月d日");
            if (item.Time != null) date += "  " + item.Time;
            if (item.Reminder) date += " · 提醒";
            if (item.SeriesId != null) date += " · 重复";
            if (Dates.Overdue(item, DateTime.Today)) date += " · 逾期";
            if (flat) date = (Dates.Overdue(item, DateTime.Today) ? DateTime.ParseExact(item.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("M/d") + " · 逾期 · " : "") + (item.Time ?? "未指定时间") + (String.IsNullOrWhiteSpace(item.Location) ? "" : "  ·  " + item.Location);
            var label = Text(date, compact ? 10 : 12, Dates.Overdue(item, DateTime.Today) ? "Danger" : "Muted"); label.Margin = new Thickness(0, 6, 0, 0); content.Children.Add(label);
            if (flat)
            {
                content.Children.Remove(label); label.Text = (Dates.Overdue(item, DateTime.Today) ? DateTime.ParseExact(item.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("M/d") + " · 逾期  " : "") + (item.Time ?? "未指定时间"); label.FontSize = 11; label.FontWeight = FontWeights.SemiBold; label.Margin = new Thickness(0, 0, 0, 6); label.SetResourceReference(TextBlock.ForegroundProperty, Dates.Overdue(item, DateTime.Today) ? "Danger" : "Accent"); content.Children.Insert(0, label);
                if (!String.IsNullOrWhiteSpace(item.Location)) { var where = Text(item.Location, 11, "Muted"); where.Margin = new Thickness(0, 6, 0, 0); content.Children.Add(where); }
            }

            if (!flat && !String.IsNullOrWhiteSpace(item.Location)) { var location = Text("地点：" + item.Location, 11, "Muted"); location.MaxHeight = 34; location.Margin = new Thickness(0, 4, 0, 0); location.ToolTip = item.Location; content.Children.Add(location); }
            if (!compact && item.Tags.Count > 0) { var tags = Text(String.Join("  ", item.Tags.Select(t => "#" + t)), 11, "Accent"); tags.Margin = new Thickness(0, 5, 0, 0); content.Children.Add(tags); }
            content.MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) app.Edit(item, null); };
            Grid.SetColumn(content, 1); row.Children.Add(content);
            var star = Button(item.Important ? "★" : "☆", () => { if (!flat) app.ToggleImportant(item.Id); }, "Quiet"); star.Padding = new Thickness(0); star.FontSize = 18; star.VerticalAlignment = VerticalAlignment.Top; star.SetResourceReference(System.Windows.Controls.Button.ForegroundProperty, item.Important ? "Accent" : "Muted"); star.ToolTip = item.Important ? "取消重要任务" : "标为重要任务"; AutomationProperties.SetName(star, "重要 " + item.Title); Grid.SetColumn(star, 2); row.Children.Add(star);
            if (flat) star.MinHeight = 0;
            if (!compact)
            {
                var edit = Button("✎", () => app.Edit(item, null), "Quiet"); edit.Padding = new Thickness(0); edit.ToolTip = "编辑"; edit.VerticalAlignment = VerticalAlignment.Top; AutomationProperties.SetName(edit, "编辑 " + item.Title); Grid.SetColumn(edit, 3); row.Children.Add(edit);
                var remove = Button("×", () => app.Delete(item.Id), "Quiet"); remove.Padding = new Thickness(0); remove.ToolTip = "删除当次（可撤销）"; remove.FontSize = 19; remove.VerticalAlignment = VerticalAlignment.Top; AutomationProperties.SetName(remove, "删除 " + item.Title); Grid.SetColumn(remove, 4); row.Children.Add(remove);
                if (flat) { edit.Visibility = remove.Visibility = Visibility.Collapsed; }
            }
            var card = Card(row, new Thickness(compact ? 12 : 14)); card.Margin = new Thickness(0, 0, 0, 9);
            if (flat) { card.Padding = new Thickness(12, 16, 10, 16); card.Margin = new Thickness(0, 0, 0, 12); card.CornerRadius = new CornerRadius(12); card.ToolTip = item.Title + "\n" + (item.Note ?? ""); card.SetResourceReference(Border.BackgroundProperty, "SelectedDay"); if (item.Important) { card.BorderThickness = new Thickness(3, 0, 0, 0); card.SetResourceReference(Border.BorderBrushProperty, "Accent"); } }
            if (!compact)
            {
                card.Background = Brushes.Transparent; card.CornerRadius = new CornerRadius(0);
                card.BorderThickness = new Thickness(0, 0, 0, 1); card.SetResourceReference(Border.BorderBrushProperty, "Line");
                card.Padding = new Thickness(4, 15, 4, 15); card.Margin = new Thickness(0);
            }
            if (compact) { card.SetResourceReference(Border.BackgroundProperty, "GlassCard"); card.SetResourceReference(Border.BorderBrushProperty, "GlassBorder"); }
            var menu = new ContextMenu();
            var editMenu = new MenuItem { Header = "编辑", Icon = MenuIcon("\uE70F") }; editMenu.Click += (s, e) => app.Edit(item, null); menu.Items.Add(editMenu);
            var importantMenu = new MenuItem { Header = item.Important ? "取消重要" : "标为重要", Icon = MenuIcon(item.Important ? "\uE735" : "\uE734") }; importantMenu.Click += (s, e) => app.ToggleImportant(item.Id); menu.Items.Add(importantMenu);
            if (item.SeriesId != null) { var stop = new MenuItem { Header = "停止后续重复", Icon = MenuIcon("\uE8EE") }; stop.Click += (s, e) => app.StopRepeating(item); menu.Items.Add(stop); }
            menu.Items.Add(new Separator());
            var deleteMenu = new MenuItem { Header = "删除（可撤销）", Tag = "Danger", Icon = MenuIcon("\uE74D") }; deleteMenu.Click += (s, e) => app.Delete(item.Id); menu.Items.Add(deleteMenu);
            if (flat) { star.Content = "···"; star.FontSize = 18; star.ToolTip = "更多操作"; AutomationProperties.SetName(star, "更多操作 " + item.Title); star.Click += (s, e) => { menu.PlacementTarget = star; menu.IsOpen = true; }; }
            card.ContextMenu = menu; return card;
        }
        public static TextBlock MenuIcon(string glyph) { return new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15, VerticalAlignment = VerticalAlignment.Center }; }
        public static void Empty(Panel panel, string title, string hint)
        {
            var box = new StackPanel { Margin = new Thickness(10, 26, 10, 26) };
            var mark = Text("✓", 30, "Accent", true); mark.HorizontalAlignment = HorizontalAlignment.Center; box.Children.Add(mark);
            var t = Text(title, 15, "Text", true); t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 12, 0, 6); box.Children.Add(t);
            var h = Text(hint, 12, "Muted"); h.TextAlignment = TextAlignment.Center; box.Children.Add(h); panel.Children.Add(box);
        }
    }

    public class CreditWindow : Window
    {
        public CreditWindow(AppController app, CreditRecord existing, DateTime? initialDate = null)
        {
            Title = existing == null ? "添加综测加分" : "修改综测加分"; Width = 480; Height = Math.Min(540, SystemParameters.WorkArea.Height - 64); MinWidth = 420; MinHeight = 430; ShowInTaskbar = false; Ui.Icon(this);
            SourceInitialized += (s, e) => NativeDesktop.DarkTitle(this, app.Settings.Theme == "dark");
            var root = new DockPanel { Margin = new Thickness(26) }; Content = root;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);
            var cancel = Ui.Button("取消", () => Close()); cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 10, 0); buttons.Children.Add(cancel);
            var fields = new StackPanel(); root.Children.Add(Ui.Scroll(fields)); fields.Children.Add(Ui.Text(Title, 24, "Text", true));
            var title = new TextBox { Text = existing == null ? "" : existing.Title, MaxLength = 200 };
            var date = new DatePicker { SelectedDate = existing == null ? initialDate ?? DateTime.Today : DateTime.ParseExact(existing.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture), FirstDayOfWeek = DayOfWeek.Monday };
            var points = new TextBox { Text = existing == null ? "" : existing.Points.ToString(CultureInfo.CurrentCulture), MaxLength = 32 };
            string[] labels = { "活动名称", "活动日期", "加分分数（支持小数）" }; Control[] inputs = { title, date, points };
            for (int i = 0; i < labels.Length; i++) { var label = Ui.Text(labels[i], 12, "Muted"); label.Margin = new Thickness(0, 16, 0, 6); fields.Children.Add(label); AutomationProperties.SetName(inputs[i], labels[i]); fields.Children.Add(inputs[i]); }
            if (existing != null && existing.SourceTaskId != null) { var source = Ui.Text("来自任务加分；后续修改或撤销来源任务会同步更新。", 11, "Muted"); source.Margin = new Thickness(0, 12, 0, 0); fields.Children.Add(source); }
            var error = Ui.Text("", 12, "Danger"); error.Margin = new Thickness(0, 12, 0, 0); fields.Children.Add(error);
            title.TextChanged += (o, e) => error.Text = ""; points.TextChanged += (o, e) => error.Text = ""; date.SelectedDateChanged += (o, e) => error.Text = "";
            var save = Ui.Button("保存加分", () =>
            {
                decimal value;
                if (!decimal.TryParse(points.Text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out value)) { error.Text = "请输入有效的加分分数，例如 0.5。"; points.Focus(); return; }
                var record = new CreditRecord { Id = existing == null ? Guid.NewGuid().ToString("N") : existing.Id, SourceTaskId = existing == null ? null : existing.SourceTaskId, Title = title.Text.Trim(), Date = date.SelectedDate.HasValue ? Dates.Key(date.SelectedDate.Value) : null, Points = value };
                try { record.Validate(); } catch (Exception ex) { error.Text = ex.Message; return; }
                if (app.SaveCredit(record, existing != null)) Close();
            }, "Primary"); save.IsDefault = true; buttons.Children.Add(save); Loaded += (o, e) => title.Focus();
        }
    }

    public class EditWindow : Window
    {
        public EditWindow(AppController app, TodoItem existing, DateTime? initialDate)
        {
            Title = existing == null ? "添加待办" : "编辑待办"; Width = 600; Height = Math.Min(860, SystemParameters.WorkArea.Height - 64); MinWidth = 500; MinHeight = 580;
            WindowStartupLocation = WindowStartupLocation.CenterScreen; ShowInTaskbar = false; Ui.Icon(this);
            SourceInitialized += (s, e) => NativeDesktop.DarkTitle(this, app.Settings.Theme == "dark");
            var root = new DockPanel { Margin = new Thickness(26) }; Content = root;
            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
            var cancel = Ui.Button("取消", () => Close()); cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 10, 0); bottom.Children.Add(cancel);
            var fields = new StackPanel(); root.Children.Add(Ui.Scroll(fields));
            fields.Children.Add(Ui.Text(Title, 25, "Text", true));
            var titleLabel = Ui.Text("标题", 12, "Muted"); titleLabel.Margin = new Thickness(0, 20, 0, 6); fields.Children.Add(titleLabel);
            var title = new TextBox { Text = existing == null ? "" : existing.Title, MaxLength = 200 }; AutomationProperties.SetName(title, "待办标题"); fields.Children.Add(title);
            var dateLabel = Ui.Text("日期", 12, "Muted"); dateLabel.Margin = new Thickness(0, 15, 0, 6); fields.Children.Add(dateLabel);
            var dateRow = new StackPanel { Orientation = Orientation.Horizontal };
            var picker = new DatePicker { Width = 200, FirstDayOfWeek = DayOfWeek.Monday, SelectedDateFormat = DatePickerFormat.Long };
            DateTime? date = existing == null ? initialDate : existing.Date == null ? (DateTime?)null : DateTime.ParseExact(existing.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            picker.SelectedDate = date; AutomationProperties.SetName(picker, "待办日期"); dateRow.Children.Add(picker);
            var noDate = new CheckBox { Content = "不设日期", IsChecked = !date.HasValue, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            picker.IsEnabled = date.HasValue;
            dateRow.Children.Add(noDate); fields.Children.Add(dateRow);
            var timeLabel = Ui.Text("时间（可选）", 12, "Muted"); timeLabel.Margin = new Thickness(0, 15, 0, 6); fields.Children.Add(timeLabel);
            var timeRow = new StackPanel { Orientation = Orientation.Horizontal };
            var hours = new ComboBox { Width = 76, Height = 36, ItemsSource = Enumerable.Range(0, 24).Select(v => v.ToString("D2")).ToArray() };
            var minutes = new ComboBox { Width = 76, Height = 36, ItemsSource = Enumerable.Range(0, 60).Select(v => v.ToString("D2")).ToArray() };
            AutomationProperties.SetName(hours, "待办小时"); AutomationProperties.SetName(minutes, "待办分钟");
            string initialTime = existing == null || existing.Time == null ? DateTime.Now.ToString("HH:mm") : existing.Time;
            hours.SelectedItem = initialTime.Substring(0, 2); minutes.SelectedItem = initialTime.Substring(3, 2);
            var clock = new StackPanel { Orientation = Orientation.Horizontal }; clock.Children.Add(hours);
            var colon = Ui.Text(":", 18, "Muted"); colon.Margin = new Thickness(9, 3, 9, 0); clock.Children.Add(colon); clock.Children.Add(minutes); timeRow.Children.Add(clock);
            var timed = new CheckBox { Content = "指定时间", IsChecked = existing != null && existing.Time != null, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), ToolTip = "需先选择日期；不勾选时仅保存日期" }; timeRow.Children.Add(timed); fields.Children.Add(timeRow);
            Action updateClock = () => { bool dated = noDate.IsChecked != true && picker.SelectedDate.HasValue; timed.IsEnabled = dated; if (!dated) timed.IsChecked = false; clock.IsEnabled = dated && timed.IsChecked == true; };
            noDate.Click += (s, e) => { picker.IsEnabled = noDate.IsChecked != true; if (picker.IsEnabled && !picker.SelectedDate.HasValue) picker.SelectedDate = DateTime.Today; updateClock(); };
            timed.Click += (s, e) => updateClock(); picker.SelectedDateChanged += (s, e) => updateClock(); updateClock();
            var reminder = new CheckBox { Content = "到点提醒", IsChecked = existing == null || existing.Reminder, Margin = new Thickness(0, 12, 0, 0), ToolTip = "右下角小通知，无声音；需要日期和时间，程序须保持运行" }; AutomationProperties.SetName(reminder, "到点提醒"); fields.Children.Add(reminder);
            Action updateReminder = () => reminder.IsEnabled = timed.IsChecked == true && noDate.IsChecked != true;
            timed.Checked += (s, e) => updateReminder(); timed.Unchecked += (s, e) => updateReminder(); updateReminder();
            var repeatLabel = Ui.Text("重复", 12, "Muted"); repeatLabel.Margin = new Thickness(0, 15, 0, 6); fields.Children.Add(repeatLabel);
            string[] repeatNames = { "不重复", "每天", "每周", "每月" }; string[] repeatKinds = { null, "daily", "weekly", "monthly" };
            var repeat = new ComboBox { ItemsSource = repeatNames, SelectedIndex = 0, Height = 36 }; AutomationProperties.SetName(repeat, "重复周期"); fields.Children.Add(repeat);
            if (existing != null && existing.SeriesId != null) { var rule = app.Store.State.Series.First(r => r.Id == existing.SeriesId); repeat.SelectedIndex = Array.IndexOf(repeatKinds, rule.Kind); repeat.IsEnabled = false; fields.Children.Add(Ui.Text("编辑只影响当次；右键任务可停止后续重复。", 11, "Muted")); }
            var important = new CheckBox { Content = "重要任务（星标置顶）", IsChecked = existing != null && existing.Important, Margin = new Thickness(0, 12, 0, 0) }; AutomationProperties.SetName(important, "重要任务"); fields.Children.Add(important);
            var credit = new CheckBox { Content = "综测活动（完成后自动记录加分）", IsChecked = existing != null && existing.CreditPoints > 0, Margin = new Thickness(0, 14, 0, 0) };
            AutomationProperties.SetName(credit, "综测活动"); fields.Children.Add(credit);
            var creditFields = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            creditFields.Children.Add(Ui.Text("综测分数（支持小数）", 12, "Muted"));
            var creditPoints = new TextBox { Text = existing != null && existing.CreditPoints > 0 ? existing.CreditPoints.ToString(CultureInfo.InvariantCulture) : "", MaxLength = 32, Margin = new Thickness(0, 6, 0, 0) };
            AutomationProperties.SetName(creditPoints, "任务综测分数"); creditFields.Children.Add(creditPoints);
            creditFields.Children.Add(Ui.Text("标记完成时记入；撤销完成会撤回。无日期任务使用完成当天。", 11, "Muted")); fields.Children.Add(creditFields);
            Action updateCredit = () => creditFields.Visibility = credit.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            credit.Checked += (s, e) => updateCredit(); credit.Unchecked += (s, e) => updateCredit(); updateCredit();
            var locationLabel = Ui.Text("地点（可选）", 12, "Muted"); locationLabel.Margin = new Thickness(0, 15, 0, 6); fields.Children.Add(locationLabel);
            var location = new TextBox { Text = existing == null ? "" : existing.Location ?? "", MaxLength = 200, ToolTip = "例如：会议室、实验室、线上" }; AutomationProperties.SetName(location, "待办地点"); fields.Children.Add(location);
            var noteLabel = Ui.Text("备注（可选）", 12, "Muted"); noteLabel.Margin = new Thickness(0, 15, 0, 6); fields.Children.Add(noteLabel);
            var note = new TextBox { Text = existing == null ? "" : existing.Note ?? "", MaxLength = 4000, Height = 80, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            AutomationProperties.SetName(note, "备注"); fields.Children.Add(note);
            var tagLabel = Ui.Text("标签（可选，用逗号分隔）", 12, "Muted"); tagLabel.Margin = new Thickness(0, 15, 0, 6); fields.Children.Add(tagLabel);
            var tags = new TextBox { Text = existing == null ? "" : String.Join("，", existing.Tags), MaxLength = 220, ToolTip = "例如：课程，论文，生活；最多 10 个，每个最多 20 字" }; AutomationProperties.SetName(tags, "待办标签"); fields.Children.Add(tags);
            var done = new CheckBox { Content = "已完成", IsChecked = existing != null && existing.Done, Margin = new Thickness(0, 14, 0, 0) }; fields.Children.Add(done);
            var error = Ui.Text("", 12, "Danger"); error.Margin = new Thickness(0, 8, 0, 0); fields.Children.Add(error);
            var heading = fields.Children[0];
            var repeatHint = fields.Children.OfType<TextBlock>().FirstOrDefault(t => t.Text.StartsWith("编辑只影响当次"));
            fields.Children.Clear(); fields.Children.Add(heading);
            var subtitle = Ui.Text("把安排写清楚，接下来的事交给拾序。", 12, "Muted"); subtitle.Margin = new Thickness(0, 6, 0, 0); fields.Children.Add(subtitle);
            fields.Children.Add(titleLabel); fields.Children.Add(title);
            Action<string, UIElement[]> section = (name, controls) =>
            {
                var label = Ui.Text(name, 14, "Text", true); label.Margin = new Thickness(0, 18, 0, 9); fields.Children.Add(label);
                var body = new StackPanel(); foreach (var control in controls) body.Children.Add(control); fields.Children.Add(Ui.Card(body, new Thickness(16)));
            };
            dateRow.Orientation = Orientation.Vertical; timeRow.Orientation = Orientation.Vertical;
            noDate.Margin = timed.Margin = new Thickness(0, 9, 0, 0); picker.Width = Double.NaN; picker.HorizontalAlignment = HorizontalAlignment.Stretch;
            dateLabel.Margin = timeLabel.Margin = new Thickness(0, 0, 0, 6);
            var dateColumn = new StackPanel { Margin = new Thickness(0, 0, 10, 0) }; dateColumn.Children.Add(dateLabel); dateColumn.Children.Add(dateRow);
            var timeColumn = new StackPanel { Margin = new Thickness(10, 0, 0, 0) }; timeColumn.Children.Add(timeLabel); timeColumn.Children.Add(timeRow);
            var scheduleGrid = new Grid(); scheduleGrid.ColumnDefinitions.Add(new ColumnDefinition()); scheduleGrid.ColumnDefinitions.Add(new ColumnDefinition());
            scheduleGrid.Children.Add(dateColumn); Grid.SetColumn(timeColumn, 1); scheduleGrid.Children.Add(timeColumn);
            var scheduleFields = new StackPanel(); scheduleFields.Children.Add(scheduleGrid); scheduleFields.Children.Add(repeatLabel); scheduleFields.Children.Add(repeat); if (repeatHint != null) scheduleFields.Children.Add(repeatHint);
            section("日程安排", new UIElement[] { scheduleFields });
            reminder.Margin = new Thickness(0, 0, 24, 0); important.Margin = new Thickness(0);
            var flags = new WrapPanel(); flags.Children.Add(reminder); flags.Children.Add(important);
            done.Margin = new Thickness(0, 14, 0, 0); section("任务属性", new UIElement[] { flags, credit, creditFields, done });
            locationLabel.Margin = new Thickness(0, 0, 0, 6);
            section("补充信息", new UIElement[] { locationLabel, location, tagLabel, tags, noteLabel, note });
            fields.Children.Add(error);
            var save = Ui.Button("保存待办", () =>
            {
                if (String.IsNullOrWhiteSpace(title.Text)) { error.Text = "请填写待办标题。"; title.Focus(); return; }
                if (noDate.IsChecked != true && !picker.SelectedDate.HasValue) { error.Text = "请选择日期，或勾选“不设日期”。"; return; }
                if (timed.IsChecked == true && (hours.SelectedItem == null || minutes.SelectedItem == null)) { error.Text = "请选择小时和分钟。"; return; }
                if (noDate.IsChecked == true && repeat.SelectedIndex > 0 && repeat.IsEnabled) { error.Text = "重复任务需要设置日期。"; return; }
                if (existing != null && existing.SeriesId != null && noDate.IsChecked == true) { error.Text = "重复任务需要日期；请先停止后续重复。"; return; }
                var item = existing == null ? new TodoItem { Id = Guid.NewGuid().ToString("N"), CreatedUtc = DateTime.UtcNow.ToString("o") } : existing.Copy();
                decimal points = 0;
                if (credit.IsChecked == true && (!Decimal.TryParse(creditPoints.Text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out points) || points <= 0 || points > 10000)) { error.Text = "请填写大于 0 且不超过 10000 的综测分数。"; creditPoints.Focus(); return; }
                item.CreditPoints = points;
                item.Title = title.Text.Trim(); item.Note = note.Text.Trim(); item.Done = done.IsChecked == true;
                item.Date = noDate.IsChecked == true ? null : Dates.Key(picker.SelectedDate.Value);
                item.Time = item.Date != null && timed.IsChecked == true ? hours.SelectedItem + ":" + minutes.SelectedItem : null;
                item.Location = String.IsNullOrWhiteSpace(location.Text) ? null : location.Text.Trim();
                item.Tags = TodoSearch.ParseTags(tags.Text);
                if (item.Tags.Count > 10 || item.Tags.Any(t => t.Length > 20)) { error.Text = "最多 10 个标签，每个最多 20 字。"; tags.Focus(); return; }
                item.Important = important.IsChecked == true; item.Reminder = item.Time != null && reminder.IsChecked == true;
                if (app.SaveTodo(item, existing, repeat.IsEnabled ? repeatKinds[repeat.SelectedIndex] : null)) Close();
            }, "Primary"); save.IsDefault = true; bottom.Children.Add(save);
            Loaded += (s, e) => { title.Focus(); title.SelectAll(); };
        }
    }

    public class ReminderWindow : Window
    {
        readonly System.Windows.Threading.DispatcherTimer dismiss;
        public ReminderWindow(AppController app, System.Collections.Generic.List<TodoItem> items, string destination = "今天", string caption = null)
        {
            Title = "拾序提醒"; Width = 360; SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None;
            AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Ui.Icon(this);
            var panel = new StackPanel();
            var header = new DockPanel(); var close = Ui.Button("×", () => Close(), "Quiet"); close.ToolTip = "关闭提醒"; close.Padding = new Thickness(6, 0, 6, 0); DockPanel.SetDock(close, Dock.Right); header.Children.Add(close);
            header.Children.Add(Ui.Text(caption ?? (items.Count == 1 ? "拾序 · 到点提醒" : "拾序 · " + items.Count + " 件待办到点"), 14, "Accent", true)); panel.Children.Add(header);
            foreach (var item in items.Take(3))
            {
                var title = Ui.Text((item.Important ? "★ " : "") + item.Title, 15, "Text", true); title.Margin = new Thickness(0, 12, 0, 4); title.MaxHeight = 44; panel.Children.Add(title);
                var details = Ui.Text(item.Time + (String.IsNullOrWhiteSpace(item.Location) ? "" : " · " + item.Location), 12, "Muted"); details.MaxHeight = 36; details.ToolTip = details.Text; panel.Children.Add(details);
            }
            var hint = Ui.Text(items.Count > 3 ? "还有 " + (items.Count - 3) + " 件，点击查看全部" : "点击查看 · 8 秒后收起", 11, "Muted"); hint.Margin = new Thickness(0, 14, 0, 0); panel.Children.Add(hint);
            var card = Ui.Card(panel, new Thickness(18)); card.Margin = new Thickness(4); Content = card;
            card.MouseLeftButtonUp += (s, e) => { app.ShowMain(); app.Main.SelectPage(destination); Close(); };
            dismiss = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            dismiss.Tick += (s, e) => Close();
            MouseEnter += (s, e) => dismiss.Stop(); MouseLeave += (s, e) => dismiss.Start();
            Loaded += (s, e) => { var area = SystemParameters.WorkArea; Left = area.Right - ActualWidth - 16; Top = area.Bottom - ActualHeight - 16; dismiss.Start(); };
            Closed += (s, e) => dismiss.Stop();
        }
    }

    public class SettingsWindow : Window
    {
        public SettingsWindow(AppController app)
        {
            Title = "拾序设置"; Width = 1060; Height = 800; MinWidth = 520; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen; ShowInTaskbar = false; Ui.Icon(this);
            SourceInitialized += (s, e) => NativeDesktop.DarkTitle(this, app.Settings.Theme == "dark");
            var root = new DockPanel { Margin = new Thickness(28) }; Content = root;
            var close = Ui.Button("完成", () => Close(), "Primary"); close.IsCancel = true; close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new Thickness(0, 16, 0, 0); DockPanel.SetDock(close, Dock.Bottom); root.Children.Add(close);
            var fields = new StackPanel(); root.Children.Add(Ui.Scroll(fields));
            fields.Children.Add(Ui.Text("设置", 32, "Text", true));
            var subtitle = Ui.Text("按自己的习惯，整理拾序。", 14, "Muted"); subtitle.Margin = new Thickness(0, 5, 0, 24); fields.Children.Add(subtitle);
            var columns = new Grid(); columns.ColumnDefinitions.Add(new ColumnDefinition()); columns.ColumnDefinitions.Add(new ColumnDefinition());
            fields.Children.Add(columns);
            var left = new StackPanel { Margin = new Thickness(0, 0, 8, 0) }; columns.Children.Add(left);
            var right = new StackPanel { Margin = new Thickness(8, 0, 0, 0) }; Grid.SetColumn(right, 1); columns.Children.Add(right);
            SizeChanged += (s, e) =>
            {
                bool narrow = ActualWidth < 820;
                if (narrow && columns.RowDefinitions.Count == 0) { columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); }
                Grid.SetColumn(right, narrow ? 0 : 1); Grid.SetRow(right, narrow ? 1 : 0);
                columns.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                left.Margin = new Thickness(0, 0, narrow ? 0 : 8, 0); right.Margin = new Thickness(narrow ? 0 : 8, 0, 0, 0);
            };
            var appearance = AddSection(left, "外观");
            appearance.Children.Add(Ui.Text("深蓝侧栏 · 清浅内容", 15, "Text", true));
            appearance.Children.Add(Ui.Text("使用当前拾序外观，可继续设置个人背景。", 12, "Muted"));
            var backgroundLabel = Ui.Text("自定义背景", 14, "Text", true); backgroundLabel.Margin = new Thickness(0, 18, 0, 8); appearance.Children.Add(backgroundLabel);
            var backgrounds = new WrapPanel(); appearance.Children.Add(backgrounds);
            var choose = Ui.Button("选择图片…", () =>
            {
                var picker = new OpenFileDialog { Title = "选择拾序背景", Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp|所有文件|*.*" };
                if (picker.ShowDialog(this) == true) app.ImportBackground(picker.FileName);
            }, "Primary"); choose.Margin = new Thickness(0, 0, 8, 8); backgrounds.Children.Add(choose);
            var reset = Ui.Button("恢复默认", () => app.ResetBackground()); reset.Margin = new Thickness(0, 0, 0, 8); backgrounds.Children.Add(reset);
            var shadeLabel = Ui.Text("背景遮罩", 13); shadeLabel.Margin = new Thickness(0, 10, 0, 8); appearance.Children.Add(shadeLabel);
            var shades = new WrapPanel(); appearance.Children.Add(shades);
            foreach (double value in new[] { 0.2, 0.4, 0.65, 0.8, 0.9 })
            {
                double opacity = value; var choice = Ui.Button((value * 100).ToString("0") + "%", () => app.SetBackgroundShade(opacity));
                choice.Margin = new Thickness(0, 0, 6, 6); shades.Children.Add(choice);
            }
            var desktop = AddSection(left, "桌面组件");
            var widget = new StackPanel { Orientation = Orientation.Horizontal };
            var toggle = Ui.Button(app.Settings.WidgetVisible ? "隐藏小组件" : "显示小组件", () => app.ToggleWidget());
            toggle.Click += (s, e) => toggle.Content = app.Settings.WidgetVisible ? "隐藏小组件" : "显示小组件"; toggle.Margin = new Thickness(0, 0, 10, 0); widget.Children.Add(toggle);
            widget.Children.Add(Ui.Button("找回小组件", () => app.ResetWidget())); desktop.Children.Add(widget);
            var info = Ui.Text("拖动小组件顶部可移动，拖动右下角可调整大小。普通软件窗口会盖住它。", 12, "Muted"); info.Margin = new Thickness(0, 10, 0, 0); desktop.Children.Add(info);

            var sync = AddSection(right, "账号与同步"); AddSyncLogin(sync, app);
            var data = AddSection(right, "数据与备份");
            var label = Ui.Text("待办数据位置", 15, "Text", true); label.Margin = new Thickness(0, 24, 0, 8); data.Children.Add(label);
            var path = new TextBox { Text = app.Store.DirectoryPath, IsReadOnly = true, TextWrapping = TextWrapping.Wrap }; data.Children.Add(path);
            var location = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var change = Ui.Button("更换位置…", () =>
            {
                using (var folder = new Forms.FolderBrowserDialog { Description = "选择空文件夹；当前待办会复制过去，原数据会保留。", ShowNewFolderButton = true })
                {
                    if (folder.ShowDialog() == Forms.DialogResult.OK && app.MoveData(folder.SelectedPath)) path.Text = app.Store.DirectoryPath;
                }
            }); change.Margin = new Thickness(0, 0, 10, 0); location.Children.Add(change);
            location.Children.Add(Ui.Button("打开文件夹", () => { try { Process.Start("explorer.exe", "\"" + app.Store.DirectoryPath + "\""); } catch (Exception ex) { app.Error("打开文件夹失败", ex); } })); data.Children.Add(location);
            var hint = Ui.Text("每次修改自动保存，并保留上一份备份。更换位置不会删除原目录的数据。", 12, "Muted"); hint.Margin = new Thickness(0, 10, 0, 0); data.Children.Add(hint);
            var backup = Ui.Text("备份与恢复", 15, "Text", true); backup.Margin = new Thickness(0, 24, 0, 10); data.Children.Add(backup);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            var export = Ui.Button("导出备份…", () =>
            {
                var picker = new SaveFileDialog { Filter = "待办备份 (*.json)|*.json", FileName = "待办备份-" + DateTime.Now.ToString("yyyyMMdd") + ".json", DefaultExt = ".json" };
                if (picker.ShowDialog(this) == true) try { app.Store.Export(picker.FileName); MessageBox.Show(this, "备份已导出。", "拾序"); } catch (Exception ex) { app.Error("导出失败", ex); }
            }); export.Margin = new Thickness(0, 0, 10, 0); actions.Children.Add(export);
            actions.Children.Add(Ui.Button("导入备份…", () =>
            {
                var picker = new OpenFileDialog { Filter = "待办备份 (*.json)|*.json", CheckFileExists = true };
                if (picker.ShowDialog(this) == true)
                {
                    try { DataStore.ReadState(picker.FileName); } catch (Exception ex) { app.Error("备份文件无效", ex); return; }
                    if (MessageBox.Show(this, "导入会替换当前待办，当前数据会保留为自动备份。\n\n确认导入？", "导入备份", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) app.Import(picker.FileName);
                }
            })); data.Children.Add(actions);

            var warning = Ui.Text("导入将替换当前数据，请先备份。", 12, "Muted"); warning.Margin = new Thickness(0, 12, 0, 0); data.Children.Add(warning);

        }

        static StackPanel AddSection(StackPanel parent, string title)
        {
            var content = new StackPanel();
            var heading = Ui.Text(title, 23, "Text", true); content.Children.Add(heading);
            var marker = new Border { Width = 32, Height = 2, Background = new SolidColorBrush(Color.FromRgb(224, 163, 28)), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 18) }; content.Children.Add(marker);
            var card = Ui.Card(content, new Thickness(20)); card.Margin = new Thickness(0, 0, 0, 16); parent.Children.Add(card); return content;
        }

        void AddSyncLogin(StackPanel fields, AppController app)
        {
            fields.Children.Add(Ui.Text("修改先保存在本机。点击同步待办，上传并拉取当前账号的待办。", 12, "Muted"));
            var syncButton = SyncPanel.Button(app, this); syncButton.HorizontalAlignment = HorizontalAlignment.Left;
            syncButton.Margin = new Thickness(0, 8, 0, 0); fields.Children.Add(syncButton);
            var syncStatus = Ui.Text(app.SyncStatus ?? "尚未同步", 12, "Muted"); fields.Children.Add(syncStatus);
            Action syncRefresh = () => syncStatus.Text = app.SyncStatus ?? "尚未同步";
            Loaded += (s, e) => app.SyncChanged += syncRefresh;
            Closed += (s, e) => app.SyncChanged -= syncRefresh;

            SyncLoginConfig config = null;
            string configError = null;
            if (File.Exists(app.SyncConfigPath))
            {
                try { config = SyncLoginConfig.Read(app.SyncConfigPath); }
                catch { configError = "同步配置无效，请重新导入。"; }
            }

            var status = Ui.Text("", 12, "Muted");
            status.Margin = new Thickness(0, 8, 0, 8);
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            fields.Children.Add(status);
            var configure = new Button();
            configure.HorizontalAlignment = HorizontalAlignment.Left;
            fields.Children.Add(configure);

            var form = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            fields.Children.Add(form);
            form.Children.Add(Ui.Text("邮箱"));
            var email = new TextBox { MaxLength = 254, Margin = new Thickness(0, 4, 0, 8) };
            AutomationProperties.SetName(email, "同步账号邮箱");
            form.Children.Add(email);
            form.Children.Add(Ui.Text("密码"));
            var password = new PasswordBox { MaxLength = 1024, Padding = new Thickness(11, 9, 11, 9), Margin = new Thickness(0, 4, 0, 8) };
            password.SetResourceReference(Control.BackgroundProperty, "Panel");
            password.SetResourceReference(Control.ForegroundProperty, "Text");
            password.SetResourceReference(Control.BorderBrushProperty, "Line");
            AutomationProperties.SetName(password, "同步账号密码");
            form.Children.Add(password);
            var remember = new CheckBox { Content = "记住我", Margin = new Thickness(0, 2, 0, 8) };
            AutomationProperties.SetName(remember, "记住我"); form.Children.Add(remember);
            var login = new Button { Content = "登录" };
            login.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            login.HorizontalAlignment = HorizontalAlignment.Left;
            form.Children.Add(login);
            var logout = new Button { Content = "退出登录" };
            logout.Margin = new Thickness(0, 8, 0, 0);
            logout.HorizontalAlignment = HorizontalAlignment.Left;
            fields.Children.Add(logout);

            Action refresh = () =>
            {
                string host = config == null ? null : config.TokenUrl().Host;
                var session = app.SyncSession;
                if (session != null && host != session.ProjectHost)
                    app.SyncSession = session = null;
                form.Visibility = host != null && session == null ? Visibility.Visible : Visibility.Collapsed;
                logout.Visibility = session == null ? Visibility.Collapsed : Visibility.Visible;
                configure.Content = host == null ? "导入同步配置…" : "更换同步配置…";
                AutomationProperties.SetName(configure, (string)configure.Content);
                status.Text = session != null ? "已登录 " + session.Email + "（有效至 " + session.ExpiresUtc.ToLocalTime().ToString("HH:mm") + "）" :
                    host != null ? "登录项目 " + host : configError ?? "本地模式 · 未配置云端";
            };

            configure.Click += (s, e) =>
            {
                var picker = new OpenFileDialog { Filter = "同步配置 (*.json)|*.json", CheckFileExists = true };
                if (picker.ShowDialog(this) != true) return;
                try
                {
                    var next = SyncLoginConfig.Read(picker.FileName);
                    app.ForgetSyncLogin();
                    JsonFile.Write(app.SyncConfigPath, next);
                    config = next;
                    app.SyncSession = null;
                    email.Clear();
                    password.Clear();
                    refresh();
                }
                catch { status.Text = "导入失败。请检查 JSON 格式、项目地址、公开密钥及设置目录权限。"; }
            };
            logout.Click += (s, e) =>
            {
                try { app.ForgetSyncLogin(); password.Clear(); remember.IsChecked = false; refresh(); }
                catch { status.Text = "清除登录记录失败，请检查设置目录权限后重试。"; }
            };
            CancellationTokenSource pending = null;
            Closed += (s, e) => { if (pending != null) pending.Cancel(); };
            login.Click += async (s, e) =>
            {
                if (pending != null || config == null) return;
                string address = email.Text.Trim(), secret = password.Password;
                if (!address.Contains("@") || String.IsNullOrEmpty(secret))
                {
                    status.Text = "请输入邮箱和密码。";
                    return;
                }
                var selected = config;
                pending = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var attempt = pending;
                configure.IsEnabled = form.IsEnabled = false;
                password.Clear();
                status.Text = "正在登录 " + selected.TokenUrl().Host + "…";
                try
                {
                    var session = await Task.Run(() => selected.SignIn(address, secret, attempt.Token));
                    attempt.Token.ThrowIfCancellationRequested();
                    app.AcceptSyncLogin(session, remember.IsChecked == true);
                    refresh();
                }
                catch (OperationCanceledException) { status.Text = "登录超时，请检查网络后重试。"; }
                catch (InvalidOperationException ex) { status.Text = ex.Message; }
                catch { status.Text = "登录失败，服务响应无效。"; }
                finally
                {
                    pending = null;
                    attempt.Dispose();
                    configure.IsEnabled = form.IsEnabled = true;
                }
            };
            refresh();
        }
    }
}
