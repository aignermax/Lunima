using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services.Diagnostics;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// "Copy share link" serializes and compresses the whole design. Against the shipped examples the UI thread must stay within the 100 ms budget, whether the link fits or is refused.
/// Like <see cref="ResponsivenessBudgetTests"/>, an independent fixture runs the command first, so
/// the measurement sees the steady state rather than first-call JIT compilation.
/// </summary>
[Collection("LocalizationSingleton")]
public class ShareLinkResponsivenessTests
{
    [AvaloniaTheory]
    [InlineData("Mach-Zehnder Interferometer.lun", true)]
    [InlineData("Length Matching - Fiber Array Fan-In.lun", true)]
    public async Task CopyShareLink_OnLargeExample_StaysUnderResponsivenessBudget(string example, bool fitsALink)
    {
        await using (var warmup = await ResponsivenessFixture.LoadAsync(example, "CopyLinkCommand"))
        {
            warmup.Vm.ShareLink.CopyToClipboard = _ => Task.CompletedTask;
            await warmup.Vm.ShareLink.CopyLinkCommand.ExecuteAsync(null);
        }

        await using var fixture = await ResponsivenessFixture.LoadAsync(example, "CopyLinkCommand");
        var share = fixture.Vm.ShareLink;
        share.CopyToClipboard = _ => Task.CompletedTask;
        var stalls = new List<UiStallMeasurement>();
        void Capture(UiStallMeasurement stall) => stalls.Add(stall);
        UiThreadWatchdog.StallDetected += Capture;
        try
        {
            await UiThreadWatchdog.MeasureAsync("CopyLinkCommand", () => share.CopyLinkCommand.ExecuteAsync(null));
        }
        finally
        {
            UiThreadWatchdog.StallDetected -= Capture;
        }

        (share.LastLink != null).ShouldBe(fitsALink);
        stalls.ShouldBeEmpty("UI-thread stalls exceeded the 100 ms budget: " + string.Join("; ", stalls));
    }
}
