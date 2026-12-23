namespace Latchwright.Core.Locking;

/// <summary>What gets locked. A sub-switch only counts while its main switch is on.</summary>
public sealed record LockOptions
{
    public bool Keyboard { get; set; } = true;
    public bool MediaKeys { get; set; } = true;
    public bool Mouse { get; set; } = true;
    public bool Movement { get; set; } = true;
    public bool Clicks { get; set; } = true;
    public bool Scrolling { get; set; } = true;
    /// <summary>Remote control and the on-screen keyboard keep working.</summary>
    public bool AllowOtherPrograms { get; set; } = true;

    public bool LocksMouse => Mouse && (Movement || Clicks || Scrolling);
    public bool LocksAnything => Keyboard || LocksMouse;
}
