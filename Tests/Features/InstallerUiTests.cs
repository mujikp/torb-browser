using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static class InstallerUiTests
{
    private delegate bool EnumCallback(IntPtr window, IntPtr state);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, IntPtr state);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, EnumCallback callback, IntPtr state);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int maximum);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wparam, IntPtr lparam);
    [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr window, int id);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wparam, IntPtr lparam);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr window);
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
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../"));
        string package = Path.GetFullPath(Path.Combine(root, "artifacts/windows/TORB-0.2.3-win-x64.msi"));
        var isolated = Environment.GetEnvironmentVariable("TORB_VERIFICATION_PACKAGE");
        if (!string.IsNullOrEmpty(isolated))
            package = Path.GetFullPath(isolated);
        var identity = ReadPackageIdentity(package);
        if (!string.IsNullOrEmpty(isolated) && (!package.StartsWith(Path.Combine(root, "Verification") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !identity.Name.StartsWith("TORB Verification ", StringComparison.Ordinal) || identity.Upgrade.Equals("{C436AE1C-F5DB-451C-A8FA-944B3649EAA8}", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Verification package identity is not isolated");
        GuardNoInstalledProduct(identity.Name);
        string install = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", identity.Name);
        string fixtureFile = Path.GetFullPath(Path.Combine(root, "Verification/setup-close-fixtures/torb/TORB.exe"));
        string marker = Path.GetFullPath(Path.Combine(root, "Verification/installer-ui-normal-close.txt"));
        File.Delete(marker);
        if (Directory.Exists(install))
            throw new Exception("UI install destination already exists; inspect before retrying");
        using var fixture = Start(fixtureFile, marker);
        var installers = new List<Process>();
        try
        {
            Wait(() => fixture.MainWindowHandle != IntPtr.Zero, "synthetic running TORB window is ready");
            var cancel = Start("msiexec.exe", "/i", package, "REBOOT=ReallySuppress", "/l*v", Path.Combine(root, "Verification/msi-ui-decline.log"));
            installers.Add(cancel);
            {
                ChooseOptions(cancel.Id, false);
                var no = WaitWindow(cancel.Id, window => ConsentButton(window, false) != IntPtr.Zero);
                ClickConsent(no, false);
                Wait(() => cancel.HasExited, "declined installer exits");
                Check(cancel.ExitCode == 1602 && !fixture.HasExited && !File.Exists(Path.Combine(install, "TORB.exe")), "real MSI decline keeps TORB running and writes no application files");
            }
            var accept = Start("msiexec.exe", "/i", package, "REBOOT=ReallySuppress", "/l*v", Path.Combine(root, "Verification/msi-ui-accept.log"));
            installers.Add(accept);
            {
                ChooseOptions(accept.Id, true);
                var yes = WaitWindow(accept.Id, window => ConsentButton(window, true) != IntPtr.Zero && ConsentButton(window, false) != IntPtr.Zero);
                ClickConsent(yes, true);
                Wait(() => fixture.HasExited, "approved MSI normally closes its running TORB before update");
                Check(File.ReadAllText(marker) == "closed normally", "real MSI uses normal close without terminating process");
                var finish = WaitWindow(accept.Id, window => FindButton(window, "完了") != IntPtr.Zero);
                PostMessage(FindButton(finish, "完了"), 0x00f5, IntPtr.Zero, IntPtr.Zero);
                Wait(() => accept.HasExited, "completed MSI exits");
                Check(accept.ExitCode == 0, "real interactive MSI install succeeds");
                string installedExe = Path.GetFullPath(Path.Combine(install, "TORB.exe"));
                Process? launched = null;
                Wait(() =>
                {
                    launched = Process.GetProcessesByName("TORB").FirstOrDefault(process => SamePath(process, installedExe));
                    return launched != null && launched.MainWindowHandle != IntPtr.Zero;
                }, "successful MSI automatically starts the installed TORB main window", 25000);
                using (launched!)
                {
                    Check(FileVersionInfo.GetVersionInfo(installedExe).ProductVersion!.StartsWith("0.2.3"), "automatically started executable is the new installed version");
                    launched!.CloseMainWindow();
                    Check(launched.WaitForExit(10000), "verification launch exits normally without opening a site");
                }

            }
        }
        finally
        {
            foreach (var installer in installers)
            {
                CancelInstaller(installer);
                installer.Dispose();
            }
            foreach (var process in Process.GetProcessesByName("TORB"))
            {
                using (process)
                {
                    if (!SamePath(process, Path.GetFullPath(Path.Combine(install, "TORB.exe"))))
                        continue;
                    var started = Stopwatch.StartNew();
                    while (!process.HasExited && process.MainWindowHandle == IntPtr.Zero && started.ElapsedMilliseconds < 5000)
                    {
                        Thread.Sleep(25);
                        process.Refresh();
                    }
                    if (!process.HasExited)
                    {
                        process.CloseMainWindow();
                        if (!process.WaitForExit(10000))
                            throw new Exception("Owned verification browser remains running");
                    }
                }
            }
            if (!fixture.HasExited)
            {
                fixture.CloseMainWindow();
                fixture.WaitForExit(5000);
            }
            if (File.Exists(Path.Combine(install, "TORB.exe")))
            {
                using var remove = Start("msiexec.exe", "/x", identity.Product, "/qn", "REBOOT=ReallySuppress", "/l*v", Path.Combine(root, "Verification/msi-ui-uninstall.log"));
                if (!remove.WaitForExit(30000) || remove.ExitCode != 0)
                    throw new Exception("UI verification product uninstall failed");
            }
        }
        Check(!File.Exists(Path.Combine(install, "TORB.exe")), "interactive verification installation is removed");
        Console.WriteLine($"RESULT {passed} real MSI UI, consent and installed startup checks passed on private non-input desktop");
    }
    private static void CancelInstaller(Process process)
    {
        if (process.HasExited)
            return;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner != process.Id)
                return true;
            var no = ConsentButton(window, false);
            var finish = FindButton(window, "完了");
            var cancel = FindButton(window, "キャンセル");
            if (no != IntPtr.Zero)
                ClickConsent(window, false);
            else if (finish != IntPtr.Zero)
                PostMessage(finish, 0x00f5, IntPtr.Zero, IntPtr.Zero);
            else if (cancel != IntPtr.Zero)
                PostMessage(cancel, 0x00f5, IntPtr.Zero, IntPtr.Zero);
            else
                PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
        if (!process.WaitForExit(10000))
            throw new Exception("Installer verification remains pending: PID " + process.Id);
    }
    private static void ClickConsent(IntPtr dialog, bool isYes)
    {
        var button = ConsentButton(dialog, isYes);
        PostMessage(dialog, 0x0111, (IntPtr)GetDlgCtrlID(button), button);
    }
    private static IntPtr ConsentButton(IntPtr window, bool isYes)
    {
        // Windows Installer uses its own 3001/3002 controls when rendering MsiProcessMessage.
        var standard = GetDlgItem(window, isYes ? 6 : 7);
        return standard != IntPtr.Zero ? standard : GetDlgItem(window, isYes ? 3001 : 3002);
    }
    private static bool SamePath(Process process, string expected)
    {
        try
        {
            return string.Equals(Path.GetFullPath(process.MainModule!.FileName), expected, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }
    private static void ChooseOptions(int process, bool shortcut)
    {
        var window = WaitWindow(process, handle => FindButton(handle, "インストール") != IntPtr.Zero);
        var checkbox = FindButton(window, "デスクトップにショートカットを作成する");
        Check(checkbox != IntPtr.Zero && SendMessage(checkbox, 0x00f0, IntPtr.Zero, IntPtr.Zero) == IntPtr.Zero, "real MSI offers an initially unchecked desktop shortcut option");
        if (shortcut)
            SendMessage(checkbox, 0x00f5, IntPtr.Zero, IntPtr.Zero);
        PostMessage(FindButton(window, "インストール"), 0x00f5, IntPtr.Zero, IntPtr.Zero);
    }
    private static IntPtr FindButton(IntPtr parent, string title)
    {
        IntPtr result = IntPtr.Zero;
        EnumChildWindows(parent, (window, _) => { var text = new StringBuilder(512); GetWindowText(window, text, text.Capacity); if (text.ToString() == title) result = window; return true; }, IntPtr.Zero);
        return result;
    }
    private static IntPtr WaitWindow(int process, Func<IntPtr, bool> predicate)
    {
        IntPtr found = IntPtr.Zero;
        Wait(() =>
        {
            EnumWindows((window, _) => { GetWindowThreadProcessId(window, out var owner); if (owner == process && predicate(window)) found = window; return true; }, IntPtr.Zero);
            return found != IntPtr.Zero;
        }, "expected installer dialog appears", 15000);
        return found;
    }
    private static void Wait(Func<bool> ready, string label, int milliseconds = 10000)
    {
        var watch = Stopwatch.StartNew();
        while (!ready() && watch.ElapsedMilliseconds < milliseconds)
            Thread.Sleep(25);
        Check(ready(), label);
    }
    private static Process Start(string file, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        return Process.Start(start)!;
    }
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiOpenPackageEx(string file, uint flags, out uint package);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiGetProperty(uint package, string name, StringBuilder value, ref uint size);
    [DllImport("msi.dll")] private static extern uint MsiCloseHandle(uint handle);
    private static (string Name, string Product, string Upgrade) ReadPackageIdentity(string file)
    {
        if (MsiOpenPackageEx(file, 1, out var package) != 0)
            throw new InvalidDataException("Cannot read verification package");
        try
        {
            string Read(string name)
            {
                uint size = 1024;
                var value = new StringBuilder((int)size);
                if (MsiGetProperty(package, name, value, ref size) != 0)
                    throw new InvalidDataException("Cannot read installer identity");
                return value.ToString();
            }
            return (Read("ProductName"), Read("ProductCode"), Read("UpgradeCode"));
        }
        finally { MsiCloseHandle(package); }
    }
    private static void GuardNoInstalledProduct(string productName)
    {
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (var path in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
            {
                using var uninstall = hive.OpenSubKey(path);
                if (uninstall == null)
                    continue;
                foreach (var name in uninstall.GetSubKeyNames())
                {
                    using var item = uninstall.OpenSubKey(name);
                    if (item?.GetValue("DisplayName") as string == productName)
                        throw new InvalidOperationException("An existing TORB installation must not be changed by this verification");
                }
            }
    }
}
