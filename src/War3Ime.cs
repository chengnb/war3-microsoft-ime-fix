using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("War3 微软拼音启动器")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

internal static class War3Ime
{
    private const int LimitedQuery = 0x1000;
    private const int AllProcessRights = 0x1fffff;
    private const int DaclInformation = 4;
    private const string GameExeHash = "EA8F5192EFEDE23F84BC60140C2D4A0085EA68B86F430C1D60C354A555922DEF";
    private const string GameDllHash = "7FC80921CA832B08CC1629477A37D9AA986F9462D145FF610A8DE1D49838456B";
    private const string Title = "War3 微软拼音启动器";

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

    // Only the exact DACL seen on this game build. Keep all other denied rights
    // intact. An unlisted SID still has no access to the remaining query bit.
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

    private static bool Matches(string path, string expected)
    {
        if (!File.Exists(path)) return false;
        using (SHA256 sha = SHA256.Create())
        using (FileStream stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") == expected;
    }

    private static string FindGame()
    {
        string here = AppDomain.CurrentDomain.BaseDirectory;
        string installed = Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Blizzard Entertainment\Warcraft III", "InstallPath", null) as string;
        foreach (string folder in new[] { here, installed, @"D:\魔兽争霸3：冰封王座" })
        {
            if (String.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder) ||
                folder.StartsWith(@"\\", StringComparison.Ordinal)) continue;
            string path = Path.Combine(folder, "War3.exe");
            if (Matches(path, GameExeHash) && Matches(Path.Combine(folder, "Game.dll"), GameDllHash))
                return path;
        }
        throw new InvalidOperationException("未找到已验证的 War3 游戏文件。请将启动器放在本机原来的 War3.exe 和 Game.dll 旁边。若已更换版本，需重新验证。");
    }

    private static void Launch(string path, bool fullscreen)
    {
        var sid = LogonSid();
        var info = new ProcessStartInfo(path, fullscreen ? "" : "-window");
        info.WorkingDirectory = Path.GetDirectoryName(path);
        info.UseShellExecute = false;

        // Retain only the handle returned when starting our child. War3 sets
        // its own DACL during startup, before TSF first requests process info.
        using (Process p = Process.Start(info))
        {
            Stopwatch watch = Stopwatch.StartNew();
            IntPtr handle = p.Handle;
            while (watch.ElapsedMilliseconds < 8000 && !p.HasExited)
            {
                RawSecurityDescriptor sd = ReadDacl(handle);
                if (Adjust(sd, sid))
                {
                    if (!SetKernelObjectSecurity(handle, DaclInformation, Bytes(sd)))
                        throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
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
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            bool fullscreen = args.Length == 1 && args[0] == "--fullscreen";
            if (args.Length != 0 && !fullscreen)
                throw new ArgumentException("双击启动窗口模式，或使用 --fullscreen 启动全屏模式。");
            bool first;
            using (var guard = new Mutex(false, @"Local\War3Ime.Start.6387", out first))
            {
                if (!first) return 1;
                if (Process.GetProcessesByName("War3").Length != 0 ||
                    Process.GetProcessesByName("War3.exe.bak").Length != 0)
                    throw new InvalidOperationException("War3 已在运行。请先正常退出游戏，再双击此启动器。");
                Launch(FindGame(), fullscreen);
            }
            return 0;
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }
}
