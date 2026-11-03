using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TimePlanner.Core;

namespace TimePlanner.App
{
    public class NbaReminderWindow : Window
    {
        StackPanel games;
        TextBlock note;

        public static void ShowTomorrow()
        {
            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    List<NbaGame> all = NbaLive.TodayAndTomorrow();
                    List<NbaGame> tomorrow = new List<NbaGame>();
                    for (int i = 0; i < all.Count; i++)
                        if (all[i].DayLabel == "明天") tomorrow.Add(all[i]);
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        new NbaReminderWindow(tomorrow).Show();
                    }));
                }
                catch (Exception)
                {
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        new NbaReminderWindow(null).Show();
                    }));
                }
            });
        }

        NbaReminderWindow(List<NbaGame> tomorrow)
        {
            Title = "明日 NBA 赛程";
            Width = 500;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height - 60;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Theme.B(Colors.Transparent);
            ShowInTaskbar = false;
            Topmost = true;

            Border card = Ui.Round(12, Theme.B(Theme.Panel), Theme.B(Theme.Border), 1);
            card.Padding = new Thickness(18, 15, 18, 16);
            StackPanel root = new StackPanel();
            Grid header = new Grid();
            TextBlock title = Ui.Txt("明日 NBA 赛程", 18, Theme.B(Theme.Text), true);
            header.Children.Add(title);
            Border close = Ui.IconButton("close", 28, 12, delegate() { Close(); }, "关闭");
            close.HorizontalAlignment = HorizontalAlignment.Right;
            header.Children.Add(close);
            root.Children.Add(header);
            note = Ui.Txt("中国标准时间 · 正在获取数据", 11.5, Theme.B(Theme.TextFaint), false);
            note.Margin = new Thickness(0, 5, 0, 10);
            root.Children.Add(note);
            games = new StackPanel();
            root.Children.Add(games);
            Border ok = Ui.TextButton("知道了", delegate() { Close(); }, false);
            ok.HorizontalAlignment = HorizontalAlignment.Right;
            ok.Margin = new Thickness(0, 12, 0, 0);
            root.Children.Add(ok);
            card.Child = root;
            Content = card;
            Paint(tomorrow);
        }

        void Paint(List<NbaGame> tomorrow)
        {
            games.Children.Clear();
            if (tomorrow == null)
            {
                note.Text = "网络暂时不可用，请稍后从 NBA 小窗手动刷新";
                return;
            }
            note.Text = "中国标准时间 · 明天共 " + tomorrow.Count + " 场";
            if (tomorrow.Count == 0)
            {
                games.Children.Add(Ui.Txt("明天没有 NBA 比赛", 13, Theme.B(Theme.TextMuted), false));
                return;
            }
            for (int i = 0; i < tomorrow.Count; i++)
            {
                NbaGame game = tomorrow[i];
                Border row = Ui.Round(7, Theme.B(Theme.PanelSoft), Theme.B(Theme.Border), 1);
                row.Padding = new Thickness(10, 7, 10, 7);
                row.Margin = new Thickness(0, 0, 0, 5);
                Grid grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                TextBlock time = Ui.Txt(game.Start.ToString("HH:mm"), 12, Theme.B(Theme.Accent), true);
                TextBlock away = Ui.Txt(game.Away, 12.5, Theme.B(Theme.Text), true);
                TextBlock vs = Ui.Txt("vs", 11, Theme.B(Theme.TextFaint), false);
                TextBlock home = Ui.Txt(game.Home, 12.5, Theme.B(Theme.Text), true);
                home.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(time, 0);
                Grid.SetColumn(away, 1);
                Grid.SetColumn(vs, 2);
                Grid.SetColumn(home, 3);
                grid.Children.Add(time);
                grid.Children.Add(away);
                grid.Children.Add(vs);
                grid.Children.Add(home);
                row.Child = grid;
                games.Children.Add(row);
            }
        }
    }
}
