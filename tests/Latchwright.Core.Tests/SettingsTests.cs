using Latchwright.Core.Locking;
using Latchwright.Core.Settings;

namespace Latchwright.Core.Tests;

public class SettingsTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("latchwright-test").FullName;
    string File => Path.Combine(_folder, "settings.json");
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void First_start_uses_the_defaults()
    {
        var s = new SettingsStore(File).Load();
        Assert.False(s.SetupDone);
        Assert.True(s.Lock is { Keyboard: true, MediaKeys: true, Mouse: true, Movement: true, Clicks: true, Scrolling: true, AllowOtherPrograms: true });
        Assert.Equal(Hotkey.Default, s.EffectiveUnlock);
        Assert.Null(s.AutoRelease);
        Assert.False(s.Sound);
        Assert.False(s.ToSetup().Proven);
    }

    [Fact]
    public void Saves_and_loads()
    {
        var store = new SettingsStore(File);
        var unlock = new Hotkey(Hotkey.Control | Hotkey.Shift, 'U');
        store.Save(new() { SetupDone = true, Language = "de", UnlockHotkey = unlock, ProvenHotkey = unlock, AutoRelease = 15, Lock = new() { Scrolling = false } });
        var s = store.Load();
        Assert.True(s.ToSetup() is { Proven: true, SetupDone: true, Options.Scrolling: false });
        Assert.Equal(unlock, s.ToSetup().UnlockHotkey);
        Assert.Equal(TimeSpan.FromMinutes(15), s.ToSetup().AutoRelease);
    }

    [Theory]
    [InlineData("not json"), InlineData("null"), InlineData("[]")]
    public void A_damaged_file_is_kept_and_replaced_by_defaults(string content)
    {
        System.IO.File.WriteAllText(File, content);
        var s = new SettingsStore(File).Load();
        Assert.True(s.SetupDone);
        Assert.False(s.ToSetup().Proven);
        Assert.Equal(content, System.IO.File.ReadAllText(File + ".broken"));
    }

    [Theory]
    [InlineData("""{"language":"fr","theme":"pink","autoRelease":100000,"hotkey":{"modifiers":0,"key":65},"lock":null}""", 120)]
    [InlineData("""{"autoRelease":-5,"hotkey":null}""", 1)]
    [InlineData("""{"autoRelease":0,"hotkey":{"modifiers":8,"key":76}}""", 1)]
    public void Impossible_values_are_corrected(string json, int minutes)
    {
        System.IO.File.WriteAllText(File, json);
        var s = new SettingsStore(File).Load();
        Assert.Null(s.Language);
        Assert.Null(s.Theme);
        Assert.Equal(minutes, s.AutoRelease);
        Assert.Equal(Hotkey.Default, s.Hotkey);
        Assert.True(s.Lock.Keyboard);
    }

    [Fact]
    public void A_changed_hotkey_is_not_proven()
    {
        var s = new AppSettings { ProvenHotkey = Hotkey.Default };
        Assert.True(s.ToSetup().Proven);
        s.Hotkey = new(Hotkey.Control | Hotkey.Alt, 'K');
        Assert.False(s.ToSetup().Proven);
    }

    [Theory]
    [InlineData(0u, 'A', HotkeyVerdict.Incomplete)]
    [InlineData(Hotkey.Control, 0xA2, HotkeyVerdict.Incomplete)]
    [InlineData(Hotkey.Control, 0x14, HotkeyVerdict.Incomplete)]
    [InlineData(Hotkey.Control, 0x01, HotkeyVerdict.Incomplete)]
    [InlineData(Hotkey.Control | Hotkey.Alt, 0x2E, HotkeyVerdict.Reserved)]
    [InlineData(Hotkey.Windows, 'L', HotkeyVerdict.Reserved)]
    [InlineData(Hotkey.Control, 'C', HotkeyVerdict.Common)]
    [InlineData(Hotkey.Alt, 0x73, HotkeyVerdict.Common)]
    [InlineData(Hotkey.Control | Hotkey.Alt, 'Q', HotkeyVerdict.Types)]
    [InlineData(Hotkey.Shift, 'A', HotkeyVerdict.Types)]
    [InlineData(0u, 0x78, HotkeyVerdict.Ok)]
    [InlineData(Hotkey.Control | Hotkey.Alt | Hotkey.Shift, 'L', HotkeyVerdict.Ok)]
    public void Hotkeys_are_checked(uint modifiers, int key, HotkeyVerdict expected)
    {
        // On a German keyboard AltGr+Q types @, Shift+A types A.
        static bool German(Hotkey h) => h is { Modifiers: Hotkey.Control | Hotkey.Alt, Key: 'Q' or 'E' } or { Modifiers: Hotkey.Shift };
        Assert.Equal(expected, HotkeyCheck.Check(new(modifiers, (uint)key), German));
    }
}
