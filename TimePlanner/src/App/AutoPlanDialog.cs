using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using TimePlanner.Core;

namespace TimePlanner.App
{
    static class PlanningInputs
    {
        public static TextBox Box(string text, double width, string hint)
        {
            TextBox box = new TextBox {
                Text = text, Width = width, Height = 34, FontFamily = Theme.Font, FontSize = 13,
                Background = Theme.B(Theme.PanelSoft), Foreground = Theme.B(Theme.Text),
                CaretBrush = Theme.B(Theme.Accent), BorderBrush = Theme.B(Theme.BorderHi),
                BorderThickness = new Thickness(1), Padding = new Thickness(9, 6, 9, 5),
                VerticalContentAlignment = VerticalAlignment.Center, ToolTip = hint
            };
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            FrameworkElementFactory host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            border.AppendChild(host);
            box.Template = new ControlTemplate(typeof(TextBox)) { VisualTree = border };
            box.GotKeyboardFocus += delegate { box.BorderBrush = Theme.B(Theme.Accent); };
            box.LostKeyboardFocus += delegate { box.BorderBrush = Theme.B(Theme.BorderHi); };
            return box;
        }

        public static StackPanel Duration(TextBox box)
        {
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(box);
            TextBlock unit = Ui.Txt("分钟", 12, Theme.B(Theme.TextMuted), false);
            unit.Margin = new Thickness(6, 0, 6, 0);
            unit.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(unit);
            Border choose = Ui.Chip("选择 ▾", false, delegate
            {
                ContextMenu menu = MenuSkin.Create();
                foreach (int preset in new[] { 5, 10, 15, 25, 30, 45, 60, 90, 120, 180, 240 })
                {
                    int minutes = preset;
                    MenuSkin.Add(menu, "check", minutes + " 分钟", delegate { box.Text = minutes.ToString(); }, box.Text == minutes.ToString(), false);
                }
                menu.PlacementTarget = box;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.IsOpen = true;
            }, Theme.Accent);
            row.Children.Add(choose);
            return row;
        }

        public static CheckBox Check(string text, bool value)
        {
            CheckBox check = new CheckBox {
                Content = text, IsChecked = value, Foreground = Theme.B(Theme.TextMuted),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0)
            };
            FrameworkElementFactory layout = new FrameworkElementFactory(typeof(DockPanel));
            FrameworkElementFactory box = new FrameworkElementFactory(typeof(Border), "CheckBorder");
            box.SetValue(Border.WidthProperty, 15.0);
            box.SetValue(Border.HeightProperty, 15.0);
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            box.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            box.SetValue(Border.BorderBrushProperty, Theme.B(Theme.BorderHi));
            box.SetValue(Border.BackgroundProperty, Theme.B(Theme.PanelSoft));
            FrameworkElementFactory mark = new FrameworkElementFactory(typeof(TextBlock), "CheckMark");
            mark.SetValue(TextBlock.TextProperty, "✓");
            mark.SetValue(TextBlock.FontSizeProperty, 11.0);
            mark.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            mark.SetValue(TextBlock.ForegroundProperty, Theme.B(Theme.OnAccent));
            mark.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            mark.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            mark.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            box.AppendChild(mark);
            FrameworkElementFactory label = new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(FrameworkElement.MarginProperty, new Thickness(7, 0, 0, 0));
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            layout.AppendChild(box);
            layout.AppendChild(label);
            ControlTemplate template = new ControlTemplate(typeof(CheckBox)) { VisualTree = layout };
            Trigger checkedTrigger = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            checkedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.B(Theme.Accent), "CheckBorder"));
            checkedTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.B(Theme.Accent), "CheckBorder"));
            checkedTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "CheckMark"));
            template.Triggers.Add(checkedTrigger);
            check.Template = template;
            return check;
        }

        public static int Time(string text)
        {
            return AutoPlanner.ParseTime(text);
        }

        public static string Clock(int minutes)
        {
            return string.Format("{0:00}:{1:00}", minutes / 60, minutes % 60);
        }

        public static void FormatTime(TextBox box)
        {
            try { box.Text = Clock(Time(box.Text)); }
            catch (ArgumentException) { }
        }
    }

    sealed class AutoPlanDialog : Window
    {
        readonly List<TaskItem> tasks;
        readonly DateTime day;
        readonly StackPanel periodRows = new StackPanel();
        readonly StackPanel resultRows = new StackPanel();
        readonly List<StackPanel> periods = new List<StackPanel>();
        readonly Dictionary<string, TextBox> minutesBoxes = new Dictionary<string, TextBox>();
        readonly Dictionary<string, CheckBox> splitBoxes = new Dictionary<string, CheckBox>();
        readonly Dictionary<string, CheckBox> todayBoxes = new Dictionary<string, CheckBox>();
        readonly Dictionary<string, PlanningInfo> taskInfo = new Dictionary<string, PlanningInfo>();
        readonly TextBlock status;
        TextBlock selectionLabel;
        List<PlannedBlock> preview;
        public List<string> DeferredTaskIds = new List<string>();

        public AutoPlanDialog(IEnumerable<TaskItem> source, DateTime day)
        {
            tasks = source.Where(delegate(TaskItem task) { return !task.Done && task.Day == day.Date; })
                .Select(delegate(TaskItem task) { return task.Clone(); }).ToList();
            this.day = day.Date;
            Title = "智能安排时间";
            Width = 780;
            Height = 810;
            MinWidth = 720;
            MinHeight = 500;
            MaxHeight = SystemParameters.WorkArea.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Theme.B(Theme.Bg);
            Foreground = Theme.B(Theme.Text);
            FontFamily = Theme.Font;

            DockPanel layout = new DockPanel { Margin = new Thickness(24) };
            StackPanel footer = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            status = Ui.Txt("", 12, Theme.B(Theme.TextMuted), false);
            status.TextWrapping = TextWrapping.Wrap;
            status.Margin = new Thickness(0, 0, 0, 10);
            footer.Children.Add(status);
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(Ui.TextButton("取消", delegate { Close(); }, false));
            Border generate = Ui.TextButton("预览安排", delegate { Generate(true); }, false);
            generate.Margin = new Thickness(8, 0, 8, 0);
            buttons.Children.Add(generate);
            buttons.Children.Add(Ui.TextButton("确认保存", delegate
            {
                if (!Generate(true)) return;
                try
                {
                    AutoPlanner.Apply(preview, ReadSettings(), ReadPeriods());
                    DeferredTaskIds = tasks.Where(delegate(TaskItem task) { return todayBoxes[task.Id].IsChecked != true; })
                        .Select(delegate(TaskItem task) { return task.Id; }).ToList();
                    AutoPlanner.MoveScheduleDate(DeferredTaskIds, day, day.AddDays(1));
                    DialogResult = true;
                }
                catch (Exception ex) { Error(ex.Message); }
            }, true));
            footer.Children.Add(buttons);
            DockPanel.SetDock(footer, Dock.Bottom);
            layout.Children.Add(footer);

            StackPanel body = new StackPanel();
            body.Children.Add(Ui.Txt(Fmt.DateCN(day) + " · 智能排时间", 23, Theme.B(Theme.Text), true));
            TextBlock intro = Ui.Txt("先设置空闲时段，再为每项任务选择耗时；空档自动留给午休、吃饭或课程。", 12, Theme.B(Theme.TextMuted), false);
            intro.TextWrapping = TextWrapping.Wrap;
            intro.Margin = new Thickness(0, 8, 0, 22);
            body.Children.Add(intro);
            body.Children.Add(Heading("1  可安排时段", "默认 12:00～14:00 午休；可修改、删除或添加任意时段。"));
            body.Children.Add(periodRows);
            foreach (PlanningPeriod period in AutoPlanner.Periods()) AddPeriod(period.From, period.Until);
            Border add = Ui.TextButton("＋ 添加时段", delegate
            {
                int from = 19 * 60;
                if (periods.Count > 0)
                {
                    try { from = Math.Min(1380, PlanningInputs.Time(((TextBox)periods[periods.Count - 1].Children[2]).Text) + 60); }
                    catch (ArgumentException) { }
                }
                AddPeriod(from, Math.Min(from + 120, 1440));
                Invalidate();
            }, false);
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Margin = new Thickness(0, 2, 0, 20);
            body.Children.Add(add);
            body.Children.Add(Heading("2  今日安排与预计耗时", "勾选“今日做完”的任务参与排期；未勾选的确认后顺延到明天。未设置耗时需逐项选择；“可分段”允许跨午休安排。"));
            Border toggleAll = Ui.TextButton("全选", delegate
            {
                bool select = selectionLabel.Text == "全选";
                foreach (CheckBox check in todayBoxes.Values) check.IsChecked = select;
                UpdateSelectionLabel();
                Invalidate();
            }, false);
            selectionLabel = Ui.Txt("全选", 13, Theme.B(Theme.Text), false);
            toggleAll.Child = selectionLabel;
            toggleAll.HorizontalAlignment = HorizontalAlignment.Left;
            toggleAll.Margin = new Thickness(0, 0, 0, 12);
            body.Children.Add(toggleAll);

            foreach (TaskItem task in tasks)
            {
                PlanningInfo info = AutoPlanner.Get(task.Id);
                taskInfo.Add(task.Id, info);
                Border card = Ui.Round(10, Theme.B(Theme.Panel), Theme.B(Theme.Border), 1);
                card.Padding = new Thickness(14);
                card.Margin = new Thickness(0, 0, 0, 9);
                StackPanel content = new StackPanel();
                TextBlock title = Ui.Txt(task.Title, 14, Theme.B(Theme.Text), true);
                title.TextWrapping = TextWrapping.Wrap;
                content.Children.Add(title);
                StackPanel fields = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
                CheckBox today = PlanningInputs.Check("今日做完", true);
                today.Margin = new Thickness(0, 0, 12, 0);
                todayBoxes.Add(task.Id, today);
                today.Click += delegate { UpdateSelectionLabel(); Invalidate(); };
                fields.Children.Add(today);
                TextBox minutes = PlanningInputs.Box(info.Minutes == 0 ? "" : info.Minutes.ToString(), 72, "预计耗时，可选择或输入 5～1440 分钟");
                minutesBoxes.Add(task.Id, minutes);
                fields.Children.Add(PlanningInputs.Duration(minutes));
                CheckBox split = PlanningInputs.Check("可分段", info.Splittable);
                splitBoxes.Add(task.Id, split);
                fields.Children.Add(split);
                if (info.Locked)
                {
                    TextBlock locked = Ui.Txt(info.Start.HasValue ? "锁定 " + info.Start.Value.ToString("HH:mm") : "锁定时间未设置", 12, Theme.B(Theme.Warning), false);
                    locked.Margin = new Thickness(12, 0, 0, 0);
                    locked.VerticalAlignment = VerticalAlignment.Center;
                    fields.Children.Add(locked);
                }
                minutes.TextChanged += delegate { Invalidate(); };
                split.Click += delegate { Invalidate(); };
                content.Children.Add(fields);
                card.Child = content;
                body.Children.Add(card);
            }
            body.Children.Add(Heading("3  时间安排预览", "按连续用时与累计用时留出休息；已有空档可抵扣休息。可分段任务会在合适位置拆开，锁定任务保持原时刻。时间不足会单独列出。"));
            body.Children.Add(resultRows);
            layout.Children.Add(Ui.Scroll(body));
            Content = layout;
            KeyDown += delegate(object sender, KeyEventArgs args) { if (args.Key == Key.Escape) Close(); };
            Generate(false);
        }

        static StackPanel Heading(string title, string hint)
        {
            StackPanel panel = new StackPanel { Margin = new Thickness(0, 8, 0, 12) };
            panel.Children.Add(Ui.Txt(title, 15, Theme.B(Theme.Text), true));
            TextBlock note = Ui.Txt(hint, 12, Theme.B(Theme.TextMuted), false);
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(0, 6, 0, 0);
            panel.Children.Add(note);
            return panel;
        }

        void UpdateSelectionLabel()
        {
            selectionLabel.Text = todayBoxes.Count > 0 && todayBoxes.Values.All(
                delegate(CheckBox check) { return check.IsChecked == true; }) ? "全不选" : "全选";
        }

        void AddPeriod(int from, int until)
        {
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            TextBox start = PlanningInputs.Box(PlanningInputs.Clock(from), 92, "开始时间 HH:mm");
            TextBox end = PlanningInputs.Box(PlanningInputs.Clock(until), 92, "结束时间 HH:mm");
            start.PreviewTextInput += delegate(object sender, TextCompositionEventArgs args) { args.Handled = !args.Text.All(char.IsDigit) && args.Text != ":"; };
            end.PreviewTextInput += delegate(object sender, TextCompositionEventArgs args) { args.Handled = !args.Text.All(char.IsDigit) && args.Text != ":"; };
            start.LostKeyboardFocus += delegate { PlanningInputs.FormatTime(start); };
            end.LostKeyboardFocus += delegate { PlanningInputs.FormatTime(end); };
            row.Children.Add(start);
            TextBlock separator = Ui.Txt("至", 12, Theme.B(Theme.TextMuted), false);
            separator.Margin = new Thickness(12, 0, 12, 0);
            separator.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(separator);
            row.Children.Add(end);
            Border remove = Ui.TextButton("删除", delegate { periods.Remove(row); periodRows.Children.Remove(row); Invalidate(); }, false);
            remove.Margin = new Thickness(12, 0, 0, 0);
            row.Children.Add(remove);
            start.TextChanged += delegate { Invalidate(); };
            end.TextChanged += delegate { Invalidate(); };
            periods.Add(row);
            periodRows.Children.Add(row);
        }

        List<PlanningPeriod> ReadPeriods()
        {
            return periods.Select(delegate(StackPanel row) {
                return new PlanningPeriod {
                    From = PlanningInputs.Time(((TextBox)row.Children[0]).Text),
                    Until = PlanningInputs.Time(((TextBox)row.Children[2]).Text)
                };
            }).ToList();
        }

        List<TaskItem> TodayTasks()
        {
            return tasks.Where(delegate(TaskItem task) { return todayBoxes[task.Id].IsChecked == true; }).ToList();
        }

        List<PlanningInfo> ReadSettings()
        {
            List<PlanningInfo> settings = new List<PlanningInfo>();
            foreach (TaskItem task in TodayTasks())
            {
                int minutes;
                if (!int.TryParse(minutesBoxes[task.Id].Text, out minutes) || minutes < 5 || minutes > 1440)
                    throw new ArgumentException("请先为“" + task.Title + "”选择耗时（5～1440 分钟）。");
                PlanningInfo saved = taskInfo[task.Id];
                settings.Add(new PlanningInfo {
                    TaskId = task.Id, Minutes = minutes, Deadline = saved.Deadline,
                    Locked = saved.Locked, Start = saved.Start, Splittable = splitBoxes[task.Id].IsChecked == true
                });
            }
            return settings;
        }

        bool Generate(bool showError)
        {
            try
            {
                List<PlanningInfo> settings = ReadSettings();
                preview = AutoPlanner.Preview(TodayTasks(), day, ReadPeriods(), settings);
                List<PlanningSpan> breaks = AutoPlanner.Breaks(preview);
                resultRows.Children.Clear();
                foreach (PlannedBlock block in preview)
                {
                    PlanningSpan rest = breaks.Find(delegate(PlanningSpan span) { return span.Start == block.End; });
                    TextBlock line = Ui.Txt(block.Start.ToString("HH:mm") + " – " + block.End.ToString("HH:mm") + "    " + block.Task.Title,
                        13, Theme.B(Theme.Text), false);
                    line.TextWrapping = TextWrapping.Wrap;
                    line.Margin = new Thickness(0, 0, 0, 10);
                    resultRows.Children.Add(line);
                    if (rest != null)
                    {
                        TextBlock pause = Ui.Txt(rest.Start.ToString("HH:mm") + " – " + rest.End.ToString("HH:mm") +
                            "    休息 · 起身活动、喝水或远眺", 12, Theme.B(Theme.Accent), false);
                        pause.Margin = new Thickness(0, 0, 0, 10);
                        pause.TextWrapping = TextWrapping.Wrap;
                        resultRows.Children.Add(pause);
                    }
                }
                HashSet<string> scheduled = new HashSet<string>(preview.Select(delegate(PlannedBlock block) { return block.Task.Id; }));
                foreach (TaskItem task in tasks)
                {
                    if (scheduled.Contains(task.Id)) continue;
                    bool selected = todayBoxes[task.Id].IsChecked == true;
                    PlanningInfo info = taskInfo[task.Id];
                    TextBlock line = Ui.Txt(selected
                        ? "未排入 · " + task.Title + (info.Locked ? "（锁定时段冲突或不在可用时段内）" : "（时间不足或缺少足够连续时间）")
                        : "明日继续 · " + task.Title + "（确认后顺延）",
                        12, Theme.B(selected ? Theme.Warning : Theme.TextMuted), false);
                    line.TextWrapping = TextWrapping.Wrap;
                    resultRows.Children.Add(line);
                }
                status.Text = "今日安排 " + scheduled.Count + "/" + TodayTasks().Count + " 项 · 顺延 " + (tasks.Count - TodayTasks().Count) + " 项 · 共 " +
                    preview.Sum(delegate(PlannedBlock block) { return (int)(block.End - block.Start).TotalMinutes; }) + " 分钟 · 休息 " +
                    breaks.Sum(delegate(PlanningSpan span) { return (int)(span.End - span.Start).TotalMinutes; }) + " 分钟；确认后保存。";
                status.Foreground = Theme.B(Theme.TextMuted);
                return true;
            }
            catch (Exception ex)
            {
                Invalidate();
                if (showError) Error(ex.Message);
                return false;
            }
        }

        void Invalidate()
        {
            preview = null;
            resultRows.Children.Clear();
            status.Text = "选择每项耗时与可用时段后，点击“预览安排”。";
            status.Foreground = Theme.B(Theme.TextMuted);
        }

        void Error(string message)
        {
            status.Text = message;
            status.Foreground = Theme.B(Theme.Warning);
        }
    }
}
