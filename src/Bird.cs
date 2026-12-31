using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace Kingfisher
{
    internal enum Activity { Calm, Normal, Lively }

    /// <summary>Show a frame for a while. Behaviours are iterators that yield these.</summary>
    internal readonly record struct Pose(int Frame, int Ms);

    internal sealed class Bird
    {
        const int Tick = 16, Blink = 81, Asleep = 82;
        static readonly int[] Flap = { 5, 6, 7, 6 }, FlapFish = { 53, 55, 54, 55 };
        static readonly int[] Hover = { 10, 13, 11, 12 }, HoverDown = { 15, 17, 16, 14 }, HoverFish = { 75, 78, 76, 77 };

        // One generator for the whole flock: separate ones made in the same instant would act in unison.
        static readonly Random random = new(Guid.NewGuid().GetHashCode());
        readonly IReadOnlyList<Bird> flock;
        IEnumerator<Pose> script;
        double wait;
        int exposureCheck;

        /// <summary>Feet position in screen pixels.</summary>
        public double X, Y;
        public double Scale = 1;
        public bool FacingRight, Hanging;
        public int Frame { get; private set; } = 5;
        public Surface? Perch { get; private set; }
        public bool Held { get; private set; }
        public Activity Activity = Activity.Normal;
        public Action Sing = () => { };
        /// <summary>When set, the script to run instead of choosing at random; null ends the queue.</summary>
        public Queue<string>? Orders;
        public bool OrdersDone { get; private set; }
        /// <summary>Told to go: it flies off the desktop, then Gone turns true.</summary>
        public bool Leaving { get; private set; }
        public bool Gone { get; private set; }
        /// <summary>True when nothing is moving, so the caller can tick slowly.</summary>
        public bool Resting => Perch != null && !Held && wait > 60;

        public static readonly (string Id, string Label)[] Actions =
        {
            ("fly", "Fly somewhere"), ("walk", "Walk"), ("fish", "Catch a fish"), ("chase", "Chase the mouse"),
            ("hang", "Hang upside down"), ("preen", "Preen"), ("look", "Look around"), ("sing", "Sing"), ("sleep", "Sleep"),
        };

        /// <param name="flock">All birds, this one included; read whenever it needs to know who is nearby.</param>
        public Bird(IReadOnlyList<Bird> flock)
        {
            this.flock = flock;
            script = Arrive().GetEnumerator();
        }

        double Height => 85 * Scale;
        double Margin => 45 * Scale;
        double Rand(double lo, double hi) => lo + random.NextDouble() * (hi - lo);
        bool Chance(double p) => random.NextDouble() < p;

        // ---- engine ----

        public void Advance(double ms)
        {
            if (Held) { FlapInHand(ms); return; }
            FollowPerch(ms);
            wait -= Math.Min(ms, 250);
            while (wait <= 0)
            {
                if (!script.MoveNext()) { Begin(Next()); continue; }
                Frame = script.Current.Frame;
                wait += script.Current.Ms;
            }
        }

        void Begin(IEnumerable<Pose> next)
        {
            script = next.GetEnumerator();
            Hanging = false;
        }

        void Interrupt(IEnumerable<Pose> next) { Begin(next); wait = 0; }

        public void Do(string id) => Interrupt(Action(id));

        public void Leave()
        {
            Leaving = true;
            if (!Held) Interrupt(Depart());
        }

        IEnumerable<Pose> Action(string id) => id switch
        {
            "fly" => FlyTo(PickPerch()), "walk" => Walk(), "fish" => Fish(), "chase" => Chase(), "hang" => Hang(),
            "preen" => Preen(), "look" => LookAround(), "sing" => Chirp(), "sleep" => Sleep(), _ => Idle(1500),
        };

        IEnumerable<Pose> Next()
        {
            if (Leaving) return Depart();
            if (Perch == null) return FlyTo(PickPerch());
            if (Orders != null)
            {
                if (Orders.Count > 0) return Action(Orders.Dequeue());
                OrdersDone = true;
                return Idle(1000);
            }
            // Calm birds mostly sit and sleep; lively ones are rarely still.
            var (still, busy) = Activity switch { Activity.Calm => (10, 1), Activity.Lively => (3, 5), _ => (6, 2) };
            return Pick(
                (still * 2, () => Idle(Rand(2000, 6000))), (still, LookAround), (still, Preen), (still / 2, Sleep), (2, Chirp),
                (busy * 2, Walk), (busy * 2, () => FlyTo(PickPerch())), (busy, Fish), (busy, Hang), (busy / 2, Chase));
        }

        IEnumerable<Pose> Pick(params (int Weight, Func<IEnumerable<Pose>> Make)[] choices)
        {
            int roll = random.Next(choices.Sum(c => c.Weight));
            foreach (var (weight, make) in choices)
                if ((roll -= weight) < 0) return make();
            return Idle(1000);
        }

        /// <summary>Rides along when the window underfoot moves, and takes off when it goes away.</summary>
        void FollowPerch(double ms)
        {
            if (Perch is not { } old) return;
            if (!old.IsWindow)
            {
                Perch = World.GroundAt(X, Y - 5);
                Y = Perch.Y;
                return;
            }
            var now = World.TopOf(old.Window);
            if (now != null && now != old)
            {
                X += now.Left - old.Left;
                Y = now.Y;
                Perch = now;
            }
            bool lost = now == null || X < now.Left || X > now.Right || Y - Height < World.AreaAt(X, Y).Top - Height / 2;
            if (!lost && (exposureCheck += (int)ms) > 400)
            {
                exposureCheck = 0;
                lost = !World.IsExposed(now!, X);
            }
            if (lost) Interrupt(Startled());
        }

        // ---- being handled ----

        public void Grab() { Held = true; Perch = null; landing = null; Hanging = false; wait = 0; }

        public void Release()
        {
            Held = false;
            Interrupt(Dropped());
        }

        public void Poke() { Sing(); Interrupt(Startled()); }

        void FlapInHand(double ms)
        {
            wait += ms;
            Frame = Hover[(int)(wait / 70) % 4];
        }

        // ---- choosing places ----

        Surface PickPerch()
        {
            var windows = World.Windows((int)Height).OrderBy(_ => random.Next()).ToList();
            if (Chance(.75))
                foreach (var s in windows)
                    for (int i = 0; i < 4; i++)
                    {
                        double x = Rand(s.Left + Margin, s.Right - Margin);
                        if (!Crowded(s, x) && World.IsExposed(s, x) && OnScreen(x, s.Y)) return Spot(s, x);
                    }
            var screen = Screen.AllScreens[random.Next(Screen.AllScreens.Length)].WorkingArea;
            var ground = new Surface(IntPtr.Zero, screen.Left, screen.Right, screen.Bottom);
            double gx = Rand(ground.Left + Margin, ground.Right - Margin);
            for (int i = 0; i < 12 && Crowded(ground, gx); i++) gx = Rand(ground.Left + Margin, ground.Right - Margin);
            return Spot(ground, gx);
        }

        double landingX;
        Surface? landing;
        Surface Spot(Surface s, double x) { landingX = x; landing = s; return s; }

        /// <summary>Distance to the nearest spot on the same surface that another bird is sitting on or has chosen to land on.</summary>
        double Gap(Surface s, double x)
        {
            double gap = double.MaxValue;
            foreach (var b in flock)
            {
                if (b == this) continue;
                if (b.Perch != null && b.Perch.Window == s.Window) gap = Math.Min(gap, Math.Abs(b.X - x));
                if (b.landing != null && b.landing.Window == s.Window) gap = Math.Min(gap, Math.Abs(b.landingX - x));
            }
            return gap;
        }

        bool Crowded(Surface s, double x) => Gap(s, x) < 80 * Scale;

        bool OnScreen(double x, double y) => World.AreaAt(x, y).Contains((int)x, (int)y - 1);

        // ---- behaviours ----

        IEnumerable<Pose> Arrive()
        {
            var a = Screen.PrimaryScreen.WorkingArea;
            FacingRight = Chance(.5);
            X = FacingRight ? a.Left - Margin * 2 : a.Right + Margin * 2;
            Y = a.Top + a.Height * Rand(.2, .5);
            return FlyTo(PickPerch());
        }

        IEnumerable<Pose> Depart()
        {
            Perch = null;
            landing = null;
            var all = SystemInformation.VirtualScreen;
            double x = X < all.Left + all.Width / 2 ? all.Left - Margin * 2 : all.Right + Margin * 2;
            foreach (var p in Glide(x, Y - 60 * Scale, false)) yield return p;
            Gone = true;
            yield return new(5, 1000);
        }

        IEnumerable<Pose> FlyTo(Surface target) => FlyTo(target, landingX, false);

        IEnumerable<Pose> FlyTo(Surface target, double tx, bool fish)
        {
            if (Perch != null)
            {
                if (Math.Sign(tx - X) == (FacingRight ? -1 : 1)) foreach (var p in Turn(fish)) yield return p;
                yield return new(fish ? 57 : 9, 140);
                Perch = null;
            }
            foreach (var p in Glide(tx, target.Y, fish)) yield return p;

            // The window may have moved or closed while the bird was on its way.
            var now = target.IsWindow ? World.TopOf(target.Window) : World.GroundAt(X, Y - 5);
            if (now == null || Math.Abs(now.Y - Y) > 3 || X < now.Left || X > now.Right)
            {
                now = World.GroundAt(X, Y - 5);
                double x = X;
                for (int i = 0; i < 12 && (i == 0 || Crowded(now, x)); i++)
                    x = Math.Max(now.Left + Margin, Math.Min(now.Right - Margin, X + (FacingRight ? 1 : -1) * Rand(20, 120 + i * 60) * Scale));
                Spot(now, x);
                foreach (var p in Glide(x, now.Y, fish)) yield return p;
                now = World.GroundAt(X, Y - 5);
            }
            Perch = now;
            landing = null;
            Y = now.Y;
            yield return new(fish ? 57 : 9, 160);
            yield return new(fish ? 58 : 0, 200);
        }

        /// <summary>Flaps along an arc to a point.</summary>
        IEnumerable<Pose> Glide(double tx, double ty, bool fish)
        {
            double x0 = X, y0 = Y, distance = Math.Sqrt((tx - x0) * (tx - x0) + (ty - y0) * (ty - y0));
            if (distance < 2) yield break;
            if (Math.Abs(tx - x0) > 1) FacingRight = tx > x0;
            double seconds = Math.Max(.45, Math.Min(4, distance / (430 * Scale)));
            double top = World.AreaAt(x0, y0).Top + Height;
            double cx = (x0 + tx) / 2, cy = Math.Max(Math.Min(y0, ty) - Math.Min(distance * .35, 260 * Scale), Math.Min(top, Math.Min(y0, ty)));
            var wings = fish ? FlapFish : Flap;
            for (double t = 0, clock = 0; t < 1; clock += Tick)
            {
                t = Math.Min(1, t + Tick / 1000.0 / seconds);
                double e = t < .5 ? 2 * t * t * .6 + t * .4 : 1 - (2 * (1 - t) * (1 - t) * .6 + (1 - t) * .4), u = 1 - e;
                X = u * u * x0 + 2 * u * e * cx + e * e * tx;
                Y = u * u * y0 + 2 * u * e * cy + e * e * ty;
                double left = (1 - t) * seconds;
                yield return new(left < .16 ? (fish ? 56 : 8) : wings[(int)(clock / 60) % 4], Tick);
            }
        }

        IEnumerable<Pose> HoverFor(double ms, int[] wings)
        {
            double y = Y;
            for (double clock = 0; clock < ms; clock += Tick)
            {
                Y = y + Math.Sin(clock / 260) * 4 * Scale;
                yield return new(wings[(int)(clock / 55) % 4], Tick);
            }
            Y = y;
        }

        IEnumerable<Pose> Startled()
        {
            Perch = null;
            foreach (var p in HoverFor(260, Hover)) yield return p;
            foreach (var p in FlyTo(PickPerch())) yield return p;
        }

        IEnumerable<Pose> Dropped()
        {
            foreach (var p in HoverFor(500, Hover)) yield return p;
            var below = World.Windows((int)Height)
                .Where(s => X > s.Left + 5 && X < s.Right - 5 && s.Y >= Y - 15 * Scale && World.IsExposed(s, X))
                .OrderBy(s => s.Y).FirstOrDefault() ?? World.GroundAt(X, Y - 5);
            foreach (var p in FlyTo(Spot(below, X), X, false)) yield return p;
        }

        IEnumerable<Pose> Idle(double ms)
        {
            while (ms > 0)
            {
                int open = (int)Rand(900, 2800);
                ms -= open;
                yield return new(0, open);
                yield return new(Blink, 130);
                if (Chance(.25)) foreach (var f in new[] { 21, 0, 21, 0 }) yield return new(f, 110);
            }
        }

        IEnumerable<Pose> Turn(bool fish)
        {
            if (!fish) { yield return new(72, 90); yield return new(33, 110); }
            FacingRight = !FacingRight;
            if (!fish) yield return new(72, 90);
        }

        IEnumerable<Pose> LookAround()
        {
            for (int i = random.Next(2, 5); i > 0; i--)
            {
                int[] looks = { 23, 24, 25, 26, 33, 65, 66, 67, 68, 72, 73, 74 };
                yield return new(looks[random.Next(looks.Length)], (int)Rand(500, 1300));
                if (Chance(.4)) yield return new(0, (int)Rand(300, 900));
            }
            if (Chance(.4)) foreach (var p in Turn(false)) yield return p;
            yield return new(0, 400);
        }

        IEnumerable<Pose> Preen()
        {
            yield return new(25, 200);
            for (int i = random.Next(5, 12); i > 0; i--)
            {
                yield return new(28, 150);
                yield return new(29, 150);
            }
            yield return new(26, 300);
            yield return new(0, 500);
        }

        IEnumerable<Pose> Sleep()
        {
            yield return new(0, 700);
            yield return new(Blink, 500);
            yield return new(30, 700);
            for (double ms = Rand(8000, 25000); ms > 0; ms -= 1000) yield return new(Asleep, 1000);
            yield return new(30, 500);
            yield return new(Asleep, 300);
            yield return new(23, 600);
            yield return new(0, 400);
        }

        IEnumerable<Pose> Chirp()
        {
            Sing();
            for (int i = 0; i < 4; i++) { yield return new(27, 110); yield return new(0, 80); }
            yield return new(0, 600);
        }

        IEnumerable<Pose> Walk()
        {
            if (Perch == null) yield break;
            double room = FacingRight ? Perch.Right - Margin - X : X - Perch.Left - Margin;
            if (room < 60 * Scale || Chance(.3)) foreach (var p in Turn(false)) yield return p;
            for (int i = random.Next(6, 20); i > 0; i--)
            {
                for (int half = 0; half < 2; half++)
                {
                    if (Perch == null) yield break;
                    double nx = X + (FacingRight ? 5 : -5) * Scale;
                    if (nx < Perch.Left + Margin || nx > Perch.Right - Margin) { yield return new(0, 300); yield break; }
                    double gap = Gap(Perch, nx);
                    if (gap < 65 * Scale && gap < Gap(Perch, X)) { yield return new(0, 300); yield break; } // someone's in the way
                    X = nx;
                    yield return new(half == 0 ? 19 : 18, 100);
                }
            }
            yield return new(0, 500);
        }

        /// <summary>Swings under the edge of a window. On the ground there is nothing to hang from.</summary>
        IEnumerable<Pose> Hang()
        {
            if (Perch is not { IsWindow: true }) { foreach (var p in LookAround()) yield return p; yield break; }
            yield return new(9, 200);
            Hanging = true;
            yield return new(47, (int)Rand(2500, 6000));
            Hanging = false;
            yield return new(9, 200);
            yield return new(0, 400);
        }

        IEnumerable<Pose> Fish()
        {
            var area = World.AreaAt(X, Y - 5);
            double x = Rand(area.Left + Margin * 2, area.Right - Margin * 2), water = area.Bottom;
            if (Perch != null) { yield return new(9, 140); Perch = null; }
            foreach (var p in Glide(x, water - 260 * Scale, false)) yield return p;
            foreach (var p in HoverFor(Rand(1300, 2600), HoverDown)) yield return p;

            for (double v = 2 * Scale; Y < water;)
            {
                v += 1.1 * Scale;
                Y = Math.Min(water, Y + v);
                X += (FacingRight ? 1 : -1) * v * .35;
                yield return new(v < 5 * Scale ? 45 : 46, Tick);
            }
            yield return new(79, 260);
            yield return new(80, 380);

            bool caught = Chance(.75);
            double side = FacingRight ? 1 : -1;
            for (int i = 0; i < 30; i++)
            {
                Y -= 3.2 * Scale;
                X += side * .8 * Scale;
                yield return new((caught ? HoverFish : Hover)[i / 4 % 4], Tick);
            }
            var perch = PickPerch();
            foreach (var p in FlyTo(perch, landingX, caught)) yield return p;
            if (!caught) { foreach (var p in Preen()) yield return p; yield break; }

            yield return new(59, 500);
            for (int i = random.Next(3, 6); i > 0; i--) { yield return new(60, 140); yield return new(61, 160); }
            yield return new(58, 350);
            foreach (var f in new[] { 62, 63, 62, 64 }) yield return new(f, 260);
            yield return new(23, 500);
            foreach (var p in Chirp()) yield return p;
        }

        IEnumerable<Pose> Chase()
        {
            if (Perch != null) { yield return new(9, 140); Perch = null; }
            double vx = 0, vy = 0, clock = 0;
            for (double left = Rand(7000, 12000); left > 0; left -= Tick, clock += Tick)
            {
                var m = Cursor.Position;
                var area = World.AreaAt(m.X, m.Y);
                double dx = m.X - X, dy = Math.Min(area.Bottom, Math.Max(area.Top + Height, m.Y + Height * .4)) - Y;
                // Stop just short of the pointer, beak towards it.
                dx -= Math.Sign(dx) * Math.Min(Math.Abs(dx), 70 * Scale);
                double d = Math.Sqrt(dx * dx + dy * dy), speed = Math.Min(8 * Scale, d * .06), pull = d < 1 ? 0 : speed / d;
                vx += (dx * pull - vx) * .1;
                vy += (dy * pull - vy) * .1;
                foreach (var b in flock)
                {
                    // Several birds after the same pointer keep a wingspan apart.
                    if (b == this || b.Perch != null) continue;
                    double ax = X - b.X, ay = Y - b.Y, apart = Math.Sqrt(ax * ax + ay * ay), near = 110 * Scale;
                    if (apart >= near) continue;
                    double push = (1 - apart / near) * .9 * Scale;
                    vx += apart < 1 ? Rand(-push, push) : ax / apart * push;
                    vy += apart < 1 ? Rand(-push, push) : ay / apart * push;
                }
                X += vx;
                Y += vy;
                if (Math.Abs(m.X - X) > 20 * Scale) FacingRight = m.X > X;
                yield return new((d < 50 * Scale ? Hover : Flap)[(int)(clock / 58) % 4], Tick);
            }
            foreach (var p in FlyTo(PickPerch())) yield return p;
        }
    }
}
