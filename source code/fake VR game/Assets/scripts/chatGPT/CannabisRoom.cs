using System;
using System.Collections;
using UnityEngine;

// 只產生空間聲道。原始語音仍由 PerceptualAudioManager 播放，音高、長度、字序均不變。
internal static class CannabisRoom
{
    internal static float Limit(float x)
    {
        float over = Math.Abs(x) - .55f;
        if (over <= 0) return x;
        float soft = .55f + .35f * over / (.35f + over);
        return x < 0 ? -soft : soft;
    }

    // 四條互相擴散的延遲線。分批處理後沿用同一組延遲線。
    private sealed class Delay
    {
        private readonly float[] ring;
        private readonly float feedback;
        private int index;
        private float damped;

        public Delay(int rate, float seconds, float decay)
        {
            ring = new float[Math.Max(1, (int)(rate * seconds))];
            feedback = (float)Math.Pow(.001, seconds / decay);
        }

        public float Read() => ring[index];
        public void Push(float input, float returned)
        {
            damped += .84f * (returned - damped);
            ring[index] = input + damped * feedback;
            if (++index == ring.Length) index = 0;
        }
    }

    internal static int OutputFrames(int frames, int frequency, CannabisAudioSettings s, out int rate)
    {
        int ratio = Math.Max(1, frequency / 22050);
        rate = frequency / ratio;
        return frames / ratio + (int)(rate * (Math.Max(.3f, s.tailSeconds) + .1f));
    }

    // 每次 MoveNext 最多算 256 個立體聲樣本。迭代器保留濾波器、延遲線與包絡狀態。
    internal static IEnumerator Render(float[] data, int samples, int channels, int frequency,
        CannabisAudioSettings s, float[] wet)
    {
        // 只處理短句的反射音，原聲保留全頻。降低高取樣率素材的計算量。
        int ratio = Math.Max(1, frequency / 22050);
        int count = OutputFrames(samples, frequency, s, out int rate);
        int frames = samples / ratio;
        float decay = Math.Max(.3f, s.tailSeconds);
        var history = new float[(int)(rate * .12f) + 1];
        int pre = (int)(rate * s.preDelayMs * .001f);
        int left = (int)(rate * .021f), right = (int)(rate * .031f);
        var a = new Delay(rate, .0297f, decay);
        var b = new Delay(rate, .0371f, decay);
        var c = new Delay(rate, .0413f, decay);
        var d = new Delay(rate, .0533f, decay);
        float low = 0, high = 0, envelope = 0;
        float hp = 1f - (float)Math.Exp(-2 * Math.PI * 320 / rate);
        float lp = 1f - (float)Math.Exp(-2 * Math.PI * 7100 / rate);
        float release = (float)Math.Exp(-1.0 / (.066 * rate));
        float width = s.voiceWidth;
        int read = 0, write = 0;
        for (int i = 0; i < count; i++)
        {
            if (i > 0 && (i & 255) == 0) yield return null;
            float x = 0;
            if (i < frames)
            {
                for (int j = 0; j < channels * ratio; j++) x += data[read++];
                x /= channels * ratio;
            }
            low += hp * (x - low);
            high += lp * (x - low - high);
            history[write] = high;
            int p = write + history.Length;
            float input = history[(p - pre) % history.Length] * .5f;
            float l = history[(p - left) % history.Length];
            float r = history[(p - right) % history.Length];
            if (++write == history.Length) write = 0;

            float u = a.Read(), v = b.Read(), w = c.Read(), z = d.Read();
            // 正交混合，反射能量隨回授衰減，不隨回圈累積。
            a.Push(input, (u + v + w + z) * .5f);
            b.Push(input, (u - v + w - z) * .5f);
            c.Push(-input, (u + v - w - z) * .5f);
            d.Push(input, (u - v - w + z) * .5f);

            // 說話時壓低尾韻，字句之間自然露出空間感。
            envelope = Math.Max(Math.Abs(x), envelope * release);
            float gain = s.tailGain * (1f - .5f * Math.Min(1f, envelope * 9f));
            l = l * s.earlyReflection + (u + w - z) * gain * .62f;
            r = r * s.earlyReflection + (v - w - z) * gain * .62f;
            float mid = (l + r) * .5f, side = (l - r) * (.5f * width);
            wet[2*i] = Limit(mid + side);
            wet[2*i+1] = Limit(mid - side);
        }
    }
}
