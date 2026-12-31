using System.Diagnostics;
using System.Media;
using System.Reflection;

namespace Kingfisher
{
    /// <summary>The bird call, embedded in the exe.</summary>
    internal sealed class Voice
    {
        readonly SoundPlayer player = new(Assembly.GetExecutingAssembly().GetManifestResourceStream("call.wav"));

        readonly Stopwatch since = new();

        public Voice() => player.Load();

        /// <summary>Lets a call finish before the next, so a flock doesn't cut itself off.</summary>
        public void Call()
        {
            if (since.IsRunning && since.ElapsedMilliseconds < 600) return;
            since.Restart();
            player.Play();
        }
    }
}
