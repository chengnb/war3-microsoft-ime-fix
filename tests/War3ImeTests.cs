using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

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

    private static void CheckGameDirectory()
    {
        string original = Environment.CurrentDirectory;
        string root = Path.Combine(Path.GetTempPath(), "War3Ime-" + Guid.NewGuid().ToString("N"));
        string folder = Path.Combine(root, "魔兽争霸 III");
        string launcher = Path.Combine(folder, "War3IME.exe");
        string game = Path.Combine(folder, "War3.exe");
        string library = Path.Combine(folder, "Game.dll");
        string other = Path.Combine(root, "War3.exe");
        Directory.CreateDirectory(folder);
        try
        {
            // Only inspect start parameters. The dummy files are never executed.
            File.WriteAllText(other, "unrelated game");
            Environment.CurrentDirectory = root;
            bool missing = false;
            try { War3Ime.GameStartInfo(launcher, false); }
            catch (FileNotFoundException) { missing = true; }
            Check(missing, "no fallback to working directory or installed game");

            File.WriteAllText(game, "first build");
            var info = War3Ime.GameStartInfo(launcher, false);
            Check(info.FileName == game, "sibling War3.exe without a separate Game.dll");
            Check(info.WorkingDirectory == folder, "working directory follows the launcher");
            Check(info.Arguments == "-window" && !info.UseShellExecute, "direct windowed launch");

            File.WriteAllText(game, "another build");
            File.WriteAllText(library, "another library");
            var alternate = War3Ime.GameStartInfo(Path.Combine(folder, "War3微软拼音.exe"), true);
            Check(alternate.FileName == game && alternate.Arguments == "", "different build and fullscreen mode");

            bool rejected = false;
            try { War3Ime.GameStartInfo(Path.Combine(folder, "war3.EXE"), false); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "launcher renamed to War3.exe cannot start itself");
        }
        finally
        {
            Environment.CurrentDirectory = original;
            File.Delete(other);
            File.Delete(game);
            File.Delete(library);
            Directory.Delete(folder);
            Directory.Delete(root);
        }
    }

    public static void Main()
    {
        CheckGameDirectory();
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
    }
}
