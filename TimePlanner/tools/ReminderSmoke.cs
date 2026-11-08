using System;
using System.IO;
using System.Linq;
using System.Text;
using TimePlanner.Core;

class ReminderSmoke
{
    static void Main()
    {
        string dir = Path.Combine(Path.GetTempPath(), "TimePlanner-event-reminder-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        ReminderStore.FilePathOverride = Path.Combine(dir, "reminders.json");
        File.WriteAllText(ReminderStore.FilePath,
            "{\"items\":[{\"id\":\"legacy-1\",\"title\":\"1\",\"month\":11,\"day\":7,\"hour\":8,\"minute\":0,\"lastFiredYear\":0}]}",
            new UTF8Encoding(false));
        ReminderStore.Load();
        Assert(ReminderStore.Items.Count == 1 && ReminderStore.IsLegacy(ReminderStore.Items[0]), "legacy item retained");
        Assert(ReminderStore.TakeDue(new DateTime(2026, 11, 7, 9, 0, 0), new TaskItem[0]).Count == 0, "legacy disabled");
        TaskItem once = TaskItem.Create("once", new DateTime(2026, 11, 7));
        ReminderStore.Add(NewReminder(once, "once"));
        Assert(Due(new DateTime(2026, 11, 7, 9, 14, 0), once) == 0, "one-time early");
        Assert(Due(new DateTime(2026, 11, 7, 9, 15, 0), once) == 1, "one-time fires");
        Assert(Due(new DateTime(2026, 11, 8, 9, 15, 0), once) == 0, "one-time does not repeat");
        TaskItem daily = TaskItem.Create("daily", new DateTime(2026, 11, 7));
        ReminderStore.Add(NewReminder(daily, "daily"));
        Assert(Due(new DateTime(2026, 11, 8, 9, 15, 0), daily) == 1, "daily repeats");
        ReminderStore.Load();
        Assert(Due(new DateTime(2026, 11, 8, 9, 16, 0), daily) == 0, "daily deduplicates after restart");
        daily.Title = "renamed daily event";
        Assert(ReminderStore.TakeDue(new DateTime(2026, 11, 9, 9, 15, 0), new[] { daily })[0].Title == daily.Title, "current title");
        Assert(ReminderStore.TakeDue(new DateTime(2026, 11, 10, 9, 15, 0), new TaskItem[0]).Count == 0, "deleted event");
        TaskItem weekly = TaskItem.Create("weekly", new DateTime(2026, 11, 8));
        ReminderStore.Add(NewReminder(weekly, "weekly"));
        Assert(Due(new DateTime(2026, 11, 9, 9, 15, 0), weekly) == 0, "weekly skips other weekdays");
        Assert(Due(new DateTime(2026, 11, 15, 9, 15, 0), weekly) == 1, "weekly fires");
        weekly.Date = new DateTime(2026, 11, 16);
        Assert(Due(new DateTime(2026, 11, 22, 9, 15, 0), weekly) == 0, "weekly moved date");
        Assert(Due(new DateTime(2026, 11, 23, 9, 15, 0), weekly) == 1, "weekly moved weekday");
        TaskItem monthly = TaskItem.Create("monthly", new DateTime(2026, 1, 31));
        ReminderStore.Add(NewReminder(monthly, "monthly"));
        Assert(Due(new DateTime(2026, 2, 28, 9, 15, 0), monthly) == 0, "monthly skips missing day");
        Assert(Due(new DateTime(2026, 3, 31, 9, 15, 0), monthly) == 1, "monthly fires");
        TaskItem workday = TaskItem.Create("workday", new DateTime(2026, 11, 7));
        ReminderStore.Add(NewReminder(workday, "workday"));
        Assert(Due(new DateTime(2026, 11, 8, 9, 15, 0), workday) == 0, "workday skips Sunday");
        Assert(Due(new DateTime(2026, 11, 9, 9, 15, 0), workday) == 1, "workday fires Monday");
        Assert(ReminderStore.Items.Count == 6 && ReminderStore.IsLegacy(ReminderStore.Items[0]), "legacy remains intact");
        string[] resources = typeof(ReminderStore).Assembly.GetManifestResourceNames();
        Assert(resources.Contains("TimePlanner.PotatoMine.obj") && resources.Contains("TimePlanner.PotatoMine.mtl"), "model embedded");
        Assert(resources.Count(delegate(string name) { return name.StartsWith("TimePlanner.PotatoBoom."); }) == 30, "30 original frames");
        string corrupt = Path.Combine(dir, "corrupt.json");
        File.WriteAllText(corrupt, "broken");
        ReminderStore.FilePathOverride = corrupt;
        ReminderStore.Load();
        bool rejected = false;
        try { ReminderStore.Add(NewReminder(daily, "daily")); }
        catch (InvalidDataException) { rejected = true; }
        Assert(rejected && File.ReadAllText(corrupt) == "broken", "unreadable file preserved");
        Console.WriteLine("PASS: reminder recurrence, deduplication, legacy data, original assets and corrupt-file protection.");
    }

    static ReminderItem NewReminder(TaskItem task, string repeat)
    {
        return new ReminderItem { TaskId = task.Id, Title = task.Title, Repeat = repeat, Hour = 9, Minute = 15 };
    }

    static int Due(DateTime time, TaskItem task)
    {
        return ReminderStore.TakeDue(time, new[] { task }).Count;
    }

    static void Assert(bool condition, string name)
    {
        if (!condition) throw new Exception("Failed: " + name);
    }
}
