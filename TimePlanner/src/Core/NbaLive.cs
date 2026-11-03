using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Runtime.Serialization;
using System.Text;

namespace TimePlanner.Core
{
    [DataContract]
    public class NbaScoreboard
    {
        [DataMember(Name = "events")] public NbaEvent[] Events;
    }

    [DataContract]
    public class NbaEvent
    {
        [DataMember(Name = "date")] public string Date;
        [DataMember(Name = "status")] public NbaStatus Status;
        [DataMember(Name = "competitions")] public NbaCompetition[] Competitions;
    }

    [DataContract]
    public class NbaStatus { [DataMember(Name = "type")] public NbaStatusType Type; }

    [DataContract]
    public class NbaStatusType
    {
        [DataMember(Name = "shortDetail")] public string ShortDetail;
        [DataMember(Name = "detail")] public string Detail;
    }

    [DataContract]
    public class NbaCompetition { [DataMember(Name = "competitors")] public NbaCompetitor[] Competitors; }

    [DataContract]
    public class NbaCompetitor
    {
        [DataMember(Name = "homeAway")] public string HomeAway;
        [DataMember(Name = "score")] public string Score;
        [DataMember(Name = "team")] public NbaTeam Team;
    }

    [DataContract]
    public class NbaTeam
    {
        [DataMember(Name = "abbreviation")] public string Abbreviation;
        [DataMember(Name = "displayName")] public string DisplayName;
    }

    public class NbaGame
    {
        public string DayLabel;
        public string Away;
        public string Home;
        public string AwayScore;
        public string HomeScore;
        public string Status;
        public DateTime Start;
    }

    public static class NbaLive
    {
        const string ScoreboardUrl = "https://site.api.espn.com/apis/site/v2/sports/basketball/nba/scoreboard";
        static readonly TimeZoneInfo ChinaZone = TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");

        public static List<NbaGame> TodayAndTomorrow()
        {
            DateTime chinaToday = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ChinaZone).Date;
            List<NbaGame> games = new List<NbaGame>();
            for (int offset = -1; offset <= 1; offset++)
                games.AddRange(GamesFor(chinaToday.AddDays(offset), chinaToday));
            games.Sort(delegate(NbaGame a, NbaGame b) { return a.Start.CompareTo(b.Start); });
            return games;
        }

        static List<NbaGame> GamesFor(DateTime queryDate, DateTime chinaToday)
        {
            string json = Get(ScoreboardUrl + "?dates=" + queryDate.ToString("yyyyMMdd"));
            NbaScoreboard board = NetCloud.Json<NbaScoreboard>(json);
            List<NbaGame> games = new List<NbaGame>();
            if (board == null || board.Events == null) return games;
            for (int i = 0; i < board.Events.Length; i++)
            {
                NbaEvent e = board.Events[i];
                if (e == null || e.Competitions == null || e.Competitions.Length == 0) continue;
                NbaCompetition competition = e.Competitions[0];
                if (competition.Competitors == null) continue;
                NbaCompetitor away = null;
                NbaCompetitor home = null;
                for (int k = 0; k < competition.Competitors.Length; k++)
                {
                    if (competition.Competitors[k].HomeAway == "away") away = competition.Competitors[k];
                    if (competition.Competitors[k].HomeAway == "home") home = competition.Competitors[k];
                }
                if (away == null || home == null) continue;

                DateTimeOffset utcStart;
                if (!DateTimeOffset.TryParse(e.Date, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out utcStart)) continue;
                DateTime start = TimeZoneInfo.ConvertTime(utcStart, ChinaZone).DateTime;
                if (start.Date != chinaToday && start.Date != chinaToday.AddDays(1)) continue;

                NbaGame game = new NbaGame();
                game.DayLabel = start.Date == chinaToday ? "今天" : "明天";
                game.Away = TeamName(away);
                game.Home = TeamName(home);
                game.AwayScore = Blank(away.Score) ? "-" : away.Score;
                game.HomeScore = Blank(home.Score) ? "-" : home.Score;
                game.Status = e.Status == null || e.Status.Type == null ? "待定" :
                    (Blank(e.Status.Type.ShortDetail) ? e.Status.Type.Detail : e.Status.Type.ShortDetail);
                game.Start = start;
                games.Add(game);
            }
            return games;
        }

        static string TeamName(NbaCompetitor competitor)
        {
            if (competitor == null || competitor.Team == null) return "球队";
            return Blank(competitor.Team.Abbreviation) ? competitor.Team.DisplayName : competitor.Team.Abbreviation;
        }

        static string Get(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.Timeout = 8000;
            request.ReadWriteTimeout = 8000;
            request.UserAgent = "TimePlanner/" + AppVersion.Number;
            request.Accept = "application/json";
            request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        static bool Blank(string value)
        {
            return value == null || value.Trim().Length == 0;
        }
    }
}
