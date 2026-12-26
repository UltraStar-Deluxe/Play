using UnityEngine;

public class SineToneGenerator
{
    // A tone that starts at full volume starts with a click.
    // Small speakers, for example of a laptop, play this click much louder than the tone itself.
    private const float FadeInDurationInSeconds = 0.01f;

    private int frequency;
    public int Frequency
    {
        get => frequency;
        set
        {
            frequency = value;
            // Start the new tone from its beginning, including the fade-in
            totalMonoSampleIndex = 0;
        }
    }

    public int SampleRate { get; set; }
    private int totalMonoSampleIndex;

    public SineToneGenerator(int frequency, int sampleRate)
    {
        Frequency = frequency;
        SampleRate = sampleRate;
    }

    public void FillBuffer(float[] data, int channelCount)
    {
        float fadeInSampleCount = FadeInDurationInSeconds * SampleRate;
        for (int sampleIndex = 0; sampleIndex < data.Length; sampleIndex += channelCount)
        {
            float fadeInFactor = Mathf.Min(1, totalMonoSampleIndex / fadeInSampleCount);
            float sample = fadeInFactor * Mathf.Sin(2 * Mathf.PI * Frequency * totalMonoSampleIndex / SampleRate);
            for (int channelIndex = 0; channelIndex < channelCount; channelIndex++)
            {
                data[sampleIndex + channelIndex] = sample;
            }
            totalMonoSampleIndex++;
        }
    }
}
