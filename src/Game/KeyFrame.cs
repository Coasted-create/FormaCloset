// Modified for Forma Closet from Mod Closet 2 by Coasted-create and contributors (Apache-2.0).
using System.Diagnostics;
using System.Runtime.InteropServices;
using Dalamud.Plugin.Services;

namespace FormaCloset.Game;

// Only the physical snapshot is shared. The window can suppress game keys
// before On You runs, so game-buffer reads must remain local to each face.
internal sealed partial class KeyFrame
{
    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int virtualKey);

    private readonly bool?[] physical = new bool?[256];
    private long started, osTicks, gameTicks, windowTicks;
    private int frames, reads, unsupported, reports, active;
    private double total, peak, osPeak, gamePeak, otherPeak, overlayPeak;

    internal void Begin()
    {
        Array.Clear(physical);
        osTicks = gameTicks = windowTicks = 0;
        reads = 0;
        started = Stopwatch.GetTimestamp();
    }

    internal bool Physical(int vk)
    {
        if (physical[vk] is bool value)
            return value;
        var start = Stopwatch.GetTimestamp();
        value = (GetAsyncKeyState(vk) & 0x8000) != 0;
        osTicks += Stopwatch.GetTimestamp() - start;
        reads++;
        physical[vk] = value;
        return value;
    }

    // This instance belongs to one plugin and one IKeyState service.
    private readonly bool?[] supported = new bool?[256];
    internal bool Game(IKeyState keys, int vk)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            if (supported[vk] is not bool valid)
            {
                valid = keys.IsVirtualKeyValid(vk) || keys.IsExtendedVirtualKeyValid(vk);
                supported[vk] = valid;
                if (!valid)
                    unsupported++;
            }
            return valid && keys[vk];
        }
        finally { gameTicks += Stopwatch.GetTimestamp() - start; }
    }

    internal void WindowDone() => windowTicks = Stopwatch.GetTimestamp() - started;

    internal void End(IPluginLog log)
    {
        var ticks = Stopwatch.GetTimestamp() - started;
        static double Ms(long t) => t * 1000d / Stopwatch.Frequency;
        var elapsed = Ms(ticks);
        if (elapsed >= 30)
            log.Warning($"Key frame {elapsed:F3} ms · window {Ms(windowTicks):F3} · overlay {Ms(ticks-windowTicks):F3} · physical {Ms(osTicks):F3} · buffer {Ms(gameTicks):F3}");
        if (reports >= 6)
            return;
        if (reads > 0) active++;
        overlayPeak = Math.Max(overlayPeak, Ms(ticks-windowTicks));
        total += elapsed;
        peak = Math.Max(peak, elapsed);
        osPeak = Math.Max(osPeak, Ms(osTicks));
        gamePeak = Math.Max(gamePeak, Ms(gameTicks));
        otherPeak = Math.Max(otherPeak, Ms(ticks - osTicks - gameTicks));
        // Aggregate only. Never log individual keys or typed text.
        if (++frames != 1800)
            return;
        log.Information($"Key frames {frames} · active {active} · mean {total/frames:F4} ms · peak {peak:F3} ms · overlay peak {overlayPeak:F3} · peaks physical {osPeak:F3} / buffer {gamePeak:F3} / remaining {otherPeak:F3} · last polls {reads} · unsupported {unsupported}");
        reports++;
        frames = active = 0;
        total = peak = osPeak = gamePeak = otherPeak = overlayPeak = 0;
    }
}
