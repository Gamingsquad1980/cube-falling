using UnityEngine;

// Small retro sound effects generated at runtime, so the game has audio without any imported files.
public static class GameSounds
{
    private const int SampleRate = 44100;
    private static AudioClip hurt, death, victory, hiss, hit;

    // "Oof" when the player gets hurt: a short, punchy downward thump
    public static AudioClip Hurt => hurt != null ? hurt : hurt = Make("Hurt", 0.22f, (t, p) =>
        Square(Mathf.Lerp(320f, 140f, p), t) * 0.5f * Mathf.Exp(-6f * p) + Noise() * 0.25f * Mathf.Exp(-20f * p));

    // Sad falling tone when the player dies
    public static AudioClip Death => death != null ? death : death = Make("Death", 0.9f, (t, p) =>
        Square(Mathf.Lerp(440f, 70f, p), t) * 0.45f * (1f - p));

    // Cheerful rising arpeggio when an enemy snake is defeated
    public static AudioClip Victory => victory != null ? victory : victory = Make("Victory", 0.45f, (t, p) =>
    {
        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
        int index = Mathf.Min(notes.Length - 1, (int)(p * notes.Length));
        float local = p * notes.Length - index;
        return Square(notes[index], t) * 0.35f * Mathf.Exp(-3f * local);
    });

    // Snake hiss when an enemy notices you
    public static AudioClip Hiss => hiss != null ? hiss : hiss = Make("Hiss", 0.55f, (t, p) =>
        Noise() * 0.35f * Mathf.Sin(Mathf.PI * p) * (0.7f + 0.3f * Mathf.Sin(t * 90f)));

    // Thwack when the player rams an enemy
    public static AudioClip Hit => hit != null ? hit : hit = Make("Hit", 0.15f, (t, p) =>
        (Square(Mathf.Lerp(600f, 200f, p), t) * 0.4f + Noise() * 0.4f) * Mathf.Exp(-10f * p));

    private static float Square(float frequency, float t) => Mathf.Sign(Mathf.Sin(2f * Mathf.PI * frequency * t));

    private static float Noise() => Random.value * 2f - 1f;

    private static AudioClip Make(string name, float duration, System.Func<float, float, float> sample)
    {
        int count = Mathf.FloorToInt(SampleRate * duration);
        float[] data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / SampleRate;
            float p = t / duration;
            // Tiny fade in/out so there are no clicks
            float fade = Mathf.Clamp01(i / 200f) * Mathf.Clamp01((count - i) / 200f);
            data[i] = Mathf.Clamp(sample(t, p), -1f, 1f) * fade;
        }
        AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
