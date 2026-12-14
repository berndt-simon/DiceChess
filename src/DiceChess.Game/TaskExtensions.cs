using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Godot;

namespace DiceChess;

public static class TaskExtensions
{
    /// <summary>
    /// The one sanctioned way to start work without awaiting it: failures are logged with the
    /// caller's location instead of vanishing with an unobserved task.
    /// </summary>
    public static void SafeFireAndForget(
        this Task task,
        [CallerMemberName] string caller = "",
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0) =>
        _ = ObserveAsync(task, caller, file, line);

    private static async Task ObserveAsync(Task task, string caller, string file, int line)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            GD.Print($"Cancelled: {caller} ({System.IO.Path.GetFileName(file)}:{line}).");
        }
#pragma warning disable CA1031 // End of the line for fire-and-forget work: log it, never crash the game loop.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            GD.PushError($"{caller} ({System.IO.Path.GetFileName(file)}:{line}) failed: {exception}");
        }
    }
}
