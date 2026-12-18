using AngleSharp.Io;
namespace TORB;

internal sealed class BlockedPageRequester : BaseRequester
{
    internal int BlockedRequests
    {
        get; private set;
    }
    public override bool SupportsProtocol(string protocol) => true;
    protected override Task<IResponse?> PerformRequestAsync(Request request, CancellationToken cancel)
    {
        BlockedRequests++;
        return Task.FromException<IResponse?>(new InvalidOperationException("ページ内JSからの通信は禁止されています。"));
    }
}
