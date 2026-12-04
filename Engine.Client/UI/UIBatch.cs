using Apos.Shapes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended;

namespace Engine.Client.UI;

public enum TextureSampling
{
    /// <summary>
    /// Smooth - default.
    /// </summary>
    Linear,

    /// <summary>
    /// Nearest pixel, for pixel art.
    /// </summary>
    Point,
}

/// <summary>
/// Starts the UI ShapeBatch with the state the control being drawn needs. Anything that has to End() the batch mid-draw
/// (to change the scissor rect, for example) must Begin() it again through here, or it drops the current sampling.
/// </summary>
public static class UIBatch
{
    private static readonly RasterizerState ScissorRasterizer = new() { ScissorTestEnable = true };
    public static TextureSampling Sampling { get; private set; } = TextureSampling.Linear;

    /// <summary>
    /// The UI position at the top left of the target being drawn.
    /// </summary>
    public static Vector2 Origin { get; internal set; }

    public static void Begin(ShapeBatch sb, float uiScale)
    {
        UIProfiler.RecordBatch();
        var sampler = Sampling == TextureSampling.Point ? SamplerState.PointClamp : null;
        var view = Matrix.CreateTranslation(-Origin.X, -Origin.Y, 0f) * Matrix.CreateScale(uiScale);
        sb.Begin(view: view, samplerState: sampler, rasterizerState: ScissorRasterizer);
    }

    /// <summary>
    /// A rectangle in UI units to target pixels, for <see cref="GraphicsDevice.ScissorRectangle"/>.
    /// </summary>
    public static Rectangle ToPhysical(RectangleF area, float uiScale) => new(
        (int)((area.X - Origin.X) * uiScale), (int)((area.Y - Origin.Y) * uiScale),
        (int)(area.Width * uiScale), (int)(area.Height * uiScale));
    
    public static void SetSampling(ShapeBatch sb, float uiScale, TextureSampling sampling)
    {
        if (sampling == Sampling)
            return;

        sb.End();
        Sampling = sampling;
        Begin(sb, uiScale);
    }

    internal static void Reset() => Sampling = TextureSampling.Linear;
}
