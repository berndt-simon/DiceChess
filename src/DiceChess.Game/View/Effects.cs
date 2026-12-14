using Godot;

namespace DiceChess.View;

/// <summary>One-shot particle bursts. Each frees itself once its particles have died.</summary>
public static class Effects
{
    /// <summary>The stuck-chip death: shards in the chip's colour, a fireball and a flash.</summary>
    public static void Explode(Node parent, Vector3 at, Color chipColor)
    {
        var root = new Node3D { Position = at };
        parent.AddChild(root);

        root.AddChild(Burst(
            amount: 70,
            lifetime: 1.6f,
            mesh: new BoxMesh { Size = new Vector3(0.07f, 0.03f, 0.05f) },
            material: Palette.Solid(chipColor, roughness: 0.3f),
            velocity: new SpeedRange(3.5f, 7.5f),
            gravity: -12f,
            ramp: null));

        var fire = new Gradient();
        fire.SetColor(0, new Color(1f, 0.95f, 0.6f));
        fire.SetColor(1, new Color(0.6f, 0.05f, 0.0f, 0f));
        fire.AddPoint(0.35f, new Color(1f, 0.45f, 0.05f, 0.9f));

        root.AddChild(Burst(
            amount: 40,
            lifetime: 0.9f,
            mesh: new SphereMesh { Radius = 0.09f, Height = 0.18f, RadialSegments = 8, Rings = 4 },
            material: FireMaterial(),
            velocity: new SpeedRange(1.2f, 3.2f),
            gravity: 2f,
            ramp: fire));

        var flash = new OmniLight3D { LightColor = new Color(1f, 0.55f, 0.2f), LightEnergy = 9f, OmniRange = 5f, Position = new Vector3(0f, 0.6f, 0f) };
        root.AddChild(flash);
        root.CreateTween().TweenProperty(flash, Light3D.PropertyName.LightEnergy.ToString(), 0f, 0.5f);

        FreeLater(root, 2.2f);
    }

    /// <summary>A smaller puff where a captured chip is knocked off.</summary>
    public static void Puff(Node parent, Vector3 at, Color color)
    {
        var root = new Node3D { Position = at };
        parent.AddChild(root);
        root.AddChild(Burst(
            amount: 24,
            lifetime: 0.8f,
            mesh: new BoxMesh { Size = new Vector3(0.05f, 0.05f, 0.05f) },
            material: Palette.Solid(color, roughness: 0.4f),
            velocity: new SpeedRange(1.5f, 3.5f),
            gravity: -9f,
            ramp: null));
        FreeLater(root, 1.2f);
    }

    private static CpuParticles3D Burst(int amount, float lifetime, Mesh mesh, Material material, SpeedRange velocity, float gravity, Gradient? ramp)
    {
        mesh.SurfaceSetMaterial(0, material);

        var particles = new CpuParticles3D
        {
            Amount = amount,
            Lifetime = lifetime,
            OneShot = true,
            Explosiveness = 1f,
            Mesh = mesh,
            Direction = Vector3.Up,
            Spread = 75f,
            InitialVelocityMin = velocity.Min,
            InitialVelocityMax = velocity.Max,
            Gravity = new Vector3(0f, gravity, 0f),
            AngularVelocityMin = -360f,
            AngularVelocityMax = 360f,
            ParticleFlagRotateY = true,
            ScaleAmountMin = 0.6f,
            ScaleAmountMax = 1.4f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 0.15f,
            Emitting = true
        };

        if (ramp is not null)
        {
            particles.ColorRamp = ramp;
        }

        return particles;
    }

    private static StandardMaterial3D FireMaterial() => new()
    {
        VertexColorUseAsAlbedo = true,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = new Color(1f, 1f, 1f)
    };

    private static void FreeLater(Node node, float seconds) =>
        node.GetTree().CreateTimer(seconds).Timeout += node.QueueFree;

    /// <summary>Initial particle speed bounds, metres per second.</summary>
    private readonly record struct SpeedRange(float Min, float Max);
}
