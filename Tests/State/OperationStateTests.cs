using TORB;

internal static class OperationStateTests
{
    private static int passed;
    private static void Check(bool success, string name)
    {
        if (!success) throw new Exception(name);
        Console.WriteLine("PASS " + name);
        passed++;
    }
    internal static async Task Run()
    {
        var navigation = new OperationChannel();
        var media = new OperationChannel();
        Check(navigation.Snapshot.Phase == OperationPhase.Ready, "initial state is explicit READY");
        using var old = navigation.Begin(TimeSpan.FromSeconds(5), default);
        Check(navigation.Snapshot.IsBusy, "starting navigation sets a bounded active state");
        using var current = navigation.Begin(TimeSpan.FromSeconds(5), default);
        Check(!old.Finish(OperationPhase.Error) && current.IsCurrent, "superseded work cannot overwrite the newer operation");
        current.Finish(OperationPhase.Done);
        using var images = media.Begin(TimeSpan.FromSeconds(5), default);
        Check(navigation.Snapshot.Phase == OperationPhase.Done && media.Snapshot.IsBusy, "media activity never changes completed page status");
        media.Stop();
        Check(media.Snapshot.Phase == OperationPhase.Stopped && !media.Snapshot.IsBusy, "cancellation always terminates media loading");
        await VerifyDeadline(media);
        using var external = new CancellationTokenSource();
        using var canceled = media.Begin(TimeSpan.FromSeconds(5), external.Token);
        external.Cancel();
        Check(media.Snapshot.Phase == OperationPhase.Stopped, "lifetime cancellation ends loading");
        using (var abandoned = media.Begin(TimeSpan.FromSeconds(5), default)) { }
        Check(!media.Snapshot.IsBusy && media.Snapshot.Phase == OperationPhase.Stopped, "disposing unfinished work cannot leave LOADING");
        using var failure = media.Begin(TimeSpan.FromSeconds(5), default);
        failure.Finish(OperationPhase.Error, "media.decode");
        Check(media.Snapshot.Phase == OperationPhase.Error && media.Snapshot.ErrorCode == "media.decode", "failure publishes a terminal error independent of localized text");
        Console.WriteLine($"RESULT {passed} operation lifecycle checks passed");
    }
    private static async Task VerifyDeadline(OperationChannel channel)
    {
        using var lease = channel.Begin(TimeSpan.FromMilliseconds(40), default);
        var blocked = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        try { await lease.RunAsync(_ => blocked.Task); throw new Exception("Unbounded provider was awaited"); }
        catch (OperationCanceledException) { }
        Check(channel.Snapshot.Phase == OperationPhase.TimedOut && !channel.Snapshot.IsBusy, "provider ignoring cancellation still exits loading on deadline");
        blocked.SetException(new IOException("synthetic late fault"));
        for (int retry = 0; lease.LateFailuresObserved == 0 && retry < 50; retry++) await Task.Delay(2);
        Check(lease.LateFailuresObserved == 1, "late failure after timeout is observed");
        using var done = channel.Begin(TimeSpan.FromMilliseconds(40), default);
        done.Finish(OperationPhase.Done);
        await Task.Delay(70);
        Check(channel.Snapshot.Phase == OperationPhase.Done, "a deadline cannot replace an already completed result");
    }
}
