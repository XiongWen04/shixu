using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace DeskTodo
{
    public class CreditPanel : ScrollViewer
    {
        readonly AppController app;
        readonly StackPanel root = new StackPanel();
        DateTime month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        public DateTime SelectedDate { get; private set; }
        public bool ShowingAllRecords { get; private set; }
        bool compact;
        public CreditPanel(AppController controller)
        {
            app = controller; SelectedDate = DateTime.Today; Content = root; VerticalScrollBarVisibility = ScrollBarVisibility.Auto; HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            SizeChanged += (s, e) => { bool value = ActualWidth < 830; if (value != compact) { compact = value; Refresh(); } };
        }
        public static string Format(decimal points) { return points.ToString("0.############################", CultureInfo.CurrentCulture); }
        static Border Card(UIElement content) { var card = Ui.Card(content, new Thickness(22)); card.Margin = new Thickness(0, 0, 0, 16); return card; }
        static StackPanel Heading(string text)
        {
            var panel = new StackPanel(); panel.Children.Add(Ui.Text(text, 22, "Text", true));
            panel.Children.Add(new Border { Width = 34, Height = 2, Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(211, 156, 42)), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 6) }); return panel;
        }
        static TextBlock Hint(string text) { return Ui.Text(text, 11, "Muted"); }
        static Viewbox Number(string text, double size, double height, string color = "Accent")
        {
            var label = Ui.Text(text, size, color, true); label.FontFamily = new FontFamily("Segoe UI"); label.ToolTip = text;
            return new Viewbox { Child = label, Height = height, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
        }
        Grid Columns(UIElement left, UIElement right, double ratio = 1)
        {
            var grid = new Grid();
            if (compact) { grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(right, 1); }
            else { grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ratio, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(right, 1); ((FrameworkElement)left).Margin = new Thickness(0, 0, 16, 16); }
            grid.Children.Add(left); grid.Children.Add(right); return grid;
        }
        void ChangeMonth(DateTime date)
        {
            month = new DateTime(date.Year, date.Month, 1); SelectedDate = month.Year == DateTime.Today.Year && month.Month == DateTime.Today.Month ? DateTime.Today : month; Refresh();
        }
        public void ToggleRecords() { ShowingAllRecords = !ShowingAllRecords; app.Refresh(); ScrollToTop(); }
        void RenderAllRecords()
        {
            var records = app.Store.State.Credits.AsEnumerable().Reverse().OrderByDescending(c => c.Date).ToList();
            var panel = new StackPanel(); panel.Children.Add(Ui.Text("全部加分记录", 18, "Text", true)); panel.Children.Add(Hint(records.Count + " 项活动 · 合计 " + Format(records.Sum(c => c.Points)) + " 分 · 按活动日期倒序"));
            if (records.Count == 0) Ui.Empty(panel, "还没有综测加分记录", "点击“添加加分”，记录参加过的活动");
            var titles = new Grid { Margin = new Thickness(0, 18, 0, 6) }; titles.ColumnDefinitions.Add(new ColumnDefinition()); foreach (double width in new[] { 105d, 125d, 95d, 126d }) titles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            string[] labels = { "活动名称", "活动日期", "加分来源", "加分", "操作" }; for (int n = 0; n < labels.Length; n++) { var text = Hint(labels[n]); Grid.SetColumn(text, n); titles.Children.Add(text); } panel.Children.Add(titles);
            var taskIds = new HashSet<string>(app.Store.State.Items.Select(i => i.Id));
            foreach (var record in records)
            {
                var row = new Grid { Margin = new Thickness(0, 12, 0, 12) }; foreach (var column in titles.ColumnDefinitions) row.ColumnDefinitions.Add(new ColumnDefinition { Width = column.Width }); AutomationProperties.SetName(row, "综测记录 " + record.Id);
                var title = Ui.Text(record.Title, 18, "Text", true); title.Margin = new Thickness(0, 0, 12, 0); title.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(title);
                var date = Hint(record.Date); date.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(date, 1); row.Children.Add(date);
                var source = Hint(record.SourceTaskId == null ? "手动添加" : taskIds.Contains(record.SourceTaskId) ? "任务完成自动加分" : "任务历史加分"); source.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(source, 2); row.Children.Add(source);
                var points = Number("+" + Format(record.Points), 18, 28); points.Margin = new Thickness(0, 0, 8, 0); Grid.SetColumn(points, 3); row.Children.Add(points);
                var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; actions.Children.Add(Ui.Button("修改", () => app.EditCredit(record), "Quiet")); actions.Children.Add(Ui.Button("删除", () => app.DeleteCredit(record), "Quiet")); Grid.SetColumn(actions, 4); row.Children.Add(actions);
                var line = new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1) }; line.SetResourceReference(Border.BorderBrushProperty, "Line"); panel.Children.Add(line);
            }
            root.Children.Add(Card(panel));
        }
        public void Refresh()
        {
            root.Children.Clear(); var summary = CreditSummary.Create(app.Store.State.Credits, month);
            var overview = new UniformGrid { Columns = compact ? 1 : 3 };
            string[] labels = { "本月加分", "独立记录", "任务关联" };
            decimal[] totals = { summary.MonthTotal, summary.Records.Where(c => c.SourceTaskId == null).Sum(c => c.Points), summary.Records.Where(c => c.SourceTaskId != null).Sum(c => c.Points) };
            for (int n = 0; n < labels.Length; n++)
            {
                var item = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8) };
                var title = Ui.Text(labels[n], 18, "Text", true); title.VerticalAlignment = VerticalAlignment.Center; title.Margin = new Thickness(0, 0, 24, 0); item.Children.Add(title); item.Children.Add(Number(Format(totals[n]), 30, 42, n == 0 ? "Accent" : "Text")); overview.Children.Add(item);
            }
            var summaryCard = Card(overview); summaryCard.Padding = new Thickness(12, 6, 12, 6); summaryCard.ToolTip = "累计综测加分 " + Format(summary.Total) + " 分 · " + summary.Count + " 项活动"; root.Children.Add(summaryCard);
            if (ShowingAllRecords) { RenderAllRecords(); return; }
            var calendar = new StackPanel(); var top = new DockPanel(); var controls = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(controls, Dock.Right); top.Children.Add(controls);
            var previous = Ui.Button("‹", () => ChangeMonth(month.AddMonths(-1)), "Quiet"); previous.IsEnabled = month.Year > 1 || month.Month > 1; previous.ToolTip = "上个月"; AutomationProperties.SetName(previous, "综测上个月"); controls.Children.Add(previous);
            controls.Children.Add(Ui.Button("本月", () => ChangeMonth(DateTime.Today), "Quiet")); var next = Ui.Button("›", () => ChangeMonth(month.AddMonths(1)), "Quiet"); next.IsEnabled = month.Year < 9999 || month.Month < 12; next.ToolTip = "下个月"; AutomationProperties.SetName(next, "综测下个月"); controls.Children.Add(next);
            top.Children.Add(Heading(month.ToString("yyyy年M月"))); calendar.Children.Add(top);
            if (app.Store.State.Credits.Count == 0) { var empty = Hint("还没有综测加分记录"); empty.Margin = new Thickness(0, 12, 0, 0); calendar.Children.Add(empty); }
            var weekdays = new UniformGrid { Columns = 7, Margin = new Thickness(0, 16, 0, 6) }; foreach (string weekday in new[] { "一", "二", "三", "四", "五", "六", "日" }) { var text = Hint(weekday); text.TextAlignment = TextAlignment.Center; weekdays.Children.Add(text); } calendar.Children.Add(weekdays);
            int offset = ((int)month.DayOfWeek + 6) % 7, count = DateTime.DaysInMonth(month.Year, month.Month), cells = ((offset + count + 6) / 7) * 7;
            var days = new UniformGrid { Columns = 7, Rows = cells / 7 }; AutomationProperties.SetName(days, "综测活动月历");
            for (int n = 0; n < cells; n++)
            {
                int day = n - offset + 1; if (day < 1 || day > count) { days.Children.Add(new Border()); continue; }
                DateTime date = month.AddDays(day - 1); decimal points = summary.ByDay[Dates.Key(date)]; bool selected = date == SelectedDate; var content = new StackPanel(); var label = Ui.Text(day.ToString(), 16, selected ? "Accent" : "Text", selected || date == DateTime.Today); label.TextAlignment = TextAlignment.Center; content.Children.Add(label);
                var value = Number(points == 0 ? "" : "+" + Format(points), 12, 18, points > 0 ? "Accent" : "Muted"); value.HorizontalAlignment = HorizontalAlignment.Stretch; value.Margin = new Thickness(0, 5, 0, 0); content.Children.Add(value);
                var button = Ui.Button("", () => { SelectedDate = date; Refresh(); }, "Quiet"); button.Content = content; button.Height = 57; button.MinWidth = 0; button.Padding = new Thickness(2, 6, 2, 6); button.Margin = new Thickness(2); button.HorizontalContentAlignment = HorizontalAlignment.Stretch; button.BorderThickness = new Thickness(selected ? 1 : 0); button.SetResourceReference(Button.BorderBrushProperty, selected ? "Accent" : "Line"); button.SetResourceReference(Button.BackgroundProperty, selected ? "Soft" : "MainCanvas"); button.ToolTip = Dates.Key(date) + " · " + Format(points) + " 分"; AutomationProperties.SetName(button, "综测日期 " + Dates.Key(date)); days.Children.Add(button);
            }
            calendar.Children.Add(days); var hint = Hint("格内显示当日加分 · 点击日期查看全部活动"); hint.Margin = new Thickness(0, 12, 0, 0); calendar.Children.Add(hint);
            var detail = new StackPanel(); detail.Children.Add(Heading(SelectedDate.ToString("M月d日 dddd"))); var records = summary.Records.Where(c => c.Date == Dates.Key(SelectedDate)).Reverse().ToList(); var subtotal = Ui.Text("合计  +" + Format(records.Sum(c => c.Points)), 24, "Accent", true); subtotal.Margin = new Thickness(0, 8, 0, 6); detail.Children.Add(subtotal);
            if (records.Count == 0) Ui.Empty(detail, "这一天还没有加分记录", "点击“添加加分”，记下这一天的活动");
            foreach (var record in records)
            {
                var row = new StackPanel { Margin = new Thickness(0, 17, 0, 17) }; var heading = new Grid(); heading.ColumnDefinitions.Add(new ColumnDefinition()); heading.ColumnDefinitions.Add(new ColumnDefinition());
                var title = Ui.Text(record.Title, 18, "Text", true); title.Margin = new Thickness(0, 0, 10, 0); heading.Children.Add(title); var points = Number("+" + Format(record.Points), 22, 31); points.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(points, 1); heading.Children.Add(points); row.Children.Add(heading);
                bool linked = record.SourceTaskId != null, live = linked && app.Store.State.Items.Any(i => i.Id == record.SourceTaskId); row.Children.Add(Hint(linked ? live ? "任务关联 · 完成关联待办后计入" : "任务历史加分" : "独立记录"));
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) }; buttons.Children.Add(Ui.Button("修改", () => app.EditCredit(record), "Quiet")); buttons.Children.Add(Ui.Button("删除", () => app.DeleteCredit(record), "Quiet")); row.Children.Add(buttons); var line = new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1) }; line.SetResourceReference(Border.BorderBrushProperty, "Line"); detail.Children.Add(line);
            }
            var left = new StackPanel(); left.Children.Add(Card(calendar));
            var recent = new StackPanel(); recent.Children.Add(Heading("最近记录"));
            var table = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) }); table.ColumnDefinitions.Add(new ColumnDefinition()); table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) }); table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(65) });
            string[] headers = { "日期", "事项", "来源", "分值" };
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int n = 0; n < headers.Length; n++) { var label = Ui.Text(headers[n], 12, "Muted"); label.Margin = new Thickness(4, 6, 4, 8); Grid.SetColumn(label, n); table.Children.Add(label); }
            int recentRow = 1;
            foreach (var record in app.Store.State.Credits.AsEnumerable().Reverse().OrderByDescending(c => c.Date).Take(3))
            {
                table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                string[] fields = { record.Date, record.Title, record.SourceTaskId == null ? "独立记录" : "任务关联", "+" + Format(record.Points) };
                for (int n = 0; n < fields.Length; n++) { var label = Ui.Text(fields[n], 12, n == 3 ? "Accent" : "Text"); label.Margin = new Thickness(4, 8, 4, 8); label.ToolTip = fields[n]; Grid.SetRow(label, recentRow); Grid.SetColumn(label, n); table.Children.Add(label); }
                recentRow++;
            }
            recent.Children.Add(table); left.Children.Add(Card(recent));
            var right = new StackPanel(); var detailCard = Card(detail); detailCard.MinHeight = compact ? 0 : 465; right.Children.Add(detailCard); right.Children.Add(Hint("任务关联加分随待办完成状态调整。累计 " + Format(summary.Total) + " 分"));
            root.Children.Add(Columns(left, right, 1.55));
            var chartPanel = new StackPanel(); chartPanel.Children.Add(Ui.Text("每月加分", 15, "Text", true)); chartPanel.Children.Add(Hint("近 " + summary.ByMonth.Count + " 个月 · 点击柱形切换月份"));
            var chart = new Grid { Margin = new Thickness(0, 18, 0, 0) }; AutomationProperties.SetName(chart, "每月综测加分图"); chart.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) }); var axis = new Grid { Height = 168 }; var maximum = summary.ByMonth.Values.Max(); if (maximum == 0) maximum = 1;
            foreach (double fraction in new[] { 0d, .5d, 1d }) { var label = Number(Format(maximum * (decimal)fraction), 11, 17, "Muted"); label.VerticalAlignment = VerticalAlignment.Top; label.Margin = new Thickness(0, (1 - fraction) * 136 + 10, 2, 0); axis.Children.Add(label); } chart.Children.Add(axis);
            int column = 1;
            foreach (var pair in summary.ByMonth.OrderBy(p => p.Key))
            {
                string key = pair.Key; chart.ColumnDefinitions.Add(new ColumnDefinition()); var body = new StackPanel { Margin = new Thickness(7, 0, 7, 0) }; var value = Number(Format(pair.Value), 11, 18, "Muted"); value.HorizontalAlignment = HorizontalAlignment.Center;
                var plot = new Grid { Height = 154 }; var bar = new Border { Height = (double)(pair.Value / maximum) * 136, Width = 29, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(4, 4, 0, 0), Opacity = key == month.ToString("yyyy-MM", CultureInfo.InvariantCulture) ? 1 : .45 }; bar.SetResourceReference(Border.BackgroundProperty, "Accent"); plot.Children.Add(bar); value.VerticalAlignment = VerticalAlignment.Top; value.Margin = new Thickness(0, 136 - bar.Height, 0, 0); plot.Children.Add(value); body.Children.Add(plot); var monthLabel = Hint(DateTime.ParseExact(key, "yyyy-MM", CultureInfo.InvariantCulture).ToString("M月")); monthLabel.Margin = new Thickness(0, 8, 0, 0); monthLabel.TextAlignment = TextAlignment.Center; body.Children.Add(monthLabel);
                var button = Ui.Button("", () => ChangeMonth(DateTime.ParseExact(key, "yyyy-MM", CultureInfo.InvariantCulture)), "Quiet"); button.Content = body; button.Padding = new Thickness(0); button.BorderThickness = new Thickness(0); button.Background = Brushes.Transparent; button.ToolTip = key + " · " + Format(pair.Value) + " 分"; AutomationProperties.SetName(button, "综测月份 " + key + "，" + Format(pair.Value) + "分"); Grid.SetColumn(button, column++); chart.Children.Add(button);
            }
            var gridlines = new Grid { Height = 136, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(38, 18, 0, 0), IsHitTestVisible = false }; Grid.SetColumnSpan(gridlines, summary.ByMonth.Count + 1);
            foreach (double fraction in new[] { 0d, .5d, 1d }) { var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, (1 - fraction) * 135, 0, 0) }; line.SetResourceReference(Border.BackgroundProperty, "Line"); gridlines.Children.Add(line); } chart.Children.Insert(0, gridlines);
            chartPanel.Children.Add(chart); root.Children.Add(Card(chartPanel));
        }
    }
}
