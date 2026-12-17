using System.Collections.Concurrent;
using System.Diagnostics.Tracing;

internal sealed class PageNetworkProbe : EventListener
{
    internal ConcurrentQueue<string> Requests { get; } = new();
    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name is "System.Net.Http" or "System.Net.Sockets" or "System.Net.NameResolution")
            EnableEvents(source, EventLevel.Informational);
    }
    protected override void OnEventWritten(EventWrittenEventArgs message)
    {
        if (message.EventName is "RequestStart" or "ConnectStart" or "ResolutionStart")
            Requests?.Enqueue(message.EventSource.Name + ":" + message.EventName);
    }
}
