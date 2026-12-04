using Engine.Shared.Graphics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Client.Graphics;

// only exist because sprite comp is shared :p

public struct TextureLighting
{
    public LightBaseMode Mode;

    /// <summary>
    /// World position of the base, for <see cref="LightBaseMode.Line"/> and <see cref="LightBaseMode.Point"/>.
    /// </summary>
    public Vector2 Base;

    /// <summary>
    /// 0 is lit, 1 unlit
    /// </summary>
    public float Emission;

    /// <summary>
    /// Emission per pixel, added to <see cref="Emission"/>: r premultiplied by a, read at the same uv as the texture
    /// drawn. For an image made of several pieces that each take the light their own way (a post shader).
    /// </summary>
    public Texture2D? EmissionMap;

    public TextureLighting(LightBaseMode mode, Vector2 @base, float emission)
    {
        Mode = mode;
        Base = @base;
        Emission = emission;
    }

    /// <summary>
    /// Drawn at full brightness whatever the light.
    /// </summary>
    public static TextureLighting Unshaded => new(LightBaseMode.Pixel, Vector2.Zero, 1f);
}
