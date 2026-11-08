using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace TimePlanner.Core
{
    [DataContract]
    public sealed class PlanningInfo
    {
        [DataMember(Name = "taskId", Order = 0)] public string TaskId;
        [DataMember(Name = "minutes", Order = 1)] public int Minutes;
        [DataMember(Name = "deadline", Order = 2)] public DateTime? Deadline;
        [DataMember(Name = "locked", Order = 3)] public bool Locked;
        [DataMember(Name = "start", Order = 4)] public DateTime? Start;
        [DataMember(Name = "splittable", Order = 5)] public bool Splittable;
        [DataMember(Name = "segments", Order = 6)] public List<PlanningSpan> Segments;
    }

    [DataContract]
    public sealed class PlanningSpan
    {
        [DataMember(Name = "start")] public DateTime Start;
        [DataMember(Name = "end")] public DateTime End;
    }

    [DataContract]
    public sealed class PlanningPeriod
    {
        [DataMember(Name = "from")] public int From;
        [DataMember(Name = "until")] public int Until;
    }

    [DataContract]
    sealed class PlanningFile
    {
        [DataMember(Name = "items")] public List<PlanningInfo> Items;
        [DataMember(Name = "periods")] public List<PlanningPeriod> Periods;
    }

    public sealed class PlannedBlock
    {
        public TaskItem Task;
        public DateTime Start;
        public DateTime End;
    }

    public static class AutoPlanner
    {
        static readonly object Gate = new object();
        static string FilePath { get { return Path.Combine(Store.DataDir, "schedule.json"); } }

        public static PlanningInfo Get(string taskId)
        {
            lock (Gate)
                return Read().Items.Find(delegate(PlanningInfo info) { return info.TaskId == taskId; })
                    ?? new PlanningInfo { TaskId = taskId };
        }

        public static List<PlanningPeriod> Periods()
        {
            lock (Gate)
                return Read().Periods ?? new List<PlanningPeriod> {
                    new PlanningPeriod { From = 9 * 60, Until = 12 * 60 },
                    new PlanningPeriod { From = 14 * 60, Until = 18 * 60 }
                };
        }

        public static void ValidateMinutes(int minutes, bool allowEmpty)
        {
            if (allowEmpty && minutes == 0) return;
            if (minutes < 5 || minutes > 1440)
                throw new ArgumentException("每项任务请填写 5～1440 分钟的预计耗时。");
        }

        public static int ParseTime(string text)
        {
            text = text == null ? "" : text.Trim();
            if (text == "24:00" || text == "24") return 1440;
            int hour;
            if (int.TryParse(text, out hour) && hour >= 0 && hour <= 23) return hour * 60;
            TimeSpan time;
            if (!TimeSpan.TryParseExact(text, "hh\\:mm", System.Globalization.CultureInfo.InvariantCulture, out time))
                throw new ArgumentException("时间请填写小时（如 9）或 HH:mm，例如 09:30。");
            return (int)time.TotalMinutes;
        }

        public static void Set(PlanningInfo info)
        {
            if (info == null || string.IsNullOrEmpty(info.TaskId)) return;
            ValidateMinutes(info.Minutes, true);
            lock (Gate)
            {
                PlanningFile file = Read();
                int index = file.Items.FindIndex(delegate(PlanningInfo item) { return item.TaskId == info.TaskId; });
                if (index < 0) file.Items.Add(info);
                else file.Items[index] = info;
                Write(file);
            }
        }

        public static List<PlannedBlock> Preview(IEnumerable<TaskItem> tasks, DateTime day,
            IEnumerable<PlanningPeriod> periods, IEnumerable<PlanningInfo> settings)
        {
            List<PlanningPeriod> hours = ValidatePeriods(periods);
            Dictionary<string, PlanningInfo> infoById = settings.ToDictionary(
                delegate(PlanningInfo info) { return info.TaskId; });
            List<TaskItem> queue = tasks.Where(delegate(TaskItem task) { return !task.Done && task.Day == day.Date; })
                .OrderByDescending(delegate(TaskItem task) { return task.Priority; })
                .ThenBy(delegate(TaskItem task) {
                    PlanningInfo info;
                    return infoById.TryGetValue(task.Id, out info) ? info.Deadline ?? DateTime.MaxValue : DateTime.MaxValue;
                }).ThenBy(delegate(TaskItem task) { return task.Sort; })
                .ThenBy(delegate(TaskItem task) { return task.CreatedAt; }).ToList();
            List<PlannedBlock> result = new List<PlannedBlock>();
            foreach (TaskItem task in queue)
            {
                PlanningInfo info;
                if (!infoById.TryGetValue(task.Id, out info) || info.Minutes == 0) continue;
                ValidateMinutes(info.Minutes, false);
                if (!info.Locked || !info.Start.HasValue || info.Start.Value.Date != day.Date) continue;
                DateTime end = info.Start.Value.AddMinutes(info.Minutes);
                bool contained = hours.Any(delegate(PlanningPeriod period) {
                    return info.Start.Value >= day.Date.AddMinutes(period.From) && end <= day.Date.AddMinutes(period.Until);
                });
                if (contained && !result.Any(delegate(PlannedBlock block) {
                    return info.Start.Value < block.End && end > block.Start;
                }))
                    result.Add(new PlannedBlock { Task = task, Start = info.Start.Value, End = end });
            }
            foreach (TaskItem task in queue)
            {
                PlanningInfo info;
                if (!infoById.TryGetValue(task.Id, out info) || info.Minutes == 0 || info.Locked) continue;
                int remaining = info.Minutes;
                List<PlannedBlock> draft = new List<PlannedBlock>();
                foreach (PlanningPeriod period in hours)
                {
                    DateTime cursor = day.Date.AddMinutes(period.From);
                    DateTime finish = day.Date.AddMinutes(period.Until);
                    List<PlannedBlock> occupied = result.Where(delegate(PlannedBlock block) {
                        return block.Start < finish && block.End > cursor;
                    }).OrderBy(delegate(PlannedBlock block) { return block.Start; }).ToList();
                    occupied.Add(new PlannedBlock { Start = finish, End = finish });
                    foreach (PlannedBlock busy in occupied)
                    {
                        while (cursor < busy.Start && remaining > 0)
                        {
                            List<PlannedBlock> timeline = result.Concat(draft).ToList();
                            int take = info.Splittable ? Math.Min(remaining, 60) : remaining;
                            if (info.Splittable && remaining > 60 && remaining < 75)
                                take = (remaining + 1) / 2;
                            DateTime start = cursor;
                            while (take > 0)
                            {
                                int rest = RestMinutes(timeline, cursor, take);
                                PlannedBlock previous = timeline.Where(delegate(PlannedBlock block) { return block.End <= cursor; })
                                    .OrderByDescending(delegate(PlannedBlock block) { return block.End; }).FirstOrDefault();
                                start = previous == null ? cursor : new[] { cursor, previous.End.AddMinutes(rest) }.Max();
                                PlannedBlock candidate = new PlannedBlock { Task = task, Start = start, End = start.AddMinutes(take) };
                                bool fits = candidate.End <= busy.Start;
                                if (fits && busy.Task != null)
                                {
                                    timeline.Add(candidate);
                                    int nextRest = RestMinutes(timeline, candidate.End, (int)(busy.End - busy.Start).TotalMinutes);
                                    timeline.Remove(candidate);
                                    fits = candidate.End.AddMinutes(nextRest) <= busy.Start;
                                }
                                if (fits) break;
                                if (!info.Splittable) { take = 0; break; }
                                take--;
                            }
                            if (take <= 0) break;
                            draft.Add(new PlannedBlock { Task = task, Start = start, End = start.AddMinutes(take) });
                            remaining -= take;
                            cursor = start.AddMinutes(take);
                        }
                        if (remaining == 0) break;
                        if (busy.End > cursor) cursor = busy.End;
                    }
                    if (remaining == 0) break;
                }
                if (remaining == 0) result.AddRange(draft);
            }
            return result.OrderBy(delegate(PlannedBlock block) { return block.Start; }).ToList();
        }

        static int RestMinutes(IEnumerable<PlannedBlock> blocks, DateTime cursor, int upcoming)
        {
            List<PlannedBlock> previous = blocks.Where(delegate(PlannedBlock block) { return block.End <= cursor; })
                .OrderByDescending(delegate(PlannedBlock block) { return block.End; }).ToList();
            if (previous.Count == 0) return 0;
            int continuous = 0;
            int session = 0;
            DateTime edge = previous[0].End;
            bool continuousRun = true;
            foreach (PlannedBlock block in previous)
            {
                double gap = (edge - block.End).TotalMinutes;
                if (gap >= 15) break;
                if (gap >= 5) continuousRun = false;
                int minutes = (int)(block.End - block.Start).TotalMinutes;
                session += minutes;
                if (continuousRun) continuous += minutes;
                edge = block.Start;
            }
            if (session >= 100) return Math.Min(20, 15 + (session - 100) / 30 * 5);
            if (continuous >= 50) return continuous >= 75 ? 10 : 5;
            if (continuous >= 30 && continuous + upcoming > 60) return 5;
            return 0;
        }

        public static List<PlanningSpan> Breaks(IEnumerable<PlannedBlock> blocks)
        {
            List<PlannedBlock> sorted = blocks.OrderBy(delegate(PlannedBlock block) { return block.Start; }).ToList();
            List<PlanningSpan> breaks = new List<PlanningSpan>();
            for (int index = 1; index < sorted.Count; index++)
            {
                PlannedBlock previous = sorted[index - 1];
                PlannedBlock next = sorted[index];
                int minutes = RestMinutes(sorted.Take(index), previous.End, (int)(next.End - next.Start).TotalMinutes);
                DateTime end = previous.End.AddMinutes(minutes);
                if (minutes > 0 && end <= next.Start)
                    breaks.Add(new PlanningSpan { Start = previous.End, End = end });
            }
            return breaks;
        }

        public static void Apply(List<PlannedBlock> blocks, List<PlanningInfo> settings, List<PlanningPeriod> periods)
        {
            ValidatePeriods(periods);
            foreach (PlanningInfo info in settings) ValidateMinutes(info.Minutes, false);
            lock (Gate)
            {
                PlanningFile file = Read();
                foreach (PlanningInfo info in settings)
                {
                    info.Segments = blocks.Where(delegate(PlannedBlock block) { return block.Task.Id == info.TaskId; })
                        .Select(delegate(PlannedBlock block) { return new PlanningSpan { Start = block.Start, End = block.End }; }).ToList();
                    if (!info.Locked) info.Start = info.Segments.Count == 0 ? (DateTime?)null : info.Segments[0].Start;
                    int index = file.Items.FindIndex(delegate(PlanningInfo item) { return item.TaskId == info.TaskId; });
                    if (index < 0) file.Items.Add(info);
                    else file.Items[index] = info;
                }
                file.Periods = periods;
                Write(file);
            }
        }

        public static void MoveScheduleDate(IEnumerable<string> taskIds, DateTime fromDay, DateTime toDay)
        {
            HashSet<string> ids = new HashSet<string>(taskIds);
            if (ids.Count == 0 || !File.Exists(FilePath)) return;
            lock (Gate)
            {
                PlanningFile file = Read();
                int days = (int)(toDay.Date - fromDay.Date).TotalDays;
                foreach (PlanningInfo info in file.Items)
                {
                    if (!ids.Contains(info.TaskId)) continue;
                    if (info.Start.HasValue && info.Start.Value.Date == fromDay.Date)
                        info.Start = info.Start.Value.AddDays(days);
                    if (info.Segments != null)
                    {
                        foreach (PlanningSpan span in info.Segments)
                        {
                            if (span.Start.Date == fromDay.Date) span.Start = span.Start.AddDays(days);
                            if (span.End.Date == fromDay.Date) span.End = span.End.AddDays(days);
                        }
                    }
                }
                Write(file);
            }
        }

        static List<PlanningPeriod> ValidatePeriods(IEnumerable<PlanningPeriod> periods)
        {
            List<PlanningPeriod> sorted = periods.OrderBy(delegate(PlanningPeriod period) { return period.From; }).ToList();
            if (sorted.Count == 0) throw new ArgumentException("请至少添加一个可安排时段。");
            int previousEnd = -1;
            foreach (PlanningPeriod period in sorted)
            {
                if (period.From < 0 || period.Until > 1440 || period.Until <= period.From)
                    throw new ArgumentException("每个时段的结束时间须晚于开始时间，且在同一天内。");
                if (period.From < previousEnd) throw new ArgumentException("可安排时段不能互相重叠。");
                previousEnd = period.Until;
            }
            return sorted;
        }

        static PlanningFile Read()
        {
            if (!File.Exists(FilePath)) return new PlanningFile { Items = new List<PlanningInfo>() };
            using (FileStream stream = File.OpenRead(FilePath))
            {
                PlanningFile file = (PlanningFile)new DataContractJsonSerializer(typeof(PlanningFile)).ReadObject(stream);
                if (file == null || file.Items == null || file.Items.Any(delegate(PlanningInfo info) {
                    return info == null || string.IsNullOrEmpty(info.TaskId) || info.Minutes < 0 || info.Minutes > 1440;
                }))
                    throw new InvalidDataException("排期文件无法安全读取，未覆盖原文件。");
                return file;
            }
        }

        static void Write(PlanningFile file)
        {
            string path = FilePath;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try
            {
                using (FileStream stream = File.Create(temp))
                    new DataContractJsonSerializer(typeof(PlanningFile)).WriteObject(stream, file);
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
