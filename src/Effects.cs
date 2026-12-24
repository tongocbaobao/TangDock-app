// Themes, sounds and the water ripple shown when an icon is clicked.
using System;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace TangDock
{
    class Theme
    {
        public string Name, Back, Back2, Border, Accent;
        public int Opacity, Corner;

        public static readonly Theme[] All =
        {
            New("Mặc định", "#1E1E22", "", "#5AFFFFFF", "#00BFFF", 84, 16),
            New("Kính đen", "#000000", "", "#33FFFFFF", "#FFFFFF", 45, 22),
            New("Đại dương", "#14507A", "#0A1A33", "#7066D9FF", "#66D9FF", 90, 18),
            New("Hoàng hôn", "#7A2F4F", "#2A1433", "#70FFB27A", "#FFB27A", 90, 18),
            New("Rừng", "#1F4D3A", "#0E2119", "#6090E8A8", "#90E8A8", 90, 12),
            New("Neon", "#12081F", "", "#FFFF2BD6", "#39FF14", 92, 10),
            New("Phẳng vuông", "#2B2B2B", "", "#00000000", "#FFB020", 100, 0)
        };

        static Theme New(string name, string back, string back2, string border, string accent, int opacity, int corner)
        {
            return new Theme { Name = name, Back = back, Back2 = back2, Border = border, Accent = accent, Opacity = opacity, Corner = corner };
        }

        public void ApplyTo(Config c)
        {
            c.Theme = Name;
            c.BackColor = Back;
            c.BackColor2 = Back2;
            c.BorderColor = Border;
            c.AccentColor = Accent;
            c.BackOpacity = Opacity;
            c.Corner = Corner;
        }

        public static Color Parse(string text, Color fallback)
        {
            if (String.IsNullOrEmpty(text)) return fallback;
            try { return (Color)ColorConverter.ConvertFromString(text); }
            catch (Exception) { return fallback; }
        }
    }

    // Short tones generated in memory, so no sound files have to ship with the dock.
    static class Sound
    {
        static SoundPlayer player;
        static string loaded;

        public static void Click(Config c)
        {
            if (c.Sounds) Play(c.ClickSound, 520, 880, 260, c.SoundVolume);
        }

        public static void Hover(Config c)
        {
            if (c.Sounds && c.HoverSound) Play("", 1100, 1200, 70, c.SoundVolume / 2);
        }

        static void Play(string file, int from, int to, int ms, int volume)
        {
            try
            {
                bool custom = !String.IsNullOrEmpty(file) && File.Exists(file);
                string key = custom ? file : from + "/" + to + "/" + ms + "/" + volume;
                if (key != loaded)
                {
                    player = custom ? new SoundPlayer(file) : new SoundPlayer(Tone(from, to, ms, volume));
                    player.Load();
                    loaded = key;
                }
                player.Play();
            }
            // No sound device or an unreadable file must not disturb the dock.
            catch (Exception) { }
        }

        static Stream Tone(int from, int to, int ms, int volume)
        {
            const int rate = 22050;
            int samples = rate * ms / 1000;
            MemoryStream m = new MemoryStream();
            BinaryWriter w = new BinaryWriter(m);
            w.Write("RIFF".ToCharArray()); w.Write(36 + samples * 2); w.Write("WAVEfmt ".ToCharArray());
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(samples * 2);
            double phase = 0;
            for (int i = 0; i < samples; i++)
            {
                double t = (double)i / samples;
                phase += 2 * Math.PI * (from + (to - from) * t) / rate;
                // Fade in and out so the tone does not click.
                double envelope = Math.Min(1, t * 20) * (1 - t);
                w.Write((short)(Math.Sin(phase) * envelope * 26000 * volume / 100));
            }
            m.Position = 0;
            return m;
        }
    }

    public partial class DockWindow
    {
        // Drawn over the dock and ignored by the mouse.
        readonly Canvas ripples = new Canvas { IsHitTestVisible = false };

        void Ripple(FrameworkElement cell)
        {
            if (!config.WaterRipple || !config.Animations || !cell.IsDescendantOf(panel)) return;
            Point center = cell.TranslatePoint(new Point(cell.ActualWidth / 2, config.IconSize / 2.0), ripples);
            Color color = Theme.Parse(config.AccentColor, Colors.DeepSkyBlue);
            double size = config.IconSize * 2.2;
            for (int i = 0; i < 3; i++)
            {
                Ellipse ring = new Ellipse { Width = size, Height = size, Stroke = new SolidColorBrush(color), StrokeThickness = 2.5, Opacity = 0 };
                ScaleTransform scale = new ScaleTransform(0.2, 0.2);
                ring.RenderTransformOrigin = new Point(0.5, 0.5);
                ring.RenderTransform = scale;
                Canvas.SetLeft(ring, center.X - size / 2);
                Canvas.SetTop(ring, center.Y - size / 2);
                ripples.Children.Add(ring);

                TimeSpan delay = TimeSpan.FromMilliseconds(i * 130), length = TimeSpan.FromMilliseconds(600);
                DoubleAnimation grow = new DoubleAnimation(0.2, 1, length) { BeginTime = delay, EasingFunction = new QuadraticEase() };
                DoubleAnimation fade = new DoubleAnimation(0.85, 0, length) { BeginTime = delay };
                Ellipse done = ring;
                fade.Completed += delegate { ripples.Children.Remove(done); };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                ring.BeginAnimation(OpacityProperty, fade);
            }
        }
    }
}
