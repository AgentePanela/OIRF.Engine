using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace Engine.Client.UI;

/// <summary>
/// Tracks interface frame usage
/// </summary>
public static class UIProfiler
{
    private static Dictionary<string, (long Ticks, int Count)> _samples = new();
    private static Dictionary<string, (long Ticks, int Count)> _shownSamples = new();
    private static int _batches;
    private static int _batchesShown;
    private static readonly Stopwatch _frameWatch = new();
    private static int _controlCount;

    private static long _updateStart;
    private static double _frameUpdateMs;

    // added up over the current second
    private static long _windowStart = Stopwatch.GetTimestamp();
    private static int _frames;
    private static double _sumUpdate;
    private static double _sumDraw;
    private static double _maxDraw;
    private static double _maxTotal;
    private static double _sumLayout;
    private static int _layoutRuns;

    // published once a second
    private static int _shownFrames;
    private static double _avgUpdate;
    private static double _avgDraw;
    private static double _maxDrawShown;
    private static double _maxTotalShown;
    private static double _layoutShown;
    private static int _layoutRunsShown;
    private static int _controlsShown;

    internal static void BeginFrame()
    {
        _controlCount = 0;
        _frameWatch.Restart();
    }

    internal static void EndFrame()
    {
        _frameWatch.Stop();
        var drawMs = _frameWatch.Elapsed.TotalMilliseconds;

        _frames++;
        _sumUpdate += _frameUpdateMs;
        _sumDraw += drawMs;
        _maxDraw = Math.Max(_maxDraw, drawMs);
        _maxTotal = Math.Max(_maxTotal, _frameUpdateMs + drawMs);
        _frameUpdateMs = 0;

        if (Stopwatch.GetElapsedTime(_windowStart).TotalSeconds < 1.0)
            return;

        _shownFrames = _frames;
        _avgUpdate = _sumUpdate / _frames;
        _avgDraw = _sumDraw / _frames;
        _maxDrawShown = _maxDraw;
        _maxTotalShown = _maxTotal;
        _layoutShown = _sumLayout;
        _layoutRunsShown = _layoutRuns;
        _controlsShown = _controlCount;
        _batchesShown = _batches;
        (_shownSamples, _samples) = (_samples, _shownSamples);
        _samples.Clear();

        _windowStart = Stopwatch.GetTimestamp();
        _frames = 0;
        _sumUpdate = _sumDraw = _maxDraw = _maxTotal = _sumLayout = 0;
        _layoutRuns = 0;
        _batches = 0;
    }

    internal static void RecordBatch() => _batches++;

    internal static void BeginUpdate() => _updateStart = Stopwatch.GetTimestamp();

    // more than one Update can run before a Draw
    internal static void EndUpdate()
        => _frameUpdateMs += (Stopwatch.GetTimestamp() - _updateStart) * 1000.0 / Stopwatch.Frequency;

    internal static void RecordLayout(long ticks)
    {
        _layoutRuns++;
        _sumLayout += ticks * 1000.0 / Stopwatch.Frequency;
    }

    internal static void Record(string typeName, long ticks)
    {
        _controlCount++;
        _samples[typeName] = _samples.TryGetValue(typeName, out var existing)
            ? (existing.Ticks + ticks, existing.Count + 1)
            : (ticks, 1);
    }

    /// <summary>
    /// Averages and peaks of the last second.
    /// </summary>
    public static string LogSnapshot(bool shortVersion = false)
    {
        var sb = new StringBuilder();
        var frameMs = GameClient.Instance.FrameMeter.AvgFrameMs;
        var uiAvg = _avgUpdate + _avgDraw;
        var share = frameMs > 0 ? uiAvg / frameMs * 100 : 0;

        sb.AppendLine($"UI avg {uiAvg:0.00}ms ({share:0}% of the frame) | max {_maxTotalShown:0.00}ms");
        sb.AppendLine(
            $"  update {_avgUpdate:0.00}ms | draw avg {_avgDraw:0.00} / max {_maxDrawShown:0.00}ms over {_controlsShown} controls | " +
            $"layout {_layoutShown:0.00}ms, ran {_layoutRunsShown}/{_shownFrames} frames");

        if (shortVersion)
            return sb.ToString();

        var frames = Math.Max(1, _shownFrames);
        var selfMs = _shownSamples.Values.Sum(v => v.Ticks) * 1000.0 / Stopwatch.Frequency / frames;
        sb.AppendLine($"  batches per frame: {(double)_batchesShown / frames:0.0} (each Begin of the UI ShapeBatch: scissor, sampling)");
        sb.AppendLine($"  DrawSelf of every control: {selfMs:0.000}ms | the rest of draw (flushes, scissor, state): {Math.Max(0, _avgDraw - selfMs):0.000}ms");
        sb.AppendLine($"  {"type",-24} {"ms/frame",9} {"count",7} {"us each",9}");

        foreach (var (type, sample) in _shownSamples.OrderByDescending(kv => kv.Value.Ticks))
        {
            var ms = sample.Ticks * 1000.0 / Stopwatch.Frequency / frames;
            var count = (double)sample.Count / frames;
            sb.AppendLine($"  {type,-24} {ms,9:0.000} {count,7:0.#} {ms * 1000.0 / Math.Max(1, count),9:0.0}");
        }

        return sb.ToString();
    }
}
