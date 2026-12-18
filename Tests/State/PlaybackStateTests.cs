using TORB;
internal static class PlaybackStateTests
{
    private static int passed;
    private static void Check(bool valid, string name)
    {
        if (!valid) throw new Exception(name);
        passed++; Console.WriteLine("PASS " + name);
    }
    internal static async Task Run()
    {
        var driver = new PlaybackDriverStub();
        using var player = new PlaybackController(driver);
        string file = Path.Combine(Path.GetTempPath(), "torb-fixture.mp4");
        player.SetSources([file], false);
        var first = driver.Current;
        Check(player.Snapshot.Phase == PlaybackPhase.Loading, "selected local source has an explicit loading state");
        player.Pause();
        driver.Complete();
        Check(player.Snapshot.Phase == PlaybackPhase.Paused && driver.Plays == 0, "pause while opening never autoplays after open completes");
        player.Play();
        Check(player.Snapshot.Phase == PlaybackPhase.Playing && driver.Opens == 1, "resume reuses the same opened player");
        player.Pause(); player.Play();
        Check(driver.Opens == 1, "repeated pause and resume never reopen the source");
        player.Stop(); player.Play();
        Check(player.Snapshot.Phase == PlaybackPhase.Playing && driver.Rewinds == 1 && driver.Opens == 1, "stopped video restarts from the beginning without forgetting its source");
        int opens = driver.Opens;
        player.SetVisible(false); player.SetVisible(true); player.SetMuted(false); player.SetMuted(true);
        Check(driver.Opens == opens && driver.IsMuted && driver.IsVisible, "visual and audio switches do not reload playback");
        player.SetSources([file], false);
        Check(driver.Opens == opens, "reapplying unchanged appearance does not reload video");
        int changes = 0; player.Changed += () => changes++;
        player.Pause(); int pausedChanges = changes;
        await Task.Delay(80);
        Check(changes == pausedChanges, "paused playback produces no periodic state or redraw notifications");
        player.Play(); driver.Finish();
        Check(player.Snapshot.Phase == PlaybackPhase.Playing && driver.Rewinds == 2, "single background video loops through the retained driver");
        driver.Fail();
        Check(player.Snapshot.Phase == PlaybackPhase.Error && player.Snapshot.Source == file, "decoder failure retains a restartable selected source");
        player.Play(); var retry = driver.Current;
        driver.Complete(first);
        Check(player.Snapshot.Phase == PlaybackPhase.Loading, "late open callback cannot complete the retry generation");
        driver.Complete(retry);
        Check(player.Snapshot.Phase == PlaybackPhase.Playing, "retry recovers after decoder failure");
        player.SetSources([], false);
        driver.Fail(); driver.Complete(retry);
        Check(player.Snapshot.Phase == PlaybackPhase.Empty, "late decoder events cannot restore a cleared source");
        player.SetSources([file], false); player.Play();
        Check(driver.Opens == opens + 2, "play while opening does not reopen the same pending source");
        player.Stop(); player.Play(); driver.Complete();
        Check(player.Snapshot.Phase == PlaybackPhase.Playing, "stop during open remains restartable");
        await VerifyOpenDeadline(file);
        VerifyUnavailablePlaylist();
        VerifyQueuedSkipCancellation();
        VerifyPreviousNavigation();
        Console.WriteLine($"RESULT {passed} playback lifecycle checks passed");
    }
    private static void VerifyUnavailablePlaylist()
    {
        string first = Path.Combine(Path.GetTempPath(), "unsupported.avi"), second = Path.Combine(Path.GetTempPath(), "supported.mp4");
        var driver = new PlaybackDriverStub();
        using var player = new PlaybackController(driver);
        player.SetSources([first, second], false, skipsUnavailable: true);
        var failed = driver.Current;
        driver.Fail();
        Check(driver.Current!.File == second && player.Snapshot.Phase == PlaybackPhase.Loading && player.Snapshot.SkippedSource == first, "a folder skips a failed decoder and exposes the skipped file");
        driver.Complete(failed);
        Check(!player.Snapshot.IsReady, "late callbacks from a skipped video cannot complete its replacement");
        driver.Complete();
        Check(player.Snapshot.Phase == PlaybackPhase.Playing, "the next playable folder video starts automatically");
        driver.Finish();
        Check(driver.Current!.File == second, "the next playlist cycle does not reopen a known unsupported video");
        driver.Fail();
        Check(player.Snapshot.Phase == PlaybackPhase.Error && player.Snapshot.ErrorCode == "video.noPlayableSources" && player.Snapshot.SkippedCount == 2, "an entirely unavailable folder stops after one bounded traversal");
        int attempts = driver.Opens;
        driver.Fail();
        Check(driver.Opens == attempts, "duplicate failure callbacks cannot restart an exhausted playlist");
        player.Next(); driver.Complete();
        Check(player.Snapshot.Phase == PlaybackPhase.Playing, "manual Next after an exhausted playlist requests playback rather than opening paused");
        var singleDriver = new PlaybackDriverStub();
        using var single = new PlaybackController(singleDriver);
        single.SetSources([first], false, skipsUnavailable: true); singleDriver.Fail();
        Check(single.Snapshot.Phase == PlaybackPhase.Error && single.Snapshot.Source == first && singleDriver.Opens == 1, "a single unsupported file remains an explicit error without a retry loop");
    }
    private static void VerifyQueuedSkipCancellation()
    {
        var queue = new Queue<Action>(); var driver = new PlaybackDriverStub();
        using var player = new PlaybackController(driver, queue.Enqueue);
        player.SetSources([Path.Combine(Path.GetTempPath(), "bad.avi"), Path.Combine(Path.GetTempPath(), "good.mp4")], false, skipsUnavailable: true);
        driver.Fail();
        while (player.Snapshot.SkippedCount == 0 && queue.Count > 0) queue.Dequeue()();
        player.Pause();
        while (queue.Count > 0) queue.Dequeue()();
        Check(driver.Opens == 1 && player.Snapshot.Phase == PlaybackPhase.Paused, "pause cancels an automatic skip queued before the user's action");
    }
    private static void VerifyPreviousNavigation()
    {
        string[] files = ["first.mp4", "second.mp4", "third.mp4"];
        files = files.Select(file => Path.Combine(Path.GetTempPath(), file)).ToArray();
        var driver = new PlaybackDriverStub(); using var player = new PlaybackController(driver);
        player.SetSources(files, false); driver.Complete(); player.Previous(); driver.Complete();
        Check(driver.Current!.File == files[2] && player.Snapshot.Phase == PlaybackPhase.Playing, "sequential Previous wraps to the last file and continues playback");
        player.Pause(); player.Previous(); driver.Complete();
        Check(driver.Current!.File == files[1] && player.Snapshot.Phase == PlaybackPhase.Paused, "Previous preserves the user's paused state");
        player.SetSources([], false); player.SetSources(files, true); driver.Complete();
        string first = driver.Current!.File; player.Next(); driver.Complete(); string second = driver.Current!.File;
        player.Previous(); var older = driver.Current!; driver.Complete();
        Check(driver.Current!.File == first, "random Previous returns to the actually played previous file");
        player.Next(); driver.Complete(older);
        Check(player.Snapshot.Phase == PlaybackPhase.Loading, "an old Previous callback cannot complete the newer Next request");
        driver.Complete();
        Check(driver.Current!.File == second, "Next after random Previous follows the existing forward history");
        player.SetSources([], false); int opens = driver.Opens; player.Previous();
        Check(!player.CanGoPrevious && driver.Opens == opens, "clearing sources also clears Previous availability and history");
    }
    private static async Task VerifyOpenDeadline(string file)
    {
        var driver = new PlaybackDriverStub();
        using var player = new PlaybackController(driver) { OpenTimeout = TimeSpan.FromMilliseconds(30) };
        player.SetSources([file], false);
        for (int retry = 0; player.Snapshot.Phase != PlaybackPhase.Error && retry < 100; retry++) await Task.Delay(2);
        Check(player.Snapshot.Phase == PlaybackPhase.Error && player.Snapshot.ErrorCode == "video.timeout", "a decoder that never opens terminates loading on deadline");
        player.Play(); driver.Complete();
        Check(player.Snapshot.Phase == PlaybackPhase.Playing, "play after open timeout can reopen and resume");
    }
}
