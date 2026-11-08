using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Reflection;
using TimePlanner.Core;

namespace TimePlanner.App
{
    public sealed class ReminderWindow : Window
    {
        readonly Action<bool> animateModel;
        readonly RotateTransform3D rotateX;
        readonly RotateTransform3D rotateY;
        readonly Image blast;
        readonly Viewport3D viewport;
        readonly DispatcherTimer blastTimer = new DispatcherTimer();
        int blastFrame;
        TextBlock explodeLabel;
        Point dragStart;
        Point lastPoint;
        bool dragging;
        bool moved;
        bool exploded;

        public static void ShowReminder(ReminderItem reminder, DateTime firedAt)
        {
            ReminderWindow window = new ReminderWindow(reminder, firedAt);
            window.Show();
            window.Activate();
        }

        ReminderWindow(ReminderItem reminder, DateTime firedAt)
        {
            Title = "事件提醒";
            Width = 760;
            Height = 500;
            MinWidth = 620;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Theme.B(Colors.Transparent);
            ShowInTaskbar = true;
            Topmost = true;
            blastTimer.Interval = TimeSpan.FromSeconds(1.0 / 24);
            blastTimer.Tick += delegate
            {
                if (blastFrame >= 30) { blastTimer.Stop(); Close(); return; }
                ShowBlastFrame(blastFrame++);
            };
            Closed += delegate { blastTimer.Stop(); };

            Border card = Ui.Round(12, Theme.B(Theme.Panel), Theme.B(Theme.Border), 1);
            card.Padding = new Thickness(20);
            Grid layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition());
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 18, 12) };
            TextBlock label = Ui.Txt("事件提醒", 15, Theme.B(Theme.Accent), true);
            text.Children.Add(label);
            TextBlock title = Ui.Txt(reminder.Title, 24, Theme.B(Theme.Text), true);
            title.TextWrapping = TextWrapping.Wrap;
            title.Margin = new Thickness(0, 12, 0, 10);
            text.Children.Add(title);
            TextBlock due = Ui.Txt(firedAt.ToString("yyyy年M月d日 HH:mm"), 13, Theme.B(Theme.TextMuted), false);
            text.Children.Add(due);
            Grid.SetRow(text, 1);
            layout.Children.Add(text);

            Model3DGroup model = PotatoModel.Load(out animateModel);
            ModelVisual3D visual = new ModelVisual3D();
            visual.Content = model;

            Transform3DGroup viewTransform = new Transform3DGroup();
            rotateY = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), -18));
            rotateX = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), -7));
            viewTransform.Children.Add(rotateY);
            viewTransform.Children.Add(rotateX);
            visual.Transform = viewTransform;

            viewport = new Viewport3D
            {
                ClipToBounds = true,
                Camera = new PerspectiveCamera(new Point3D(0, 0, 3.8), new Vector3D(0, 0, -1),
                    new Vector3D(0, 1, 0), 42)
            };
            Border modelFrame = Ui.Round(8, Theme.B(Theme.PanelSoft), Theme.B(Theme.Border), 1);
            Grid stage = new Grid { ClipToBounds = true };
            stage.Children.Add(viewport);
            blast = new Image { IsHitTestVisible = false, Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed };
            stage.Children.Add(blast);
            modelFrame.Child = stage;
            Grid.SetColumn(modelFrame, 1);
            Grid.SetRow(modelFrame, 1);
            Model3DGroup lighting = new Model3DGroup();
            lighting.Children.Add(new AmbientLight(Color.FromRgb(155, 155, 155)));
            lighting.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-1, -2, -3)));
            ModelVisual3D lights = new ModelVisual3D { Content = lighting };
            viewport.Children.Add(lights);
            viewport.Children.Add(visual);
            viewport.MouseLeftButtonDown += OnModelMouseDown;
            viewport.MouseMove += OnModelMouseMove;
            viewport.MouseLeftButtonUp += OnModelMouseUp;
            viewport.MouseWheel += delegate(object sender, MouseWheelEventArgs e)
            {
                PerspectiveCamera camera = viewport.Camera as PerspectiveCamera;
                if (camera != null) camera.FieldOfView = Math.Max(24, Math.Min(65, camera.FieldOfView - e.Delta / 120.0 * 2));
            };
            layout.Children.Add(modelFrame);

            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            explodeLabel = Ui.Txt("爆炸", 13, Theme.B(Theme.OnAccent), true);
            Border explode = Ui.TextButton("点击模型爆炸", ToggleExplosion, true);
            explode.Child = explodeLabel;
            Border close = Ui.TextButton("知道了", delegate { Close(); }, false);
            close.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(explode);
            actions.Children.Add(close);
            Grid.SetRow(actions, 2);
            Grid.SetColumnSpan(actions, 2);
            layout.Children.Add(actions);

            Border closeIcon = Ui.IconButton("close", 28, 12, delegate { Close(); }, "关闭提醒");
            closeIcon.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumnSpan(closeIcon, 2);
            layout.Children.Add(closeIcon);
            card.Child = layout;
            Content = card;
        }

        void OnModelMouseDown(object sender, MouseButtonEventArgs e)
        {
            dragStart = e.GetPosition(this);
            lastPoint = dragStart;
            moved = false;
            dragging = true;
            ((UIElement)sender).CaptureMouse();
        }

        void OnModelMouseMove(object sender, MouseEventArgs e)
        {
            if (!dragging || e.LeftButton != MouseButtonState.Pressed) return;
            Point current = e.GetPosition(this);
            double dx = current.X - lastPoint.X;
            double dy = current.Y - lastPoint.Y;
            if (Math.Abs(current.X - dragStart.X) + Math.Abs(current.Y - dragStart.Y) > 4)
                moved = true;
            if (Math.Abs(dx) + Math.Abs(dy) > 2)
            {
                AxisAngleRotation3D y = rotateY.Rotation as AxisAngleRotation3D;
                AxisAngleRotation3D x = rotateX.Rotation as AxisAngleRotation3D;
                y.Angle += dx * 0.7;
                x.Angle = Math.Max(-75, Math.Min(75, x.Angle + dy * 0.7));
                lastPoint = current;
            }
        }

        void OnModelMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            ((UIElement)sender).ReleaseMouseCapture();
            if (!moved)
                ToggleExplosion();
        }

        void ToggleExplosion()
        {
            if (exploded) return;
            exploded = true;
            viewport.Visibility = Visibility.Hidden;
            blast.Visibility = Visibility.Visible;
            explodeLabel.Text = "播放原爆炸动画";
            ShowBlastFrame(0);
            blastFrame = 1;
            blastTimer.Start();
        }

        void ShowBlastFrame(int frame)
        {
            string name = "TimePlanner.PotatoBoom.b" + frame.ToString("00") + ".png";
            using (System.IO.Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null) throw new System.IO.InvalidDataException("缺少原爆炸动画帧：" + name);
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                blast.Source = image;
            }
        }
    }
}
