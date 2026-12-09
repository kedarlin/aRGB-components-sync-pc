using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace ArgbSync.Core.Audio;

/// <summary>
/// Records what the PC is playing ("loopback") from the default output device, mixed down to mono.
/// Follows the default device, so switching from speakers to headphones keeps working.
/// </summary>
public sealed class LoopbackCapture : IDisposable
{
    private readonly Lock _gate = new();
    private MMDeviceEnumerator? _enumerator;
    private MMDeviceNotificationClient? _notifications;
    private WasapiRecorder? _recorder;
    private float[] _mono = [];
    private bool _running;

    public LoopbackCapture(SampleRing ring)
    {
        Ring = ring;
    }

    public SampleRing Ring { get; }

    /// <summary>Name of the device being listened to, for the UI.</summary>
    public string? DeviceName { get; private set; }

    /// <summary>Raised when capture stops on its own, with a message for the user.</summary>
    public event Action<string>? Failed;

    /// <summary>Raised when the device being listened to changes.</summary>
    public event Action? DeviceChanged;

    public void Start() => OnMtaThread(StartCore);

    public void Stop() => OnMtaThread(() => { lock (_gate) StopInternal(); });

    /// <summary>
    /// Windows audio objects made on the UI thread (STA) can't be used from the threads that later
    /// restart capture, so they are always created and released on a background (MTA) thread.
    /// </summary>
    private static void OnMtaThread(Action action)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.MTA) action();
        else Task.Run(action).GetAwaiter().GetResult();
    }

    private void StartCore()
    {
        lock (_gate)
        {
            if (_running) return;
            _enumerator = new MMDeviceEnumerator();
            // Raised on a Windows audio thread that must not block, so the restart is queued
            _notifications = _enumerator.CreateNotificationClient(useSynchronizationContext: false);
            _notifications.DefaultDeviceChanged += (_, e) =>
            {
                if (e.Flow == DataFlow.Render && e.Role == Role.Multimedia)
                    ThreadPool.QueueUserWorkItem(_ => Restart());
            };
            _running = true;
            try
            {
                StartRecorder();
            }
            catch
            {
                StopInternal();
                throw;
            }
        }
    }


    private void StopInternal()
    {
        _running = false;
        StopRecorder();
        _notifications?.Dispose();
        _notifications = null;
        _enumerator?.Dispose();
        _enumerator = null;
        DeviceName = null;
    }

    private void Restart()
    {
        lock (_gate)
        {
            if (!_running) return;
            StopRecorder();
            try
            {
                StartRecorder();
                Log.Info($"Audio output changed, now listening to {DeviceName}");
            }
            catch (UserFacingException e)
            {
                StopInternal();
                Failed?.Invoke(e.Message);
            }
        }
        DeviceChanged?.Invoke();
    }

    private void StartRecorder()
    {
        MMDevice device;
        try
        {
            device = _enumerator!.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        }
        catch (COMException e)
        {
            throw new UserFacingException("No speakers or headphones found to listen to", e);
        }

        try
        {
            var recorder = new WasapiRecorderBuilder().WithDevice(device).WithLoopbackCapture().Build();
            recorder.DataAvailable += OnData;
            recorder.RecordingStopped += OnStopped;
            recorder.StartRecording();
            _recorder = recorder;
            Ring.SampleRate = recorder.WaveFormat.SampleRate;
            DeviceName = device.FriendlyName;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or ArgumentException)
        {
            throw new UserFacingException($"Couldn't listen to {device.FriendlyName} ({Errors.Describe(e)})", e);
        }
    }

    private void StopRecorder()
    {
        var recorder = _recorder;
        _recorder = null;
        if (recorder is null) return;
        recorder.DataAvailable -= OnData;
        recorder.RecordingStopped -= OnStopped;
        try
        {
            recorder.StopRecording();
            recorder.Dispose();
        }
        catch (Exception e) when (e is COMException or InvalidOperationException)
        {
            Log.Error("Stopping audio capture failed", e);
        }
    }

    private void OnData(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        var recorder = _recorder;
        if (recorder is null) return;
        var format = recorder.WaveFormat;
        var frames = buffer.Length / format.BlockAlign;
        if (_mono.Length < frames) _mono = new float[frames];
        var mono = _mono.AsSpan(0, frames);

        if ((flags & AudioClientBufferFlags.Silent) != 0)
            mono.Clear();
        else
            MixToMono(buffer, format, mono);
        Ring.Push(mono);
    }

    internal static void MixToMono(ReadOnlySpan<byte> buffer, WaveFormat format, Span<float> mono)
    {
        var channels = format.Channels;
        var bytes = format.BitsPerSample / 8;
        var isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat
            || (format is WaveFormatExtensible ext && ext.SubFormat == AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);

        for (var f = 0; f < mono.Length; f++)
        {
            float sum = 0;
            for (var c = 0; c < channels; c++)
            {
                var at = (f * channels + c) * bytes;
                sum += (isFloat, bytes) switch
                {
                    (true, 4) => BitConverter.ToSingle(buffer.Slice(at, 4)),
                    (false, 2) => BitConverter.ToInt16(buffer.Slice(at, 2)) / 32768f,
                    (false, 3) => ((buffer[at] << 8 | buffer[at + 1] << 16 | buffer[at + 2] << 24) >> 8) / 8388608f,
                    (false, 4) => BitConverter.ToInt32(buffer.Slice(at, 4)) / 2147483648f,
                    _ => 0,
                };
            }
            mono[f] = sum / channels;
        }
    }

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null) return;
        Log.Error("Audio capture stopped", e.Exception);
        // A removed device also changes the default; give that restart a moment before reporting
        ThreadPool.QueueUserWorkItem(_ =>
        {
            Thread.Sleep(500);
            lock (_gate)
            {
                if (!_running || !ReferenceEquals(sender, _recorder)) return;
                StopInternal();
            }
            Failed?.Invoke($"Audio capture stopped ({Errors.Describe(e.Exception)})");
        });
    }

    public void Dispose() => Stop();
}
