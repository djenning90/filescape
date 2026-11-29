namespace FileScape.Core.Capture;

/// <summary>
/// The undo list of one capture's acquisition (SHOT-03, AD-100): each change the app makes to get a clean, still frame —
/// freeze the game clock and world, stop the camera rig, hide the 3D markers, set the canvas cull mask to 0, buffer
/// input — is pushed with the action that undoes it, and <see cref="Run"/> undoes them all in reverse order. Every action
/// runs even if an earlier one throws, so one failure (a freed node, say) never leaves the interface hidden or the world
/// frozen; the failures are returned for the log.
/// Main thread only. Preserve: reverse order (later changes may depend on earlier ones); every action runs once; a
/// second <see cref="Run"/> does nothing.
/// </summary>
public sealed class CaptureRestore
{
    private readonly Stack<(string Name, Action Undo)> _steps = new();

    /// <summary>Steps waiting to be undone.</summary>
    public int Count => _steps.Count;

    /// <summary>Records a change just made, named for the log, with the action that undoes it.</summary>
    public void Push(string name, Action undo) => _steps.Push((name, undo));

    /// <summary>Undoes every step, newest first; returns "name: message" for each that threw (empty when all worked).</summary>
    public IReadOnlyList<string> Run()
    {
        var failures = new List<string>();
        while (_steps.TryPop(out var step))
        {
            try
            {
                step.Undo();
            }
            catch (Exception e)
            {
                failures.Add(step.Name + ": " + e.Message);
            }
        }

        return failures;
    }
}
