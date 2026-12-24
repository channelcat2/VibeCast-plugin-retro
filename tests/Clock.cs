using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VibeCast.Retro.Tests;

/// <summary>Without this a wait of 1 ms takes 16 ms in Windows, and a game in a test runs that much slower.</summary>
internal static class Clock
{
    [ModuleInitializer]
    internal static void Exact() => _ = timeBeginPeriod(1);
    [DllImport("winmm")] private static extern uint timeBeginPeriod(uint ms);
}
