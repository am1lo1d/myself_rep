namespace SI3D.Editor.Play;

/// <summary>
/// Forwards keyboard state to the play runtime while play mode is active.
///
/// Deliberately avoids a low-level keyboard hook: hooks installed from managed
/// code are fragile (they run on system threads and can crash the CLR during
/// shutdown). Instead the editor feeds events from its own window and from the
/// native viewport child window, which is all play mode needs.
/// </summary>
public sealed class PlayInput : IDisposable
{
    private bool _active;

    /// <summary>Raised when Escape is pressed while play input is active.</summary>
    public event Action? EscapePressed;

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value)
            {
                return;
            }

            _active = value;
            if (!_active)
            {
                PlayRuntime.ClearInput();
            }
        }
    }

    /// <summary>Feed a key state change. Returns true when play mode consumed it.</summary>
    public bool HandleKey(int virtualKey, bool down)
    {
        if (!_active)
        {
            return false;
        }

        PlayRuntime.SetKey(virtualKey, down);

        if (down && virtualKey == 0x1B)  // VK_ESCAPE
        {
            EscapePressed?.Invoke();
            return true;
        }

        // Movement keys are swallowed so they do not scroll the UI or move focus
        // while the game is running.
        return virtualKey is >= 0x41 and <= 0x5A   // A..Z
            or 0x20                                // Space
            or >= 0x25 and <= 0x28;                // arrows
    }

    public void Dispose()
    {
        _active = false;
        PlayRuntime.ClearInput();
    }
}
