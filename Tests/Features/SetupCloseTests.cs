using System.Diagnostics;
using System.Runtime.InteropServices;

internal static class SetupCloseTests
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint CloseAction(uint package);
    [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Unicode)] private delegate int InstallerMessage(IntPtr context, uint kind, string message);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiOpenPackageEx(string file, uint options, out uint package);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiSetProperty(uint package, string name, string value);
    [DllImport("msi.dll")] private static extern uint MsiCloseHandle(uint handle);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern IntPtr MsiSetExternalUI(InstallerMessage? callback, uint filter, IntPtr context);
    [DllImport("msi.dll")] private static extern uint MsiSetInternalUI(uint level, IntPtr window);
    private static int passed;
    private static void Check(bool valid, string label)
    {
        if (!valid)
            throw new Exception(label);
        passed++;
        Console.WriteLine("PASS " + label);
    }
    internal static void Run()
    {
        using var setupHost = new Form { Text = "Synthetic MSI client", ShowInTaskbar = false };
        setupHost.Show();
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../"));
        string folder = Path.GetFullPath(Path.Combine(root, "Verification/setup-close-fixtures"));
        Directory.CreateDirectory(folder);
        string approved = BuildFixture(root, Path.Combine(folder, "torb"), false);
        string unrelated = BuildFixture(root, Path.Combine(folder, "other"), true);
        string closed = Path.Combine(folder, "normal-close.txt");
        File.Delete(closed);
        using var owned = StartFixture(approved, closed);
        using var other = StartFixture(unrelated, Path.Combine(folder, "other-close.txt"));
        var module = NativeLibrary.Load(Path.Combine(root, "Installer/bin/CloseTorb.dll"));
        uint package = 0, previousLevel = MsiSetInternalUI(2, IntPtr.Zero);
        int response = 7, prompts = 0;
        uint lastFlags = 0;
        InstallerMessage callback = (_, kind, message) => { if ((kind & 0xff000000) == 0x03000000) { prompts++; lastFlags = kind; return response; } return 0; };
        try
        {
            string installer = Path.Combine(root, "artifacts/windows/TORB-0.2.2-win-x64.msi");
            if (!File.Exists(installer))
                installer = Path.Combine(root, "artifacts/windows/TORB-0.2.1-win-x64.msi");
            Check(MsiOpenPackageEx(installer, 1, out package) == 0, "test opens an isolated MSI session without changing installation state");
            MsiSetProperty(package, "CLIENTPROCESSID", Environment.ProcessId.ToString());
            MsiSetExternalUI(callback, 10, IntPtr.Zero);
            var close = Marshal.GetDelegateForFunctionPointer<CloseAction>(NativeLibrary.GetExport(module, "CloseTorbForUpdate"));
            Check(MsiSetProperty(package, "UILevel", "5") == 0, "interactive setup UI level selected");
            Check(close(package) == 1602 && prompts == 1 && !owned.HasExited && !File.Exists(closed), "declining close cancels setup and keeps TORB running");
            Check((lastFlags & 0xf) == 4 && (lastFlags & 0xf00) == 0x100, "native installer consent uses Yes/No with No as default");
            MsiSetProperty(package, "UILevel", "2");
            int before = prompts;
            Check(close(package) == 1602 && prompts == before && !owned.HasExited, "silent setup refuses to close an active browser without permission");
            MsiSetProperty(package, "UILevel", "5");
            response = 6;
            Check(close(package) == 0 && owned.WaitForExit(3000) && File.ReadAllText(closed) == "closed normally", "approved setup sends normal window close and waits for process exit");
            Check(!other.HasExited, "same-name executable with unrelated product identity remains running");
            Check(close(package) == 0 && prompts == before + 1, "setup proceeds without a second prompt once TORB has exited");
        }
        finally
        {
            MsiSetExternalUI(null, 0, IntPtr.Zero);
            if (package != 0)
                MsiCloseHandle(package);
            MsiSetInternalUI(previousLevel, IntPtr.Zero);
            NativeLibrary.Free(module);
            CloseFixture(owned);
            CloseFixture(other);
            GC.KeepAlive(callback);
        }
        Console.WriteLine($"RESULT {passed} setup consent and graceful-close checks passed on private non-input desktop");
    }
    private static string BuildFixture(string root, string folder, bool unrelated)
    {
        Directory.CreateDirectory(folder);
        string output = Path.Combine(folder, "TORB.exe");
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Microsoft.NET/Framework64/v4.0.30319/csc.exe")) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "/nologo", "/target:winexe", "/platform:x64", "/reference:System.Windows.Forms.dll", "/out:" + output, Path.GetFullPath(Path.Combine(root, "Tests/Fixtures/InstallerWindow.cs")) })
            start.ArgumentList.Add(argument);
        if (unrelated)
            start.ArgumentList.Add("/define:UNRELATED");
        using var compiler = Process.Start(start)!;
        string outputLog = compiler.StandardOutput.ReadToEnd() + compiler.StandardError.ReadToEnd();
        compiler.WaitForExit();
        if (compiler.ExitCode != 0)
            throw new Exception("Installer fixture compilation failed: " + outputLog);
        return output;
    }
    private static Process StartFixture(string file, string marker)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false };
        start.ArgumentList.Add(marker);
        var process = Process.Start(start)!;
        var watch = Stopwatch.StartNew();
        while (process.MainWindowHandle == IntPtr.Zero && !process.HasExited && watch.ElapsedMilliseconds < 5000)
        {
            Thread.Sleep(20);
            process.Refresh();
        }
        if (process.MainWindowHandle == IntPtr.Zero)
        {
            bool exited = process.HasExited;
            if (!exited)
            {
                process.Kill();
                process.WaitForExit();
            }
            throw new Exception("Private fixture window did not open; exited=" + exited);
        }
        return process;
    }
    private static void CloseFixture(Process fixture)
    {
        if (fixture.HasExited)
            return;
        fixture.CloseMainWindow();
        if (!fixture.WaitForExit(5000))
            throw new Exception("Owned verification fixture did not close normally");
    }
}
