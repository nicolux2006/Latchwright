using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Latchwright.Agent.Shell;

/// <param name="Icon">Character of the Windows icon font.</param>
/// <param name="Keys">Shown as keys behind the detail text.</param>
sealed record BannerText(string Icon, string Title, string? Detail = null, IReadOnlyList<string>? Keys = null, string? Note = null);

/// <summary>
/// Short message in the style of Windows 11, above the taskbar. It never takes the focus, clicks go
/// through it, and it disappears by itself, so nothing stays on the picture.
/// </summary>
sealed unsafe class Banner(HWND timerOwner)
{
    public const string LockedIcon = "\uE72E", UnlockedIcon = "\uE785", ClockIcon = "\uE916", WarningIcon = "\uE7BA";
    public const nuint HideTimer = 20, FadeTimer = 21;
    const string ClassName = "LatchwrightBanner";
    const int BaseDpi = 96, FadeStep = 51, FadeMs = 15, MaxText = 380;
    static readonly HWND Topmost = (HWND)(-1);
    static Banner? _shown;
    static bool _registered;

    HWND _window;
    BannerText? _text;
    bool _dark, _hiding;
    int _dpi = BaseDpi, _alpha;

    public string? Theme { get; set; }

    public void Show(BannerText text, TimeSpan duration)
    {
        if (_window.IsNull) Create();
        _shown = this;
        _text = text;
        _dark = Theme is { } t ? t == "dark" : Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
        var monitor = PInvoke.MonitorFromWindow(PInvoke.GetForegroundWindow(), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(monitor, &info);
        uint x, y;
        _dpi = PInvoke.GetDpiForMonitor(monitor, Windows.Win32.UI.HiDpi.MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, &x, &y).Succeeded ? (int)x : BaseDpi;

        var dark = _dark ? 1 : 0;
        PInvoke.DwmSetWindowAttribute(_window, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(int));
        var dc = PInvoke.GetDC(_window);
        var size = Draw(dc, measure: true);
        PInvoke.ReleaseDC(_window, dc);
        var area = info.rcWork;
        PInvoke.SetWindowPos(_window, Topmost, (area.left + area.right - size.Width) / 2, area.bottom - size.Height - Px(24), size.Width, size.Height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        PInvoke.InvalidateRect(_window, null, false);
        PInvoke.ShowWindow(_window, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        _hiding = false;
        PInvoke.SetTimer(timerOwner, FadeTimer, FadeMs, null);
        PInvoke.SetTimer(timerOwner, HideTimer, (uint)duration.TotalMilliseconds, null);
    }

    public void Hide()
    {
        PInvoke.KillTimer(timerOwner, HideTimer);
        if (_window.IsNull || _text is null) return;
        _hiding = true;
        PInvoke.SetTimer(timerOwner, FadeTimer, FadeMs, null);
    }

    public void OnFade()
    {
        _alpha = Math.Clamp(_alpha + (_hiding ? -FadeStep : FadeStep), 0, 255);
        PInvoke.SetLayeredWindowAttributes(_window, (COLORREF)0u, (byte)_alpha, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        if (_alpha is > 0 and < 255) return;
        PInvoke.KillTimer(timerOwner, FadeTimer);
        if (_alpha != 0) return;
        PInvoke.ShowWindow(_window, SHOW_WINDOW_CMD.SW_HIDE);
        _text = null;
    }

    int Px(int value) => (value * _dpi + BaseDpi / 2) / BaseDpi;

    void Create()
    {
        var instance = (HINSTANCE)(nint)PInvoke.GetModuleHandle((PCWSTR)null);
        fixed (char* className = ClassName)
        {
            if (!_registered)
            {
                var c = new WNDCLASSEXW { cbSize = (uint)sizeof(WNDCLASSEXW), lpfnWndProc = &WndProc, hInstance = instance, lpszClassName = className };
                if (PInvoke.RegisterClassEx(&c) == 0) throw new InvalidOperationException("RegisterClassEx failed");
                _registered = true;
            }
            _window = PInvoke.CreateWindowEx(WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TRANSPARENT,
                className, null, WINDOW_STYLE.WS_POPUP, 0, 0, 0, 0, HWND.Null, HMENU.Null, instance, null);
        }
        if (_window.IsNull) throw new InvalidOperationException("CreateWindowEx failed");
        PInvoke.SetLayeredWindowAttributes(_window, (COLORREF)0u, 0, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        var round = (int)DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
        PInvoke.DwmSetWindowAttribute(_window, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &round, sizeof(int));
    }

    // --- drawing

    static COLORREF Rgb(uint rgb) => (COLORREF)((rgb & 0xFF) << 16 | rgb & 0xFF00 | rgb >> 16);

    HFONT Font(string face, int size, int weight)
    {
        fixed (char* name = face) return PInvoke.CreateFont(-Px(size), 0, 0, 0, weight, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET, 0, 0, FONT_QUALITY.CLEARTYPE_QUALITY, 0, name);
    }

    /// <summary>Draws the message, or only returns the size it needs.</summary>
    Size Draw(HDC dc, bool measure)
    {
        const DRAW_TEXT_FORMAT line = DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_NOPREFIX;
        if (_text is not { } t) return default;
        var (back, front, soft, key, keyEdge) = _dark ? (0x2C2C2Cu, 0xFFFFFFu, 0xCFCFCFu, 0x3D3D3Du, 0x565656u) : (0xF9F9F9u, 0x1A1A1Au, 0x5C5C5Cu, 0xFFFFFFu, 0xC4C4C4u);
        int pad = Px(16), left = pad + Px(24) + Px(14), top = Px(13), right = 0;
        var iconFont = Font("Segoe Fluent Icons", 22, 400);
        var titleFont = Font("Segoe UI", 14, 600);
        var textFont = Font("Segoe UI", 13, 400);
        var before = PInvoke.SelectObject(dc, titleFont);
        PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
        if (!measure)
        {
            RECT all;
            PInvoke.GetClientRect(_window, &all);
            var brush = PInvoke.CreateSolidBrush(Rgb(back));
            PInvoke.FillRect(dc, &all, brush);
            PInvoke.DeleteObject((HGDIOBJ)brush.Value);
            PInvoke.SetTextColor(dc, Rgb(front));
            PInvoke.SelectObject(dc, iconFont);
            var icon = new RECT { left = pad, top = 0, right = pad + Px(24), bottom = all.bottom };
            Text(t.Icon, ref icon, line | DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_VCENTER);
            PInvoke.SelectObject(dc, titleFont);
        }

        var y = top;
        y += Line(t.Title, left, y).Height;
        if (t.Detail is not null || t.Keys is not null)
        {
            y += Px(4);
            PInvoke.SelectObject(dc, textFont);
            PInvoke.SetTextColor(dc, Rgb(soft));
            var height = Measure("X").Height + Px(6);
            var x = left;
            if (t.Detail is { } detail) x += Line(detail, x, y + Px(3)).Width + Px(8);
            foreach (var name in t.Keys ?? [])
            {
                var width = Math.Max(Measure(name).Width + Px(14), height);
                if (!measure)
                {
                    var (fill, edge) = (PInvoke.CreateSolidBrush(Rgb(key)), PInvoke.CreatePen(PEN_STYLE.PS_SOLID, 1, Rgb(keyEdge)));
                    var (oldFill, oldEdge) = (PInvoke.SelectObject(dc, (HGDIOBJ)fill.Value), PInvoke.SelectObject(dc, (HGDIOBJ)edge.Value));
                    PInvoke.RoundRect(dc, x, y, x + width, y + height, Px(8), Px(8));
                    PInvoke.SelectObject(dc, oldFill);
                    PInvoke.SelectObject(dc, oldEdge);
                    PInvoke.DeleteObject((HGDIOBJ)fill.Value);
                    PInvoke.DeleteObject((HGDIOBJ)edge.Value);
                    PInvoke.SetTextColor(dc, Rgb(front));
                    var r = new RECT { left = x, top = y, right = x + width, bottom = y + height };
                    Text(name, ref r, line | DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_VCENTER);
                    PInvoke.SetTextColor(dc, Rgb(soft));
                }
                x += width + Px(5);
                right = Math.Max(right, x - Px(5));
            }
            y += t.Keys is null ? height - Px(6) : height;
        }
        if (t.Note is { } note)
        {
            y += Px(8);
            PInvoke.SelectObject(dc, textFont);
            PInvoke.SetTextColor(dc, Rgb(soft));
            var r = new RECT { left = left, top = y, right = left + Px(MaxText), bottom = y + 1 };
            const DRAW_TEXT_FORMAT wrap = DRAW_TEXT_FORMAT.DT_WORDBREAK | DRAW_TEXT_FORMAT.DT_NOPREFIX;
            Text(note, ref r, wrap | DRAW_TEXT_FORMAT.DT_CALCRECT);
            if (!measure) Text(note, ref r, wrap);
            right = Math.Max(right, r.right);
            y = r.bottom;
        }

        PInvoke.SelectObject(dc, before);
        foreach (var font in (ReadOnlySpan<HFONT>)[iconFont, titleFont, textFont]) PInvoke.DeleteObject((HGDIOBJ)font.Value);
        return new(right + Px(20), y + Px(14));

        void Text(string text, ref RECT r, DRAW_TEXT_FORMAT format)
        {
            fixed (char* c = text) fixed (RECT* p = &r) PInvoke.DrawText(dc, c, text.Length, p, format);
        }

        Size Measure(string text)
        {
            var r = new RECT();
            Text(text, ref r, line | DRAW_TEXT_FORMAT.DT_CALCRECT);
            return new(r.right, r.bottom);
        }

        Size Line(string text, int x, int y)
        {
            var size = Measure(text);
            var r = new RECT { left = x, top = y, right = x + size.Width, bottom = y + size.Height };
            if (!measure) Text(text, ref r, line);
            right = Math.Max(right, r.right);
            return size;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static LRESULT WndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        const nint NoActivate = 3;
        switch (message)
        {
            case PInvoke.WM_PAINT:
                PAINTSTRUCT p;
                var dc = PInvoke.BeginPaint(window, &p);
                try { _shown?.Draw(dc, measure: false); }
                catch (Exception e) { Log.Write($"banner: {e.Message}"); }
                PInvoke.EndPaint(window, &p);
                return default;
            case PInvoke.WM_ERASEBKGND: return (LRESULT)1;
            case PInvoke.WM_MOUSEACTIVATE: return (LRESULT)NoActivate;
            case PInvoke.WM_CLOSE: return default;
        }
        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }
}
