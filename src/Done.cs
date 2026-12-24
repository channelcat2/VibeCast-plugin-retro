using System.Diagnostics;
using Vortice.Direct3D11;

namespace VibeCast.Retro;

/// <summary>
/// Tells when the graphics card was done with a picture. The processor is through long before, and only hands the work over: the filter, and whatever
/// the emulator left to the card. A thread of its own waits for each, as asking would only tell that it is done by now, and not since when.
/// </summary>
internal sealed class Done : IDisposable
{
    private readonly ID3D11DeviceContext4 _context;
    private readonly ID3D11Fence _fence;
    private readonly AutoResetEvent _over = new(false);
    private readonly Thread _thread;
    private readonly Lock _lock = new();
    private volatile bool _end;
    private ulong _number, _told;
    private long _from;
    private double _took;
    private bool _new;

    private Done(ID3D11DeviceContext4 context, ID3D11Fence fence)
    {
        (_context, _fence) = (context, fence);
        _thread = new(Wait) { IsBackground = true, Name = "Graphics card", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    /// <summary>Null where the graphics card or Windows is too old for it.</summary>
    public static Done? On(ID3D11Device device, ID3D11DeviceContext context)
    {
        try
        {
            using var five = device.QueryInterfaceOrNull<ID3D11Device5>();
            if (five is null || context.QueryInterfaceOrNull<ID3D11DeviceContext4>() is not { } four) return null;
            return new(four, five.CreateFence<ID3D11Fence>(0, FenceFlags.None));
        }
        catch (SharpGen.Runtime.SharpGenException) { return null; }
    }

    /// <summary>Everything that a picture needs was handed over. Right before it is shown, which sends it on its way.</summary>
    public void Mark()
    {
        lock (_lock)
        {
            if (_told != _number) return; // The last one is not done yet. It will tell that by its own time.
            (_number, _from) = (_number + 1, Stopwatch.GetTimestamp());
            try
            {
                _context.Signal(_fence, _number);
                _fence.SetEventOnCompletion(_number, _over);
            }
            catch (SharpGen.Runtime.SharpGenException) { _told = _number; }
        }
    }

    private void Wait()
    {
        while (true)
        {
            _over.WaitOne();
            var now = Stopwatch.GetTimestamp();
            if (_end) return;
            lock (_lock) (_took, _told, _new) = ((now - _from) / (double)Stopwatch.Frequency, _number, true);
        }
    }

    /// <summary>How long the graphics card went on after the processor was through with the picture, in seconds. Null when there is nothing new.</summary>
    public double? Took()
    {
        lock (_lock)
        {
            if (!_new) return null;
            _new = false;
            return _took;
        }
    }

    public void Dispose()
    {
        _end = true;
        _over.Set();
        _thread.Join();
        _fence.Dispose();
        _context.Dispose();
        _over.Dispose();
    }
}
