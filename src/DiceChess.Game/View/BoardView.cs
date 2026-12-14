using System;
using System.Collections.Generic;
using DiceChess.Core;
using DiceChess.Core.Geometry;
using Godot;
using Side = DiceChess.Core.Side;

namespace DiceChess.View;

/// <summary>
/// The 3D board: tiles, chips, markers and every animation. It never decides anything; it is
/// handed the engine's events in order and plays them one after another, raising
/// <see cref="EventPresented"/> as each lands so the HUD narrates in step with the picture.
/// </summary>
public sealed partial class BoardView : Node3D
{
    private const float ChipHeight = 0.14f;
    private const float GhostScale = 0.95f;

    private readonly Dictionary<int, MeshInstance3D> _chips = [];
    private string _riskWord = string.Empty;
    private Tween? _flip;

    private const int NormalTicksPerSecond = 60;
    private const int FlipTicksPerSecond = 240;

    /// <summary>Bodies of a table flip, removed when the next match starts.</summary>
    private readonly List<Node> _flipNodes = [];
    private readonly Queue<Func<Tween?>> _steps = new();
    private readonly List<Node3D> _markers = [];
    private readonly List<Label3D> _coordinates = [];
    private readonly List<MeshInstance3D> _lightTiles = new(Square.Count / 2);
    private readonly List<MeshInstance3D> _darkTiles = new(Square.Count / 2);
    private readonly MeshInstance3D _frame = new()
    {
        Name = "Frame",
        Mesh = PieceModels.ToArrayMesh(Slab.Build(4.55f, 4.55f, FrameProfile()))
    };

    private readonly List<MeshInstance3D> _inlay = new(2 * (Square.Size + 1));
    private readonly StandardMaterial3D[] _chipMaterials =
    [
        Palette.Solid(Palette.WhiteChip, roughness: 0.32f, clearcoat: 0.5f),
        Palette.Solid(Palette.BlackChip, roughness: 0.22f, clearcoat: 0.9f)
    ];

    private readonly StandardMaterial3D _selectionOverlay = Palette.Glow(Palette.Selection, alpha: 0.5f, energy: 1.8f);
    private readonly StandardMaterial3D _doomOverlay = Palette.Glow(Palette.Doom, alpha: 0.55f, energy: 2.5f);
    private readonly Random _random = new(5);

    private Tween? _active;
    private MeshInstance3D? _selectedChip;
    private Node3D? _ghost;
    private readonly MeshInstance3D _hover = Plate(Palette.Glow(new Color(1f, 1f, 1f), alpha: 0.3f, energy: 0.6f));
    private readonly MeshInstance3D _lastFrom = Plate(Palette.Glow(Palette.LastMove, alpha: 0.28f, energy: 0.6f));
    private readonly MeshInstance3D _lastTo = Plate(Palette.Glow(Palette.LastMove, alpha: 0.42f, energy: 0.6f));
    private readonly StandardMaterial3D _riskMaterial = Palette.Glow(Palette.Safe, alpha: 0.9f, energy: 1.8f);
    private readonly MeshInstance3D _riskRing = new()
    {
        Mesh = new TorusMesh { InnerRadius = 0.40f, OuterRadius = 0.47f, Rings = 40, RingSegments = 8 },
        Visible = false,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
    };
    private readonly Label3D _riskLabel = Callout(36);
    private Square? _riskSquare;
    private double _riskShown = -1;
    private Square? _hoveredSquare;
    private bool _pointing;
    private float _pulse;
    private CameraRig? _rig;

    /// <summary>A square was left-clicked.</summary>
    public event Action<Square>? SquareClicked;

    /// <summary>The square under the mouse changed (null when off the board).</summary>
    public event Action<Square?>? SquareHovered;

    /// <summary>An engine event has finished (or for instant ones, started) playing.</summary>
    public event Action<GameEvent>? EventPresented;

    /// <summary>The camera picking and shake go through. Set once, before the view is used.</summary>
    public CameraRig Rig
    {
        get => _rig ?? throw new InvalidOperationException("BoardView.Rig was not set.");
        set => _rig = value;
    }

    /// <summary>Animation speed multiplier; dev captures and bot-vs-bot run faster.</summary>
    public float Speed { get; set; } = 1f;

    public bool IsBusy => _steps.Count > 0 || _active is not null && _active.IsRunning();

    /// <summary>
    /// Whether clicking the square would do something right now. Only such squares light up
    /// under the mouse and get the pointing-hand cursor.
    /// </summary>
    public Func<Square, bool>? IsActionable { get; set; }

    public static Vector3 ToWorld(Square square) => new(square.File - 3.5f, 0f, 3.5f - square.Rank);

    public override void _Ready()
    {
        BuildBoard();
        AddChild(_hover);
        AddChild(_lastFrom);
        AddChild(_lastTo);
        _riskRing.MaterialOverride = _riskMaterial;
        AddChild(_riskRing);
        AddChild(_riskLabel);

        if (DevOptions.Showcase)
        {
            AddShowcase();
        }
    }

    /// <summary>Both sides' models of every class in a row, solid and ghost, for checking the meshes.</summary>
    private void AddShowcase()
    {
        foreach (var kind in PieceKinds.All)
        {
            var file = 1 + (int)kind;
            var solid = PieceModels.Create(kind, _chipMaterials[(int)Side.White]);
            solid.Position = ToWorld(new Square(file, 2));
            solid.Rotation = new Vector3(0f, MathF.PI * 0.75f, 0f);
            AddChild(solid);

            var dark = PieceModels.Create(kind, _chipMaterials[(int)Side.Black]);
            dark.Position = ToWorld(new Square(file, 4));
            dark.Rotation = new Vector3(0f, MathF.PI * 0.75f, 0f);
            AddChild(dark);

            var ghost = PieceModels.Create(kind, Palette.Ghost(Side.Black));
            ghost.Position = ToWorld(new Square(file, 5));
            ghost.Scale = Vector3.One * GhostScale;
            AddChild(ghost);
        }
    }

    /// <summary>Turn the camera to <paramref name="side"/>'s end, and the board letters with it.</summary>
    public void FaceSide(Side side, bool instant = false)
    {
        Rig.FaceSide(side, instant);
        var yaw = side == Side.White ? 0f : MathF.PI;

        foreach (var label in _coordinates)
        {
            label.Rotation = new Vector3(-MathF.PI / 2f, yaw, 0f);
        }
    }

    public void Reset(Board board)
    {
        // A flipped table from the last match stands back on its feet.
        _flip?.Kill();
        _flip = null;
        Engine.PhysicsTicksPerSecond = NormalTicksPerSecond;
        Transform = Transform3D.Identity;

        foreach (var node in _flipNodes)
        {
            if (IsInstanceValid(node))
            {
                node.QueueFree();
            }
        }

        _flipNodes.Clear();
        _steps.Clear();
        _active?.Kill();
        _active = null;
        ClearMarkers();
        ClearGhost();
        _selectedChip = null;
        _lastFrom.Visible = false;
        _lastTo.Visible = false;

        foreach (var chip in _chips.Values)
        {
            chip.QueueFree();
        }

        _chips.Clear();

        foreach (var (square, chip) in board.Chips())
        {
            var node = new MeshInstance3D
            {
                Name = $"Chip{chip.Id}",
                Mesh = PieceModels.Chip,
                MaterialOverride = _chipMaterials[(int)chip.Side],
                Position = ToWorld(square)
            };

            AddChild(node);
            _chips[chip.Id] = node;
        }
    }

    /// <summary>
    /// Queue the events of one command. <paramref name="movesAfter"/> are the engine's legal moves
    /// once the command is applied; they become destination markers when the batch has played.
    /// </summary>
    public void Present(IReadOnlyList<GameEvent> events, IReadOnlyList<Move> movesAfter)
    {
        foreach (var gameEvent in events)
        {
            _steps.Enqueue(() => Animate(gameEvent));
        }

        if (movesAfter.Count == 0)
        {
            return;
        }

        Move[] snapshot = [.. movesAfter];
        _steps.Enqueue(() =>
        {
            ShowMarkers(snapshot);
            return null;
        });
    }

    public override void _Process(double delta)
    {
        while ((_active is null || !_active.IsRunning()) && _steps.Count > 0)
        {
            _active = _steps.Dequeue()();
        }

        var actionable = false;

        if (_hoveredSquare is { } hovered && (IsActionable?.Invoke(hovered) ?? false))
        {
            actionable = true;
            _hover.Position = ToWorld(hovered) + new Vector3(0f, 0.0035f, 0f);
        }

        _hover.Visible = actionable;

        if (actionable != _pointing)
        {
            _pointing = actionable;
            Input.SetDefaultCursorShape(actionable ? Input.CursorShape.PointingHand : Input.CursorShape.Arrow);
        }

        // Destination markers breathe, so they read as "click me" rather than decoration.
        _pulse += (float)delta;
        var scale = 1f + 0.1f * MathF.Sin(_pulse * 5f);

        foreach (var marker in _markers)
        {
            marker.Scale = new Vector3(scale, 1f, scale);
        }
    }

    /// <summary>
    /// Ring and floating label on the chip the player is considering: how likely a fresh roll
    /// leaves it without a move. Null hides them.
    /// </summary>
    /// <param name="square">The chip; null hides ring and label.</param>
    /// <param name="risk">Chance a fresh roll has no move for it.</param>
    /// <param name="stuckWord">What that means under the current rules, e.g. "dies".</param>
    public void ShowRisk(Square? square, double risk, string stuckWord)
    {
        if (square == _riskSquare && Math.Abs(risk - _riskShown) < 1e-9 && stuckWord == _riskWord)
        {
            return;
        }

        _riskSquare = square;
        _riskShown = risk;
        _riskWord = stuckWord;
        _riskRing.Visible = square is not null;
        _riskLabel.Visible = square is not null;

        if (square is not { } at)
        {
            return;
        }

        var color = risk <= 0 ? Palette.Safe : Palette.Warning.Lerp(Palette.Doom, (float)Math.Min(1.0, risk * 2.0));
        _riskMaterial.AlbedoColor = new Color(color, 0.9f);
        _riskMaterial.Emission = color;
        _riskRing.Position = ToWorld(at) + new Vector3(0f, 0.02f, 0f);
        _riskLabel.Position = ToWorld(at) + new Vector3(0f, 0.75f, 0f);
        _riskLabel.Modulate = color;
        _riskLabel.Text = risk <= 0
            ? "safe"
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{risk * 100:0}% {stuckWord}");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseMotion motion:
                var hovered = Pick(motion.Position);

                if (hovered != _hoveredSquare)
                {
                    _hoveredSquare = hovered;
                    SquareHovered?.Invoke(hovered);
                }

                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click:
                if (Pick(click.Position) is { } clicked)
                {
                    SquareClicked?.Invoke(clicked);
                    GetViewport().SetInputAsHandled();
                }

                break;
        }
    }

    private Square? Pick(Vector2 screen)
    {
        var camera = Rig.Camera;
        var origin = camera.ProjectRayOrigin(screen);
        var direction = camera.ProjectRayNormal(screen);

        if (Math.Abs(direction.Y) < 1e-5f)
        {
            return null;
        }

        // Intersect the plane through the chips' middle, so clicking a chip's face hits its square.
        var distance = (ChipHeight * 0.5f - origin.Y) / direction.Y;

        if (distance < 0f)
        {
            return null;
        }

        var hit = origin + direction * distance;
        var square = new Square((int)MathF.Floor(hit.X + 4f), (int)MathF.Floor(4f - hit.Z));
        return square.IsOnBoard ? square : null;
    }

    private Tween? Animate(GameEvent gameEvent)
    {
        switch (gameEvent)
        {
            case ChipSelected selected:
                return AnimateSelect(selected);

            case DieRolled rolled:
                return AnimateRoll(rolled);

            case ChipMoved moved:
                return AnimateMove(moved);

            case ChipCaptured captured:
                return AnimateCapture(captured);

            case ChipDestroyed destroyed:
                return AnimateDestruction(destroyed);

            case TurnForfeited or RerollRequired:
                return AnimateFizzle(gameEvent);

            case TurnStarted:
                Deselect();
                EventPresented?.Invoke(gameEvent);
                return null;

            default:
                EventPresented?.Invoke(gameEvent);
                return null;
        }
    }

    private Tween AnimateSelect(ChipSelected selected)
    {
        Deselect();
        ClearGhost();
        var chip = ChipAt(selected.Square);
        _selectedChip = chip;
        chip.MaterialOverlay = _selectionOverlay;
        EventPresented?.Invoke(selected);

        var rest = ToWorld(selected.Square);
        var tween = NewTween();
        tween.TweenProperty(chip, Node3D.PropertyName.Position.ToString(), rest + new Vector3(0f, 0.14f, 0f), 0.09f / Speed)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(chip, Node3D.PropertyName.Position.ToString(), rest, 0.12f / Speed)
            .SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
        return tween;
    }

    /// <summary>
    /// The die: a ghost above the chip flicks through the classes, slowing down, and settles on
    /// the rolled one. The models of all six are built once and only visibility changes.
    /// </summary>
    private Tween AnimateRoll(DieRolled rolled)
    {
        ClearGhost();
        var chip = ChipAt(rolled.Square);
        var ghost = new Node3D { Position = new Vector3(0f, ChipHeight, 0f), Scale = Vector3.One * GhostScale };
        var material = Palette.Ghost(rolled.Side);
        var models = new Node3D[PieceKinds.Count];

        foreach (var kind in PieceKinds.All)
        {
            var model = PieceModels.Create(kind, material);
            model.Visible = false;

            // The knight's muzzle is +Z; turn it toward the enemy.
            model.Rotation = new Vector3(0f, rolled.Side == Side.White ? MathF.PI : 0f, 0f);
            ghost.AddChild(model);
            models[(int)kind] = model;
        }

        // The class name floats over the ghost once it settles; a doomed roll says so.
        var caption = Callout(44);
        caption.Position = new Vector3(0f, 1.3f, 0f);
        caption.Visible = false;
        caption.Text = rolled.LegalMoveCount > 0 ? rolled.Face.ToString().ToUpperInvariant() : $"{rolled.Face.ToString().ToUpperInvariant()}: NO MOVE";
        caption.Modulate = rolled.LegalMoveCount > 0 ? Palette.GhostColor(rolled.Side) : Palette.Doom;
        ghost.AddChild(caption);

        chip.AddChild(ghost);
        _ghost = ghost;

        var tween = NewTween();
        const int flicks = 13;
        var shown = _random.Next(PieceKinds.Count);

        for (var flick = 0; flick < flicks; flick++)
        {
            var index = flick == flicks - 1 ? (int)rolled.Face : (shown + 1 + _random.Next(PieceKinds.Count - 1)) % PieceKinds.Count;
            shown = index;
            tween.TweenCallback(Callable.From(() =>
            {
                foreach (var model in models)
                {
                    model.Visible = false;
                }

                models[index].Visible = true;
            }));

            // Quadratic slow-down: fast flicker first, last faces linger.
            var t = flick / (float)(flicks - 1);
            tween.TweenInterval((0.035f + 0.16f * t * t) / Speed);
        }

        tween.TweenCallback(Callable.From(() => caption.Visible = true));
        tween.TweenProperty(ghost, Node3D.PropertyName.Scale.ToString(), Vector3.One * GhostScale * 1.25f, 0.08f / Speed);
        tween.TweenProperty(ghost, Node3D.PropertyName.Scale.ToString(), Vector3.One * GhostScale, 0.18f / Speed)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenCallback(Callable.From(() => EventPresented?.Invoke(rolled)));
        return tween;
    }

    private Tween AnimateMove(ChipMoved moved)
    {
        ClearMarkers();
        var chip = _chips[moved.Chip.Id];
        var from = ToWorld(moved.From);
        var to = ToWorld(moved.To);
        var distance = from.DistanceTo(to);
        var seconds = (0.28f + 0.07f * distance) / Speed;

        // Knights jump; everything else glides with a slight lift.
        var lift = moved.As == PieceKind.Knight ? 1.1f : 0.18f;

        var tween = NewTween();
        tween.TweenMethod(
            Callable.From<float>(t =>
            {
                var eased = t < 0.5f ? 2f * t * t : 1f - MathF.Pow(-2f * t + 2f, 2f) / 2f;
                var position = from.Lerp(to, eased);
                position.Y = lift * 4f * eased * (1f - eased);
                chip.Position = position;
            }),
            0f,
            1f,
            seconds);
        tween.TweenCallback(Callable.From(() =>
        {
            _lastFrom.Position = from + new Vector3(0f, 0.002f, 0f);
            _lastTo.Position = to + new Vector3(0f, 0.002f, 0f);
            _lastFrom.Visible = true;
            _lastTo.Visible = true;
            Deselect();
            FadeGhost();
            EventPresented?.Invoke(moved);
        }));
        return tween;
    }

    private Tween AnimateCapture(ChipCaptured captured)
    {
        var victim = _chips[captured.Chip.Id];
        _chips.Remove(captured.Chip.Id);

        var start = ToWorld(captured.Square);

        // Knocked away from the board centre, over the frame, onto the table.
        var outward = new Vector3(start.X, 0f, start.Z).Normalized();

        if (outward.LengthSquared() < 0.01f)
        {
            outward = captured.Chip.Side == Side.White ? Vector3.Back : Vector3.Forward;
        }

        var landing = start + outward * 3.2f + new Vector3(0f, -0.3f, 0f);
        Effects.Puff(this, start + new Vector3(0f, 0.15f, 0f), Palette.ChipColor(captured.Chip.Side));
        Rig.Shake(0.10f);
        EventPresented?.Invoke(captured);

        var tween = NewTween();
        tween.SetParallel();
        tween.TweenMethod(
            Callable.From<float>(t =>
            {
                var position = start.Lerp(landing, t);
                position.Y += 1.4f * 4f * t * (1f - t);
                victim.Position = position;
            }),
            0f,
            1f,
            0.55f / Speed);
        tween.TweenProperty(victim, Node3D.PropertyName.Rotation.ToString(), new Vector3(MathF.Tau * 1.5f, 0f, MathF.Tau), 0.55f / Speed);
        tween.Chain().TweenProperty(victim, Node3D.PropertyName.Scale.ToString(), Vector3.Zero, 0.2f / Speed);
        tween.Chain().TweenCallback(Callable.From(victim.QueueFree));
        return tween;
    }

    /// <summary>The stuck chip trembles, glows red, and blows apart.</summary>
    private Tween AnimateDestruction(ChipDestroyed destroyed)
    {
        var chip = _chips[destroyed.Chip.Id];
        _chips.Remove(destroyed.Chip.Id);
        chip.MaterialOverlay = _doomOverlay;
        var rest = ToWorld(destroyed.Square);

        var tween = NewTween();
        tween.TweenMethod(
            Callable.From<float>(t =>
            {
                var amplitude = 0.02f + 0.06f * t;
                chip.Position = rest + new Vector3(Jitter() * amplitude, 0.05f * t, Jitter() * amplitude);
                chip.Scale = Vector3.One * (1f + 0.15f * t);
            }),
            0f,
            1f,
            0.75f / Speed);
        tween.TweenCallback(Callable.From(() =>
        {
            Effects.Explode(this, rest + new Vector3(0f, 0.1f, 0f), Palette.ChipColor(destroyed.Chip.Side));
            Rig.Shake(0.35f);
            ClearGhost();
            _selectedChip = null;
            chip.QueueFree();
            EventPresented?.Invoke(destroyed);
        }));
        tween.TweenInterval(0.6f / Speed);
        return tween;
    }

    private Tween AnimateFizzle(GameEvent gameEvent)
    {
        var tween = NewTween();
        tween.TweenInterval(0.35f / Speed);
        tween.TweenCallback(Callable.From(() =>
        {
            FadeGhost();
            EventPresented?.Invoke(gameEvent);
        }));
        return tween;
    }

    private void ShowMarkers(IReadOnlyList<Move> moves)
    {
        ClearMarkers();
        var dot = Palette.Glow(Palette.MoveMarker, alpha: 0.85f, energy: 1.6f);
        var ring = Palette.Glow(Palette.CaptureMarker, alpha: 0.9f, energy: 2.2f);

        foreach (var move in moves)
        {
            var marker = move.IsCapture
                ? new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.38f, OuterRadius = 0.45f, Rings = 32, RingSegments = 8 }, MaterialOverride = ring }
                : new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 0.02f, RadialSegments = 32 }, MaterialOverride = dot };
            marker.Position = ToWorld(move.To) + new Vector3(0f, move.IsCapture ? 0.03f : 0.012f, 0f);
            AddChild(marker);
            _markers.Add(marker);
        }
    }

    private void ClearMarkers()
    {
        foreach (var marker in _markers)
        {
            marker.QueueFree();
        }

        _markers.Clear();
    }

    private void Deselect()
    {
        _selectedChip?.MaterialOverlay = null;
        _selectedChip = null;
    }

    private void ClearGhost()
    {
        _ghost?.QueueFree();
        _ghost = null;
    }

    private void FadeGhost()
    {
        if (_ghost is not { } ghost)
        {
            return;
        }

        _ghost = null;
        var fade = ghost.CreateTween();
        fade.TweenProperty(ghost, Node3D.PropertyName.Scale.ToString(), Vector3.Zero, 0.25f / Speed)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
        fade.TweenCallback(Callable.From(ghost.QueueFree));
    }

    private MeshInstance3D ChipAt(Square square)
    {
        var position = ToWorld(square);

        foreach (var chip in _chips.Values)
        {
            if (new Vector2(chip.Position.X - position.X, chip.Position.Z - position.Z).LengthSquared() < 0.01f)
            {
                return chip;
            }
        }

        throw new InvalidOperationException($"No chip node on {square}.");
    }

    /// <summary>
    /// Someone gave up: <paramref name="leaver"/>'s edge of the board lifts, every chip is flung
    /// away from them, and the chips burst as they come down. Whatever was animating stops.
    /// </summary>
    public void FlipTable(Side leaver)
    {
        _steps.Clear();
        _active?.Kill();
        _active = null;
        ClearMarkers();
        ClearGhost();
        ShowRisk(null, 0, string.Empty);
        _selectedChip = null;
        _lastFrom.Visible = false;
        _lastTo.Visible = false;

        // Which way the leaver sits along Z: their back rank is on that side.
        var leaverZ = MathF.Sign(ToWorld(leaver == Side.White ? new Square(0, 0) : new Square(0, Square.Size - 1)).Z);
        var hinge = new Vector3(0f, 0f, -leaverZ * 4.6f);
        // Real bodies, so chips bounce off each other and off the board instead of passing through.
        // Table and chips live in the parent, which stays put. The table is kinematic and must move
        // by its own transform: AnimatableBody3D only syncs changes of its local transform, so a
        // body riding on this node's tilt would stay flat in the physics world while the board rose
        // through the chips. The visible board follows the body instead.
        var world = GetParent<Node3D>();
        var table = new AnimatableBody3D { Name = "FlipTable" };
        table.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(9.1f, 0.3f, 9.1f) },
            Position = new Vector3(0f, -0.15f, 0f)
        });
        world.AddChild(table);
        table.GlobalTransform = GlobalTransform;
        _flipNodes.Add(table);
        var rest = table.Transform;
        var flung = new List<FlungChip>(_chips.Count);
        var bounce = new PhysicsMaterial { Bounce = 0.35f, Friction = 0.6f };

        foreach (var chip in _chips.Values)
        {
            var side = chip.MaterialOverride == _chipMaterials[(int)Side.White] ? Side.White : Side.Black;
            var body = new RigidBody3D
            {
                Name = "Flung" + chip.Name,
                Mass = 0.05f,
                PhysicsMaterialOverride = bounce,

                // Thin and fast: without it a chip can tunnel through another in one step.
                ContinuousCd = true
            };
            body.AddChild(new CollisionShape3D
            {
                Shape = new CylinderShape3D { Radius = 0.36f, Height = 0.14f },
                Position = new Vector3(0f, 0.07f, 0f)
            });
            world.AddChild(body);
            body.GlobalTransform = chip.GlobalTransform;
            chip.Reparent(body);

            // Low and short enough that the far side's chips stay in view.
            body.LinearVelocity = new Vector3(Jitter() * 2.2f, 4.2f + 1.8f * (float)_random.NextDouble(), -leaverZ * (1.2f + 2.2f * (float)_random.NextDouble()));
            body.AngularVelocity = new Vector3(Jitter(), Jitter(), Jitter()).Normalized() * (7f + 9f * (float)_random.NextDouble());
            _flipNodes.Add(body);
            flung.Add(new FlungChip(body, side));
        }

        _chips.Clear();
        Rig.Shake(0.5f);

        // At 60 steps a second the table's edge moves about 0.28 per step, twice a chip's
        // thickness, so a chip could sit inside the board or another chip for a frame. Finer steps
        // while the table flies; the normal rate comes back when the flip is over.
        Engine.PhysicsTicksPerSecond = FlipTicksPerSecond;

        _flip = CreateTween();

        // In step with physics, so the tilting table pushes the chips smoothly.
        _flip.SetProcessMode(Tween.TweenProcessMode.Physics);
        _flip.TweenMethod(
            Callable.From<float>(t =>
            {
                // The board rears up on the leaver's side and drops back. Eased in, so it lifts the
                // chips rather than batting them out of view: the near edge is about 9 from the hinge.
                var rise = MathF.Sin(t * MathF.PI);
                var lift = rise * rise * 0.3f;
                var basis = new Basis(Vector3.Right, -leaverZ * lift);
                table.Transform = rest * new Transform3D(basis, hinge - basis * hinge);
                Transform = table.Transform;
            }),
            0f,
            1f,
            0.9f);
        _flip.TweenInterval(0.15f);

        foreach (var chip in flung)
        {
            _flip.TweenInterval(0.035f);
            _flip.TweenCallback(Callable.From(() =>
            {
                Effects.Explode(world, chip.Body.GlobalPosition, Palette.ChipColor(chip.Side));
                Rig.Shake(0.2f);
                chip.Body.QueueFree();
            }));
        }

        _flip.TweenCallback(Callable.From(() => Engine.PhysicsTicksPerSecond = NormalTicksPerSecond));
    }

    private Tween NewTween() => CreateTween();

    private float Jitter() => (float)(_random.NextDouble() * 2.0 - 1.0);

    private static MeshInstance3D Plate(Material material) => new()
    {
        Mesh = new PlaneMesh { Size = new Vector2(0.98f, 0.98f) },
        MaterialOverride = material,
        Visible = false,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
    };

    /// <summary>Re-skin squares and frame; the pieces and markers are unaffected.</summary>
    public void SetStyle(BoardStyle style)
    {
        var skin = BoardMaterials.For(style);

        foreach (var tile in _lightTiles)
        {
            tile.MaterialOverride = skin.Light;
        }

        foreach (var tile in _darkTiles)
        {
            tile.MaterialOverride = skin.Dark;
        }

        _frame.MaterialOverride = skin.Frame;

        foreach (var strip in _inlay)
        {
            strip.MaterialOverride = skin.Inlay;
        }
    }

    /// <summary>Show or hide the raised metal strips between the squares.</summary>
    public void SetInlay(bool visible)
    {
        foreach (var strip in _inlay)
        {
            strip.Visible = visible;
        }
    }

    /// <summary>
    /// The frame's cross-section: a straight wall, then a quarter-round rim that catches the
    /// light, then the flat top the tiles sit on.
    /// </summary>
    private static System.Numerics.Vector2[] FrameProfile()
    {
        const float radius = 0.08f;
        const float top = -0.01f;
        const int steps = 6;
        var profile = new System.Numerics.Vector2[steps + 3];
        profile[0] = new System.Numerics.Vector2(0f, -0.35f);

        for (var step = 0; step <= steps; step++)
        {
            var angle = step * MathF.PI / 2f / steps;
            profile[step + 1] = new System.Numerics.Vector2(radius - radius * MathF.Cos(angle), top - radius + radius * MathF.Sin(angle));
        }

        // Inset far enough that the top cap reaches under every tile.
        profile[^1] = new System.Numerics.Vector2(1f, top);
        return profile;
    }

    /// <summary>Thin strips on every square boundary, standing a hair above the tiles.</summary>
    private void BuildInlay()
    {
        const float width = 0.035f;
        const float height = 0.016f;
        var span = Square.Size + width;
        var alongX = new BoxMesh { Size = new Vector3(span, height, width) };
        var alongZ = new BoxMesh { Size = new Vector3(width, height, span) };

        for (var line = 0; line <= Square.Size; line++)
        {
            var offset = line - Square.Size / 2f;

            foreach (var (mesh, position) in (ReadOnlySpan<InlayStrip>)[new(alongX, new Vector3(0f, height / 2f - 0.004f, offset)), new(alongZ, new Vector3(offset, height / 2f - 0.004f, 0f))])
            {
                var strip = new MeshInstance3D
                {
                    Name = "Inlay",
                    Mesh = mesh,
                    Position = position,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                _inlay.Add(strip);
                AddChild(strip);
            }
        }
    }

    private void BuildBoard()
    {
        var tile = new BoxMesh { Size = new Vector3(1f, 0.06f, 1f) };

        for (var index = 0; index < Square.Count; index++)
        {
            var square = Square.FromIndex(index);
            var node = new MeshInstance3D
            {
                Name = $"Tile{square}",
                Mesh = tile,
                Position = ToWorld(square) + new Vector3(0f, -0.03f, 0f),

                // Flat tiles only shade themselves: casting gives striped, flickering shadow acne.
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            // Fixed per tile, so the grain or veining stays put however the board moves.
            node.SetInstanceShaderParameter("tile_seed", node.Position);
            ((square.File + square.Rank) % 2 == 0 ? _darkTiles : _lightTiles).Add(node);
            AddChild(node);
        }

        AddChild(_frame);
        BuildInlay();

        AddChild(new MeshInstance3D
        {
            Name = "Table",
            Mesh = new PlaneMesh { Size = new Vector2(80f, 80f) },
            MaterialOverride = Palette.Solid(Palette.Table, roughness: 0.95f),
            Position = new Vector3(0f, -0.35f, 0f)
        });

        for (var i = 0; i < Square.Size; i++)
        {
            _coordinates.Add(Coordinate(((char)('a' + i)).ToString(), new Vector3(i - 3.5f, 0.0f, 4.28f)));
            _coordinates.Add(Coordinate(((char)('1' + i)).ToString(), new Vector3(-4.28f, 0.0f, 3.5f - i)));
        }

        foreach (var label in _coordinates)
        {
            AddChild(label);
        }
    }

    /// <summary>Camera-facing text that stays readable over chips and markers.</summary>
    private static Label3D Callout(int fontSize) => new()
    {
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        NoDepthTest = true,
        FontSize = fontSize,
        PixelSize = 0.005f,
        // Thick, opaque outline: the text sits over light squares, dark chips and glowing
        // markers alike and must read on all of them.
        OutlineSize = 48,
        OutlineModulate = new Color(0.02f, 0.02f, 0.03f),
        RenderPriority = 10,
        OutlineRenderPriority = 9,
        Visible = false
    };

    private static Label3D Coordinate(string text, Vector3 position) => new()
    {
        Text = text,
        Position = position + new Vector3(0f, 0.005f, 0f),
        Rotation = new Vector3(-MathF.PI / 2f, 0f, 0f),
        FontSize = 64,
        PixelSize = 0.0035f,
        Modulate = new Color(0.97f, 0.90f, 0.72f),
        OutlineSize = 0
    };
    private readonly record struct InlayStrip(Mesh Mesh, Vector3 Position);
    private readonly record struct FlungChip(RigidBody3D Body, Side Side);
}
