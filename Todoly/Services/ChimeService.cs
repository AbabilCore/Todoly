using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Todoly.Services;

/// <summary>
/// Plays a short, synthesized completion chime. Desktop playback uses the OS audio stack
/// (winmm on Windows, paplay/pw-play/aplay/ffplay on Linux, afplay on macOS). Platform heads
/// can register <see cref="PlatformPlayer"/> for native playback (used on Android); platforms
/// without a player and audio failures are ignored so completing a task never fails because of sound.
/// </summary>
public static class ChimeService
{
    private const int SampleRate = 44100;
    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndMemory = 0x0004;

    private static readonly Lazy<byte[]> CompletionWav = new(BuildCompletionChime, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly (string FileName, string[] Arguments)[] LinuxPlayers =
    {
        ("paplay", Array.Empty<string>()),
        ("pw-play", Array.Empty<string>()),
        ("aplay", new[] { "-q" }),
        ("ffplay", new[] { "-nodisp", "-autoexit", "-loglevel", "quiet" })
    };

    private static readonly object Sync = new();
    private static GCHandle _wavHandle;
    private static IntPtr _wavPointer;
    private static string? _tempWavPath;
    private static int _linuxPlayerIndex;

    /// <summary>
    /// Optional platform-specific playback hook receiving the complete in-memory WAV
    /// (RIFF/WAVE, 44.1 kHz, 16-bit, mono PCM). Platform heads register this during startup.
    /// </summary>
    public static Action<byte[]>? PlatformPlayer { get; set; }

    /// <summary>Starts playing the completion chime without blocking the caller.</summary>
    public static void PlayCompletion()
    {
        _ = Task.Run(() =>
        {
            try
            {
                PlayCompletionCore();
            }
            catch
            {
                // Sound is a nice-to-have; never let playback errors surface to the UI.
            }
        });
    }

    private static void PlayCompletionCore()
    {
        var wav = CompletionWav.Value;

        var platformPlayer = PlatformPlayer;
        if (platformPlayer is not null)
        {
            platformPlayer(wav);
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            PlayWindows(wav);
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            var path = EnsureTempWav(wav);
            if (path is not null)
                TryStart("afplay", Array.Empty<string>(), path);
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            var path = EnsureTempWav(wav);
            if (path is not null)
                PlayLinux(path);
        }
    }

    private static void PlayWindows(byte[] wav)
    {
        lock (Sync)
        {
            if (_wavPointer == IntPtr.Zero)
            {
                _wavHandle = GCHandle.Alloc(wav, GCHandleType.Pinned);
                _wavPointer = _wavHandle.AddrOfPinnedObject();
            }
        }

        // SND_MEMORY + SND_ASYNC keeps the buffer pinned for the lifetime of the process.
        PlaySound(_wavPointer, IntPtr.Zero, SndMemory | SndAsync | SndNoDefault);
    }

    private static void PlayLinux(string wavPath)
    {
        var start = _linuxPlayerIndex;
        for (var offset = 0; offset < LinuxPlayers.Length; offset++)
        {
            var index = (start + offset) % LinuxPlayers.Length;
            var (fileName, arguments) = LinuxPlayers[index];
            if (TryStart(fileName, arguments, wavPath))
            {
                _linuxPlayerIndex = index;
                return;
            }
        }
    }

    private static bool TryStart(string fileName, string[] arguments, string wavPath)
    {
        try
        {
            var info = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in arguments)
                info.ArgumentList.Add(argument);
            info.ArgumentList.Add(wavPath);

            var process = Process.Start(info);
            if (process is null)
                return false;

            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => process.Dispose();
            if (process.HasExited)
                process.Dispose();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? EnsureTempWav(byte[] wav)
    {
        lock (Sync)
        {
            try
            {
                if (_tempWavPath is not null && File.Exists(_tempWavPath))
                    return _tempWavPath;

                var directory = Path.Combine(Path.GetTempPath(), "Todoly");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, $"completion-chime-{Environment.ProcessId}.wav");
                File.WriteAllBytes(path, wav);
                _tempWavPath = path;
                return path;
            }
            catch
            {
                return null;
            }
        }
    }

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(IntPtr pszSound, IntPtr hmod, uint fdwSound);

    private static byte[] BuildCompletionChime()
    {
        const double totalSeconds = 0.82;
        var mix = new float[(int)(SampleRate * totalSeconds)];

        // A gentle rising C6 -> E6 bell with a soft high shimmer on the second note.
        AddBell(mix, startSeconds: 0.0, frequency: 1046.50, gain: 0.36, decay: 5.2, lengthSeconds: 0.64);
        AddBell(mix, startSeconds: 0.105, frequency: 1318.51, gain: 0.36, decay: 4.6, lengthSeconds: 0.70);
        AddBell(mix, startSeconds: 0.105, frequency: 2637.02, gain: 0.05, decay: 8.0, lengthSeconds: 0.42);

        Normalize(mix, 0.82f);
        return EncodeWav(mix);
    }

    private static void AddBell(float[] mix, double startSeconds, double frequency, double gain, double decay, double lengthSeconds)
    {
        var start = (int)(startSeconds * SampleRate);
        var count = Math.Min((int)(lengthSeconds * SampleRate), mix.Length - start);
        if (count <= 0)
            return;

        for (var i = 0; i < count; i++)
        {
            var t = i / (double)SampleRate;
            var attack = Math.Min(1.0, t / 0.005);
            var fade = Math.Min(1.0, (lengthSeconds - t) / 0.04);
            var envelope = attack * fade * Math.Exp(-decay * t);
            var phase = 2.0 * Math.PI * frequency * t;

            var sample = Math.Sin(phase)
                         + 0.30 * Math.Exp(-2.6 * t) * Math.Sin(phase * 2.0)
                         + 0.12 * Math.Exp(-5.0 * t) * Math.Sin(phase * 3.0)
                         + 0.045 * Math.Exp(-8.5 * t) * Math.Sin(phase * 4.2);

            mix[start + i] += (float)(gain * envelope * sample);
        }
    }

    private static void Normalize(float[] samples, float peak)
    {
        var max = 0f;
        foreach (var sample in samples)
            max = Math.Max(max, Math.Abs(sample));

        if (max <= 0.0001f)
            return;

        var scale = peak / max;
        for (var i = 0; i < samples.Length; i++)
            samples[i] *= scale;
    }

    private static byte[] EncodeWav(float[] samples)
    {
        const short channels = 1;
        const short bitsPerSample = 16;
        var dataSize = samples.Length * sizeof(short);

        using var stream = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);

        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write(channels);
        writer.Write(SampleRate);
        writer.Write(SampleRate * channels * (bitsPerSample / 8));
        writer.Write((short)(channels * (bitsPerSample / 8)));
        writer.Write(bitsPerSample);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);

        foreach (var sample in samples)
        {
            var value = (short)Math.Round(Math.Clamp(sample, -1f, 1f) * short.MaxValue);
            writer.Write(value);
        }

        writer.Flush();
        return stream.ToArray();
    }
}
