using System;
using static System.MathF;

namespace Strategio
{
    // Short, non-musical impact sounds: damped resonances plus a noise transient.
    public static class Clacks
    {
        public const int Rate = 44100;
        public static float[] Samples(int kind)
        {
            var rng = new Random(16 + kind);
            var samples = new float[Rate / 5];
            float resonant = kind == 1 ? 815 : kind == 2 ? 530 : 1370;
            float gain = kind == 0 ? .23f : .44f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / Rate;
                float phase = 2 * PI * t * resonant;
                float noise = (float)rng.NextDouble() * 2 - 1;
                float click = noise * Exp(-t * 630);
                float body = .64f * Sin(phase) * Exp(-t * 58) + .28f * Sin(phase * 2.821f) * Exp(-t * 104)
                    + .22f * Sin(phase * 1.438f) * Exp(-t * 168);
                samples[i] = gain * (body + click * .8f) * Min(1, t * 4800);
            }
            return samples;
        }
    }
}
