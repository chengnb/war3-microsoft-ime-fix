using System;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

internal static class War3ImeTests
{
    private const string Original = "D:(D;;0x1fffff;;;WD)";
    private static readonly SecurityIdentifier Session = new SecurityIdentifier("S-1-5-5-123-456");
    private static int count;

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + name);
        count++;
    }

    private static void Unchanged(string sddl, SecurityIdentifier sid, string name)
    {
        var descriptor = new RawSecurityDescriptor(sddl);
        string old = descriptor.GetSddlForm(AccessControlSections.All);
        Check(!War3Ime.Adjust(descriptor, sid) &&
              descriptor.GetSddlForm(AccessControlSections.All) == old, name);
    }

    private const string TestVariable = "WAR3IME_TEST_TAIL";
    private const string TestWorkingDirectory = "WAR3IME_TEST_WORKING_DIRECTORY";

    // Stand in for the real game. Compare the actual child command line with
    // the parent's input independently of the launcher's parsing code.
    private static int Child(string expected)
    {
        string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
        string workingDirectory = Environment.CurrentDirectory.TrimEnd(Path.DirectorySeparatorChar);
        if (!String.Equals(workingDirectory, Environment.GetEnvironmentVariable(TestWorkingDirectory),
                           StringComparison.OrdinalIgnoreCase)) return 40;
        string commandLine = "\"" + self + "\"" + (expected == "" ? "" : " " + expected);
        if (Environment.CommandLine != commandLine) return 41;
        Thread.Sleep(200);
        return 37;
    }

    private static void RunEntry(string entry, string raw, string name)
    {
        var info = new ProcessStartInfo(entry, raw) {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath()
        };
        info.EnvironmentVariables[TestVariable] = "!" + raw;
        info.EnvironmentVariables[TestWorkingDirectory] = Path.GetFullPath(info.WorkingDirectory)
            .TrimEnd(Path.DirectorySeparatorChar);
        using (Process p = Process.Start(info))
        {
            if (!p.WaitForExit(10000)) throw new Exception("Timeout: " + name);
            Check(p.ExitCode == 37, name + " (exit " + p.ExitCode + ")");
        }
    }

    private static void CheckPlatform(string binary)
    {
        string folder = Path.Combine(Path.GetTempPath(), "War3 中文 " + Guid.NewGuid().ToString("N"));
        string game = Path.Combine(folder, "War3.exe");
        string original = Path.Combine(folder, "War3Original.exe");
        Directory.CreateDirectory(folder);
        try
        {
            File.Copy(binary, game);
            bool missing = false;
            try { War3Ime.GameStartInfo(game, ""); }
            catch (FileNotFoundException) { missing = true; }
            Check(missing, "missing original");

            File.Copy(binary, original);
            bool recursive = false;
            try { War3Ime.GameStartInfo(game, ""); }
            catch (InvalidOperationException) { recursive = true; }
            Check(recursive, "reject launcher copied as the original");
            File.Delete(original);

            File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location, original);
            RunEntry(game, "", "empty command line is forwarded");
            RunEntry(game, "--fullscreen", "literal fullscreen switch, wait and return game exit code");
            RunEntry(game, "-fullscreen   -adaptive  -window", "platform flags and spacing");
            RunEntry(game, "-loadfile \"Maps\\中文 地图.w3x\" \"\" \"x\\\"y\" \"end\\\\\"",
                     "quoted path, empty argument, escapes and trailing backslashes");
            RunEntry(game, "  -flag\t\"中文\" & | < > %TEMP% ^  ", "no shell expansion or trimming");
        }
        finally
        {
            File.Delete(game);
            File.Delete(original);
            Directory.Delete(folder);
        }
    }

    public static int Main(string[] args)
    {
        try { return RunTests(args); }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.GetType().Name + " " + e.Message);
            return 1;
        }
    }

    private static int RunTests(string[] args)
    {
        string probe = Environment.GetEnvironmentVariable(TestVariable);
        if (!String.IsNullOrEmpty(probe) && probe.StartsWith("!", StringComparison.Ordinal))
            return Child(probe.Substring(1));
        Check(War3Ime.ArgumentTail("\"War 3\".exe\t-a  b") == "-a  b", "partially quoted executable");
        CheckPlatform(args[0]);
        var descriptor = new RawSecurityDescriptor(Original);
        Check(War3Ime.Adjust(descriptor, Session), "known game ACL");
        var binary = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(binary, 0);
        var result = new RawSecurityDescriptor(binary, 0);
        var acl = result.DiscretionaryAcl;
        Check(acl.Count == 2, "only two entries after serialization");
        var deny = (CommonAce)acl[0];
        Check(deny.AceType == AceType.AccessDenied && deny.AccessMask == 0x1fefff &&
              deny.SecurityIdentifier.IsWellKnown(WellKnownSidType.WorldSid), "all other rights remain denied");
        var allow = (CommonAce)acl[1];
        Check(allow.AceType == AceType.AccessAllowed && allow.AccessMask == 0x1000 &&
              allow.AceFlags == AceFlags.None && allow.SecurityIdentifier == Session, "limited query for this logon only");
        Unchanged(result.GetSddlForm(AccessControlSections.All), Session, "idempotent");
        Unchanged("D:", Session, "empty ACL");
        Unchanged("O:SY", Session, "no ACL");
        Unchanged("D:(D;;0x1fffff;;;SY)", Session, "different target");
        Unchanged("D:(A;;0x1fffff;;;WD)", Session, "allow entry");
        Unchanged("D:(D;;0x1fefff;;;WD)", Session, "different rights");
        Unchanged("D:(D;ID;0x1fffff;;;WD)", Session, "inherited entry");
        Unchanged(Original + "(A;;0x1000;;;SY)", Session, "additional entry");
        Unchanged(Original, null, "missing session");
        Unchanged(Original, new SecurityIdentifier(WellKnownSidType.WorldSid, null), "reject broad SID");
        Console.WriteLine("Passed {0} tests.", count);
        return 0;
    }
}
