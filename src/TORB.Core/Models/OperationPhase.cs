namespace TORB;

internal enum OperationPhase
{
    Ready, Loading, Connecting, AwaitingReview, Done, Stopped, TimedOut, Blocked, Error
}
