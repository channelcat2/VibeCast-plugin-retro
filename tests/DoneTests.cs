using System.Diagnostics;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Xunit;

namespace VibeCast.Retro.Tests;

public class DoneTests
{
    [Fact]
    public void TellsWhenTheGraphicsCardIsDone()
    {
        if (D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device device, out ID3D11DeviceContext context).Failure)
            D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out device, out context).CheckError();
        using (device)
        using (context)
        using (var done = Done.On(device!, context!))
        {
            if (done is null) return; // Too old for it.
            Assert.Null(done.Took());
            using var a = device!.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, 4096, 4096, 1, 1, BindFlags.ShaderResource));
            using var b = device.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, 4096, 4096, 1, 1, BindFlags.ShaderResource));
            double Of(int copies)
            {
                for (var i = 0; i < copies; i++) context!.CopyResource(b, a);
                done.Mark();
                context!.Flush();
                var clock = Stopwatch.StartNew();
                double? took;
                while ((took = done.Took()) is null) { Assert.True(clock.Elapsed.TotalSeconds < 60); Thread.Sleep(1); }
                Assert.InRange(took.Value, 0, clock.Elapsed.TotalSeconds + 1);
                Assert.Null(done.Took()); // Each is told once.
                return took.Value;
            }
            Of(1);
            var (little, much) = (Enumerable.Range(0, 5).Min(_ => Of(1)), Of(400));
            Assert.True(much > little, $"{little * 1000:0.00} and {much * 1000:0.00} ms");
            done.Mark();
            done.Mark(); // Before the first one is over, or right after. Nothing waits for it.
        }
    }
}
