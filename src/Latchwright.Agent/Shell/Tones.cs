using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.Audio;

namespace Latchwright.Agent.Shell;

/// <summary>Two short soft tones: falling for locked, rising for free. Made here, no files needed.</summary>
static unsafe class Tones
{
    const int Rate = 22050, ToneMs = 90;
    // Windows keeps reading while it plays, so this memory stays.
    static byte* _locked, _free;

    public static void Locked() => Play(_locked == null ? _locked = Make(660, 440) : _locked);
    public static void Free() => Play(_free == null ? _free = Make(440, 660) : _free);

    static void Play(byte* wave) => PInvoke.PlaySound((PCWSTR)(char*)wave, HMODULE.Null, SND_FLAGS.SND_MEMORY | SND_FLAGS.SND_ASYNC | SND_FLAGS.SND_NODEFAULT);

    static byte* Make(params ReadOnlySpan<int> tones)
    {
        const int header = 44, volume = 5000;
        var each = Rate * ToneMs / 1000;
        var bytes = each * tones.Length * 2;
        var memory = (byte*)NativeMemory.Alloc((nuint)(header + bytes));
        var writer = new BinaryWriter(new UnmanagedMemoryStream(memory, header + bytes, header + bytes, FileAccess.Write));
        writer.Write("RIFF"u8); writer.Write(header - 8 + bytes); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(Rate); writer.Write(Rate * 2); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(bytes);
        foreach (var hertz in tones)
            for (var i = 0; i < each; i++)
                writer.Write((short)(Math.Sin(2 * Math.PI * hertz * i / Rate) * Math.Sin(Math.PI * i / each) * volume));
        return memory;
    }
}
