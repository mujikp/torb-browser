namespace TORB;

internal sealed class OperationChannel
{
    private readonly object gate = new();
    private OperationLease? current;
    private long epoch;
    private volatile OperationSnapshot snapshot = new(0, OperationPhase.Ready);
    internal OperationSnapshot Snapshot => snapshot;
    internal event Action? Changed;

    internal OperationLease Begin(TimeSpan timeout, CancellationToken lifetime, OperationPhase phase = OperationPhase.Loading)
    {
        OperationLease? previous;
        OperationLease fresh;
        lock (gate)
        {
            fresh = new OperationLease(this, ++epoch, lifetime);
            previous = current;
            current = fresh;
            snapshot = new(epoch, phase);
        }
        previous?.Stop();
        Changed?.Invoke();
        fresh.Arm(timeout);
        return fresh;
    }
    internal bool IsCurrent(OperationLease operation)
    {
        lock (gate) return ReferenceEquals(current, operation);
    }
    internal bool Transition(OperationLease operation, OperationPhase phase, string? errorCode = null)
    {
        lock (gate)
        {
            if (!ReferenceEquals(current, operation)) return false;
            snapshot = new(operation.Epoch, phase, errorCode);
            if (!snapshot.IsBusy) current = null;
        }
        // Subscribers read Snapshot, so a late notification cannot carry an obsolete status into a new page.
        Changed?.Invoke();
        return true;
    }
    internal bool Publish(OperationLease operation, Action commit)
    {
        lock (gate)
        {
            if (!ReferenceEquals(current, operation) || operation.Token.IsCancellationRequested) return false;
            commit();
            snapshot = new(operation.Epoch, OperationPhase.Done);
            current = null;
        }
        Changed?.Invoke();
        return true;
    }
    internal void Stop()
    {
        OperationLease? operation;
        lock (gate) operation = current;
        operation?.Stop();
    }
}
