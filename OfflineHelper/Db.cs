using System;
using System.Collections.Generic;
using System.IO;

namespace EEHOffline
{
    // File-backed local store for the offline server. SQLite is not available in this game's
    // runtime (no Mono.Data.Sqlite / native sqlite3 / System.Data in the Unity 4.6.3 Mono 2.0
    // x86 player), so persistence is one self-describing binary file in persistentDataPath.
    //
    // The API is deliberately "table-shaped" (mirrors the schema in
    // ElementsEpicHeroes_LocalServer_Design.md) so per-op handlers read/write typed rows and
    // the backing engine could later be swapped for real SQLite with no handler changes.
    // Depends only on System.IO + collections -> unit-testable outside Unity.
    public sealed class Db
    {
        // "EEH1" little-endian magic + format version guard.
        private const uint Magic = 0x31484545;
        private const int FormatVersion = 1;

        private string _path;

        public AccountRow Account;                                   // singleton (null until created)
        public readonly List<HeroRow> Heroes = new List<HeroRow>();
        public readonly List<ItemRow> Items = new List<ItemRow>();
        public readonly List<QuestRow> Quests = new List<QuestRow>();
        public readonly Dictionary<string, string> Progress = new Dictionary<string, string>();
        public readonly Dictionary<string, string> Meta = new Dictionary<string, string>();
        public readonly Dictionary<long, byte[]> StorageKv = new Dictionary<long, byte[]>();

        public string Path { get { return _path; } }
        public bool Existed { get; private set; }

        public static Db Open(string path)
        {
            var db = new Db();
            db._path = path;
            db.Existed = File.Exists(path);
            if (db.Existed) db.Load();
            return db;
        }

        // Guarantee the invariants the handlers assume (uid allocator present, etc.).
        public void EnsureSchema()
        {
            if (!Meta.ContainsKey("uid_next")) Meta["uid_next"] = "1";
            if (!Meta.ContainsKey("format_version")) Meta["format_version"] = FormatVersion.ToString();
        }

        // Monotonic InvGameItem.uid allocator, persisted in Meta.
        public long NextUid()
        {
            long v;
            string s;
            if (!Meta.TryGetValue("uid_next", out s) || !long.TryParse(s, out v)) v = 1;
            Meta["uid_next"] = (v + 1).ToString();
            return v;
        }

        public void Save()
        {
            // Write to a temp file then atomically replace, so a crash mid-write can't corrupt
            // the live save.
            string tmp = _path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var w = new BinaryWriter(fs))
            {
                w.Write(Magic);
                w.Write(FormatVersion);

                w.Write(Account != null);
                if (Account != null)
                {
                    WriteStr(w, Account.PartyName);
                    w.Write(Account.LeaderHero);
                    w.Write(Account.Gold); w.Write(Account.Crystal); w.Write(Account.Teeth);
                    w.Write(Account.HealthPotions); w.Write(Account.ManaPotions);
                    w.Write(Account.FinishedLevel); w.Write(Account.LocalQuestStatus);
                    WriteBytes(w, Account.ClientData);
                    w.Write(Account.StorageVersion);
                }

                w.Write(Heroes.Count);
                foreach (var h in Heroes)
                {
                    w.Write(h.Id); w.Write(h.Type); w.Write(h.Exp);
                    w.Write(h.Skill0); w.Write(h.Skill1); w.Write(h.Skill2);
                    WriteStr(w, h.PartyIds);
                }

                w.Write(Items.Count);
                foreach (var it in Items)
                {
                    w.Write(it.Uid);
                    w.Write(it.HeroId.HasValue);
                    w.Write(it.HeroId.HasValue ? it.HeroId.Value : 0);
                    w.Write(it.BaseId); w.Write(it.LevelCount); w.Write(it.Equipped); w.Write(it.Slot);
                }

                w.Write(Quests.Count);
                foreach (var q in Quests)
                {
                    w.Write(q.Id); w.Write(q.Type); w.Write(q.Status); WriteStr(w, q.Data);
                }

                WriteStrDict(w, Progress);
                WriteStrDict(w, Meta);

                w.Write(StorageKv.Count);
                foreach (var kv in StorageKv)
                {
                    w.Write(kv.Key);
                    WriteBytes(w, kv.Value);
                }
            }

#if EEH_ANDROID
            if (Rename(tmp, _path) != 0)
                throw new IOException("eeh_local: could not replace the database");
#else
            if (File.Exists(_path)) File.Delete(_path);
            File.Move(tmp, _path);
#endif
            Existed = true;
        }

#if EEH_ANDROID
        // Same-directory rename replaces the previous complete save as one filesystem operation.
        [System.Runtime.InteropServices.DllImport("libc.so", EntryPoint = "rename")]
        private static extern int Rename(string source, string destination);
#endif

        private void Load()
        {
            using (var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var r = new BinaryReader(fs))
            {
                uint magic = r.ReadUInt32();
                if (magic != Magic) throw new IOException("eeh_local: bad magic 0x" + magic.ToString("x"));
                int ver = r.ReadInt32();
                if (ver != FormatVersion) throw new IOException("eeh_local: unsupported format version " + ver);

                if (r.ReadBoolean())
                {
                    Account = new AccountRow();
                    Account.PartyName = ReadStr(r);
                    Account.LeaderHero = r.ReadInt32();
                    Account.Gold = r.ReadInt32(); Account.Crystal = r.ReadInt32(); Account.Teeth = r.ReadInt32();
                    Account.HealthPotions = r.ReadInt32(); Account.ManaPotions = r.ReadInt32();
                    Account.FinishedLevel = r.ReadInt32(); Account.LocalQuestStatus = r.ReadInt32();
                    Account.ClientData = ReadBytes(r, fs);
                    Account.StorageVersion = r.ReadInt32();
                }

                int nh = r.ReadInt32();
                for (int i = 0; i < nh; i++)
                {
                    var h = new HeroRow();
                    h.Id = r.ReadInt32(); h.Type = r.ReadInt32(); h.Exp = r.ReadInt32();
                    h.Skill0 = r.ReadInt32(); h.Skill1 = r.ReadInt32(); h.Skill2 = r.ReadInt32();
                    h.PartyIds = ReadStr(r);
                    Heroes.Add(h);
                }

                int ni = r.ReadInt32();
                for (int i = 0; i < ni; i++)
                {
                    var it = new ItemRow();
                    it.Uid = r.ReadInt64();
                    bool hasHero = r.ReadBoolean();
                    int hid = r.ReadInt32();
                    it.HeroId = hasHero ? (int?)hid : null;
                    it.BaseId = r.ReadInt32(); it.LevelCount = r.ReadInt32(); it.Equipped = r.ReadInt32(); it.Slot = r.ReadInt32();
                    Items.Add(it);
                }

                int nq = r.ReadInt32();
                for (int i = 0; i < nq; i++)
                {
                    var q = new QuestRow();
                    q.Id = r.ReadInt32(); q.Type = r.ReadInt32(); q.Status = r.ReadInt32(); q.Data = ReadStr(r);
                    Quests.Add(q);
                }

                ReadStrDict(r, Progress);
                ReadStrDict(r, Meta);

                int ns = r.ReadInt32();
                for (int i = 0; i < ns; i++)
                {
                    long key = r.ReadInt64();
                    byte[] val = ReadBytes(r, fs);
                    StorageKv[key] = val;
                }
            }
        }

        // ---- primitive (de)serializers ----
        private static void WriteStr(BinaryWriter w, string s)
        {
            w.Write(s != null);
            if (s != null) w.Write(s);
        }
        private static string ReadStr(BinaryReader r)
        {
            return r.ReadBoolean() ? r.ReadString() : null;
        }
        private static void WriteBytes(BinaryWriter w, byte[] b)
        {
            w.Write(b != null ? b.Length : -1);
            if (b != null) w.Write(b);
        }
        private static byte[] ReadBytes(BinaryReader r, Stream stream)
        {
            int len = r.ReadInt32();
            if (len < 0) return null;
#if EEH_ANDROID
            if (len > stream.Length - stream.Position)
                throw new EndOfStreamException("eeh_local: truncated blob");
            var bytes = new byte[len];
            int offset = 0;
            while (offset < len)
            {
                int count = stream.Read(bytes, offset, len - offset);
                if (count == 0) throw new EndOfStreamException("eeh_local: truncated blob");
                offset += count;
            }
            return bytes;
#else
            return r.ReadBytes(len);
#endif
        }
        private static void WriteStrDict(BinaryWriter w, Dictionary<string, string> d)
        {
            w.Write(d.Count);
            foreach (var kv in d) { WriteStr(w, kv.Key); WriteStr(w, kv.Value); }
        }
        private static void ReadStrDict(BinaryReader r, Dictionary<string, string> d)
        {
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++) { string k = ReadStr(r); string v = ReadStr(r); d[k] = v; }
        }
    }

    public sealed class AccountRow
    {
        public string PartyName;
        public int LeaderHero;
        public int Gold, Crystal, Teeth;
        public int HealthPotions, ManaPotions;
        public int FinishedLevel, LocalQuestStatus;
        public byte[] ClientData;                 // opaque LocalData blob (GetClientData/UpdateClientData)
        public int StorageVersion;
    }

    public sealed class HeroRow
    {
        public int Id, Type, Exp;
        public int Skill0, Skill1, Skill2;
        public string PartyIds;                   // csv of buddy ids
    }

    public sealed class ItemRow
    {
        public long Uid;
        public int? HeroId;                       // null => shared CommonItems bag
        public int BaseId, LevelCount, Equipped, Slot;
    }

    public sealed class QuestRow
    {
        public int Id, Type, Status;
        public string Data;
    }
}
