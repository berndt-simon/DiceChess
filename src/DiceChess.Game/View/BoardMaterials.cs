using Godot;

namespace DiceChess.View;

/// <summary>Look of the board: squares and frame.</summary>
public enum BoardStyle
{
    /// <summary>Maple and walnut squares in a walnut frame.</summary>
    Wood,

    /// <summary>Carrara and bluish-grey Bardiglio squares in an Emperador frame.</summary>
    Marble
}

/// <summary>The surfaces of a board style.</summary>
public sealed class BoardSkin(Material light, Material dark, Material frame, Material inlay)
{
    /// <summary>Metal of the raised strips between squares.</summary>
    public Material Inlay { get; } = inlay;

    public Material Light { get; } = light;

    public Material Dark { get; } = dark;

    public Material Frame { get; } = frame;
}

/// <summary>
/// Procedural board surfaces from <c>game/shaders</c>: every tile samples its own part of the
/// pattern (seeded by its position), so no two squares look alike and nothing needs a texture file.
/// </summary>
public static class BoardMaterials
{
    private static readonly Shader WoodShader = GD.Load<Shader>("res://game/shaders/wood.gdshader");
    private static readonly Shader MarbleShader = GD.Load<Shader>("res://game/shaders/marble.gdshader");

    public static BoardSkin For(BoardStyle style) => style switch
    {
        BoardStyle.Marble => new BoardSkin(
            Marble(new Color(0.94f, 0.93f, 0.91f), new Color(0.80f, 0.80f, 0.82f), new Color(0.50f, 0.51f, 0.55f), fineVeins: 0.45f, sharpness: 9f, halo: 0.3f),
            // Bluish grey rather than black, so the black chips keep their contrast.
            Marble(new Color(0.36f, 0.40f, 0.47f), new Color(0.28f, 0.32f, 0.39f), new Color(0.74f, 0.78f, 0.84f), fineVeins: 0.3f, sharpness: 9f, halo: 0.1f),
            Marble(new Color(0.27f, 0.18f, 0.12f), new Color(0.21f, 0.14f, 0.09f), new Color(0.52f, 0.42f, 0.32f), fineVeins: 0.25f, sharpness: 9f, halo: 0.08f, scale: 0.45f),
            Metal(new Color(0.88f, 0.89f, 0.92f), roughness: 0.34f)),

        _ => new BoardSkin(
            Wood(new Color(0.86f, 0.73f, 0.54f), new Color(0.77f, 0.61f, 0.41f), new Color(0.62f, 0.47f, 0.30f), rings: 13f),
            Wood(new Color(0.41f, 0.27f, 0.17f), new Color(0.30f, 0.19f, 0.11f), new Color(0.18f, 0.11f, 0.06f), rings: 10f),
            Wood(new Color(0.31f, 0.19f, 0.11f), new Color(0.22f, 0.13f, 0.07f), new Color(0.12f, 0.07f, 0.04f), rings: 8f, scale: 0.7f),
            Metal(new Color(0.86f, 0.58f, 0.30f), roughness: 0.38f))
    };

    /// <summary>Polished metal: silver, bronze.</summary>
    private static StandardMaterial3D Metal(Color color, float roughness) => new()
    {
        AlbedoColor = color,

        // Not a perfect mirror: the room is dark, so pure metal would only reflect darkness.
        // A touch of diffuse and a wider highlight let the lamps show it as metal.
        Metallic = 0.8f,
        Roughness = roughness,
        MetallicSpecular = 0.7f
    };

    private static ShaderMaterial Wood(Color early, Color late, Color pores, float rings, float scale = 1f)
    {
        var material = new ShaderMaterial { Shader = WoodShader };
        material.SetShaderParameter("early_wood", early);
        material.SetShaderParameter("late_wood", late);
        material.SetShaderParameter("pore_color", pores);
        material.SetShaderParameter("ring_frequency", rings);
        material.SetShaderParameter("pattern_scale", scale);
        return material;
    }

    private static ShaderMaterial Marble(Color stone, Color clouds, Color veins, float fineVeins, float sharpness, float halo, float scale = 1f)
    {
        var material = new ShaderMaterial { Shader = MarbleShader };
        material.SetShaderParameter("base_color", stone);
        material.SetShaderParameter("cloud_color", clouds);
        material.SetShaderParameter("vein_color", veins);
        material.SetShaderParameter("fine_vein_strength", fineVeins);
        material.SetShaderParameter("vein_sharpness", sharpness);
        material.SetShaderParameter("halo_strength", halo);
        material.SetShaderParameter("pattern_scale", scale);
        return material;
    }
}
