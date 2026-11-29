namespace FileScape.App.Visual;

/// <summary>
/// The 3D render layers a clean capture leaves out (SHOT-02, AD-100 amendment, A3 2026-11-29). AD-100 makes every 2D item
/// interface (the canvas cull mask); in 3D, floating informational text — words that annotate the world and float or turn
/// to face you, such as a grove's "Documents · 12 shown" or Places' quarter counts — is interface too, while text fixed
/// to a built object (a gate's plate, the overlook's panel) is signage, part of the scene, and stays.
/// <para>
/// Each <c>Label3D</c> is classified where it is made (PlanetVisual.BuildSigns, PlaceWorld's Sign), explicitly rather than
/// by its billboard flag, so the exceptions are visible in code. An informational label is drawn on
/// <see cref="InfoText"/> only; the capture clears that bit from the active camera's cull mask for its one frame and puts
/// it back through the capture's restore stack (Main.Screenshot.cs BeginAcquire). Nothing else in FileScape sets render
/// layers or cull masks, and every camera starts with all 20 layers.
/// </para>
/// Preserve: <see cref="InfoText"/> is not layer 1 (the default every other node draws on); a label on it is drawn on no
/// other layer, so clearing the bit hides it entirely.
/// </summary>
public static class CaptureLayers
{
    /// <summary>The default render layer (layer 1): scenery, objects, signage.</summary>
    public const uint Scene = 1u;

    /// <summary>Floating informational 3D text (layer 20, the last of Godot's 20): hidden in clean captures.</summary>
    public const uint InfoText = 1u << 19;
}
