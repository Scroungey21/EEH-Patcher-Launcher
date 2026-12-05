using System;
using System.IO;
using EEHOffline;

class DbTest
{
    static int _fail;
    static void Check(bool cond, string msg)
    {
        Console.WriteLine((cond ? "  ok  " : "FAIL  ") + msg);
        if (!cond) _fail++;
    }

    static int Main()
    {
        string path = Path.Combine(Path.GetTempPath(), "eeh_dbtest_" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            // 1) fresh open creates nothing on disk yet
            var db = Db.Open(path);
            Check(!db.Existed, "fresh Open: Existed == false");
            db.EnsureSchema();
            Check(db.Meta.ContainsKey("uid_next"), "EnsureSchema seeds uid_next");

            // 2) populate every table
            db.Account = new AccountRow
            {
                PartyName = "Heroes\u00e9", LeaderHero = 2,
                Gold = 2200, Crystal = 0, Teeth = 7,
                HealthPotions = 5, ManaPotions = 3,
                FinishedLevel = 12, LocalQuestStatus = 4,
                ClientData = new byte[] { 1, 2, 3, 0, 255 },
                StorageVersion = 84
            };
            db.Heroes.Add(new HeroRow { Id = 0, Type = 0, Exp = 1500, Skill0 = 1, Skill1 = 0, Skill2 = 2, PartyIds = "1,2" });
            db.Heroes.Add(new HeroRow { Id = 3, Type = 3, Exp = 0, Skill0 = 0, Skill1 = 0, Skill2 = 0, PartyIds = null });
            long u1 = db.NextUid();
            long u2 = db.NextUid();
            db.Items.Add(new ItemRow { Uid = u1, HeroId = 0, BaseId = 37, LevelCount = 1, Equipped = 1, Slot = 5 });
            db.Items.Add(new ItemRow { Uid = u2, HeroId = null, BaseId = 22, LevelCount = 5, Equipped = 0, Slot = 0 });
            db.Quests.Add(new QuestRow { Id = 100, Type = 1, Status = 2, Data = "{stage:3}" });
            db.Progress["home_tutorial_done"] = "true";
            db.StorageKv[352L] = new byte[] { 48, 0, 0, 0 };
            Check(u1 == 1 && u2 == 2, "NextUid monotonic (1,2)");

            db.Save();
            Check(File.Exists(path), "Save materializes the file");
            Check(!File.Exists(path + ".tmp"), "temp file removed after atomic replace");

            // 3) reopen and verify every field round-trips
            var db2 = Db.Open(path);
            Check(db2.Existed, "reopen: Existed == true");
            Check(db2.Account != null && db2.Account.PartyName == "Heroes\u00e9", "account party_name (unicode) round-trips");
            Check(db2.Account.Gold == 2200 && db2.Account.Teeth == 7 && db2.Account.FinishedLevel == 12, "account ints round-trip");
            Check(db2.Account.ClientData != null && db2.Account.ClientData.Length == 5 && db2.Account.ClientData[4] == 255, "client_data blob round-trips");
            Check(db2.Heroes.Count == 2 && db2.Heroes[0].Exp == 1500 && db2.Heroes[0].PartyIds == "1,2", "hero[0] round-trips");
            Check(db2.Heroes[1].PartyIds == null, "null string round-trips as null");
            Check(db2.Items.Count == 2, "items count");
            Check(db2.Items[0].HeroId == 0 && db2.Items[0].BaseId == 37 && db2.Items[0].Equipped == 1, "item[0] (hero-owned) round-trips");
            Check(db2.Items[1].HeroId == null && db2.Items[1].BaseId == 22, "item[1] (shared, null hero) round-trips");
            Check(db2.Quests.Count == 1 && db2.Quests[0].Data == "{stage:3}", "quest round-trips");
            Check(db2.Progress.ContainsKey("home_tutorial_done"), "progress kv round-trips");
            Check(db2.StorageKv.ContainsKey(352L) && db2.StorageKv[352L].Length == 4, "storage_kv round-trips");

            // 4) uid allocator persisted -> continues, no reuse
            Check(db2.NextUid() == 3, "uid allocator persisted across reopen (-> 3)");

            // 5) corruption guard
            File.WriteAllBytes(path, new byte[] { 9, 9, 9, 9, 1, 0, 0, 0 });
            bool threw = false;
            try { Db.Open(path); } catch (IOException) { threw = true; }
            Check(threw, "bad magic rejected with IOException");
        }
        finally
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
            try { if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp"); } catch { }
        }

        Console.WriteLine(_fail == 0 ? "\nALL PASS" : ("\n" + _fail + " FAILED"));
        return _fail == 0 ? 0 : 1;
    }
}
