namespace TORB;

internal sealed partial class BrowserRuntime
{
    internal async Task SetConnectionAsync(bool useTor)
    {
        if (isDisposed || useTor == IsUsingTor && IsReady) return;
        Navigation.Stop();
        RetiringPage?.Invoke();
        using var operation = Connection.Begin(limits.Connection, lifetime.Token, OperationPhase.Connecting);
        tor?.Dispose();
        tor = null;
        IsUsingTor = useTor;
        IsReady = !useTor;
        RouteVersion++;
        NotifyChanged();
        if (!useTor)
        {
            operation.Finish(OperationPhase.Done);
            PageChanged?.Invoke();
            return;
        }
        TorSession? ownedSession = null;
        try
        {
            if (prepareTor != null)
                await operation.RunAsync(async token => { await prepareTor(_ => { }, token); return true; });
            else
            {
                var session = ownedSession = new TorSession();
                tor = session;
                await operation.RunAsync(async token => { await session.StartAsync(_ => { }, token); return true; });
            }
            if (operation.Publish(() => IsReady = true)) PageChanged?.Invoke();
        }
        catch (OperationCanceledException) { ReleaseOwnedSession(); operation.Finish(OperationPhase.Stopped); }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            ReleaseOwnedSession();
            operation.Finish(OperationPhase.Error, "tor.failed");
        }
        void ReleaseOwnedSession()
        {
            ownedSession?.Dispose();
            if (ReferenceEquals(tor, ownedSession)) tor = null;
        }
    }
}
