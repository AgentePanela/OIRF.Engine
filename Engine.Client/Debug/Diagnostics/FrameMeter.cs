using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Framework.Utilities;

namespace Engine.Client.Debug.Diagnostics;

public sealed class FrameMeter
{
    private readonly double Window = 1.0;

    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private double _frameStart = -1;
    private double _updateStart;
    private double _drawStart;
    private double _updateMs;
    private double _drawMs;

    private int _gen0;
    private int _gen1;
    private int _gen2;
    private long _allocated;

    // what the current second has added up so far
    private int _frames;
    private double _elapsed;
    private double _sumFrame;
    private double _minFrame = double.MaxValue;
    private double _maxFrame;
    private double _sumUpdate;
    private double _sumDraw;
    private int _sumGen0;
    private int _sumGen1;
    private int _sumGen2;
    private long _sumAllocated;

    public double MinFrameMs { get; private set; }
    public double AvgFrameMs { get; private set; }
    public double MaxFrameMs { get; private set; }
    public double UpdateMs { get; private set; }
    public double DrawMs { get; private set; }

    /// <summary>
    /// Frame time outside the game loop
    /// </summary>
    public double WaitMs { get; private set; }

    /// <summary>
    /// Collections per second (every thread)
    /// </summary>
    public int Gen0 { get; private set; }
    public int Gen1 { get; private set; }
    public int Gen2 { get; private set; }

    /// <summary>
    /// allocated per second, every thread
    /// </summary>
    public long AllocatedBytes { get; private set; }

    private string? _gpuName;

    public string GpuName => _gpuName ??= ReadGpuName();

    private double Now => _clock.Elapsed.TotalMilliseconds;

    public void BeginUpdate() 
        => _updateStart = Now;

    public void EndUpdate() 
        => _updateMs += Now - _updateStart;

    public void BeginDraw()
    {
        var now = Now;
        _drawStart = now;

        if (_frameStart >= 0)
            EndFrame(now - _frameStart);
        else
            SampleGc(out _, out _, out _, out _);

        _frameStart = now;
        _updateMs = 0;
        _drawMs = 0;
    }

    public void EndDraw() => _drawMs += Now - _drawStart;

    private void EndFrame(double frameMs)
    {
        SampleGc(out var gen0, out var gen1, out var gen2, out var allocated);

        _frames++;
        _elapsed += frameMs / 1000.0;
        _sumFrame += frameMs;
        _minFrame = Math.Min(_minFrame, frameMs);
        _maxFrame = Math.Max(_maxFrame, frameMs);
        _sumUpdate += _updateMs;
        _sumDraw += _drawMs;
        _sumGen0 += gen0;
        _sumGen1 += gen1;
        _sumGen2 += gen2;
        _sumAllocated += allocated;

        if (_elapsed < Window)
            return;

        MinFrameMs = _minFrame;
        AvgFrameMs = _sumFrame / _frames;
        MaxFrameMs = _maxFrame;
        UpdateMs = _sumUpdate / _frames;
        DrawMs = _sumDraw / _frames;
        WaitMs = Math.Max(0, AvgFrameMs - UpdateMs - DrawMs);
        Gen0 = (int)Math.Round(_sumGen0 / _elapsed);
        Gen1 = (int)Math.Round(_sumGen1 / _elapsed);
        Gen2 = (int)Math.Round(_sumGen2 / _elapsed);
        AllocatedBytes = (long)(_sumAllocated / _elapsed);

        _frames = 0;
        _elapsed = 0;
        _sumFrame = _sumUpdate = _sumDraw = 0;
        _minFrame = double.MaxValue;
        _maxFrame = 0;
        _sumGen0 = _sumGen1 = _sumGen2 = 0;
        _sumAllocated = 0;
    }

    private void SampleGc(out int gen0, out int gen1, out int gen2, out long allocated)
    {
        var now0 = GC.CollectionCount(0);
        var now1 = GC.CollectionCount(1);
        var now2 = GC.CollectionCount(2);
        var nowBytes = GC.GetTotalAllocatedBytes();

        (gen0, gen1, gen2, allocated) = (now0 - _gen0, now1 - _gen1, now2 - _gen2, nowBytes - _allocated);
        (_gen0, _gen1, _gen2, _allocated) = (now0, now1, now2, nowBytes);
    }

    private static string ReadGpuName()
    {
        try
        {
            var name = PlatformInfo.MonoGamePlatform == MonoGamePlatform.DesktopGL
                ? ReadGlRenderer()
                : GraphicsAdapter.DefaultAdapter.Description;

            return string.IsNullOrWhiteSpace(name) ? "?" : name;
        }
        catch (Exception)
        {
            return "?";
        }
    }

    private const uint GlRenderer = 0x1F01;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr GlGetString(uint name);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SDL_GL_GetProcAddress([MarshalAs(UnmanagedType.LPStr)] string proc);

    // needs the GL context, so only on the main thread
    private static string? ReadGlRenderer()
    {
        var proc = SDL_GL_GetProcAddress("glGetString");
        if (proc == IntPtr.Zero)
            return null;

        var glGetString = Marshal.GetDelegateForFunctionPointer<GlGetString>(proc);
        return Marshal.PtrToStringAnsi(glGetString(GlRenderer));
    }
}
