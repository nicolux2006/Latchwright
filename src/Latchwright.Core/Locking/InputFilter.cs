namespace Latchwright.Core.Locking;

/// <summary>What to do with one input event.</summary>
/// <param name="Swallow">Nobody else may see it.</param>
/// <param name="Unlock">The release hotkey was completed; true once per press.</param>
/// <param name="Hint">Somebody tried to use a locked device.</param>
/// <param name="Drained">After the release, the last discarded key was let go: the hooks can go.</param>
public readonly record struct Decision(bool Swallow, bool Unlock = false, bool Hint = false, bool Drained = false);

/// <summary>
/// Decides about every event inside the input hooks. Runs on the hook thread only and releases by
/// itself when the hotkey is pressed, so a program that hangs elsewhere cannot keep the lock.
/// Remembers which keys are down, never what was typed.
/// </summary>
/// <param name="held">Keys and buttons that were already down. Windows knows about them, so their release must get through.</param>
public sealed class InputFilter(LockOptions options, Hotkey unlock, IEnumerable<uint> held)
{
    /// <summary>Mouse buttons as Windows numbers them among the virtual keys.</summary>
    public const uint Left = 1, Right = 2, Middle = 4, X1 = 5, X2 = 6;

    LockOptions _options = options;
    Hotkey _unlock = unlock;
    readonly HashSet<uint> _held = [.. held.Where(k => k is not (0x10 or 0x11 or 0x12))]; // side-less Shift, Ctrl and Alt never appear in a hook
    /// <summary>Pressed while locked. Windows never saw it, so its release is discarded as well.</summary>
    readonly HashSet<uint> _swallowed = [];

    public bool Locked { get; private set; } = true;
    public bool Drained => !Locked && _swallowed.Count == 0;

    public void Change(LockOptions options, Hotkey unlock) => (_options, _unlock) = (options, unlock);

    /// <summary>Ends the lock. Until <see cref="Drained"/> the hooks have to stay.</summary>
    public void Release() => Locked = false;

    /// <summary>Input may have gone unseen: forget which keys are down. A late release then simply gets through.</summary>
    public void Forget()
    {
        _held.Clear();
        _swallowed.Clear();
    }

    public Decision Key(uint key, bool down, bool injected)
    {
        // The hotkey of a remote user reaches RegisterHotKey, because these events are passed on.
        // Keyboard software often sends the volume keys itself, so they count as pressed by hand.
        if (injected && _options.AllowOtherPrograms && !(_options is { Keyboard: true, MediaKeys: true } && IsMediaKey(key))) return default;
        if (!down) return Up(key);
        if (!Locked) return new(_swallowed.Contains(key));

        // A key that is still down from before, or repeats, is not a new press.
        if (key == _unlock.Key && !_swallowed.Contains(key) && !_held.Contains(key) && Modifiers() == _unlock.Modifiers)
        {
            _swallowed.Add(key);
            Locked = false;
            return new(Swallow: true, Unlock: true);
        }
        if (!_options.Keyboard || (!_options.MediaKeys && IsMediaKey(key))) return new(_swallowed.Contains(key));
        return Press(key, hint: Hotkey.ModifierOf(key) == 0);
    }

    public Decision Button(uint button, bool down, bool injected)
    {
        if (injected && _options.AllowOtherPrograms) return default;
        if (!down) return Up(button);
        return Locked && _options is { Mouse: true, Clicks: true } ? Press(button, hint: true) : new(_swallowed.Contains(button));
    }

    public Decision Move(bool injected) =>
        new(Locked && _options is { Mouse: true, Movement: true } && !(injected && _options.AllowOtherPrograms));

    public Decision Wheel(bool injected)
    {
        var swallow = Locked && _options is { Mouse: true, Scrolling: true } && !(injected && _options.AllowOtherPrograms);
        return new(swallow, Hint: swallow);
    }

    Decision Press(uint key, bool hint)
    {
        // Repetition of a key that was down before the lock: discarded, but its release still gets through.
        if (_held.Contains(key)) return new(Swallow: true);
        return new(Swallow: true, Hint: _swallowed.Add(key) && hint);
    }

    Decision Up(uint key)
    {
        if (_held.Remove(key)) return default;
        // A release nobody knows about does no harm, holding it back could leave a key down.
        return _swallowed.Remove(key) ? new(Swallow: true, Drained: Drained) : default;
    }

    /// <summary>AltGr arrives as Ctrl+Alt, exactly as RegisterHotKey counts it.</summary>
    uint Modifiers()
    {
        var modifiers = 0u;
        foreach (var k in _swallowed) modifiers |= Hotkey.ModifierOf(k);
        foreach (var k in _held) modifiers |= Hotkey.ModifierOf(k);
        return modifiers;
    }

    public static bool IsMediaKey(uint key) => key is >= 0xAD and <= 0xB3 or 0xB5;
}
