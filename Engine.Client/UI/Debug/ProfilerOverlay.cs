using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Engine.Client.Debug.Diagnostics;
using Engine.Client.GameStates;
using Engine.Client.Graphics;
using Microsoft.Xna.Framework.Input;
using Engine.Shared.Configuration;
using Engine.Shared.Configuration.CVars;
using Engine.Shared.Debug.Diagnostics;
using Engine.Shared.IoC;
using Engine.Shared.Networking;
using Microsoft.Xna.Framework;
using MonoGame.Framework.Utilities;

namespace Engine.Client.UI.Debug;

/// <summary>
/// general/camera/render/memory stats on the left, a per-system
/// update/draw bar chart on the right.
/// </summary>
public sealed class ProfilerOverlay : Overlay
{
    [Dependency] private readonly Camera2D _camera = default!;
    [Dependency] private readonly IRenderManager _renderMan = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly SystemsProfiler _profiler = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly ClientGameStateMetrics _netMetrics = default!;

    private const int RowsPerSection = 10;
    private const float RefreshInterval = 0.25f;

    // what the bandwidth bar treats as "full" - not a limit, just a scale to read against
    private const double BandwidthReferenceBps = 64 * 1024;

    private static readonly Color UpdateBarColor = new(80, 180, 255, 220);
    private static readonly Color DrawBarColor = new(80, 255, 140, 220);
    private static readonly Color NetBarColor = new(255, 200, 80, 220);
    private static readonly Color PanelBg = new(0, 0, 0, 140);

    private readonly Label _generalLabel;
    private readonly Label _fpsLabel;
    private readonly Label _cameraLabel;
    private readonly Label _resourcesLabel;
    private readonly Label _renderLabel;
    private readonly Label _memoryLabel;
    private readonly Label _stateLabel;

    private readonly Label _renderStatsLabel;
    private readonly Label _lightStatsLabel;

    private readonly BoxContainer _netPanel;
    private readonly Label _netLabel;
    private readonly ProfilerRow _bandwidthRow;
    private readonly ProfilerRow _queueRow;

    private readonly List<ProfilerRow> _updateRows;
    private readonly List<ProfilerRow> _drawRows;
    private readonly List<SystemSnapshot> _scratch = new(64);

    private readonly CachedContainer _leftCache;
    private readonly CachedContainer _rightCache;

    private float _refreshTimer;

    private readonly record struct ProfilerRow(BoxContainer Row, Label Name, ProgressBar Bar, Label Value);

    public ProfilerOverlay()
    {
        IoCManager.ResolveDependencies(this);
        MouseFilter = MouseFilterMode.Ignore; // never blocks clicks to the game/UI below
        //ZIndex = 998;
        StylesheetOverride = "EngineDefault";

        _leftCache = new CachedContainer
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        AddChild(_leftCache);

        var leftColumn = new BoxContainer { Orientation = Orientation.Vertical, Separation = 4 };
        _leftCache.AddChild(leftColumn);

        var left = new BoxContainer
        {
            Orientation = Orientation.Vertical,
            Separation = 4,
            Background = PanelBg,
            Padding = new(8, 6),
        };
        leftColumn.AddChild(left);

        _generalLabel = CreateLabel();
        _fpsLabel = CreateLabel();
        _cameraLabel = CreateLabel();
        _resourcesLabel = CreateLabel();
        _renderLabel = CreateLabel();
        _memoryLabel = CreateLabel();
        _stateLabel = CreateLabel();

        left.AddChild(_generalLabel);
        left.AddChild(new Separator());
        left.AddChild(_fpsLabel);
        left.AddChild(_cameraLabel);
        left.AddChild(new Separator());
        left.AddChild(_resourcesLabel);
        left.AddChild(new Separator());
        left.AddChild(_renderLabel);
        left.AddChild(_memoryLabel);
        left.AddChild(new Separator());
        left.AddChild(_stateLabel);

        var renderPanel = new BoxContainer
        {
            Orientation = Orientation.Vertical,
            Separation = 4,
            Background = PanelBg,
            Padding = new(8, 6),
            MinWidth = 260,
        };
        leftColumn.AddChild(renderPanel);

        renderPanel.AddChild(new Label { Text = "RENDERING", FontSize = 25f, Color = Color.White });
        _renderStatsLabel = CreateLabel();
        renderPanel.AddChild(_renderStatsLabel);

        var lightPanel = new BoxContainer
        {
            Orientation = Orientation.Vertical,
            Separation = 4,
            Background = PanelBg,
            Padding = new(8, 6),
            MinWidth = 260,
        };
        leftColumn.AddChild(lightPanel);

        lightPanel.AddChild(new Label { Text = "LIGHTING", FontSize = 25f, Color = Color.White });
        _lightStatsLabel = CreateLabel();
        lightPanel.AddChild(_lightStatsLabel);

        _netPanel = new BoxContainer
        {
            Orientation = Orientation.Vertical,
            Separation = 4,
            Background = PanelBg,
            Padding = new(8, 6),
            MinWidth = 260,
            Visible = false, // nothing to say until there is a server
        };
        leftColumn.AddChild(_netPanel);

        _netPanel.AddChild(new Label { Text = "NETWORKING", FontSize = 25f, Color = Color.White });
        _netLabel = CreateLabel();
        _netPanel.AddChild(_netLabel);
        _bandwidthRow = BuildRow(_netPanel, NetBarColor, "band");
        _queueRow = BuildRow(_netPanel, NetBarColor, "queue");

        var right = new BoxContainer
        {
            Orientation = Orientation.Vertical,
            Separation = 4,
            Background = PanelBg,
            Padding = new(8, 6),
            MinWidth = 350,
        };
        _rightCache = new CachedContainer
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
        };
        _rightCache.AddChild(right);
        AddChild(_rightCache);

        right.AddChild(new Label { Text = "SYSTEMS PROFILER" });
        right.AddChild(new Separator());
        right.AddChild(new Label { Text = "UPDATE", FontSize = 25f, Color = Color.White });
        _updateRows = BuildRows(right, RowsPerSection, UpdateBarColor);
        right.AddChild(new Separator());
        right.AddChild(new Label { Text = "DRAW", FontSize = 25f, Color = Color.White });
        _drawRows = BuildRows(right, RowsPerSection, DrawBarColor);

        RefreshStats();
        RefreshRendering();
        RefreshLighting();
        RefreshSystems();
        RefreshNetworking();
    }

    protected override void Update(float dt)
    {
        base.Update(dt);
        _refreshTimer += dt;
        if (_refreshTimer < RefreshInterval)
            return;

        _refreshTimer = 0f;
        RefreshStats();
        RefreshRendering();
        RefreshLighting();
        RefreshSystems();
        RefreshNetworking();
        _leftCache.Invalidate();
        _rightCache.Invalidate();
    }

    private void RefreshStats()
    {
        var time = GameClient.Timing;
        var gfx = GameClient.Graphics;
        var frame = GameClient.Instance.FrameMeter;
        var builtDate = File.GetLastWriteTime(Assembly.GetExecutingAssembly().Location);

        _generalLabel.Text = $"{GameClient.Options.Title} - {_cfg.Get(GameCVars.GameVersion)} (built {builtDate:g})\n" +
                              $"Engine {_cfg.Get(EngineCvars.EngineVersion)} | {PlatformInfo.GraphicsBackend} | {PlatformInfo.MonoGamePlatform}\n" +
                              $"GPU: {frame.GpuName}";

        _fpsLabel.Text = $"FPS: {time.Fps} ({time.DeltaTime * 1000f:0.00}ms) | frame min {FormatMs(frame.MinFrameMs)} / " +
                         $"avg {FormatMs(frame.AvgFrameMs)} / max {FormatMs(frame.MaxFrameMs)}\n" +
                         $"Update {FormatMs(frame.UpdateMs)} | Draw {FormatMs(frame.DrawMs)} | " +
                         $"Waiting {FormatMs(frame.WaitMs)} (buff-swap: GPU/vsync)";
        _cameraLabel.Text = $"Camera: {_camera.Position.X:0.0}, {_camera.Position.Y:0.0} | Zoom {_camera.Zoom:0.00}x";

        var entityCount = GameClient.EntityManager.GetEntityCount();
        _resourcesLabel.Text = $"Resolution: {gfx.PreferredBackBufferWidth}x{gfx.PreferredBackBufferHeight} | Entities: {entityCount}";

        _renderLabel.Text = UIProfiler.LogSnapshot(true).TrimEnd();

        _memoryLabel.Text = MemoryMeter.GetInfo();
        _stateLabel.Text = $"State: {GameClient.GameState} | Elapsed: {FormatTime(time.TotalTime)}";
    }

    private void RefreshRendering()
    {
        var stats = _renderMan.Stats;
        var text =
            $"World: {FormatMs(stats.TotalMs)} (submit {FormatMs(stats.SubmitMs)} | sort {FormatMs(stats.SortMs)} | " +
            $"flush {FormatMs(stats.FlushMs)} | present {FormatMs(stats.PresentMs)})\n" +
            $"Draw calls: {stats.DrawCalls} | Triangles: {stats.Primitives} | Texture swaps: {stats.TextureSwaps}\n" +
            $"Batches: {stats.Batches} ({stats.SpriteBatches} sprite, {stats.ShapeBatches} shape) | Quads: {stats.Quads}\n" +
            $"Breaks: {stats.BreaksByTexture} texture | {stats.BreaksByShader} shader | {stats.BreaksBySampler} sampler | " +
            $"{stats.BreaksByBlend} blend | {stats.BreaksByMask} mask | {stats.BreaksByKind} sprite/shape\n" +
            $"Shaders: {stats.SharedShaders} shared | {stats.OwnedShaders} owned\n" +
            $"Submitted: {stats.Submitted} | Culled: {stats.Culled} | Target switches: {stats.TargetSwitches}";

        text += $"\nPost effects: {stats.PostEffects} ({FormatMs(stats.PostProcessMs)}) | Targets: {stats.TargetBytes / (1024.0 * 1024.0):0.0}MB";
        foreach (var viewport in stats.Viewports)
            text += $"\n{viewport.Name}: {viewport.Width}x{viewport.Height} | {viewport.Items} items | {FormatMs(viewport.Ms)}";

        foreach (var overlay in stats.Overlays)
            text += $"\n{overlay.Name} ({overlay.Stage}): {FormatMs(overlay.Ms)}";

        _renderStatsLabel.Text = text;
    }

    private void RefreshLighting()
    {
        var light = _renderMan.Stats.Light;

        var chunks = !light.CacheEnabled
            ? "off (light.cache)"
            : light.ChunksInUse
                ? $"{light.ChunksResident}/{light.ChunkCapacity} kept | {light.ChunksRebuilt} redrawn"
                : $"too many for the view ({light.ChunkCapacity} max): static lights added one by one";

        var fov = light.ViewportsWithFov == 0
            ? "off"
            : $"{FormatMs(light.FovMs)} | {light.FovSegments} edges";

        _lightStatsLabel.Text =
            $"Time: {FormatMs(light.PrepareMs + light.LightMapMs)} (lights {FormatMs(light.PrepareMs)} | " +
            $"light maps {FormatMs(light.LightMapMs)})\n" +
            $"Lights: {light.Lights} ({light.StaticLights} static, {light.DynamicLights} dynamic, " +
            $"{light.AnimatedLights} animated) | drawn this frame: {light.LightsDrawn}\n" +
            $"Sprite lights: {light.SpriteLights}\n" +
            $"Shadow edges drawn: {light.ShadowSegments}\n" +
            $"Field of view: {fov}\n" +
            $"Bloom: {(light.BloomMs > 0 ? FormatMs(light.BloomMs) : "off")}\n" +
            $"Chunks: {chunks}\n" +
            $"Atlas pages: {light.StaticAtlasPages} static, {light.DynamicAtlasPages} dynamic | " +
            $"Memory: {light.CacheBytes / (1024.0 * 1024.0):0.0}MB\n" +
            $"Light maps: {light.LightMapTexels / 1000.0:0.#}k texels";
    }

    private void RefreshSystems()
    {
        _scratch.Clear();
        foreach (var snapshot in _profiler.GetAll())
            _scratch.Add(snapshot);

        FillSection(_updateRows, s => s.UpdateMs);
        FillSection(_drawRows, s => s.DrawMs);
    }

    private void FillSection(List<ProfilerRow> rows, Func<SystemSnapshot, double> selector)
    {
        var ordered = _scratch.OrderByDescending(selector).Take(rows.Count).ToList();
        var maxMs = ordered.Count > 0 ? Math.Max(0.001, selector(ordered[0])) : 0.001;

        for (var i = 0; i < rows.Count; i++)
        {
            if (i >= ordered.Count)
            {
                rows[i].Row.Visible = false;
                continue;
            }

            var snapshot = ordered[i];
            var ms = selector(snapshot);

            rows[i].Row.Visible = true;
            rows[i].Name.Text = TruncateName(snapshot.Name);
            rows[i].Bar.Value = (float)(ms / maxMs);
            rows[i].Value.Text = FormatMs(ms);
        }
    }

    private static List<ProfilerRow> BuildRows(BoxContainer parent, int count, Color barColor)
    {
        var rows = new List<ProfilerRow>(count);
        for (var i = 0; i < count; i++)
            rows.Add(BuildRow(parent, barColor, null));

        return rows;
    }

    /// <summary>
    /// One name/bar/value row. A row with a fixed <paramref name="name"/> starts visible; the profiler chart builds
    /// them hidden and names them as it fills them.
    /// </summary>
    private static ProfilerRow BuildRow(BoxContainer parent, Color barColor, string? name)
    {
        var row = new BoxContainer { Orientation = Orientation.Horizontal, Separation = 6, Visible = name is not null };
        var nameLabel = new Label { Width = 120, FontSize = 18f, Color = Color.White, AutoWrap = false, Text = name ?? "" };
        var bar = new ProgressBar { Width = 100, BarThickness = 12f, FillColor = barColor };
        var value = new Label { MinWidth = 55, FontSize = 18f, Color = Color.White, TextAlign = HorizontalAlignment.Right };

        row.AddChild(nameLabel);
        row.AddChild(bar);
        row.AddChild(value);
        parent.AddChild(row);

        return new ProfilerRow(row, nameLabel, bar, value);
    }

    private void RefreshNetworking()
    {
        // only a connected client can report
        if (!_net.IsClient || _net.MySession is not { } session)
        {
            _netPanel.Visible = false;
            return;
        }

        _netPanel.Visible = true;

        var timing = GameClient.Timing;
        var latest = _netMetrics.Latest;
        var bps = _netMetrics.BytesPerSecond(timing.TickRate);
        var behind = timing.CurTick.Value > _netMetrics.LastAppliedTick.Value
            ? timing.CurTick - _netMetrics.LastAppliedTick
            : 0;

        _netLabel.Text =
            $"Ping: {session.Ping}ms | {session.RemoteEndPoint}\n" +
            $"Tick: {_netMetrics.LastAppliedTick} (behind {behind})\n" +
            $"State: {FormatBytes(latest.Bytes)} in {latest.Blocks} block(s)\n" +
            $"Entities: {latest.Entities} (+{latest.Entering} / -{latest.Leaving})" +
            (_netMetrics.AwaitingFull ? "\nWaiting on a full state" : "");

        _bandwidthRow.Bar.Value = (float)Math.Clamp(bps / BandwidthReferenceBps, 0.0, 1.0);
        _bandwidthRow.Value.Text = $"{FormatBytes((int)bps)}/s";

        _queueRow.Bar.Value = Math.Clamp(latest.Queued / 5f, 0f, 1f);
        _queueRow.Value.Text = latest.Queued.ToString();
    }

    private static string FormatBytes(int bytes)
    {
        if (bytes >= 1024 * 1024)
            return $"{bytes / (1024.0 * 1024.0):0.00}MB";

        return bytes >= 1024 ? $"{bytes / 1024.0:0.0}KB" : $"{bytes}B";
    }

    private static Label CreateLabel() => new() { Color = Color.White, FontSize = 18f };

    private static string TruncateName(string name)
    {
        name = name.Replace("System", "Sys").Replace("Manager", "Mgr");
        return name.Length <= 14 ? name : name[..14];
    }

    private static string FormatTime(double t)
    {
        var span = TimeSpan.FromSeconds(t);
        return span.TotalHours >= 1 ? span.ToString(@"hh\:mm\:ss") : span.ToString(@"mm\:ss");
    }

    private static string FormatMs(double ms)
    {
        if (ms >= 1000.0) return $"{ms / 1000.0:0.00}s";
        if (ms >= 1.0) return $"{ms:0.00}ms";
        if (ms >= 0.001) return $"{ms * 1000.0:0.0}µs";
        return "0µs";
    }
}
