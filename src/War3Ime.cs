using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("War3 微软输入法修复补丁")]
[assembly: System.Reflection.AssemblyProduct("War3 Microsoft IME Fix")]
[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]

internal static class War3Ime
{
    private const int LimitedQuery = 0x1000;
    private const int AllProcessRights = 0x1fffff;
    private const int DaclInformation = 4;
    private const string Title = "War3 微软输入法修复补丁";

    [DllImport("advapi32.dll", SetLastError=true)]
    private static extern bool GetKernelObjectSecurity(IntPtr handle, int info, byte[] data, int length, out int needed);
    [DllImport("advapi32.dll", SetLastError=true)]
    private static extern bool SetKernelObjectSecurity(IntPtr handle, int info, byte[] data);
    [DllImport("advapi32.dll", SetLastError=true)]
    private static extern bool GetTokenInformation(IntPtr token, int type, IntPtr data, int length, out int needed);

    internal static SecurityIdentifier LogonSid()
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

    private static RawSecurityDescriptor ReadSecurity(IntPtr h, bool includeOwner)
    {
        const int OwnerInformation = 1;
        int info = includeOwner ? DaclInformation | OwnerInformation : DaclInformation;
        byte[] b = new byte[4096];
        int size;
        if (!GetKernelObjectSecurity(h, info, b, b.Length, out size))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return new RawSecurityDescriptor(b,0);
    }

    private static byte[] Bytes(GenericSecurityDescriptor sd)
    {
        byte[] b = new byte[sd.BinaryLength];
        sd.GetBinaryForm(b, 0);
        return b;
    }

    internal static bool RepairOnce(IntPtr handle, SecurityIdentifier sid, SecurityIdentifier requiredOwner)
    {
        RawSecurityDescriptor sd = ReadSecurity(handle, true);
        if (requiredOwner == null || sd.Owner != requiredOwner)
            throw new InvalidOperationException("游戏进程的所有者与当前用户不同，已停止。");
        if (!Adjust(sd, sid)) return false;
        if (!SetKernelObjectSecurity(handle, DaclInformation, Bytes(sd)))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if (ReadSecurity(handle, false).GetSddlForm(AccessControlSections.Access) !=
            sd.GetSddlForm(AccessControlSections.Access))
            throw new InvalidOperationException("未能确认本次启动的输入法兼容设置。");
        return true;
    }

    [STAThread]
    private static int Main()
    {
        try
        {
            Application.EnableVisualStyles();
            using (var window = new RunningGameWindow())
            {
                Application.Run(window);
                return window.Result;
            }
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }
}
