using Godot;
using Side = DiceChess.Core.Side;

namespace DiceChess.View;

/// <summary>Every colour and material in one place so the look can be tuned without a hunt.</summary>
public static class Palette
{
    public static readonly Color Table = new(0.09f, 0.12f, 0.11f);

    public static readonly Color WhiteChip = new(0.93f, 0.90f, 0.82f);
    public static readonly Color BlackChip = new(0.11f, 0.09f, 0.09f);

    public static readonly Color Selection = new(1.00f, 0.72f, 0.20f);
    public static readonly Color MoveMarker = new(0.35f, 0.68f, 1.00f);
    public static readonly Color CaptureMarker = new(1.00f, 0.50f, 0.10f);
    public static readonly Color LastMove = new(0.20f, 0.85f, 0.80f);
    public static readonly Color Safe = new(0.35f, 0.90f, 0.45f);
    public static readonly Color Warning = new(1.00f, 0.80f, 0.20f);
    public static readonly Color Doom = new(1.00f, 0.15f, 0.05f);

    public static Color ChipColor(Side side) => side == Side.White ? WhiteChip : BlackChip;

    /// <summary>Ghost tint for the class a chip has rolled: warm for White, cold for Black.</summary>
    public static Color GhostColor(Side side) => side == Side.White ? new Color(1.0f, 0.6f, 0.1f) : new Color(0.45f, 0.75f, 1.0f);

    public static StandardMaterial3D Solid(Color albedo, float roughness = 0.6f, float clearcoat = 0f) => new()
    {
        AlbedoColor = albedo,
        Roughness = roughness,
        ClearcoatEnabled = clearcoat > 0f,
        Clearcoat = clearcoat
    };

    public static StandardMaterial3D Glow(Color color, float alpha, float energy) => new()
    {
        AlbedoColor = new Color(color, alpha),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        EmissionEnabled = true,
        Emission = color,
        EmissionEnergyMultiplier = energy,
        CullMode = BaseMaterial3D.CullModeEnum.Back
    };

    public static StandardMaterial3D Ghost(Side side) => new()
    {
        AlbedoColor = new Color(GhostColor(side), 0.85f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        EmissionEnabled = true,
        Emission = GhostColor(side),
        EmissionEnergyMultiplier = 1.4f,
        Roughness = 0.2f,
        RimEnabled = true,
        Rim = 0.8f
    };
}
