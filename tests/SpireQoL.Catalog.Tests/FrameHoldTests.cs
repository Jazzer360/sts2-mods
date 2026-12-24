using System.Diagnostics;
using Sts2Mods.Core.Ui;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// What held a slow frame up beside the code it ran (FrameHold, decision #900): the dev review of 2.2.2 had slow frames told as Potion Tabs' and Dev Checks'
/// that were a collection's 30 ms pause, and a second where the game's thread hardly ran at all, which no line showed.
/// </summary>
[Collection(GameFightCollection.Name)]
public class FrameHoldTests
{
    private static (FrameHold.Held Held, double Milliseconds) Over(Action work)
    {
        var hold = new FrameHold();
        var watch = Stopwatch.StartNew();
        hold.Start();
        work();
        var milliseconds = watch.Elapsed.TotalMilliseconds;
        return (hold.Until(milliseconds), milliseconds);
    }

    private static void Busy(int milliseconds)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds) Thread.SpinWait(20);
    }

    [Fact]
    public void AStretchTheThreadWaitedThroughSaysHowLittleItRan()
    {
        for (var i = 0; i < 20; i++) Over(() => Busy(milliseconds: 5)); // how many cycles a running thread gets
        var (held, milliseconds) = Over(() => Thread.Sleep(60));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Null(held.RanMs);
            return;
        }
        Assert.True(held.RanMs < 20, $"ran {held.RanMs} of {milliseconds} ms asleep");
        Assert.Contains("the game's thread ran", held.Note(milliseconds));
    }

    [Fact]
    public void ACollectionsPauseIsToldApart()
    {
        var (held, _) = Over(() => GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true));
        Assert.True(held.PauseMs > 0);
        Assert.Equal("garbage collection paused it 29 ms", new FrameHold.Held(PauseMs: 29.4, RanMs: 3).Note(milliseconds: 32.6));
        Assert.Equal("the game's thread ran 12 of the 125 ms", new FrameHold.Held(PauseMs: 0, RanMs: 12).Note(milliseconds: 125));
        Assert.Equal("", new FrameHold.Held(PauseMs: 1, RanMs: 60).Note(milliseconds: 62));
        Assert.Equal("", new FrameHold.Held(PauseMs: 0, RanMs: null).Note(milliseconds: 90));
    }

    [Fact]
    public void MeasuringAFrameMakesNothing()
    {
        var hold = new FrameHold();
        var perFrame = PerFrameMemoryTests.BytesPerCall(() =>
        {
            hold.Start();
            _ = hold.Until(milliseconds: 0.1);
        });
        Assert.True(perFrame == 0, $"{perFrame} bytes a frame");
    }
}
