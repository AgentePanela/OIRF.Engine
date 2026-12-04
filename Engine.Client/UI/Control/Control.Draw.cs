using System;
using System.Collections.Generic;
using System.Diagnostics;
using Apos.Shapes;
using Engine.Client.Graphics.Fonts;
using Engine.Shared.IoC;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Client.UI;

public abstract partial class Control : IDisposable
{
    private long _lastProfileStart;

    /// <summary>
    /// How this control and everything under it samples textures.
    /// Null for using the parent.
    /// </summary>
    [StyleField("sampler")]
    private TextureSampling? _sampler;

    /// <summary>
    /// Whether this control clips its children to its own <see cref="Bounds"/>. 
    /// </summary>
    protected internal virtual bool ClipsContent => false;

    /// <summary>
    /// Draws this control and its subtree, clipped to <see cref="Bounds"/> intersected with
    /// whatever was already clipped by an ancestor.
    /// </summary>
    internal void Draw(ShapeBatch sb, IFontManager fontManager, float dt)
    {
        if (!EffectivelyVisible)
            return;

        var device = GameClient.GraphicsDevice;
        var uiScale = IoCManager.Resolve<UIManager>().UIScale;
        var previousScissor = device.ScissorRectangle;
        var physicalBounds = UIBatch.ToPhysical(Bounds, uiScale);
        var clipped = Rectangle.Intersect(previousScissor, physicalBounds);

        if (clipped.Width <= 0 || clipped.Height <= 0)
            return; // fully clipped out - this and everything under it is off-screen

        // the batch already carries the parent's sampling, so leaving Sampler null inherits it for free
        var inheritedSampling = UIBatch.Sampling;
        UIBatch.SetSampling(sb, uiScale, Sampler ?? inheritedSampling);

        _lastProfileStart = Stopwatch.GetTimestamp();
        DrawSelf(sb, fontManager, dt);
        UIProfiler.Record(GetType().Name, Stopwatch.GetTimestamp() - _lastProfileStart);

        if (Children.Count > 0 && DrawsChildren)
            DrawChildren(sb, fontManager, dt, device, uiScale, previousScissor, clipped);

        UIBatch.SetSampling(sb, uiScale, inheritedSampling);
    }

    private void DrawChildren(ShapeBatch sb, IFontManager fontManager, float dt, GraphicsDevice device, float uiScale,
        Rectangle previousScissor, Rectangle clipped)
    {
        var scissorChanged = ClipsContent && clipped != previousScissor;
        if (scissorChanged)
        {
            sb.End(); //todo: fork apos.shapes and add Flush as public member instead of end/begin
            device.ScissorRectangle = clipped;
            UIBatch.Begin(sb, uiScale);
        }

        var ordered = OrderedChildren;
        for (var i = 0; i < ordered.Count; i++)
            ordered[i].Draw(sb, fontManager, dt);

        if (scissorChanged)
        {
            sb.End();
            device.ScissorRectangle = previousScissor;
            UIBatch.Begin(sb, uiScale);
        }
    }

    /// <summary>
    /// False for a control that draws its children itself.
    /// </summary>
    internal virtual bool DrawsChildren => true;

    /// <summary>
    /// Has <see cref="DrawOffscreen"/> run before the next frame is drawn.
    /// </summary>
    protected void RequestOffscreenDraw() => UIManager.RequestOffscreen(this);

    /// <summary>
    /// Draws into a render target of this controls own.
    /// </summary>
    protected internal virtual void DrawOffscreen(ShapeBatch sb, IFontManager fontManager, float dt)
    {
    }

    /// <summary>
    /// Draws this control's own visuals (background, text, sprite, etc... not its children).
    /// Runs before children, so children render on top. The base implementation draws nothing.
    /// </summary>
    protected virtual void DrawSelf(ShapeBatch sb, IFontManager fontManager, float dt)
    {
    }

    /// <summary>
    /// Rounds a logical-space draw position so it lands on a whole physical pixel once
    /// <paramref name="uiScale"/> is applied. Text especially needs this!!!!!!!!!!!!!!!!
    /// </summary>
    protected static Vector2 SnapToPixel(Vector2 logical, float uiScale)
    {
        if (uiScale <= 0f)
            return logical;

        return new Vector2(MathF.Round(logical.X * uiScale), MathF.Round(logical.Y * uiScale)) / uiScale;
    }
}
