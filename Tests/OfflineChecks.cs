using System;
using System.IO;

namespace ArcaneRuntime.Tests
{
    /// <summary>Source-level checks runnable without the game (via OfflineRunner or manual).</summary>
    public static class OfflineChecks
    {
        public static int Run(string runtimeRoot)
        {
            int fail = 0;
            fail += Expect("DialogueBand", File.ReadAllText(Path.Combine(runtimeRoot, "ArcaneDrama.cs")).Contains("884212000"));
            fail += Expect("OptionBand", File.ReadAllText(Path.Combine(runtimeRoot, "ArcaneDrama.cs")).Contains("884212100"));
            fail += Expect("No ModLib 99989", !File.ReadAllText(Path.Combine(runtimeRoot, "ArcaneDrama.cs")).Contains("999890"));
            fail += Expect("Hold skips ModLib", File.ReadAllText(Path.Combine(runtimeRoot, "ArcaneBattleEndHold.cs")).Contains("HasModLib"));
            fail += Expect("Honor dungeon 11", File.ReadAllText(Path.Combine(runtimeRoot, "ArcaneBattle.cs")).Contains("HonorDungeonId = 11"));
            fail += Expect("ArcaneMusic PlayBed", File.ReadAllText(Path.Combine(runtimeRoot, "ArcaneMusic.cs")).Contains("PlayBed"));
            fail += Expect("ArcaneMusic Mods folder", File.ReadAllText(Path.Combine(runtimeRoot, "ArcaneMusic.cs")).Contains("ArcaneMusic"));
            fail += Expect("ArcaneMusic Dynasty content path",
                File.ReadAllText(Path.Combine(runtimeRoot, "ArcaneMusic.cs")).Contains("content\", \"music\"")
                || File.ReadAllText(Path.Combine(runtimeRoot, "ArcaneMusic.cs")).Contains("DynastyContentMusicRoot"));
            return fail;
        }

        static int Expect(string name, bool ok)
        {
            Console.WriteLine((ok ? "OK  " : "FAIL") + " " + name);
            return ok ? 0 : 1;
        }
    }
}
