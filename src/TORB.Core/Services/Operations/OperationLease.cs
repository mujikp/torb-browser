namespace TORB;

internal sealed class OperationLease : IDisposable
{
    private readonly OperationChannel owner;
    private readonly CancellationToken lifetime;
    private readonly CancellationTokenSource cancellation;
    private readonly object cancellationGate = new();
    private CancellationTokenRegistration registration;
    private int isUserStopped, lateFailures;
    private bool isDisposed;
    internal long Epoch { get; }
    internal CancellationToken Token { get; }
    internal bool IsCurrent => owner.IsCurrent(this);
    internal int LateFailuresObserved => Volatile.Read(ref lateFailures);

    internal OperationLease(OperationChannel owner, long epoch, CancellationToken lifetime)
    {
        this.owner = owner;
        this.lifetime = lifetime;
        Epoch = epoch;
        cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        Token = cancellation.Token;
    }
    internal void Arm(TimeSpan timeout)
    {
        lock (cancellationGate)
        {
            if (isDisposed) return;
            registration = Token.Register(OnCancellation);
            cancellation.CancelAfter(timeout);
        }
    }
    private void OnCancellation() => Finish(
        Volatile.Read(ref isUserStopped) != 0 || lifetime.IsCancellationRequested ? OperationPhase.Stopped : OperationPhase.TimedOut);
    internal bool Finish(OperationPhase phase, string? errorCode = null)
    {
        return owner.Transition(this, phase, errorCode);
    }
    internal bool Publish(Action commit) => owner.Publish(this, commit);
    internal bool Review() => owner.Transition(this, OperationPhase.AwaitingReview);
    internal void Stop()
    {
        lock (cancellationGate)
        {
            if (isDisposed) return;
            Interlocked.Exchange(ref isUserStopped, 1);
            cancellation.Cancel();
        }
    }
    internal async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work)
    {
        var pending = work(Token);
        try { return await pending.WaitAsync(Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (Token.IsCancellationRequested)
        {
            OnCancellation();
            throw;
        }
        finally
        {
            // A provider that ignores cancellation must not hold the status open or leave late faults unobserved.
            if (!pending.IsCompleted)
                _ = pending.ContinueWith(task => { _ = task.Exception; Interlocked.Increment(ref lateFailures); },
                    CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }
    public void Dispose()
    {
        lock (cancellationGate)
        {
            if (isDisposed) return;
            Stop();
            registration.Dispose();
            cancellation.Dispose();
            isDisposed = true;
        }
    }
}
