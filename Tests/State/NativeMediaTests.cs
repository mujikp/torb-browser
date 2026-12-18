using System.Collections.Concurrent;
using System.Diagnostics;
using TORB;
internal static class NativeMediaTests
{
    internal static async Task Run(string folder)
    {
        string bad = Path.Combine(folder, "01-unavailable.mp4"), red = Path.Combine(folder, "02-red.mp4"), blue = Path.Combine(folder, "03-blue.mp4");
        var queue = new ConcurrentQueue<Action>();
        using var driver = new NativeMediaPlayback(queue.Enqueue);
        using var playback = new PlaybackController(driver, queue.Enqueue) { OpenTimeout = TimeSpan.FromSeconds(8) };
        async Task Wait(Func<bool> ready, string label)
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < TimeSpan.FromSeconds(20))
            {
                while (queue.TryDequeue(out var action)) action();
                if (ready()) { Console.WriteLine("PASS " + label); return; }
                await Task.Delay(20);
            }
            throw new Exception(label + ": " + playback.Snapshot.Phase + "/" + playback.Snapshot.ErrorCode);
        }
        File.WriteAllText(bad, "Not a video: owned decoder error test.");
        playback.SetSources([bad, red, blue], false, skipsUnavailable: true);
        await Wait(() => playback.Snapshot.IsReady && playback.Snapshot.Phase == PlaybackPhase.Playing && playback.Snapshot.Source == red && playback.Snapshot.SkippedCount == 1,
            "actual Windows decoder failure advances to the next playable file");
        if (!driver.Player!.IsMuted) throw new Exception("Verification must remain muted while OBS is recording.");
        await Wait(() => driver.Player?.PlaybackSession.Position > TimeSpan.FromMilliseconds(200), "actual media position advances without a visible window");
        playback.Pause(); await Task.Delay(150);
        var paused = driver.Player!.PlaybackSession.Position; await Task.Delay(250);
        if ((driver.Player.PlaybackSession.Position - paused).Duration() > TimeSpan.FromMilliseconds(80)) throw new Exception("Paused media continued advancing.");
        Console.WriteLine("PASS actual native pause retains its position");
        playback.Play();
        await Wait(() => driver.Player?.PlaybackSession.Position > paused + TimeSpan.FromMilliseconds(150), "actual native resume advances the retained player");
        await Wait(() => playback.Snapshot.IsReady && playback.Snapshot.Source == blue, "native end-of-video event automatically opens the next clip");
        playback.Previous();
        await Wait(() => playback.Snapshot.IsReady && playback.Snapshot.Source == red && playback.Snapshot.Phase == PlaybackPhase.Playing, "Previous actually opens and plays the preceding native video");
        playback.Pause(); playback.Previous();
        await Wait(() => playback.Snapshot.IsReady && playback.Snapshot.Source == blue && playback.Snapshot.Phase == PlaybackPhase.Paused, "native Previous preserves pause while changing its file");
        playback.Play();
        await Wait(() => playback.Snapshot.IsReady && playback.Snapshot.Source == red, "playlist wraps without reopening the known failed source");
        playback.SetSources([bad], false);
        await Wait(() => playback.Snapshot.Phase == PlaybackPhase.Error, "a single invalid video reaches a terminal native decoder error");
        File.Copy(red, bad, true); playback.Play();
        await Wait(() => playback.Snapshot.IsReady && playback.Snapshot.Phase == PlaybackPhase.Playing, "retry recovers a previously failed source using the actual decoder");
        playback.SetSources([], false);
        if (driver.Player != null || playback.Snapshot.Phase != PlaybackPhase.Empty) throw new Exception("Native media was not released.");
        await Wait(() =>
        {
            try { using var released = File.Open(bad, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return true; }
            catch (IOException) { return false; }
        }, "clearing the playlist releases the owned player, source and file handle");
        File.WriteAllText(bad, "Not a video: owned decoder error test.");
        string anotherBad = Path.Combine(folder, "04-unavailable.mp4"); File.WriteAllText(anotherBad, "Not a video either.");
        playback.SetSources([bad, anotherBad], false, skipsUnavailable: true);
        await Wait(() => playback.Snapshot.ErrorCode == "video.noPlayableSources" && playback.Snapshot.SkippedCount == 2,
            "an entirely invalid folder terminates after actual decoder failures");
        playback.SetSources([red], false);
        await Wait(() => playback.Snapshot.IsReady && driver.Player?.PlaybackSession.Position > TimeSpan.FromMilliseconds(700), "single-file native loop begins playback");
        var retained = driver.Player;
        await Wait(() => driver.Player == retained && driver.Player?.PlaybackSession.Position < TimeSpan.FromMilliseconds(350),
            "single-file end event loops the retained native player");
        playback.SetSources([bad, red, blue], true, skipsUnavailable: true);
        await Wait(() => playback.Snapshot.IsReady && playback.Snapshot.Phase == PlaybackPhase.Playing && playback.Snapshot.Source != bad,
            "random folder mode reaches a playable native source");
        playback.SetSources([], false);
        File.Delete(anotherBad);
        Console.WriteLine("RESULT 15 native decoder checks passed in background; no audio, screen capture or user media modification");
    }
}
