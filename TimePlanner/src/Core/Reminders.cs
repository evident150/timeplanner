using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace TimePlanner.Core
{
    [DataContract]
    public sealed class ReminderItem
    {
        [DataMember(Name = "id", Order = 0)] public string Id;
        [DataMember(Name = "title", Order = 1)] public string Title;
        [DataMember(Name = "month", Order = 2)] public int Month;
        [DataMember(Name = "day", Order = 3)] public int Day;
        [DataMember(Name = "hour", Order = 4)] public int Hour;
        [DataMember(Name = "minute", Order = 5)] public int Minute;
        [DataMember(Name = "lastFiredYear", Order = 6)] public int LastFiredYear;
        [DataMember(Name = "taskId", Order = 7, EmitDefaultValue = false)] public string TaskId;
        [DataMember(Name = "repeat", Order = 8, EmitDefaultValue = false)] public string Repeat;
        [DataMember(Name = "lastFiredDate", Order = 9, EmitDefaultValue = false)] public string LastFiredDate;
        [DataMember(Name = "fired", Order = 10, EmitDefaultValue = false)] public bool Fired;
    }

    [DataContract]
    sealed class ReminderData
    {
        [DataMember(Name = "items", Order = 0)] public List<ReminderItem> Items;
    }

    public static class ReminderStore
    {
        static readonly object Gate = new object();
        static List<ReminderItem> items = new List<ReminderItem>();
        static bool canWrite = true;

        public static string FilePathOverride;
        public static string LoadError { get; private set; }
        public static string FilePath { get { return FilePathOverride ?? Path.Combine(Store.DataDir, "reminders.json"); } }
        public static IList<ReminderItem> Items { get { lock (Gate) { return items.ToArray(); } } }

        public static void Load()
        {
            lock (Gate)
            {
                items = new List<ReminderItem>();
                canWrite = true;
                LoadError = null;
                if (!File.Exists(FilePath)) return;
                try { items = Read(FilePath); }
                catch (Exception mainError)
                {
                    string backup = FilePath + ".bak";
                    if (File.Exists(backup))
                    {
                        try
                        {
                            items = Read(backup);
                            File.Copy(FilePath, FilePath + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmssfff"), false);
                            File.Copy(backup, FilePath, true);
                            return;
                        }
                        catch (Exception backupError)
                        {
                            LoadError = "提醒文件与备份均无法读取，原文件已保留。\n" +
                                mainError.Message + "\n" + backupError.Message;
                        }
                    }
                    else LoadError = "提醒文件无法读取，原文件已保留。\n" + mainError.Message;
                    canWrite = false;
                    items = new List<ReminderItem>();
                }
            }
        }

        public static void Add(ReminderItem item)
        {
            if (item == null) throw new ArgumentNullException("item");
            if (string.IsNullOrWhiteSpace(item.Title)) throw new ArgumentException("请选择一个已有事件。");
            if (string.IsNullOrWhiteSpace(item.TaskId)) throw new ArgumentException("提醒必须关联已有事件。");
            if (item.Hour < 0 || item.Hour > 23 || item.Minute < 0 || item.Minute > 59)
                throw new ArgumentException("时间请使用 24 小时制。");
            if (!IsRepeat(item.Repeat)) throw new ArgumentException("请选择有效的重复方式。");
            lock (Gate)
            {
                EnsureWritable();
                List<ReminderItem> before = CopyItems();
                item.Id = Guid.NewGuid().ToString("N");
                item.Title = item.Title.Trim();
                item.LastFiredYear = 0;
                item.LastFiredDate = null;
                item.Fired = false;
                items.Add(item);
                try { Save(); }
                catch { items = before; throw; }
            }
        }

        public static void Delete(string id)
        {
            lock (Gate)
            {
                EnsureWritable();
                List<ReminderItem> before = CopyItems();
                for (int i = items.Count - 1; i >= 0; i--)
                    if (items[i].Id == id) items.RemoveAt(i);
                try { Save(); }
                catch { items = before; throw; }
            }
        }

        public static List<ReminderItem> TakeDue(DateTime now, IList<TaskItem> tasks)
        {
            lock (Gate)
            {
                List<ReminderItem> due = new List<ReminderItem>();
                if (!canWrite) return due;
                List<ReminderItem> before = CopyItems();
                for (int i = 0; i < items.Count; i++)
                {
                    ReminderItem item = items[i];
                    if (string.IsNullOrWhiteSpace(item.TaskId)) continue;
                    TaskItem task = FindTask(tasks, item.TaskId);
                    if (task == null || now.Date < task.Date.Date ||
                        now.TimeOfDay < new TimeSpan(item.Hour, item.Minute, 0) ||
                        (item.LastFiredDate == now.ToString("yyyyMMdd")) ||
                        (item.Repeat == "once" && item.Fired) ||
                        !Matches(item.Repeat, task.Date, now.Date))
                        continue;
                    item.LastFiredDate = now.ToString("yyyyMMdd");
                    if (item.Repeat == "once") item.Fired = true;
                    ReminderItem fired = Clone(item);
                    fired.Title = task.Title;
                    due.Add(fired);
                }
                if (due.Count > 0)
                {
                    try { Save(); }
                    catch { items = before; throw; }
                }
                return due;
            }
        }

        public static TaskItem FindTask(IList<TaskItem> tasks, string id)
        {
            if (tasks == null) return null;
            for (int i = 0; i < tasks.Count; i++)
                if (tasks[i] != null && tasks[i].Id == id) return tasks[i];
            return null;
        }

        public static bool IsLegacy(ReminderItem item) { return string.IsNullOrWhiteSpace(item.TaskId); }

        static bool Matches(string repeat, DateTime anchor, DateTime date)
        {
            if (date < anchor.Date) return false;
            if (repeat == "once") return date == anchor.Date;
            if (repeat == "daily") return true;
            if (repeat == "weekly") return date.DayOfWeek == anchor.DayOfWeek;
            if (repeat == "monthly") return date.Day == anchor.Day;
            if (repeat == "workday")
                return date.DayOfWeek != DayOfWeek.Saturday && date.DayOfWeek != DayOfWeek.Sunday;
            return false;
        }

        static bool IsRepeat(string repeat)
        {
            return repeat == "once" || repeat == "daily" || repeat == "weekly" ||
                repeat == "monthly" || repeat == "workday";
        }

        static void EnsureWritable()
        {
            if (!canWrite) throw new InvalidDataException(LoadError ?? "提醒数据无法安全读取，未覆盖原文件。");
        }

        static List<ReminderItem> Read(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ReminderData));
                ReminderData data = serializer.ReadObject(stream) as ReminderData;
                if (data == null || data.Items == null) throw new InvalidDataException("提醒数据格式无效。");
                for (int i = 0; i < data.Items.Count; i++)
                {
                    ReminderItem item = data.Items[i];
                    if (item == null || string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Title) ||
                        item.Hour < 0 || item.Hour > 23 || item.Minute < 0 || item.Minute > 59 ||
                        (IsLegacy(item) && (item.Month < 1 || item.Month > 12 || item.Day < 1 ||
                            item.Day > DateTime.DaysInMonth(2000, item.Month))) ||
                        (!IsLegacy(item) && !IsRepeat(item.Repeat)))
                        throw new InvalidDataException("提醒数据包含无效项目。");
                }
                return data.Items;
            }
        }

        static void Save()
        {
            string path = FilePath;
            string directory = Path.GetDirectoryName(path);
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
            string temp = path + ".tmp";
            using (FileStream stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                new DataContractJsonSerializer(typeof(ReminderData)).WriteObject(stream, new ReminderData { Items = items });
                stream.Flush();
            }
            if (File.Exists(path))
            {
                File.Copy(path, path + ".bak", true);
                File.Replace(temp, path, null, true);
            }
            else File.Move(temp, path);
        }

        static List<ReminderItem> CopyItems()
        {
            List<ReminderItem> copy = new List<ReminderItem>(items.Count);
            for (int i = 0; i < items.Count; i++) copy.Add(Clone(items[i]));
            return copy;
        }

        static ReminderItem Clone(ReminderItem item)
        {
            return new ReminderItem
            {
                Id = item.Id, Title = item.Title, Month = item.Month, Day = item.Day,
                Hour = item.Hour, Minute = item.Minute, LastFiredYear = item.LastFiredYear,
                TaskId = item.TaskId, Repeat = item.Repeat, LastFiredDate = item.LastFiredDate, Fired = item.Fired
            };
        }
    }
}
