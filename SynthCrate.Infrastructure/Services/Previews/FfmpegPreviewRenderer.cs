using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Previews;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services.Previews;

/// <summary>What one external process run produced.</summary>
/// <param name="Started">False when the binary could not be started (not found).</param>
/// <param name="TimedOut">True when the run was stopped at its time limit.</param>
public sealed record ProcessRunResult(bool Started, bool TimedOut, int ExitCode, string StandardOutput, string StandardErrorTail)
{
    public static readonly ProcessRunResult NotStarted = new(false, false, -1, string.Empty, string.Empty);
}

/// <summary>Runs an external program with an argument list (never a shell string). A seam so unit tests use a fake.</summary>
public interface IProcessRunner
{
    Task<ProcessRunResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct);
}

/// <summary>
/// <see cref="IProcessRunner"/> on <see cref="Process"/>: <see cref="ProcessStartInfo.ArgumentList"/> (each argument passed
/// as is, no shell), no window, stdin closed, stdout read whole and stderr kept to its last 2,000 characters. A run past
/// its timeout is killed with its whole process tree.
/// </summary>
public sealed class SystemProcessRunner : IProcessRunner
{
    private const int StandardErrorTailLength = 2000;

    public async Task<ProcessRunResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct)
    {
        ProcessStartInfo info = new(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments) info.ArgumentList.Add(argument);

        using Process process = new() { StartInfo = info };
        try
        {
            if (!process.Start()) return ProcessRunResult.NotStarted;
        }
        catch (Win32Exception)
        {
            return ProcessRunResult.NotStarted;
        }
        process.StandardInput.Close();

        Task<string> stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        Task<string> stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        bool timedOut = false;
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { /* already exited */ }
            await process.WaitForExitAsync(CancellationToken.None);
            ct.ThrowIfCancellationRequested();
            timedOut = true;
        }

        string error = await stderr;
        return new ProcessRunResult(true, timedOut, timedOut ? -1 : process.ExitCode, await stdout,
            error.Length > StandardErrorTailLength ? error[^StandardErrorTailLength..] : error);
    }
}

/// <summary>
/// <see cref="IPreviewRenderer"/> on ffmpeg and ffprobe (system binaries, <c>Preview:FfmpegPath</c> and
/// <c>Preview:FfprobePath</c>). The command is the spec's reference command (verified with ffmpeg 9.0 on 2026-12-17: 120.000 s,
/// AAC-LC 128 kbps, 44.1 kHz stereo, <c>moov</c> before <c>mdat</c>), plus <c>-nostdin</c>, <c>-y</c> (the temp output file
/// exists), <c>-map_metadata -1</c> (the original's tags are not copied into a public clip) and quiet logging. Each run is
/// stopped after <c>Preview:Worker:TimeoutSeconds</c> (5 minutes).
/// </summary>
public sealed class FfmpegPreviewRenderer(IProcessRunner runner, IOptions<PreviewOptions> options) : IPreviewRenderer
{
    private const double FadeSeconds = 0.15;
    private readonly SemaphoreSlim _availabilityGate = new(1, 1);
    private bool? _available;

    private TimeSpan Timeout => TimeSpan.FromSeconds(options.Value.Worker.TimeoutSeconds);

    public async Task<bool> IsAvailableAsync(CancellationToken ct)
    {
        if (_available is bool known) return known;
        await _availabilityGate.WaitAsync(ct);
        try
        {
            if (_available is bool raced) return raced;
            ProcessRunResult result = await runner.RunAsync(options.Value.FfmpegPath, ["-hide_banner", "-version"], TimeSpan.FromSeconds(30), ct);
            _available = result is { Started: true, TimedOut: false, ExitCode: 0 };
            return _available.Value;
        }
        finally
        {
            _availabilityGate.Release();
        }
    }

    public async Task<int?> MeasureDurationMsAsync(string inputPath, CancellationToken ct)
    {
        ProcessRunResult result = await runner.RunAsync(options.Value.FfprobePath, ProbeArguments(inputPath), Timeout, ct);
        if (!result.Started || result.TimedOut || result.ExitCode != 0) return null;
        string text = result.StandardOutput.Trim();
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)) return null;
        if (double.IsNaN(seconds) || seconds <= 0 || seconds > int.MaxValue / 1000.0) return null;
        return (int)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero);
    }

    public async Task<PreviewRenderResult> RenderAsync(
        string inputPath, string outputPath, int startMs, int durationMs, int bitrateKbps, CancellationToken ct)
    {
        IReadOnlyList<string> arguments = RenderArguments(inputPath, outputPath, startMs, durationMs, bitrateKbps);
        ProcessRunResult result = await runner.RunAsync(options.Value.FfmpegPath, arguments, Timeout, ct);
        if (!result.Started) return new PreviewRenderResult(PreviewRenderOutcome.Unavailable, "ffmpeg could not be started");
        if (result.TimedOut)
            return new PreviewRenderResult(PreviewRenderOutcome.TimedOut,
                string.Create(CultureInfo.InvariantCulture, $"ffmpeg ran past {options.Value.Worker.TimeoutSeconds} s"));
        if (result.ExitCode != 0)
            return new PreviewRenderResult(PreviewRenderOutcome.Failed,
                string.Create(CultureInfo.InvariantCulture, $"ffmpeg exited with code {result.ExitCode}"));
        return PreviewRenderResult.Rendered;
    }

    /// <summary>ffprobe's duration of the container, as plain seconds on stdout.</summary>
    internal static IReadOnlyList<string> ProbeArguments(string inputPath) =>
        ["-v", "error", "-show_entries", "format=duration", "-of", "default=noprint_wrappers=1:nokey=1", inputPath];

    /// <summary>The exact ffmpeg argument list (unit-tested; each element is one argument, nothing is parsed by a shell).</summary>
    internal static IReadOnlyList<string> RenderArguments(string inputPath, string outputPath, int startMs, int durationMs, int bitrateKbps)
    {
        string start = Seconds(startMs);
        string clip = Seconds(durationMs);
        string fadeOutStart = Seconds(Math.Max(0, durationMs - (int)(FadeSeconds * 1000)));
        string fade = string.Create(CultureInfo.InvariantCulture,
            $"afade=t=in:d={FadeSeconds:0.00},afade=t=out:st={fadeOutStart}:d={FadeSeconds:0.00}");
        return
        [
            "-hide_banner", "-nostdin", "-loglevel", "error", "-y",
            "-ss", start, "-t", clip, "-i", inputPath,
            "-vn", "-map_metadata", "-1", "-ac", "2", "-ar", "44100",
            "-c:a", "aac", "-b:a", string.Create(CultureInfo.InvariantCulture, $"{bitrateKbps}k"),
            "-af", fade,
            "-movflags", "+faststart",
            outputPath,
        ];
    }

    private static string Seconds(int milliseconds) =>
        (milliseconds / 1000.0).ToString("0.000", CultureInfo.InvariantCulture);

}
