using System;
using Apos.Shapes;
using Engine.Client.Graphics.Fonts;
using Engine.Shared.IoC;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended;

namespace Engine.Client.UI;

/// <summary>
/// A <see cref="PanelContainer"/> whose children are drawn into a texture and only drawn again when it is invalidated,
/// for a heavy subtree that rarely changes.
/// </summary>
public class CachedContainer : PanelContainer
{
    private RenderTarget2D? _target;
    private bool _dirty = true;
    private float _redrawTimer;

    /// <summary>
    /// Seconds between redraws on its own, 0 for only when invalidated. Layout passes and size changes always redraw.
    /// </summary>
    public float RedrawInterval { get; set; }

    internal override bool DrawsChildren => false;

    /// <summary>
    /// Draws the children again before the next frame.
    /// </summary>
    public void Invalidate()
    {
        _dirty = true;
        RequestOffscreenDraw();
    }

    protected override void ArrangeCore(Rectangle finalRect)
    {
        base.ArrangeCore(finalRect);
        Invalidate();
    }

    protected override void Update(float dt)
    {
        base.Update(dt);

        if (RedrawInterval <= 0f)
            return;

        _redrawTimer += dt;
        if (_redrawTimer < RedrawInterval)
            return;

        _redrawTimer = 0f;
        Invalidate();
    }

    protected internal override void DrawOffscreen(ShapeBatch sb, IFontManager fontManager, float dt)
    {
        if (!_dirty || !EffectivelyVisible)
            return;

        var device = GameClient.GraphicsDevice;
        var scale = IoCManager.Resolve<UIManager>().UIScale;
        var size = TargetSize(scale);
        if (size.X <= 0 || size.Y <= 0)
            return;

        if (_target is null || _target.IsDisposed || _target.Width != size.X || _target.Height != size.Y)
        {
            DisposeTarget();
            _target = new RenderTarget2D(device, size.X, size.Y, false, SurfaceFormat.Color,
                DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }

        device.SetRenderTarget(_target);
        device.Clear(Color.Transparent);
        var screenScissor = device.ScissorRectangle;
        device.ScissorRectangle = new Rectangle(0, 0, size.X, size.Y);
        UIBatch.Origin = new Vector2(Bounds.X, Bounds.Y);
        UIBatch.Reset();

        UIBatch.Begin(sb, scale);
        DrawCachedChildren(sb, fontManager, dt);
        sb.End();

        UIBatch.Origin = Vector2.Zero;
        UIBatch.Reset();
        device.ScissorRectangle = screenScissor;
        device.SetRenderTarget(null);

        _dirty = false;
    }

    protected override void DrawSelf(ShapeBatch sb, IFontManager fontManager, float dt)
    {
        base.DrawSelf(sb, fontManager, dt);

        // not drawn yet, or the size changed since
        var scale = IoCManager.Resolve<UIManager>().UIScale;
        var size = TargetSize(scale);
        if (_target is null || _target.Width != size.X || _target.Height != size.Y)
        {
            Invalidate();
            DrawCachedChildren(sb, fontManager, dt);
            return;
        }

        sb.Draw(_target, new RectangleF(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height),
            new RectangleF(0, 0, Bounds.Width * scale, Bounds.Height * scale), Color.White);
    }

    private void DrawCachedChildren(ShapeBatch sb, IFontManager fontManager, float dt)
    {
        var ordered = OrderedChildren;
        for (var i = 0; i < ordered.Count; i++)
            ordered[i].Draw(sb, fontManager, dt);
    }

    private Point TargetSize(float scale)
        => new((int)MathF.Ceiling(Bounds.Width * scale), (int)MathF.Ceiling(Bounds.Height * scale));

    private void DisposeTarget()
    {
        _target?.Dispose();
        _target = null;
    }

    protected override void OnDispose()
    {
        base.OnDispose();
        DisposeTarget();
    }
}
