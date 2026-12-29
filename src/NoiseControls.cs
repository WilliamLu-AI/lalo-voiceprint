using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Lalo.Voiceprint
{
    internal sealed class NoiseControls
    {
        private readonly ListBox options;
        private readonly Button compact;
        private readonly TextBlock compactLevel, hint;
        private readonly ContextMenu menu = new ContextMenu();
        private bool saved = true;
        public int TargetDb { get; private set; }

        public NoiseControls(Window main, Window floating)
        {
            options = (ListBox)main.FindName("Noise");
            hint = (TextBlock)main.FindName("NoiseHint");
            compact = (Button)floating.FindName("FloatNoise");
            compactLevel = (TextBlock)floating.FindName("FloatLevel");
            TargetDb = NoiseSettings.Load();
            options.ItemsSource = NoiseSettings.Levels.Select(NoiseSettings.Label).ToArray();
            options.SelectedIndex = Array.IndexOf(NoiseSettings.Levels, TargetDb);

            menu.PlacementTarget = compact;
            menu.Placement = PlacementMode.Bottom;
            foreach (int db in NoiseSettings.Levels)
            {
                int index = menu.Items.Count;
                var item = new MenuItem { Header = NoiseSettings.Label(db), MinWidth = 114 };
                item.Click += delegate { options.SelectedIndex = index; };
                menu.Items.Add(item);
            }
            UpdateControls();
            compact.Click += delegate { menu.IsOpen = true; };
            options.SelectionChanged += delegate
            {
                if (options.SelectedIndex < 0)
                {
                    options.SelectedIndex = Array.IndexOf(NoiseSettings.Levels, TargetDb);
                    return;
                }
                TargetDb = NoiseSettings.Levels[options.SelectedIndex];
                saved = NoiseSettings.Save(TargetDb);
                UpdateControls();
            };
            ((Button)main.FindName("Notice")).Click += delegate { ShowNotices(main); };
        }

        private void UpdateControls()
        {
            compactLevel.Text = NoiseSettings.Label(TargetDb);
            for (int i = 0; i < menu.Items.Count; ++i)
                ((MenuItem)menu.Items[i]).IsChecked = i == options.SelectedIndex;
            hint.Text = saved ? "目标衰减" : "设置仅本次有效";
        }

        public void SetRecording(bool recording)
        {
            if (recording) menu.IsOpen = false;
            options.IsEnabled = compact.IsEnabled = !recording;
            hint.Text = recording ? "录音结束后可调整" : saved ? "目标衰减" : "设置仅本次有效";
        }

        private static void ShowNotices(Window owner)
        {
            var assembly = Assembly.GetExecutingAssembly();
            using (var license = new StreamReader(assembly.GetManifestResourceStream("WebRtc.LICENSE")))
            using (var patents = new StreamReader(assembly.GetManifestResourceStream("WebRtc.PATENTS")))
            {
                new Window
                {
                    Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Title = "WebRTC · 第三方许可", Width = 570, Height = 440,
                    Content = new TextBox {
                        IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(16),
                        Text = license.ReadToEnd() + "\n\n" + patents.ReadToEnd()
                    }
                }.ShowDialog();
            }
        }
    }
}
