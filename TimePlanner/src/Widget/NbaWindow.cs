using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TimePlanner.Core;

namespace TimePlanner.Widget
{
    public class NbaWindow : Window
    {
        StackPanel body;
        TextBlock status;
        DispatcherTimer dailyTimer;
        bool loading;
        DateTime scheduledRefreshDate = DateTime.MinValue;

        public NbaWindow()
        {
            Title = "NBA";
            Width = 390;
            SizeToContent = SizeToContent.Height;
            MinHeight = 150;
            MaxHeight = SystemParameters.WorkArea.Height - 24;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Theme.B(Colors.Transparent);
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            Border card = Ui.Round(12, Theme.B(Theme.Panel), Theme.B(Theme.Border), 1);
            card.Padding = new Thickness(14, 12, 14, 12);
            StackPanel root = new StackPanel();

            Grid head = new Grid();
            TextBlock title = Ui.Txt("NBA · 中国时间 · 今明两天", 15, Theme.B(Theme.Text), true);
            head.Children.Add(title);
            Border refresh = Ui.IconButton("refresh", 25, 11, delegate() { LoadGames(); }, "手动刷新");
            refresh.HorizontalAlignment = HorizontalAlignment.Right;
            refresh.Margin = new Thickness(0, 0, 30, 0);
            head.Children.Add(refresh);
            Border close = Ui.IconButton("close", 25, 11, delegate() { Close(); }, "关闭");
            close.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(close);
            root.Children.Add(head);

            status = Ui.Txt("正在获取比赛...", 11.5, Theme.B(Theme.TextFaint), false);
            status.Margin = new Thickness(0, 5, 0, 7);
            root.Children.Add(status);
            body = new StackPanel();
            root.Children.Add(body);
            card.Child = root;
            Content = card;

            dailyTimer = new DispatcherTimer();
            dailyTimer.Interval = TimeSpan.FromMinutes(1);
            DateTime now = LocalClock.Now;
            if (now.Hour >= 14) scheduledRefreshDate = now.Date;
            dailyTimer.Tick += delegate(object sender, EventArgs args)
            {
                DateTime tickTime = LocalClock.Now;
                if (tickTime.Hour >= 14 && scheduledRefreshDate != tickTime.Date)
                {
                    scheduledRefreshDate = tickTime.Date;
                    LoadGames();
                }
            };
            dailyTimer.Start();
            Closed += delegate(object sender, EventArgs args) { dailyTimer.Stop(); };
            LoadGames();
        }

        void LoadGames()
        {
            if (loading) return;
            loading = true;
            status.Text = "正在获取中国时间赛程...";
            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    List<NbaGame> games = NbaLive.TodayAndTomorrow();
                    Dispatcher.BeginInvoke(new Action(delegate() { Paint(games, null); }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate() { Paint(null, ex.Message); }));
                }
            });
        }

        void Paint(List<NbaGame> games, string error)
        {
            loading = false;
            body.Children.Clear();
            if (error != null)
            {
                status.Text = "网络暂时不可用";
                body.Children.Add(Ui.Txt("请点击右上角刷新重试", 11, Theme.B(Theme.TextFaint), false));
                return;
            }
            status.Text = "数据源：ESPN · 中国标准时间 · " + LocalClock.Now.ToString("HH:mm");
            if (games == null || games.Count == 0)
            {
                body.Children.Add(Ui.Txt("今天和明天没有比赛", 12, Theme.B(Theme.TextMuted), false));
                return;
            }

            string lastDay = "";
            for (int i = 0; i < games.Count; i++)
            {
                if (games[i].DayLabel != lastDay)
                {
                    TextBlock day = Ui.Txt(games[i].DayLabel, 12, Theme.B(Theme.Accent), true);
                    day.Margin = new Thickness(0, 4, 0, 3);
                    body.Children.Add(day);
                    lastDay = games[i].DayLabel;
                }
                body.Children.Add(GameCard(games[i]));
            }
        }

        Border GameCard(NbaGame game)
        {
            Border card = Ui.Round(6, Theme.B(Theme.PanelSoft), Theme.B(Theme.Border), 1);
            card.Padding = new Thickness(8, 4, 8, 4);
            card.Margin = new Thickness(0, 0, 0, 3);
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock away = Ui.Txt(game.Away, 12, Theme.B(Theme.Text), true);
            TextBlock score = Ui.Txt(game.AwayScore + " - " + game.HomeScore, 12.5, Theme.B(Theme.Accent), true);
            TextBlock home = Ui.Txt(game.Home, 12, Theme.B(Theme.Text), true);
            TextBlock when = Ui.Txt(game.Start.ToString("HH:mm") + " " + game.Status, 10, Theme.B(Theme.TextFaint), false);
            home.HorizontalAlignment = HorizontalAlignment.Right;
            when.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(away, 0);
            Grid.SetColumn(score, 1);
            Grid.SetColumn(home, 2);
            Grid.SetColumn(when, 3);
            row.Children.Add(away);
            row.Children.Add(score);
            row.Children.Add(home);
            row.Children.Add(when);
            card.Child = row;
            return card;
        }
    }
}
