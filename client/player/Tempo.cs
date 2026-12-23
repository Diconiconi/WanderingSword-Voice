using System;

// Speech WSOLA for PCM16 at 44.1 kHz. All positions in this class are frames,
// relative to the selected utterance. No search may read an adjacent line.
internal static class Tempo {
    const int Overlap = 882, Hop = 1470, Radius = 396, Tail = 850;
    static readonly double[] Fade = Window(Overlap);

    public static int Frames(int inputFrames, bool fast, int percent) {
        if (inputFrames < 0) throw new ArgumentOutOfRangeException("inputFrames");
        if (percent < 75 || percent > 150) throw new ArgumentOutOfRangeException("percent");
        if (inputFrames == 0) return 0;
        int denominator = percent * (fast ? 11 : 10);
        // Round the combined rate once, including for 90% * 1.1 = 99%.
        return checked((int)Math.Max(1L, (inputFrames * 1000L + denominator / 2) / denominator));
    }

    static double[] Window(int n) {
        var w = new double[n];
        for (int i = 0; i < n; i++) w[i] = 0.5 - 0.5 * Math.Cos(Math.PI * i / (n - 1));
        return w;
    }

    // Normalized overlap score. Sum channel dot products separately so even
    // opposite-phase stereo stays aligned. Never choose different lags per ear.
    static double Fit(short[] x, int reference, int candidate, int ideal, int n, int channels, int stride) {
        long dot = 0, energy = 0;
        int a = reference * channels, b = candidate * channels, step = stride * channels;
        for (int j = 0; j < n; j += stride, a += step, b += step) {
            int l = x[a], r = x[b];
            dot += l * r;
            energy += (long)l * l + (long)r * r;
            if (channels == 2) {
                l = x[a + 1]; r = x[b + 1];
                dot += l * r;
                energy += (long)l * l + (long)r * r;
            }
        }
        double deviation = (candidate - ideal) / (double)Radius;
        return 2.0 * dot / (1.0 + energy) - 0.10 * deviation * deviation;
    }

    static int Align(short[] x, int reference, int ideal, int limit, int n, int channels) {
        ideal = Math.Max(0, Math.Min(limit, ideal));
        int lo = Math.Max(0, ideal - Radius), hi = Math.Min(limit, ideal + Radius);
        int best = ideal;
        for (int pass = 0; pass < 2; pass++) {
            int hop = pass == 0 ? 6 : 1, stride = pass == 0 ? 8 : 2;
            int first = pass == 0 ? lo : Math.Max(lo, best - 6);
            int last = pass == 0 ? hi : Math.Min(hi, best + 6);
            double score = Fit(x, reference, best, ideal, n, channels, stride);
            for (int q = first; q <= last; q += hop) {
                double value = Fit(x, reference, q, ideal, n, channels, stride);
                if (value > score) { best = q; score = value; }
            }
        }
        return best;
    }

    public static short[] Render(byte[] wav, int offsetBytes, int frames, int channels, bool fast, int percent) {
        if (wav == null) throw new ArgumentNullException("wav");
        if (channels != 1 && channels != 2) throw new ArgumentOutOfRangeException("channels");
        int m = Frames(frames, fast, percent);
        if (offsetBytes < 0 || offsetBytes + 2L * frames * channels > wav.Length)
            throw new ArgumentOutOfRangeException("offsetBytes");
        if (fast && percent == 100 && frames >= 10000)
            return Qingxu110.Stretch(wav, offsetBytes, frames, channels);
        var src = new short[checked(frames * channels)];
        Buffer.BlockCopy(wav, offsetBytes, src, 0, src.Length * 2);
        if (m == frames) return src;
        var dst = new short[checked(m * channels)];
        if (Math.Min(frames, m) < 6) {
            // A sub-millisecond stub has no useful pitch period.
            for (int i = 0; i < m; i++) {
                int k = m < 2 ? 0 : (int)Math.Round((double)i * (frames - 1) / (m - 1));
                Array.Copy(src, k * channels, dst, i * channels, channels);
            }
            return dst;
        }
        int n = Math.Min(Overlap, Math.Min(m, frames) / 3);
        double[] fade = n == Overlap ? Fade : Window(n);
        int end = m - n - Tail;
        int steps = Math.Max(1, (end + Hop / 2) / Hop);
        if (steps == 1) end = (m - n) / 2;
        int delta = frames - m, old = 0, shift = 0;
        for (int i = 1; i <= steps; i++) {
            int pos = (int)((long)end * i / steps);
            int reference = pos + shift;
            int q = pos + delta; // Last grain ends exactly at the original tail.
            if (i < steps) {
                int next = (int)((long)end * (i + 1) / steps);
                int ideal = pos + (int)Math.Round((double)delta * i / steps);
                // Reserve enough samples for the next overlap, even on slowdown.
                q = Align(src, reference, ideal, frames - n - (next - pos), n, channels);
            }
            Array.Copy(src, (old + shift) * channels, dst, old * channels, (pos - old) * channels);
            int a = reference * channels, b = q * channels, outIndex = pos * channels;
            for (int j = 0; j < n; j++) {
                double w = fade[j];
                for (int c = 0; c < channels; c++, a++, b++, outIndex++)
                    dst[outIndex] = (short)Math.Round(src[a] + (src[b] - src[a]) * w);
            }
            shift = q - pos;
            old = pos + n;
        }
        Array.Copy(src, (old + delta) * channels, dst, old * channels, (m - old) * channels);
        return dst;
    }
}
