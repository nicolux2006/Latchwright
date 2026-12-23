using Windows.Win32;
using Windows.Win32.System.Power;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Latchwright.Agent;

static unsafe class Clock
{
    /// <summary>The clock of GetLastInputInfo. Environment.TickCount64 leaves out standby since .NET 11.</summary>
    public static long Ticks => (long)PInvoke.GetTickCount64();

    public static TimeSpan Now => TimeSpan.FromMilliseconds(Ticks);

    /// <summary>Time of the last input of any kind in this session.</summary>
    public static TimeSpan LastInput
    {
        get
        {
            var info = new LASTINPUTINFO { cbSize = (uint)sizeof(LASTINPUTINFO) };
            var now = Ticks;
            // The tick count in there has 32 bits; an event may be a little newer than "now".
            return TimeSpan.FromMilliseconds(PInvoke.GetLastInputInfo(&info) ? now - Math.Max(0, unchecked((int)((uint)now - info.dwTime))) : now);
        }
    }

    /// <summary>Null without a battery.</summary>
    public static int? BatteryPercent
    {
        get
        {
            SYSTEM_POWER_STATUS s;
            return PInvoke.GetSystemPowerStatus(&s) && s.BatteryLifePercent <= 100 ? s.BatteryLifePercent : null;
        }
    }

    public static bool OnBattery
    {
        get
        {
            SYSTEM_POWER_STATUS s;
            return PInvoke.GetSystemPowerStatus(&s) && s.ACLineStatus == 0;
        }
    }
}
