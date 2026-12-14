using Godot;

namespace DiceChess;

/// <summary>
/// Run the game with <c>-- --capture &lt;path&gt;</c> and it saves one frame to that path and
/// exits; <c>--capture-after &lt;seconds&gt;</c> waits first. Lets a change be checked in the
/// real renderer without a human watching.
/// </summary>
public sealed partial class DevCapture : Node
{
    private const int WarmupFrames = 30;

    private string _path = string.Empty;
    private double _after;
    private double _waited;
    private int _frames;

    public static DevCapture? FromCommandLine() =>
        DevOptions.CapturePath is { Length: > 0 } path ? new DevCapture { _path = path, _after = DevOptions.CaptureAfter } : null;

    public override void _Process(double delta)
    {
        if (++_frames < WarmupFrames)
        {
            return;
        }

        _waited += delta;

        if (_waited < _after)
        {
            return;
        }

        SetProcess(false);
        var image = GetViewport().GetTexture()?.GetImage();

        if (image is null)
        {
            GD.PushError($"Capture to {_path} failed: the viewport had no frame to read back.");
            GetTree().Quit(1);
            return;
        }

        var error = image.SavePng(_path);

        if (error == Error.Ok)
        {
            GD.Print($"Captured frame to {_path}");
        }
        else
        {
            GD.PushError($"Capture to {_path} failed: {error}");
        }

        GetTree().Quit(error == Error.Ok ? 0 : 1);
    }
}
