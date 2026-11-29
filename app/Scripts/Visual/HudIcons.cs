using Godot;

namespace FileScape.App.Visual;

/// <summary>
/// Icons of the interface itself, not of file types (A1, 2026-11-29: the toolbar's camera was a 📷 emoji that rendered as
/// a small ambiguous glyph). Original white silhouettes on the same 24-unit grid as <see cref="FileIcons"/>, drawn for
/// FileScape (ICON-01, AD-24: no third-party artwork), rasterised once at start-up through
/// <see cref="FileIcons.RasterizeSvg"/>. They are kept out of <see cref="IconKind"/> on purpose: that enum's values are the
/// world atlas's cells and its count feeds the badge shader.
/// Preserve: white silhouettes (a button tints them with its icon colours); textures rasterised at
/// <see cref="IconPixels"/> with mipmaps, so they stay crisp from UI scale 1 to 3 when drawn at about 20 units.
/// </summary>
public static class HudIcons
{
    /// <summary>
    /// Texture size, pixels: about three times the 20-unit size the toolbar draws it at, so it is downsampled (mipmapped)
    /// at UI scales up to 3 and never blurred by upscaling.
    /// </summary>
    public const int IconPixels = 72;

    /// <summary>The dark detail colour inside the white silhouette (the lens ring), as in the type icons.</summary>
    private const string Ink = "#1b2333";

    /// <summary>
    /// A compact camera: a rounded body with a raised viewfinder hump at the top, a dark lens ring with a light glass, and
    /// a small dark flash window top right. Drawn at the toolbar's 20 units (Hud.Screenshot.cs,
    /// CameraIconUnits), its shape reads as "camera" (A1).
    /// </summary>
    private const string CameraSvg =
        "<path d='M8.2 5.5l1.3-2h5l1.3 2H20a2 2 0 0 1 2 2v10.5a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V7.5a2 2 0 0 1 2-2z' fill='#fff'/>" +
        "<circle cx='12' cy='12.8' r='4.6' fill='" + Ink + "'/>" +
        "<circle cx='12' cy='12.8' r='2.7' fill='#fff' fill-opacity='.85'/>" +
        "<circle cx='18.4' cy='8.4' r='1' fill='" + Ink + "'/>";

    private static Texture2D? _camera;

    /// <summary>The camera (the screenshot button).</summary>
    public static Texture2D Camera => _camera ??= Make(CameraSvg, "camera");

    private static Texture2D Make(string svg, string name)
    {
        var img = FileIcons.RasterizeSvg(svg, IconPixels, name);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
}
