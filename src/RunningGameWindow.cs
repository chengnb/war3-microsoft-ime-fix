using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

// One foreground game per user request. No process IDs or paths are accepted as input.
internal sealed class RunningGameWindow : Form
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern IntPtr OpenProcess(int rights, bool inherit, int pid);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private readonly Timer timer = new Timer { Interval = 350 };
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly Label heading = new Label { Dock = DockStyle.Top, Height = 38 };
    private readonly Label detail = new Label { Dock = DockStyle.Fill };
    private readonly Button close = new Button { Text = "取消", Dock = DockStyle.Right, Width = 90 };
    private int candidate;
    internal int Result { get; private set; }

    internal RunningGameWindow()
    {
        Result = 1;
        Text = "War3 微软输入法修复补丁";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Color.White;
        ClientSize = new Size(426, 184);
        Padding = new Padding(22, 20, 22, 18);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        heading.Font = new Font(Font.FontFamily, 13, FontStyle.Bold);
        heading.Text = "等待切换到魔兽争霸 III";
        detail.Text = "请照常启动游戏，或切回已打开的游戏窗口。\r\n只处理本次游戏，等待 15 分钟后自动停止。";
        var buttons = new Panel { Dock = DockStyle.Bottom, Height = 34 };
        buttons.Controls.Add(close);
        Controls.Add(detail);
        Controls.Add(heading);
        Controls.Add(buttons);
        close.Click += delegate { Close(); };
        CancelButton = close;
        timer.Tick += CheckForeground;
        timer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }

    private static int ForegroundGame()
    {
        IntPtr window = GetForegroundWindow();
        var name = new StringBuilder(64);
        if (window == IntPtr.Zero || GetClassName(window, name, name.Capacity) == 0 ||
            name.ToString() != "Warcraft III") return 0;
        int pid;
        GetWindowThreadProcessId(window, out pid);
        return pid;
    }

    internal static bool MatchesGame(string name, int session, int currentSession)
    {
        return session == currentSession && String.Equals(name, "War3", StringComparison.OrdinalIgnoreCase);
    }

    private static bool RepairForeground(int pid)
    {
        using (Process game = Process.GetProcessById(pid))
        using (Process current = Process.GetCurrentProcess())
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
        {
            if (!MatchesGame(game.ProcessName, game.SessionId, current.SessionId) || identity.User == null)
                throw new InvalidOperationException("请确认前台游戏是当前用户运行的 War3.exe。");
            var sid = War3Ime.LogonSid();
            const int ReadControl = 0x20000, WriteDac = 0x40000;
            IntPtr handle = OpenProcess(ReadControl | WriteDac, false, pid);
            if (handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                if (ForegroundGame() != pid) throw new InvalidOperationException("游戏窗口已切换，请重新运行补丁。");
                return War3Ime.RepairOnce(handle, sid, identity.User);
            }
            finally { CloseHandle(handle); }
        }
    }

    private void Stop(string title, string message)
    {
        timer.Stop();
        heading.Text = title;
        detail.Text = message;
        close.Text = "关闭";
    }

    private void CheckForeground(object sender, EventArgs e)
    {
        if (Result == 0) { Close(); return; }
        if (elapsed.Elapsed.TotalMinutes >= 15)
        {
            Stop("等待已结束", "未检测到魔兽争霸 III 游戏窗口。需要时请重新运行补丁。");
            return;
        }
        int pid = ForegroundGame();
        if (pid == 0 || pid != candidate)
        {
            candidate = pid;
            return;
        }
        timer.Stop();
        try
        {
            if (!RepairForeground(pid))
            {
                Stop("未检测到已知限制", "游戏的访问规则与已知问题不匹配，或本次游戏已修复。");
                return;
            }
            Result = 0;
            Stop("修复已生效", "请重新打开聊天框并切到微软拼音。本窗口即将自动关闭。");
            timer.Interval = 4000;
            timer.Start();
        }
        catch (Win32Exception error)
        {
            Stop("系统未允许本次修复", "Windows 错误 " + error.NativeErrorCode + "。已停止处理。");
        }
        catch (InvalidOperationException error) { Stop("修复已停止", error.Message); }
        catch (ArgumentException) { Stop("无法确认游戏进程", "请在游戏窗口打开后重新运行补丁。"); }
    }
}
