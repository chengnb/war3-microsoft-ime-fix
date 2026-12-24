using System;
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

    public static int Main()
    {
        try { return RunTests(); }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.GetType().Name + " " + e.Message);
            return 1;
        }
    }

    private static int RunTests()
    {
        Check(RunningGameWindow.MatchesGame("war3", 1, 1), "same-session War3");
        Check(!RunningGameWindow.MatchesGame("War3", 2, 1), "reject another session");
        Check(!RunningGameWindow.MatchesGame("War3Loader", 1, 1), "reject other processes");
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
