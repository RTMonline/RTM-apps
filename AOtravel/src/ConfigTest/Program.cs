using System;
using System.IO;
using TravelPlugin;

class Program
{
    static int Main()
    {
        string path = Path.Combine(Path.GetTempPath(), "travel-config-test", "123", "Config.json");
        if (File.Exists(path)) File.Delete(path);

        // 1. New file, change, save, reload.
        var a = Config.Load(path, 123, 5, out bool created1);
        bool acceptDefault = a.CharSettings[123].AcceptTeamInvites;
        a.CharSettings[123].Slots[4].Kind = SlotKind.Item;
        a.CharSettings[123].Slots[4].Name = "Portable Gate";
        a.CharSettings[123].JoinIn = false;
        a.CharSettings[123].AcceptTeamInvites = false;
        a.Save(out string err);
        var b = Config.Load(path, 123, 5, out bool created2);
        var s = b.CharSettings[123];
        bool roundTrip = created1 && !created2 && s.Slots[4].Name == "Portable Gate" && s.Slots[4].Kind == SlotKind.Item
            && !s.JoinIn && !s.AcceptTeamInvites && s.Slots.Count == 5;
        Console.WriteLine(File.ReadAllText(path));

        // 2. A 2.5 settings file (no AcceptTeamInvites) loads with team invites accepted.
        File.WriteAllText(path, "{\"CharSettings\":{\"123\":{\"JoinIn\":true,\"Slots\":[{\"Kind\":\"Camp\",\"Name\":null}]}}}");
        var c = Config.Load(path, 123, 5, out bool created3);
        var old = c.CharSettings[123];
        bool oldFile = !created3 && old.AcceptTeamInvites && old.Slots.Count == 5 && old.Slots[0].Kind == SlotKind.Camp;

        Console.WriteLine("Default folder: " + Config.PathFor(123));
        Console.WriteLine($"round trip: {roundTrip}, accept invites default on: {acceptDefault}, 2.5 file upgrade: {oldFile}");
        bool ok = roundTrip && acceptDefault && oldFile;
        Console.WriteLine(ok ? "PASS" : "FAIL " + err);
        return ok ? 0 : 1;
    }
}
