using UnityEngine;

// Generates a crisp, juicy eating/chomp sound effect at runtime so the game
// works with audio immediately, even if no custom audio file is imported yet.
public static class SoundSynthesizer
{
    private static AudioClip cachedChompClip;

    public static AudioClip CreateChompSound()
    {
        if (cachedChompClip != null)
        {
            return cachedChompClip;
        }

        int sampleRate = 44100;
        float duration = 0.18f;
        int sampleCount = Mathf.FloorToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;
            float progress = t / duration;

            // Pitch downward sweep: 750Hz down to 220Hz (mouth closing / bite sound)
            float freq = Mathf.Lerp(750f, 220f, Mathf.Pow(progress, 0.85f));
            float tone = Mathf.Sin(2f * Mathf.PI * freq * t);

            // Crunch noise component for the crisp apple skin snap
            float noise = (Random.value * 2f - 1f) * Mathf.Max(0f, 1f - progress * 1.6f);

            // Snappy exponential decay envelope
            float envelope = Mathf.Exp(-14f * progress);

            // Mix bite tone and crisp noise
            samples[i] = (tone * 0.5f + noise * 0.5f) * envelope;
        }

        cachedChompClip = AudioClip.Create("AppleChompProcedural", sampleCount, 1, sampleRate, false);
        cachedChompClip.SetData(samples, 0);
        return cachedChompClip;
    }
}
