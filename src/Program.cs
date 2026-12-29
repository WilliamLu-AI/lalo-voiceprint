using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

[assembly: AssemblyTitle("Lalo 声纹录制 · WebRTC")]
[assembly: AssemblyProduct("Lalo Voiceprint")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace Lalo.Voiceprint
{
    internal sealed class Program
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var window = LoadWindow("MainWindow.xaml");
            new Program(window);
            app.Run(window);
        }

        private static Window LoadWindow(string name)
        {
            using (var view = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                return (Window)XamlReader.Load(view);
        }

        private readonly Window window;
        private readonly Window floating;
        private readonly NoiseControls noise;
        private Window VisibleWindow { get { return floating.IsVisible ? floating : window; } }
        private readonly ComboBox devices;
        private readonly Button record, refresh, locate;
        private readonly TextBlock status, action, time, tenths, location;
        private readonly Border glyph;
        private readonly Ellipse dot;
        private readonly Rectangle[] bars = new Rectangle[80];
        private readonly string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        private CancellationTokenSource session;
        private string savedFile;
        private bool closing;

        private Program(Window window)
        {
            this.window = window;
            devices = (ComboBox)window.FindName("Device");
            record = (Button)window.FindName("Record");
            refresh = (Button)window.FindName("Refresh");
            locate = (Button)window.FindName("Locate");
            action = (TextBlock)window.FindName("Action");
            location = (TextBlock)window.FindName("Location");
            status = (TextBlock)window.FindName("Status");
            time = (TextBlock)window.FindName("Time");
            tenths = (TextBlock)window.FindName("Tenths");
            glyph = (Border)window.FindName("Glyph");
            dot = (Ellipse)window.FindName("Dot");
            var wave = (Panel)window.FindName("Wave");
            var ink = Brush("#6FD8E8");
            for (int i = 0; i < bars.Length; i++)
            {
                bars[i] = new Rectangle {
                    Width = 3, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = ink,
                    VerticalAlignment = VerticalAlignment.Center, Opacity = 0.5
                };
                wave.Children.Add(bars[i]);
            }
            location.ToolTip = desktop;
            RefreshDevices();
            refresh.Click += delegate { RefreshDevices(); };
            record.Click += OnRecord;
            locate.Click += OnLocate;
            window.Closing += OnClosing;

            floating = LoadWindow("FloatingBar.xaml");
            noise = new NoiseControls(window, floating);
            floating.DataContext = new { Record = record, Action = action, Dot = dot, Glyph = glyph,
                                         Status = status, Time = time, Tenths = tenths };
            ((Button)window.FindName("Float")).Click += ShowFloating;
            ((Button)floating.FindName("FloatRecord")).Click += OnRecord;
            ((Button)floating.FindName("Restore")).Click += delegate
            {
                window.Show();
                window.Activate();
                floating.Hide();
            };
            ((Button)floating.FindName("Exit")).Click += delegate { window.Close(); };
            ((Grid)floating.FindName("DragArea")).MouseLeftButtonDown += delegate { floating.DragMove(); };
            floating.Closing += delegate(object sender, CancelEventArgs e)
            {
                // Alt+F4 must finish the same recording as the main window's close button.
                if (closing && session == null) return;
                e.Cancel = true;
                if (!closing) window.Dispatcher.BeginInvoke(new Action(window.Close));
            };
        }

        private void ShowFloating(object sender, RoutedEventArgs e)
        {
            if (!floating.IsLoaded)
            {
                var source = (HwndSource)PresentationSource.FromVisual(window);
                var area = System.Windows.Forms.Screen.FromHandle(source.Handle).WorkingArea;
                var corner = source.CompositionTarget.TransformFromDevice.Transform(new Point(area.Right, area.Top));
                floating.Left = corner.X - floating.Width - 18;
                floating.Top = corner.Y + 72;
            }
            floating.Show();
            window.Hide();
        }

        private static Brush Brush(string color)
        {
            return (Brush)new BrushConverter().ConvertFromString(color);
        }

        private void RefreshDevices()
        {
            var selected = devices.SelectedItem as AudioInput.Device;
            var list = AudioInput.Devices().ToList();
            devices.ItemsSource = list;
            devices.SelectedItem = list.FirstOrDefault(d => selected != null && d.Name == selected.Name) ?? list[0];
        }

        private void DisplayTime(long samples)
        {
            long ticks = samples * 10 / AudioInput.Rate;
            time.Text = string.Format("{0:00}:{1:00}", ticks / 600, ticks / 10 % 60);
            tenths.Text = "." + ticks % 10;
        }

        private void ShowFrame(long samples, int peak)
        {
            DisplayTime(samples);
            for (int i = 0; i < bars.Length - 1; i++)
            {
                bars[i].Height = bars[i + 1].Height;
                bars[i].Opacity = bars[i + 1].Opacity;
            }
            var last = bars[bars.Length - 1];
            last.Height = 3 + 51 * Math.Sqrt(peak / 32768.0);
            last.Opacity = peak == 0 ? 0.5 : 1;
        }

        private void SetButton(string label, bool active)
        {
            action.Text = label;
            System.Windows.Automation.AutomationProperties.SetName(record, label);
            record.Background = Brush(active ? "#CD3345" : "#315BD9");
            glyph.CornerRadius = new CornerRadius(active ? 3 : 8);
            devices.IsEnabled = refresh.IsEnabled = !active;
            noise.SetRecording(active);
        }

        private void Stop()
        {
            record.IsEnabled = false;
            status.Text = "正在保存";
            session.Cancel();
        }

        private async void OnRecord(object sender, RoutedEventArgs e)
        {
            if (session != null)
            {
                Stop();
                return;
            }

            var selected = (AudioInput.Device)devices.SelectedItem;
            var recording = new Recording();
            int targetDb = noise.TargetDb;
            var source = new CancellationTokenSource();
            session = source;
            savedFile = null;
            status.Text = "录音中";
            dot.Fill = Brush("#FF6677");
            SetButton("停止并保存", true);
            DisplayTime(0);
            foreach (var bar in bars) { bar.Height = 3; bar.Opacity = 0.5; }
            location.Text = "停止后自动保存到桌面";
            location.ToolTip = desktop;
            locate.Content = "打开桌面";

            try
            {
                await Task.Run(() => recording.Capture(selected.Id, desktop, targetDb, source.Token,
                    (samples, peak) => window.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (session == source) ShowFrame(samples, peak);
                    }))));
                savedFile = recording.FilePath;
                DisplayTime(recording.SampleCount);
                location.Text = System.IO.Path.GetFileName(savedFile);
                location.ToolTip = savedFile;
                locate.Content = "查看文件";
                status.Text = "已保存到桌面";
                dot.Fill = Brush("#51DAB0");
                if (recording.Warning != null)
                    MessageBox.Show(VisibleWindow, recording.Warning + "\n已保存采集到的音频。", "录音提示",
                                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception error)
            {
                closing = false;
                status.Text = "未保存";
                dot.Fill = Brush("#FFBD61");
                location.Text = "录音将保存到桌面";
                MessageBox.Show(VisibleWindow, error.Message, "录音未保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                source.Dispose();
                session = null;
                SetButton(savedFile == null ? "开始录音" : "再录一段", false);
                record.IsEnabled = true;
                if (closing) window.Close();
            }
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            closing = true;
            if (session == null) return;
            e.Cancel = true;
            Stop();
        }

        private void OnLocate(object sender, RoutedEventArgs e)
        {
            try
            {
                string target = File.Exists(savedFile) ? "/select,\"" + savedFile + "\"" : "\"" + desktop + "\"";
                Process.Start("explorer.exe", target);
            }
            catch (Win32Exception error)
            {
                MessageBox.Show(VisibleWindow, error.Message, "无法打开桌面");
            }
        }
    }
}
