using System;
using System.IO;
using System.Media;
using System.Threading;

namespace TopLeaf.App
{
    /// <summary>A soft two-note "leaf" chime, synthesized at runtime (original, no audio files). Optional, off by default.</summary>
    internal static class Sound
    {
        private static byte[] _wav;
        private static double _builtFor = -1;
        private static int _playing;

        public static void Play(double volume)
        {
            if (volume <= 0.001) return;
            if (Interlocked.Exchange(ref _playing, 1) == 1) return; // never stack sounds
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (_wav == null || Math.Abs(_builtFor - volume) > 0.001) { _wav = Build(volume); _builtFor = volume; }
                    using (var ms = new MemoryStream(_wav))
                    using (var p = new SoundPlayer(ms)) p.PlaySync();
                }
                catch { }
                finally { Interlocked.Exchange(ref _playing, 0); }
            });
        }

        private static byte[] Build(double volume)
        {
            const int rate = 44100;
            int n = (int)(rate * 0.9);
            var samples = new double[n];
            Note(samples, rate, 0.00, 1318.5, 0.55, 0.36); // E6
            Note(samples, rate, 0.11, 1975.5, 0.45, 0.30); // B6
            double peak = 1e-9;
            foreach (double s in samples) peak = Math.Max(peak, Math.Abs(s));
            double gain = 0.30 * Math.Max(0, Math.Min(1, volume)) / peak;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n * 2); w.Write(new[] { 'W', 'A', 'V', 'E' });
                w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(n * 2);
                for (int i = 0; i < n; i++)
                {
                    double fadeOut = i > n - 2000 ? (n - i) / 2000.0 : 1;
                    w.Write((short)Math.Round(samples[i] * gain * fadeOut * 32767));
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        private static void Note(double[] buf, int rate, double start, double f, double decay, double amp)
        {
            int s0 = (int)(start * rate);
            for (int i = s0; i < buf.Length; i++)
            {
                double t = (i - s0) / (double)rate;
                double env = Math.Min(1, t / 0.006) * Math.Exp(-t / (decay * 0.35));
                buf[i] += amp * env * (Math.Sin(2 * Math.PI * f * t) + 0.18 * Math.Sin(2 * Math.PI * f * 2.01 * t) + 0.06 * Math.Sin(2 * Math.PI * f * 3.02 * t));
            }
        }
    }
}
