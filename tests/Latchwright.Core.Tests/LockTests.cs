using Latchwright.Core.Locking;
using static Latchwright.Core.Tests.Desk;

namespace Latchwright.Core.Tests;

public class LockTests
{
    static Desk Locked(LockOptions? options = null, TimeSpan? limit = null, bool proven = true)
    {
        var d = new Desk(options, proven, limit);
        d.TapHotkey();
        Assert.Equal(LockState.Locked, d.State);
        d.Arrived = 0;
        return d;
    }

    [Fact]
    public void Hotkey_locks_and_releases_without_leaving_keys_down()
    {
        var d = Locked();
        d.Tap(A); d.Tap(InputFilter.Left);
        Assert.Equal(0, d.Arrived);
        d.TapHotkey();
        d.AssertNothingStuck();
        Assert.Equal(0, d.Arrived);
        Assert.Equal(Release.Hotkey, d.Reason);
        d.Tap(A);
        Assert.Equal(2, d.Arrived);
    }

    [Fact]
    public void No_hook_exists_while_free()
    {
        var d = new Desk();
        d.Tap(A);
        Assert.False(d.Hooked);
        Assert.Empty(d.Log);
    }

    [Fact]
    public void Locking_waits_until_all_keys_are_up()
    {
        var d = new Desk();
        foreach (var k in new[] { Ctrl, Alt, Shift, L }) d.Down(k);
        Assert.Equal(LockState.Arming, d.State);
        d.Up(L); d.Up(Shift); d.Up(Alt);
        Assert.False(d.Hooked);
        d.Up(Ctrl);
        Assert.True(d.Machine.IsLocked);
        Assert.Empty(d.SeenByWindows);
    }

    [Fact]
    public void A_key_held_longer_than_two_seconds_does_not_get_stuck()
    {
        var d = new Desk();
        d.Down(A);
        foreach (var k in new[] { Ctrl, Alt, Shift, L }) d.Down(k);
        d.Wait(2.1);
        Assert.True(d.Machine.IsLocked);
        foreach (var k in new[] { L, Shift, Alt, Ctrl, A }) d.Up(k);
        Assert.Empty(d.SeenByWindows);
        Assert.True(d.Machine.IsLocked);
        d.TapHotkey();
        d.AssertNothingStuck();
    }

    [Fact]
    public void Repetition_of_a_held_hotkey_does_not_release_at_once()
    {
        var d = new Desk();
        foreach (var k in new[] { Ctrl, Alt, Shift, L }) d.Down(k);
        d.Wait(2.1);
        for (var i = 0; i < 20; i++) d.Down(L);
        Assert.True(d.Machine.IsLocked);
        foreach (var k in new[] { L, Shift, Alt, Ctrl }) d.Up(k);
        d.TapHotkey();
        d.AssertNothingStuck();
    }

    [Fact]
    public void One_press_works_once_even_when_repeated()
    {
        var d = Locked();
        d.Down(Ctrl); d.Down(Alt); d.Down(Shift);
        for (var i = 0; i < 40; i++) { d.Down(L); d.Wait(0.03); }
        Assert.Equal(LockState.Draining, d.State);
        foreach (var k in new[] { L, Shift, Alt, Ctrl }) d.Up(k);
        d.AssertNothingStuck();
        Assert.Equal(1, d.Count<ShowReleased>());
        Assert.Equal(0, d.Arrived);
    }

    [Fact]
    public void Both_ways_reporting_the_same_press_do_not_lock_again()
    {
        var d = Locked();
        d.TapHotkey();
        d.Do(d.Machine.HotkeyPressed(Hotkey.Default, d.Now));
        Assert.Equal(LockState.Free, d.State);
        d.Wait(1);
        d.TapHotkey();
        Assert.True(d.Machine.IsLocked);
    }

    [Fact]
    public void Registered_hotkey_releases_when_the_hook_is_gone()
    {
        var d = Locked();
        d.Blind = true;
        d.TapHotkey();
        d.AssertNothingStuck();
        Assert.Equal(Release.Hotkey, d.Reason);
    }

    [Fact]
    public void Release_order_of_the_keys_does_not_matter()
    {
        uint[] keys = [Ctrl, Alt, Shift, L];
        foreach (var order in Permutations(keys))
        {
            var d = Locked();
            foreach (var k in keys) d.Down(k);
            foreach (var k in order) d.Up(k);
            d.AssertNothingStuck();
        }
    }

    static IEnumerable<uint[]> Permutations(uint[] keys) =>
        keys.Length == 1 ? [keys] : keys.SelectMany(k => Permutations([.. keys.Where(x => x != k)]).Select(r => (uint[])[k, .. r]));

    [Fact]
    public void AltGr_counts_as_ctrl_and_alt_and_leaves_nothing_down()
    {
        var d = Locked();
        d.Tap(Ctrl, AltGr, Shift, L); // Windows adds the left Ctrl by itself.
        d.AssertNothingStuck();
        Assert.Equal(Release.Hotkey, d.Reason);
    }

    [Fact]
    public void Right_hand_modifiers_work_too()
    {
        var d = Locked();
        d.Tap(RightCtrl, Alt, 0xA1, L);
        d.AssertNothingStuck();
    }

    [Fact]
    public void Other_combinations_do_not_release()
    {
        var d = Locked();
        d.Tap(Ctrl, Alt, L); d.Tap(Shift, L); d.Tap(L); d.Tap(Ctrl, Alt, Shift, Win, L); d.Tap(Ctrl, Alt, Shift, A); d.Tap(L, Ctrl, Alt, Shift);
        Assert.True(d.Machine.IsLocked);
        Assert.Equal(0, d.Arrived);
    }

    [Fact]
    public void A_modifier_let_go_unseen_does_not_block_the_hotkey()
    {
        var d = Locked();
        d.Down(Win);
        d.Blind = true; d.Up(Win); d.Blind = false;
        d.Filter!.Forget();
        d.TapHotkey();
        d.AssertNothingStuck();
    }

    public static TheoryData<int> Combinations => [.. Enumerable.Range(0, 128)];

    [Theory, MemberData(nameof(Combinations))]
    public void Every_combination_of_switches(int bits)
    {
        bool Bit(int i) => (bits >> i & 1) != 0;
        var o = new LockOptions { Keyboard = Bit(0), MediaKeys = Bit(1), Mouse = Bit(2), Movement = Bit(3), Clicks = Bit(4), Scrolling = Bit(5), AllowOtherPrograms = Bit(6) };
        var d = new Desk(o);
        d.TapHotkey();
        var mouse = o.Mouse && (o.Movement || o.Clicks || o.Scrolling);
        if (!o.Keyboard && !mouse)
        {
            Assert.Equal(LockState.Free, d.State);
            Assert.Equal(Refusal.NothingToLock, d.Log.OfType<ShowRefusal>().Single().Reason);
            return;
        }
        Assert.True(d.Machine.IsLocked);

        Assert.Equal(!o.Keyboard, Reaches(A, false));
        Assert.Equal(!o.Keyboard || !o.MediaKeys, Reaches(VolumeUp, false));
        Assert.Equal(!(o.Mouse && o.Clicks), Reaches(InputFilter.Right, false));
        Assert.Equal(!o.Keyboard || o.AllowOtherPrograms, Reaches(A, true));
        Assert.Equal(!(o.Mouse && o.Clicks) || o.AllowOtherPrograms, Reaches(InputFilter.Left, true));
        Assert.Equal(o.Mouse && o.Movement, d.Filter!.Move(false).Swallow);
        Assert.Equal(o.Mouse && o.Scrolling, d.Filter.Wheel(false).Swallow);
        Assert.Equal(o.Mouse && o.Movement && !o.AllowOtherPrograms, d.Filter.Move(true).Swallow);
        Assert.Equal(o.Mouse && o.Scrolling && !o.AllowOtherPrograms, d.Filter.Wheel(true).Swallow);

        d.TapHotkey();
        d.AssertNothingStuck();

        bool Reaches(uint key, bool injected)
        {
            var before = d.Arrived;
            d.Event(key, true, injected); d.Event(key, false, injected);
            Assert.True(d.Arrived - before is 0 or 2, "a press and its release must share their fate");
            return d.Arrived != before;
        }
    }

    [Fact]
    public void Options_apply_during_a_lock_and_pairs_stay_together()
    {
        var d = Locked();
        d.Down(A);
        d.Setup = d.Setup with { Options = new() { Keyboard = false } };
        d.Do(d.Machine.Change(d.Setup, d.Now));
        d.Down(A);
        d.Up(A);
        Assert.Equal(0, d.Arrived);
        d.Tap(A);
        Assert.Equal(2, d.Arrived);
        d.TapHotkey();
        d.AssertNothingStuck();
    }

    [Fact]
    public void Switching_everything_off_releases()
    {
        var d = Locked();
        d.Do(d.Machine.Change(d.Setup with { Options = new() { Keyboard = false, Mouse = false } }, d.Now));
        d.AssertNothingStuck();
        Assert.Equal(Release.NothingToLock, d.Reason);
    }

    [Fact]
    public void Separate_hotkeys()
    {
        var unlock = new Hotkey(Hotkey.Control | Hotkey.Shift, 'A');
        var d = new Desk(unlock: unlock);
        d.Tap(Ctrl, Shift, A);
        Assert.Equal(LockState.Free, d.State);
        d.TapHotkey();
        d.TapHotkey();
        Assert.True(d.Machine.IsLocked);
        d.Tap(Ctrl, Shift, A);
        d.AssertNothingStuck();
    }

    [Theory]
    [InlineData(Release.SecureDesktop), InlineData(Release.SessionLocked), InlineData(Release.SessionChanged), InlineData(Release.Standby), InlineData(Release.SessionEnding)]
    public void Windows_ends_the_lock_at_once(Release reason)
    {
        var d = Locked();
        d.Down(Ctrl); d.Down(Alt);
        d.Do(d.Machine.Interrupt(reason, d.Now));
        Assert.False(d.Hooked);
        Assert.Equal(LockState.Free, d.State);
        Assert.Equal(reason, d.Reason);
        d.Up(Alt); d.Up(Ctrl);
        d.AssertNothingStuck();
    }

    [Theory]
    [InlineData(1), InlineData(3.5)]
    public void Windows_also_ends_a_lock_that_has_not_begun(double seconds)
    {
        var d = new Desk();
        d.Down(A);
        d.Do(d.Machine.LockNow(d.Now));
        d.Wait(seconds);
        d.Do(d.Machine.Interrupt(Release.Standby, d.Now));
        d.Up(A);
        d.Wait(60);
        d.AssertNothingStuck();
        Assert.Equal(0, d.Count<EngageLock>());
    }

    [Fact]
    public void Lock_now_counts_down_and_the_hotkey_cancels()
    {
        var d = new Desk();
        d.Do(d.Machine.LockNow(d.Now));
        d.Wait(2.9);
        Assert.Equal(LockState.Countdown, d.State);
        d.TapHotkey();
        d.Wait(10);
        Assert.Equal(LockState.Free, d.State);
        d.Do(d.Machine.LockNow(d.Now));
        d.Wait(3);
        Assert.True(d.Machine.IsLocked);
    }

    [Fact]
    public void Releases_after_the_chosen_time_and_never_without_one()
    {
        var d = Locked();
        d.Wait(TimeSpan.FromDays(30).TotalSeconds);
        Assert.True(d.Machine.IsLocked);
        d.TapHotkey();
        d.Setup = d.Setup with { AutoRelease = TimeSpan.FromMinutes(5) };
        d.Do(d.Machine.Change(d.Setup, d.Now));
        d.Wait(1);
        d.TapHotkey();
        d.Wait(4.9 * 60);
        Assert.True(d.Machine.IsLocked);
        d.Wait(10);
        d.AssertNothingStuck();
        Assert.Equal(Release.TimeLimit, d.Reason);
    }

    [Fact]
    public void Changing_settings_does_not_extend_the_limit_of_a_development_build()
    {
        var d = Locked(limit: TimeSpan.FromSeconds(60));
        d.Wait(50);
        d.Do(d.Machine.Change(d.Setup with { AutoRelease = TimeSpan.FromMinutes(60) }, d.Now));
        d.Wait(11);
        Assert.Equal(LockState.Free, d.State);
    }

    [Fact]
    public void An_untested_hotkey_locks_for_ten_seconds_only()
    {
        var d = Locked(proven: false);
        d.Wait(10.1);
        Assert.Equal(Release.TrialExpired, d.Reason);
        Assert.Equal(1, d.Count<TrialFailed>());
        Assert.Equal(0, d.Count<HotkeysProven>());
        d.TapHotkey(); d.TapHotkey();
        Assert.Equal(1, d.Count<HotkeysProven>());
        d.Wait(1);
        d.TapHotkey();
        d.Wait(100);
        Assert.True(d.Machine.IsLocked);
    }

    [Fact]
    public void A_new_hotkey_applies_only_after_a_successful_trial()
    {
        var fresh = new Hotkey(Hotkey.Control | Hotkey.Alt, 'A');
        var d = new Desk();
        d.Do(d.Machine.Try(fresh, fresh, d.Now));
        d.Wait(3.1);
        Assert.True(d.Machine.IsTrial);
        d.TapHotkey();
        Assert.True(d.Machine.IsLocked);
        d.Wait(11);
        Assert.Equal(1, d.Count<TrialFailed>());
        d.TapHotkey();
        Assert.True(d.Machine.IsLocked);
        d.TapHotkey();
        Assert.Equal(LockState.Free, d.State);

        d.Do(d.Machine.Try(fresh, fresh, d.Now));
        d.Wait(3.1);
        d.Tap(Ctrl, Alt, A);
        Assert.Equal(new HotkeysProven(fresh, fresh), d.Log.OfType<HotkeysProven>().Single());
        d.AssertNothingStuck();
    }

    [Fact]
    public void Before_the_setup_only_a_trial_locks()
    {
        var d = new Desk(proven: false);
        d.Setup = d.Setup with { SetupDone = false };
        d.Do(d.Machine.Change(d.Setup, d.Now));
        d.TapHotkey();
        Assert.Equal(Refusal.SetupPending, d.Log.OfType<ShowRefusal>().Single().Reason);
        d.Do(d.Machine.Try(Hotkey.Default, Hotkey.Default, d.Now));
        d.Wait(3.1);
        Assert.True(d.Machine.IsLocked);
        d.Wait(10);
        d.AssertNothingStuck();
    }

    [Fact]
    public void Hint_appears_at_most_every_five_seconds_and_can_be_switched_off()
    {
        var d = Locked();
        for (var i = 0; i < 120; i++) { d.Down(A); d.Up(A); d.Wait(0.1); }
        Assert.Equal(2, d.Count<ShowHint>());
        d.Do(d.Machine.Change(d.Setup with { Hint = false }, d.Now));
        d.Wait(10);
        d.Tap(A);
        Assert.Equal(2, d.Count<ShowHint>());
    }

    [Fact]
    public void Lost_hooks_are_replaced_and_finally_the_lock_ends()
    {
        var d = Locked();
        for (var i = 0; i < 3; i++) d.Do(d.Machine.HookLost(d.Now));
        Assert.Equal(3, d.Count<ReinstallHooks>());
        Assert.True(d.Machine.IsLocked);
        d.Do(d.Machine.HookLost(d.Now));
        d.AssertNothingStuck();
        Assert.Equal(Release.HooksFailed, d.Reason);
    }

    [Fact]
    public void Hooks_lost_now_and_then_do_not_end_a_long_lock()
    {
        var d = Locked();
        for (var i = 1; i <= 10; i++) d.Do(d.Machine.HookLost(d.Now + TimeSpan.FromMinutes(5 * i)));
        Assert.Equal(10, d.Count<ReinstallHooks>());
        Assert.True(d.Machine.IsLocked);
    }

    [Fact]
    public void Failed_hooks_are_not_shown_as_locked()
    {
        var d = Locked();
        d.Do(d.Machine.HookFailed(d.Now));
        d.AssertNothingStuck();
    }

    [Fact]
    public void A_program_with_administrator_rights_is_reported()
    {
        var d = Locked();
        Assert.False(d.Machine.IsLeaky);
        d.Do(d.Machine.SetLeaky(true, d.Now));
        Assert.True(d.Machine.IsLeaky);
        Assert.True(d.Log.OfType<ShowLocked>().Last().Leaky);
        d.Do(d.Machine.SetLeaky(false, d.Now));
        Assert.False(d.Machine.IsLeaky);
        d.TapHotkey();
        d.Do(d.Machine.SetLeaky(true, d.Now));
        d.Wait(1);
        d.TapHotkey();
        Assert.True(d.Log.OfType<ShowLocked>().Last().Leaky);
    }

    [Fact]
    public void A_key_that_never_comes_up_does_not_keep_the_hooks()
    {
        var d = Locked();
        foreach (var k in new[] { Ctrl, Alt, Shift, L }) d.Down(k);
        d.Wait(5.1);
        Assert.False(d.Hooked);
        Assert.Equal(LockState.Free, d.State);
    }

    /// <summary>Random typing, clicking, waiting and interruptions: afterwards nothing may be stuck.</summary>
    [Fact]
    public void Random_input_never_leaves_anything_stuck()
    {
        uint[] keys = [Ctrl, RightCtrl, Alt, AltGr, Shift, Win, L, A, VolumeUp, InputFilter.Left, InputFilter.Right];
        for (var seed = 0; seed < 2000; seed++)
        {
            var r = new Random(seed);
            var d = new Desk(new() { Keyboard = r.Next(4) > 0, MediaKeys = r.Next(2) > 0, Clicks = r.Next(2) > 0 });
            for (var i = 0; i < 200; i++)
            {
                var key = keys[r.Next(keys.Length)];
                switch (r.Next(12))
                {
                    case 0: d.Wait(r.NextDouble() * 3); break;
                    case 1: d.Do(d.Machine.LockNow(d.Now)); break;
                    case 2 when r.Next(10) == 0: d.Do(d.Machine.Interrupt(Release.SecureDesktop, d.Now)); break;
                    case 3 when d.Pressed.Count == 0: d.TapHotkey(); break;
                    default: if (d.Pressed.Contains(key)) d.Up(key); else d.Down(key); break;
                }
            }
            foreach (var k in d.Pressed.ToArray()) d.Up(k);
            Assert.Empty(d.SeenByWindows);
            d.Wait(6);
            if (d.Machine.IsLocked) { d.TapHotkey(); d.Wait(1); }
            d.AssertNothingStuck();
        }
    }
}
