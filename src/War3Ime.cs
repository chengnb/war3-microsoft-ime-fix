using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("War3 微软输入法修复补丁")]
#if !TEST_BUILD
[assembly: System.Reflection.AssemblyProduct("War3 Microsoft IME Fix")]
#endif
[assembly: System.Reflection.AssemblyVersion("1.2.1.0")]

internal static class War3Ime
{
    private const int LimitedQuery = 0x1000;
    private const int AllProcessRights = 0x1fffff;
    private const int DaclInformation = 4;
    private const string Title = "War3 微软输入法修复补丁";
    private const string OriginalName = "War3Original.exe";

    [DllImport("advapi32.dll", SetLastError=true)]
    private static extern bool GetKernelObjectSecurity(IntPtr handle, int info, byte[] data, int length, out int needed);
    [DllImport("advapi32.dll", SetLastError=true)]
    private static extern bool SetKernelObjectSecurity(IntPtr handle, int info, byte[] data);
    [DllImport("advapi32.dll", SetLastError=true)]
    private static extern bool GetTokenInformation(IntPtr token, int type, IntPtr data, int length, out int needed);

    private static SecurityIdentifier LogonSid()
    {
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
        {
            int size;
            const int TokenLogonSid = 28;
            GetTokenInformation(identity.Token, TokenLogonSid, IntPtr.Zero, 0, out size);
            if (size < 2 * IntPtr.Size) throw new InvalidOperationException("无法获取登录会话。");
            IntPtr data = Marshal.AllocHGlobal(size);
            try
            {
                if (!GetTokenInformation(identity.Token, TokenLogonSid, data, size, out size) ||
                    Marshal.ReadInt32(data) != 1) throw new InvalidOperationException("无法读取登录会话。");
                SecurityIdentifier sid = new SecurityIdentifier(Marshal.ReadIntPtr(data, IntPtr.Size));
                if (!sid.IsWellKnown(WellKnownSidType.LogonIdsSid))
                    throw new InvalidOperationException("登录标识无效。");
                return sid;
            }
            finally { Marshal.FreeHGlobal(data); }
        }
    }

    // Match the observed restriction independently of the game version.
    // Preserve all other denied rights and leave unfamiliar ACLs unchanged.
    internal static bool Adjust(RawSecurityDescriptor sd, SecurityIdentifier logon)
    {
        RawAcl acl = sd.DiscretionaryAcl;
        if (acl == null || acl.Count != 1 || logon == null ||
            !logon.IsWellKnown(WellKnownSidType.LogonIdsSid)) return false;
        CommonAce deny = acl[0] as CommonAce;
        if (deny == null || deny.AceType != AceType.AccessDenied || deny.AceFlags != AceFlags.None ||
            !deny.SecurityIdentifier.IsWellKnown(WellKnownSidType.WorldSid) ||
            deny.AccessMask != AllProcessRights) return false;
        deny.AccessMask &= ~LimitedQuery;
        acl.InsertAce(1, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, LimitedQuery, logon, false, null));
        return true;
    }

    private static RawSecurityDescriptor ReadDacl(IntPtr h)
    {
        byte[] b = new byte[4096];
        int size;
        if (!GetKernelObjectSecurity(h, DaclInformation, b, b.Length, out size))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return new RawSecurityDescriptor(b,0);
    }

    private static byte[] Bytes(GenericSecurityDescriptor sd)
    {
        byte[] b = new byte[sd.BinaryLength];
        sd.GetBinaryForm(b, 0);
        return b;
    }

    // Skip the executable token only. ProcessStartInfo supplies the separator.
    // Re-quoting parsed args would lose the caller's quotes, escapes and spacing.
    internal static string ArgumentTail(string commandLine)
    {
        bool quoted = false;
        for (int i = 0; i < commandLine.Length; ++i)
        {
            char c = commandLine[i];
            if (c == '"') quoted = !quoted;
            if (!quoted && (c == ' ' || c == '\t')) return commandLine.Substring(i + 1);
        }
        return "";
    }

    internal static ProcessStartInfo GameStartInfo(string launcherPath, string arguments)
    {
        string directory = Path.GetDirectoryName(launcherPath);
        string game = Path.Combine(directory, OriginalName);
        if (!File.Exists(game))
            throw new FileNotFoundException("缺少 War3Original.exe。请将原版 War3.exe 改名为 War3Original.exe，再将补丁放入同一目录。");
        if (FileVersionInfo.GetVersionInfo(game).ProductName == "War3 Microsoft IME Fix")
            throw new InvalidOperationException("War3Original.exe 必须是原版游戏程序。");
        return new ProcessStartInfo(game, arguments)
        {
            WorkingDirectory = Environment.CurrentDirectory,
            UseShellExecute = false
        };
    }

    private static void Repair(Process p)
    {
        var sid = LogonSid();
        Stopwatch watch = Stopwatch.StartNew();
        IntPtr handle = p.Handle;
        while (watch.ElapsedMilliseconds < 8000 && !p.HasExited)
        {
            RawSecurityDescriptor sd = ReadDacl(handle);
            if (Adjust(sd, sid))
            {
                if (!SetKernelObjectSecurity(handle, DaclInformation, Bytes(sd)))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                if (ReadDacl(handle).GetSddlForm(AccessControlSections.Access) !=
                    sd.GetSddlForm(AccessControlSections.Access))
                    throw new InvalidOperationException("未能确认本次启动的输入法兼容设置。");
                return;
            }
            Thread.Sleep(watch.ElapsedMilliseconds < 500 ? 1 : 25);
        }
        throw new InvalidOperationException(p.HasExited ? "游戏在初始化期间已退出。" :
            "未检测到已知的输入法限制，本次未做修改。");
    }

    private static int Launch(ProcessStartInfo info)
    {
        // Only operate on the handle returned when starting our own child.
        using (Process game = Process.Start(info))
        {
            try { Repair(game); }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }

            // A platform may track this process even when no IME fix is needed.
            // Never block it with a dialog or replace the game's exit status.
            game.WaitForExit();
            return game.ExitCode;
        }
    }

    [STAThread]
    private static int Main()
    {
        try
        {
            return Launch(GameStartInfo(Application.ExecutablePath, ArgumentTail(Environment.CommandLine)));
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }
}
