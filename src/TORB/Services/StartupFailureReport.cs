using System.Diagnostics;
using System.Text.Json;
namespace TORB.Desktop;
internal static class StartupFailureReport
{
    internal static void Write(Exception error)
    {
        string file = Path.Combine(Path.GetTempPath(), "TORB-startup-failure.json");
        var frames = new StackTrace(error, false).GetFrames().Take(32).Select(frame =>
        {
            var method = frame.GetMethod();
            return method?.DeclaringType?.FullName + "." + method?.Name;
        }).ToArray();
        try
        {
            File.WriteAllText(file, JsonSerializer.Serialize(new { Type = error.GetType().FullName, error.HResult, Frames = frames }));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        { Trace.WriteLine("TORB diagnostic write failed: " + failure.GetType().Name); }
    }
}
