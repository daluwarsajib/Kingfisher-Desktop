using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Desktop Kingfisher")]
[assembly: AssemblyProduct("Desktop Kingfisher")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace Kingfisher
{
    internal sealed class Settings
    {
        static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Kingfisher", "settings.ini");
        public bool Sound = true, OnTop = true;
        public double Size = .8;
        public int Birds = 1;
        public Activity Activity = Activity.Normal;

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var p = line.Split('=');
                    if (p.Length != 2) continue;
                    switch (p[0])
                    {
                        case "sound": s.Sound = p[1] == "1"; break;
                        case "ontop": s.OnTop = p[1] == "1"; break;
                        case "size": if (int.TryParse(p[1], out int size) && size is >= 30 and <= 300) s.Size = size / 100.0; break;
                        case "birds": if (int.TryParse(p[1], out int birds) && birds is >= 1 and <= Flock.Most) s.Birds = birds; break;
                        case "activity": if (Enum.TryParse(p[1], out Activity a) && Enum.IsDefined(typeof(Activity), a)) s.Activity = a; break;
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* first run: defaults */ }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllLines(FilePath, new[] { $"sound={(Sound ? 1 : 0)}", $"ontop={(OnTop ? 1 : 0)}", $"size={(int)Math.Round(Size * 100)}", $"activity={Activity}", $"birds={Birds}" });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* not worth interrupting anyone */ }
        }
    }

    /// <summary>One bird on the desktop: draws it and passes on the mouse.</summary>
    internal sealed class BirdWindow : Form
    {
        readonly Settings settings;
        readonly Sprites sprites;
        readonly System.Windows.Forms.Timer timer = new();
        readonly Stopwatch clock = Stopwatch.StartNew();
        (int Frame, bool Flip, int Side, Point At) shown;
        Point pressed;
        Size grip;
        bool down;

        public Bird Bird { get; }

        /// <param name="delay">Milliseconds before the bird flies in.</param>
        public BirdWindow(Settings settings, Sprites sprites, Bird bird, Icon icon, int delay)
        {
            this.settings = settings;
            this.sprites = sprites;
            Bird = bird;
            Text = "Desktop Kingfisher";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-1000, -1000);
            TopMost = settings.OnTop;
            Icon = icon;
            World.Birds.Add(Handle);
            Rescale();
            timer.Interval = Math.Max(15, delay);
            timer.Tick += (_, _) => Step();
            timer.Start();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int Layered = 0x80000, ToolWindow = 0x80, NoActivate = 0x8000000;
                var p = base.CreateParams;
                p.ExStyle |= Layered | ToolWindow | NoActivate;
                return p;
            }
        }

        protected override bool ShowWithoutActivation => true;

        void Rescale() => Bird.Scale = settings.Size * Native.GetDpiForWindow(Handle) / 96.0;

        void Step()
        {
            double ms = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            if (down && Bird.Held)
            {
                Bird.X = Cursor.Position.X - grip.Width;
                Bird.Y = Cursor.Position.Y - grip.Height;
            }
            Bird.Advance(ms);
            if (Bird.OrdersDone || Bird.Gone) { Close(); return; }
            Rescale();
            double drop = Bird.Hanging ? Sprites.FootY - Sprites.HangY : 0;
            var at = new Point(
                (int)Math.Round(Bird.X - Sprites.FootX * Bird.Scale),
                (int)Math.Round(Bird.Y - (Sprites.FootY - drop) * Bird.Scale));
            int side = Sprites.Side(Bird.Scale);
            var now = (Bird.Frame, Bird.FacingRight, side, at);
            if (shown != now)
            {
                Native.Paint(Handle, sprites.Get(now.Frame, now.FacingRight, now.side), at, now.side);
                shown = now;
            }
            int interval = Bird.Resting ? 50 : 15;
            if (timer.Interval != interval) timer.Interval = interval;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            down = true;
            pressed = Cursor.Position;
            grip = new Size(pressed.X - (int)Bird.X, pressed.Y - (int)Bird.Y);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = Cursor.Position;
            if (down && !Bird.Held && Math.Abs(p.X - pressed.X) + Math.Abs(p.Y - pressed.Y) > 6) Bird.Grab();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !down) return;
            down = false;
            if (Bird.Held) Bird.Release(); else Bird.Poke();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (down && !Capture) { down = false; if (Bird.Held) Bird.Release(); }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Dispose();
            World.Birds.Remove(Handle);
            base.OnFormClosed(e);
        }
    }

    /// <summary>All the birds, and what they share: settings, artwork, voice, menus and the tray icon.</summary>
    internal sealed class Flock : ApplicationContext
    {
        public const int Most = 10;
        const string HomePage = "https://github.com/daluwarsajib/Kingfisher-Desktop";
        readonly Settings settings = Settings.Load();
        readonly Sprites sprites = new();
        readonly Voice voice = new();
        readonly Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        readonly List<BirdWindow> windows = new();
        readonly List<Bird> birds = new();
        readonly NotifyIcon tray;
        readonly ContextMenuStrip birdMenu;
        readonly string[]? orders;

        public Flock(string[]? orders, int? count)
        {
            this.orders = orders;
            birdMenu = BuildMenu(forOne: true);
            tray = new NotifyIcon { Icon = icon, Text = "Desktop Kingfisher", ContextMenuStrip = BuildMenu(forOne: false), Visible = orders == null };
            Resize(count ?? (orders == null ? settings.Birds : 1));
        }

        /// <summary>New birds fly in one after another; surplus ones fly away.</summary>
        void Resize(int count)
        {
            var staying = birds.Where(b => !b.Leaving).ToList();
            for (int i = staying.Count; i < count; i++) Add((i - staying.Count) * 700);
            foreach (var bird in staying.Skip(count)) bird.Leave();
        }

        void Add(int delay)
        {
            var bird = new Bird(birds) { Activity = settings.Activity, Orders = orders == null ? null : new(orders) };
            bird.Sing = () => { if (settings.Sound && orders == null) voice.Call(); };
            var window = new BirdWindow(settings, sprites, bird, icon, delay) { ContextMenuStrip = birdMenu };
            window.FormClosed += (_, _) =>
            {
                birds.Remove(bird);
                windows.Remove(window);
                if (windows.Count == 0) ExitThread();
            };
            birds.Add(bird);
            windows.Add(window);
            window.Show();
        }

        static void OpenHomePage()
        {
            try { Process.Start(new ProcessStartInfo(HomePage) { UseShellExecute = true })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception) { /* no default browser */ }
        }

        /// <param name="forOne">The menu on a bird gives orders to that bird; the tray's gives them to all.</param>
        ContextMenuStrip BuildMenu(bool forOne)
        {
            BirdWindow? clicked = null;
            var menu = new ContextMenuStrip();
            ToolStripMenuItem Sub(string text) { var i = new ToolStripMenuItem(text); menu.Items.Add(i); return i; }
            void Choice(ToolStripMenuItem parent, string text, Func<bool> on, Action set)
            {
                var item = new ToolStripMenuItem(text, null, (_, _) => { set(); settings.Save(); });
                parent.DropDownItems.Add(item);
                menu.Opening += (_, _) => item.Checked = on();
            }

            var act = Sub("Do something");
            foreach (var (id, label) in Bird.Actions)
                act.DropDownItems.Add(label, null, (_, _) =>
                {
                    foreach (var b in birds)
                        if (!b.Leaving && !b.Held && (!forOne || b == clicked?.Bird)) b.Do(id);
                });
            var number = Sub("Number of birds");
            for (int i = 1; i <= Most; i++)
            {
                int n = i;
                Choice(number, n.ToString(), () => settings.Birds == n, () => Resize(settings.Birds = n));
            }
            var size = Sub("Size");
            foreach (var (label, value) in new[] { ("Small", .55), ("Medium", .8), ("Large", 1.2) })
                Choice(size, label, () => settings.Size == value, () => { settings.Size = value; sprites.Clear(); });
            var mood = Sub("Activity");
            foreach (var a in new[] { Activity.Calm, Activity.Normal, Activity.Lively })
                Choice(mood, a.ToString(), () => settings.Activity == a, () => { settings.Activity = a; foreach (var b in birds) b.Activity = a; });

            menu.Items.Add(new ToolStripSeparator());
            var sound = new ToolStripMenuItem("Bird calls", null, (_, _) => { settings.Sound = !settings.Sound; settings.Save(); });
            var top = new ToolStripMenuItem("Keep on top", null, (_, _) =>
            {
                settings.OnTop = !settings.OnTop;
                foreach (var w in windows) w.TopMost = settings.OnTop;
                settings.Save();
            });
            menu.Items.Add(sound);
            menu.Items.Add(top);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("GitHub", null, (_, _) => OpenHomePage());
            menu.Items.Add("Exit", null, (_, _) => { foreach (var w in windows.ToList()) w.Close(); });
            menu.Opening += (_, _) =>
            {
                clicked = menu.SourceControl as BirdWindow;
                act.Text = !forOne && birds.Count > 1 ? "Everyone, do something" : "Do something";
                sound.Checked = settings.Sound;
                top.Checked = settings.OnTop;
                if (clicked != null) Native.SetForegroundWindow(clicked.Handle); // so that clicking elsewhere closes the menu
            };
            return menu;
        }

        protected override void ExitThreadCore()
        {
            tray.Dispose();
            sprites.Dispose();
            base.ExitThreadCore();
        }
    }

    internal static class Program
    {
        /// <summary>"--do fly,fish,hang [birds]" performs those actions silently and exits; used for testing.</summary>
        [STAThread]
        static void Main(string[] args)
        {
            var orders = args.Length >= 2 && args[0] == "--do" ? args[1].Split(',') : null;
            int? count = orders != null && args.Length > 2 && int.TryParse(args[2], out int n) ? Math.Max(1, Math.Min(Flock.Most, n)) : null;
            using var once = new Mutex(true, "Local\\DesktopKingfisher", out bool first);
            if (orders == null && !first) return;
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.Run(new Flock(orders, count));
        }
    }
}
