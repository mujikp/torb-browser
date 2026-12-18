namespace TORB;

internal sealed record OperationSnapshot(long Epoch, OperationPhase Phase, string? ErrorCode = null)
{
    internal bool IsBusy => Phase is OperationPhase.Loading or OperationPhase.Connecting or OperationPhase.AwaitingReview;
}
