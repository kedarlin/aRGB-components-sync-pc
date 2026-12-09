using System.Diagnostics;

namespace ArgbSync.Core.Audio;

/// <summary>
/// The most recent mono samples, written by the audio thread and read by the lighting loop.
/// Also records when audio last arrived: Windows sends nothing at all while nothing plays.
/// </summary>
public sealed class SampleRing(int size)
{
    private readonly float[] _samples = new float[size];
    private readonly Lock _gate = new();
    private int _next;
    private long _lastWrite;

    public int Size => _samples.Length;

    public int SampleRate { get; set; } = 48000;

    public void Push(ReadOnlySpan<float> mono)
    {
        lock (_gate)
        {
            foreach (var s in mono)
            {
                _samples[_next] = s;
                _next = (_next + 1) % _samples.Length;
            }
            _lastWrite = Stopwatch.GetTimestamp();
        }
    }

    /// <summary>Copies the samples oldest first and returns how long ago audio last arrived.</summary>
    public TimeSpan CopyTo(Span<double> destination)
    {
        lock (_gate)
        {
            for (var i = 0; i < _samples.Length; i++)
                destination[i] = _samples[(_next + i) % _samples.Length];
            return _lastWrite == 0 ? TimeSpan.MaxValue : Stopwatch.GetElapsedTime(_lastWrite);
        }
    }
}
