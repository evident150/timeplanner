using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TimePlanner.Core;

class PlanningSmoke
{
    static readonly DateTime Day = new DateTime(2026, 11, 8);

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Click(Border button)
    {
        button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
        button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
    }

    static List<PlannedBlock> Plan(int[] minutes, bool split, List<PlanningPeriod> periods)
    {
        List<TaskItem> tasks = new List<TaskItem>();
        List<PlanningInfo> settings = new List<PlanningInfo>();
        foreach (int duration in minutes)
        {
            TaskItem task = TaskItem.Create("验证任务", Day);
            task.Sort = tasks.Count;
            tasks.Add(task);
            settings.Add(new PlanningInfo { TaskId = task.Id, Minutes = duration, Splittable = split });
        }
        List<PlannedBlock> blocks = AutoPlanner.Preview(tasks, Day, periods, settings);
        foreach (TaskItem task in tasks)
            Require(blocks.Where(delegate(PlannedBlock block) { return block.Task.Id == task.Id; })
                .Sum(delegate(PlannedBlock block) { return (int)(block.End - block.Start).TotalMinutes; })
                == settings.Find(delegate(PlanningInfo info) { return info.TaskId == task.Id; }).Minutes,
                "Task lost minutes");
        for (int index = 1; index < blocks.Count; index++)
            Require(blocks[index].Start >= blocks[index - 1].End, "Blocks overlap");
        return blocks;
    }

    [STAThread]
    static void Main()
    {
        try { Run(); }
        catch (Exception error)
        {
            Console.WriteLine(error.GetType().FullName + ": " + error.Message);
            if (error.InnerException != null) Console.WriteLine(error.InnerException.Message);
            Console.WriteLine(error.StackTrace);
            Environment.Exit(1);
        }
    }

    static void Run()
    {
        Store.DataDirOverride = Path.Combine(Path.GetTempPath(), "TimePlanner-planning-" + Guid.NewGuid().ToString("N"));
        List<PlanningPeriod> hours = new List<PlanningPeriod> {
            new PlanningPeriod { From = 540, Until = 720 }, new PlanningPeriod { From = 840, Until = 1080 }
        };
        List<PlannedBlock> shortTasks = Plan(new[] { 10, 10, 10 }, false, hours);
        Require(AutoPlanner.Breaks(shortTasks).Count == 0 && shortTasks[2].End == Day.AddHours(9.5),
            "Short tasks must not receive mechanical breaks");
        List<PlannedBlock> longTask = Plan(new[] { 180 }, true, hours);
        Require(longTask.Count >= 3 && longTask.All(delegate(PlannedBlock block) { return (block.End - block.Start).TotalMinutes <= 60; }),
            "Splittable long task was not broken up");
        Require(AutoPlanner.Breaks(longTask).Any(delegate(PlanningSpan span) { return (span.End - span.Start).TotalMinutes >= 15; }),
            "Accumulated work needs a longer recovery");
        List<PlannedBlock> natural = Plan(new[] { 180, 30 }, false, hours);
        Require(natural[0].End == Day.AddHours(12) && natural[1].Start == Day.AddHours(14),
            "Lunch gap must cover recovery without delaying afternoon");
        Plan(new[] { 35, 40, 25, 50, 60 }, true, hours);
        TaskItem locked = TaskItem.Create("固定", Day);
        TaskItem flexible = TaskItem.Create("可分段", Day);
        List<PlanningInfo> settings = new List<PlanningInfo> {
            new PlanningInfo { TaskId = locked.Id, Minutes = 60, Locked = true, Start = Day.AddHours(10) },
            new PlanningInfo { TaskId = flexible.Id, Minutes = 90, Splittable = true }
        };
        List<PlannedBlock> fixedPlan = AutoPlanner.Preview(new[] { locked, flexible }, Day, hours, settings);
        Require(fixedPlan.Single(delegate(PlannedBlock block) { return block.Task.Id == locked.Id; }).Start == Day.AddHours(10),
            "Locked task moved");
        Require(fixedPlan.Sum(delegate(PlannedBlock block) { return (int)(block.End - block.Start).TotalMinutes; }) == 150,
            "Locked placement lost work");
        AutoPlanner.Apply(fixedPlan, settings, hours);
        Require(AutoPlanner.Get(flexible.Id).Segments.Sum(delegate(PlanningSpan span) { return (int)(span.End - span.Start).TotalMinutes; }) == 90,
            "Rest must not be saved as task minutes");
        AutoPlanner.MoveScheduleDate(new[] { flexible.Id }, Day, Day.AddDays(1));
        Require(AutoPlanner.Get(flexible.Id).Segments.All(delegate(PlanningSpan span) { return span.Start.Date == Day.AddDays(1); }),
            "Deferral lost segments");
        Require(!File.Exists(Path.Combine(Store.DataDir, "data.json")), "Test wrote task data");
        Require(AutoPlanner.ParseTime("9") == 540 && AutoPlanner.ParseTime("09:30") == 570, "Time parsing regression");
        List<PlannedBlock> empty = AutoPlanner.Preview(new TaskItem[0], Day, hours, new PlanningInfo[0]);
        Require(empty.Count == 0 && AutoPlanner.Breaks(empty).Count == 0, "Empty selection failed");
        Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.SetAccent("blue");
        Type dialogType = typeof(TimePlanner.App.ReminderWindow).Assembly.GetType("TimePlanner.App.AutoPlanDialog");
        Window dialog = (Window)Activator.CreateInstance(dialogType, new object[] { new[] { locked, flexible }, Day });
        FieldInfo boxesField = dialogType.GetField("todayBoxes", BindingFlags.Instance | BindingFlags.NonPublic);
        Dictionary<string, CheckBox> boxes = (Dictionary<string, CheckBox>)boxesField.GetValue(dialog);
        TextBlock label = (TextBlock)dialogType.GetField("selectionLabel", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dialog);
        Border button = (Border)label.Parent;
        Click(button);
        Require(boxes.Values.All(delegate(CheckBox check) { return check.IsChecked == true; }) && label.Text == "全不选", "Select all failed");
        Click(button);
        Require(boxes.Values.All(delegate(CheckBox check) { return check.IsChecked != true; }) && label.Text == "全选", "Deselect all failed");
        Click(button);
        dialog.Show();
        dialogType.GetMethod("Generate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, new object[] { true });
        Preview.Capture(dialog, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "smart-plan.png"), Theme.B(Theme.Bg));
        dialog.Close();
        TimePlanner.App.ReminderWindow.ShowReminder(new ReminderItem { Title = "原动画验证" }, Day);
        Window reminder = app.Windows[0];
        Type reminderType = reminder.GetType();
        MethodInfo showFrame = reminderType.GetMethod("ShowBlastFrame", BindingFlags.Instance | BindingFlags.NonPublic);
        for (int frame = 0; frame < 30; frame++) showFrame.Invoke(reminder, new object[] { frame });
        reminderType.GetMethod("ToggleExplosion", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(reminder, new object[0]);
        DispatcherTimer timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timeout.Tick += delegate { throw new Exception("Original explosion did not close"); };
        reminder.Closed += delegate { timeout.Stop(); app.Shutdown(); };
        timeout.Start();
        app.Run();
        Console.WriteLine("PASS: adaptive breaks, lunch, duration, locks, persistence, deferral, selection toggle, 30 original frames and animation completion.");
    }
}
