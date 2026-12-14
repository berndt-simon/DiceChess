using System;
using Godot;
using Side = DiceChess.Core.Side;

namespace DiceChess.View;

/// <summary>
/// Orbit camera around the board centre. Right-drag orbits, wheel zooms. A flick (releasing the
/// drag while still moving) keeps the camera turning at that speed; releasing it at rest stops the
/// turn. Also owns screen shake, because shake has to be layered on top of wherever the orbit
/// currently is.
/// </summary>
public sealed partial class CameraRig : Node3D
{
    private const float MinPitch = -82f;
    private const float MaxPitch = -20f;
    private const float MinDistance = 6f;
    private const float MaxDistance = 24f;
    private const float HomePitch = -58f;
    private const float HomeDistance = 16.5f;

    private float _yaw;
    private float _targetYaw;
    private float _pitch = HomePitch;
    private float _distance = HomeDistance;
    private float _targetDistance = HomeDistance;
    private float _shake;
    private bool _orbiting;

    /// <summary>Yaw speed in degrees per second while dragging, smoothed over the last frames.</summary>
    private float _dragSpeed;

    private float _dragThisFrame;

    /// <summary>Free turning after a flick, degrees per second; 0 when still.</summary>
    private float _spin;

    private const float MaxSpin = 90f;
    private const float FlickThreshold = 15f;
    private readonly Random _jitter = new(17);

    public Camera3D Camera { get; } = new() { Fov = 35f, Current = true };

    public override void _Ready() => AddChild(Camera);

    /// <summary>Swing round to look at the board from <paramref name="side"/>'s end.</summary>
    public void FaceSide(Side side, bool instant = false)
    {
        _targetYaw = side == Side.White ? 0f : 180f;
        _spin = 0f;

        if (instant)
        {
            _yaw = _targetYaw;
        }
    }

    public void Shake(float strength) => _shake = Math.Max(_shake, strength);

    /// <summary>Keep turning round the board at <paramref name="degreesPerSecond"/> until stopped.</summary>
    public void StartOrbit(float degreesPerSecond) => _spin = Math.Clamp(degreesPerSecond, -MaxSpin, MaxSpin);

    public override void _UnhandledInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                if (button.Pressed)
                {
                    // Grabbing the board holds it; the release decides whether it spins on.
                    _orbiting = true;
                    _spin = 0f;
                    _dragSpeed = 0f;
                    _dragThisFrame = 0f;
                }
                else if (_orbiting)
                {
                    _orbiting = false;
                    _spin = MathF.Abs(_dragSpeed) > FlickThreshold ? Math.Clamp(_dragSpeed, -MaxSpin, MaxSpin) : 0f;
                }

                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }:
                _targetDistance = Math.Clamp(_targetDistance - 1.2f, MinDistance, MaxDistance);
                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }:
                _targetDistance = Math.Clamp(_targetDistance + 1.2f, MinDistance, MaxDistance);
                break;

            case InputEventKey { Keycode: Key.R, Pressed: true, Echo: false }:
                // Back to the home view of whichever side the camera currently faces.
                _pitch = HomePitch;
                _targetDistance = HomeDistance;
                _targetYaw = MathF.Abs(Mathf.Wrap(_targetYaw, -180f, 180f)) > 90f ? 180f : 0f;
                _spin = 0f;
                break;

            case InputEventMouseMotion motion when _orbiting:
                _targetYaw -= motion.Relative.X * 0.3f;
                _dragThisFrame -= motion.Relative.X * 0.3f;
                _yaw = _targetYaw;
                _pitch = Math.Clamp(_pitch - motion.Relative.Y * 0.25f, MinPitch, MaxPitch);
                break;
        }
    }

    public override void _Process(double delta)
    {
        var step = (float)delta;

        if (_orbiting && step > 0f)
        {
            // Holding still for a moment before letting go brings the speed back to zero.
            _dragSpeed = Mathf.Lerp(_dragSpeed, _dragThisFrame / step, 1f - MathF.Exp(-18f * step));
            _dragThisFrame = 0f;
        }
        else if (_spin != 0f)
        {
            // Both together, or the smoothing below would trail behind the turn.
            _targetYaw += _spin * step;
            _yaw = _targetYaw;
        }
        _distance = Mathf.Lerp(_distance, _targetDistance, 1f - MathF.Exp(-10f * step));
        _yaw = Mathf.LerpAngle(Mathf.DegToRad(_yaw), Mathf.DegToRad(_targetYaw), 1f - MathF.Exp(-4f * step)) * 180f / MathF.PI;

        var orientation = Basis.FromEuler(new Vector3(Mathf.DegToRad(_pitch), Mathf.DegToRad(_yaw), 0f));
        var offset = orientation * new Vector3(0f, 0f, _distance);

        if (_shake > 0.001f)
        {
            offset += new Vector3(Noise(), Noise(), Noise()) * _shake;
            _shake *= MathF.Exp(-7f * step);
        }

        Camera.Position = offset;
        Camera.LookAt(Vector3.Zero, Vector3.Up);
    }

    private float Noise() => (float)(_jitter.NextDouble() * 2.0 - 1.0);
}
