using System;
using System.Threading.Tasks;
using Android.Media;

namespace Todoly.Android;

/// <summary>
/// Plays the shared completion chime on Android using a short-lived static AudioTrack.
/// Using notification/sonification attributes routes it through the notification stream,
/// so the device's volume and silent/vibrate settings are respected.
/// </summary>
internal static class AndroidChimePlayer
{
    private const int SampleRate = 44100;
    private const int WavHeaderBytes = 44;

    private static readonly object Sync = new();
    private static AudioTrack? _activeTrack;

    public static void Play(byte[] wav)
    {
        if (wav is null || wav.Length <= WavHeaderBytes)
            return;

        var dataSize = wav.Length - WavHeaderBytes;
        var durationMs = (int)Math.Ceiling(dataSize * 1000.0 / (SampleRate * (double)sizeof(short)));

        AudioTrack? track = null;
        try
        {
            var minBufferSize = AudioTrack.GetMinBufferSize(SampleRate, ChannelOut.Mono, Encoding.Pcm16bit);
            var bufferSize = Math.Max(minBufferSize, dataSize);

            var attributesBuilder = new AudioAttributes.Builder();
            attributesBuilder.SetUsage(AudioUsageKind.Notification);
            attributesBuilder.SetContentType(AudioContentType.Sonification);
            var attributes = attributesBuilder.Build();
            if (attributes is null)
                return;

            var formatBuilder = new AudioFormat.Builder();
            formatBuilder.SetEncoding(Encoding.Pcm16bit);
            formatBuilder.SetSampleRate(SampleRate);
            formatBuilder.SetChannelMask(ChannelOut.Mono);
            var format = formatBuilder.Build();
            if (format is null)
                return;

            var trackBuilder = new AudioTrack.Builder();
            trackBuilder.SetAudioAttributes(attributes);
            trackBuilder.SetAudioFormat(format);
            trackBuilder.SetBufferSizeInBytes(bufferSize);
            trackBuilder.SetTransferMode(AudioTrackMode.Static);
            track = trackBuilder.Build();

            if (track is null)
                return;

            var offset = WavHeaderBytes;
            var remaining = dataSize;
            while (remaining > 0)
            {
                var written = track.Write(wav, offset, remaining);
                if (written <= 0)
                {
                    ReleaseTrack(track);
                    return;
                }

                offset += written;
                remaining -= written;
            }

            track.Play();

            AudioTrack? previous;
            lock (Sync)
            {
                previous = _activeTrack;
                _activeTrack = track;
            }

            if (previous is not null)
                ReleaseTrack(previous);

            _ = ReleaseAfterAsync(track, durationMs + 150);
        }
        catch
        {
            if (track is not null)
                ReleaseTrack(track);
        }
    }

    private static async Task ReleaseAfterAsync(AudioTrack track, int delayMs)
    {
        try
        {
            await Task.Delay(delayMs).ConfigureAwait(false);
        }
        catch
        {
            // Ignore cancellation/shutdown issues; the track is still released below.
        }

        var release = false;
        lock (Sync)
        {
            if (ReferenceEquals(_activeTrack, track))
            {
                _activeTrack = null;
                release = true;
            }
        }

        if (release)
            ReleaseTrack(track);
    }

    private static void ReleaseTrack(AudioTrack track)
    {
        try
        {
            track.Stop();
        }
        catch
        {
            // Track may already have stopped naturally.
        }

        try
        {
            track.Release();
        }
        catch
        {
            // Best-effort cleanup; audio errors must never surface to the UI.
        }
    }
}
