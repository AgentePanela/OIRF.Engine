using System;
using Apos.Shapes;
using Engine.Client.Graphics.Fonts;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended;

namespace Engine.Client.UI;

/// <summary>
/// pixels in one column of a <see cref="ScrollingGraph"/>.
/// </summary>
public readonly record struct GraphSegment(int Top, int Length, Color Color);

/// <summary>
/// A graph that scrolls left one pixel column.
/// </summary>
public class ScrollingGraph : Control
{
    private readonly int _segmentsPerColumn;

    private readonly GraphSegment[] _segments;
    private readonly int[] _segmentCounts;

    private int _head;   // the slot the next column goes
    private int _filled; // how many slots have a column
    private int _pending; // columns pending
    private bool _redrawAll = true;

    private RenderTarget2D? _target;

    /// <summary>
    /// How many columns it keeps, and how wide it is.
    /// </summary>
    public int ColumnCount { get; }

    public int ColumnHeight { get; }

    /// <summary>
    /// Behind every column, and where there is no column yet.
    /// </summary>
    public Color BackgroundColor { get; set; } = Color.Transparent;

    public ScrollingGraph(int columnCount, int columnHeight, int segmentsPerColumn = 4)
    {
        ColumnCount = Math.Max(1, columnCount);
        ColumnHeight = Math.Max(1, columnHeight);
        _segmentsPerColumn = Math.Max(1, segmentsPerColumn);
        _segments = new GraphSegment[ColumnCount * _segmentsPerColumn];
        _segmentCounts = new int[ColumnCount];

        MinWidth = ColumnCount;
        MinHeight = ColumnHeight;
    }

    /// <summary>
    /// Adds a column on the right, made of <paramref name="segments"/>.
    /// </summary>
    public void PushColumn(ReadOnlySpan<GraphSegment> segments)
    {
        var count = Math.Min(segments.Length, _segmentsPerColumn);
        segments[..count].CopyTo(_segments.AsSpan(_head * _segmentsPerColumn, count));
        _segmentCounts[_head] = count;

        _head = (_head + 1) % ColumnCount;
        _filled = Math.Min(_filled + 1, ColumnCount);
        _pending = Math.Min(_pending + 1, ColumnCount);
        RequestOffscreenDraw();
    }

    /// <summary>
    /// Removes every column.
    /// </summary>
    public void Clear()
    {
        _head = _filled = _pending = 0;
        _redrawAll = true;
        RequestOffscreenDraw();
    }

    protected internal override void DrawOffscreen(ShapeBatch sb, IFontManager fontManager, float dt)
    {
        var device = GameClient.GraphicsDevice;
        if (_target is null || _target.IsDisposed)
        {
            _target = new RenderTarget2D(device, ColumnCount, ColumnHeight, false, SurfaceFormat.Color,
                DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            _redrawAll = true;
        }

        var redrawAll = _redrawAll || _pending >= ColumnCount;
        var columns = redrawAll ? _filled : _pending;

        device.SetRenderTarget(_target);
        if (redrawAll)
            device.Clear(Color.Transparent);

        // the slots being redrawn are the last columns before the head
        sb.Begin(blendState: BlendState.Opaque);
        for (var i = 0; i < columns; i++)
            Fill(sb, new Rectangle(Slot(i, columns), 0, 1, ColumnHeight), BackgroundColor);
        sb.End();

        sb.Begin();
        for (var i = 0; i < columns; i++)
        {
            var slot = Slot(i, columns);
            var first = slot * _segmentsPerColumn;
            for (var s = 0; s < _segmentCounts[slot]; s++)
            {
                var segment = _segments[first + s];
                var top = Math.Max(0, segment.Top);
                var bottom = Math.Min(ColumnHeight, segment.Top + segment.Length);
                if (bottom > top)
                    Fill(sb, new Rectangle(slot, top, 1, bottom - top), segment.Color);
            }
        }

        sb.End();
        device.SetRenderTarget(null);
        _pending = 0;
        _redrawAll = false;
    }

    private int Slot(int i, int count) => ((_head - count + i) % ColumnCount + ColumnCount) % ColumnCount;

    private static void Fill(ShapeBatch sb, Rectangle rect, Color color)
        => sb.FillRectangle(new Vector2(rect.X, rect.Y), new Vector2(rect.Width, rect.Height),
            new ColorGradient(color).Resolve(rect), aaSize: 0f);

    protected override void DrawSelf(ShapeBatch sb, IFontManager fontManager, float dt)
    {
        base.DrawSelf(sb, fontManager, dt);

        // oldest on the left, so a full history exactly fills the graph
        if (BackgroundColor.A > 0 && _filled < ColumnCount)
            Fill(sb, new Rectangle(Bounds.X + _filled, Bounds.Y, ColumnCount - _filled, ColumnHeight), BackgroundColor);

        if (_target is null || _filled == 0)
            return;

        var oldest = _filled < ColumnCount ? 0 : _head;
        var firstPart = _filled < ColumnCount ? _filled : ColumnCount - oldest;
        sb.Draw(_target, new RectangleF(Bounds.X, Bounds.Y, firstPart, ColumnHeight),
            new RectangleF(oldest, 0, firstPart, ColumnHeight), Color.White);

        if (firstPart < _filled)
        {
            sb.Draw(_target, new RectangleF(Bounds.X + firstPart, Bounds.Y, _filled - firstPart, ColumnHeight),
                new RectangleF(0, 0, _filled - firstPart, ColumnHeight), Color.White);
        }
    }

    protected override void OnDispose()
    {
        base.OnDispose();

        _target?.Dispose();
        _target = null;
    }
}
