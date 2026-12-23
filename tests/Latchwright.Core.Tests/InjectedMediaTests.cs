using Latchwright.Core.Locking;
using Xunit;

namespace Latchwright.Core.Tests;

/// <summary>Keyboard software such as Logi Options+ sends the volume keys itself, so they arrive as input of a program.</summary>
public class InjectedMediaTests
{
    const uint VolumeUp = 0xAF;

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void Volume_from_a_program_follows_the_media_switch(bool keyboard, bool media, bool discarded)
    {
        var filter = new InputFilter(new() { Keyboard = keyboard, MediaKeys = media }, Hotkey.Default, []);
        Assert.Equal(discarded, filter.Key(VolumeUp, true, injected: true).Swallow);
        Assert.Equal(discarded, filter.Key(VolumeUp, false, injected: true).Swallow);
        Assert.False(filter.Key('A', true, injected: true).Swallow);
        Assert.True(filter.Drained || filter.Locked);
    }

    [Fact]
    public void Its_release_after_the_lock_is_discarded_too()
    {
        var filter = new InputFilter(new(), Hotkey.Default, []);
        filter.Key(VolumeUp, true, injected: true);
        filter.Release();
        Assert.False(filter.Drained);
        Assert.Equal(new Decision(Swallow: true, Drained: true), filter.Key(VolumeUp, false, injected: true));
        Assert.False(filter.Key(VolumeUp, true, injected: true).Swallow);
    }
}
