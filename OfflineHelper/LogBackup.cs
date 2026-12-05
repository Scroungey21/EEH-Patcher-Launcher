using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace EEHOffline
{
    // Rolling per-session log backup.
    //
    // Unity truncates epic_Data/output_log.txt at NATIVE startup, before any managed code
    // runs -- so an in-process hook can never read the *previous* session's log at boot; it
    // would only ever see the already-empty current file. Instead, each session preserves
    // ITSELF: at startup we pick a backup path keyed to the launch time (unique per launch),
    // then mirror the live log into it immediately, periodically, and once more at quit.
    // Every session therefore lands its own file in log_backups/, so the prior session's log
    // always survives the next launch's truncation. Nothing is ever overwritten.
    //
    // Created once via Ensure() from LocalServer.Install(). All Unity/IO work is guarded so a
    // failure here can never affect the game.
    public class LogBackup : MonoBehaviour
    {
        private const float FirstDelay = 5f;    // first mirror shortly after boot
        private const float Interval = 15f;     // then refresh periodically (crash resilience)

        private string _src;
        private string _dst;
        private static bool _created;

        public static void Ensure()
        {
            if (_created) return;
            _created = true;
            try
            {
                var go = new GameObject("EEHLogBackup");
                DontDestroyOnLoad(go);
                go.AddComponent<LogBackup>();
            }
            catch (Exception ex) { SafeLog("Ensure error: " + ex); }
        }

        private void Start()
        {
            try
            {
                string data = Application.dataPath;                 // .../epic_Data
                string root = Path.GetDirectoryName(data) ?? data;  // game root (parent of epic_Data)
                _src = Path.Combine(data, "output_log.txt");

                // Write into the existing root-level log_backups/ (holds the user's prior history).
                string dir = Path.Combine(root, "log_backups");
                Directory.CreateDirectory(dir);

                // Unique per launch (matches the existing output_log_YYYYMMDD_HHMMSS scheme).
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                _dst = Path.Combine(dir, "output_log_" + stamp + ".txt");
                // Guard against two launches inside the same second (never clobber history).
                int n = 1;
                while (File.Exists(_dst))
                    _dst = Path.Combine(dir, "output_log_" + stamp + "_" + (n++) + ".txt");

                Copy();                          // capture boot immediately
                StartCoroutine(Mirror());        // then refresh on REALTIME (see below)
                SafeLog("session log -> " + _dst);

                // Diagnostic (never runs in normal play): if <root>/exp_selftest.flag exists,
                // JIT + execute the patched AccountState.AddExp once heroes are restored, to
                // prove the exp fix end-to-end in the real Mono runtime.
                if (File.Exists(Path.Combine(root, "exp_selftest.flag")))
                    StartCoroutine(ExpSelfTestLoop());

                // Compensatory exp grant (never runs in normal play): if <root>/exp_grant.flag
                // exists, restore lost progression once heroes are restored, then self-consume.
                if (File.Exists(Path.Combine(root, "exp_grant.flag")))
                    StartCoroutine(ExpGrantLoop());
            }
            catch (Exception ex) { SafeLog("Start error: " + ex); }
        }

        // Drive the periodic mirror off Time.realtimeSinceStartup, NOT InvokeRepeating/coroutine
        // WaitForSeconds -- those use SCALED time, which the game zeroes during pause, cutscenes,
        // and ad overlays (TimeScaleManager.Pause etc.). A hang/crash is most likely in exactly
        // those states, so scaled timing would freeze the mirror when it matters most. Unity 4.6
        // has no WaitForSecondsRealtime, so poll realtime each frame.
        private IEnumerator Mirror()
        {
            float next = Time.realtimeSinceStartup + FirstDelay;
            while (true)
            {
                if (Time.realtimeSinceStartup >= next)
                {
                    Copy();
                    next = Time.realtimeSinceStartup + Interval;
                }
                yield return null;
            }
        }

        // Retry the exp self-test on realtime until heroes are restored (ExpSelfTest returns
        // false until AccountState.CurrentHero exists) or a 30s budget elapses.
        private IEnumerator ExpSelfTestLoop()
        {
            float deadline = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ran = false;
                try { ran = SaveManager.ExpSelfTest(); }
                catch (Exception ex) { SafeLog("selftest error: " + ex); ran = true; }
                if (ran) yield break;
                float w = Time.realtimeSinceStartup + 1.5f;
                while (Time.realtimeSinceStartup < w) yield return null;
            }
            SafeLog("exp self-test: heroes not ready within 30s");
        }

        // Retry the compensatory exp grant on realtime until heroes are restored; ExpGrant then
        // applies once, persists, and self-consumes its flag. 60s budget (RestoreHeroExp runs in
        // BaseGameManager.Awake, which can be several scene loads into boot).
        private IEnumerator ExpGrantLoop()
        {
            float deadline = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool done = false;
                try { done = SaveManager.ExpGrant(); }
                catch (Exception ex) { SafeLog("expgrant error: " + ex); done = true; }
                if (done) yield break;
                float w = Time.realtimeSinceStartup + 1.5f;
                while (Time.realtimeSinceStartup < w) yield return null;
            }
            SafeLog("exp grant: heroes not ready within 60s");
        }

        // Mirror the live log into this session's backup. Unity holds output_log.txt open for
        // writing, so open it shared (FileShare.ReadWrite) and copy bytes manually -- File.Copy
        // and Stream.CopyTo are avoided (CopyTo does not exist on .NET 3.5; File.Copy can request
        // a non-shared handle). Write to a temp file then atomically move into place, so a kill
        // mid-copy can never leave a truncated backup. Transient IO errors are swallowed; the
        // next tick retries.
        private void Copy()
        {
            try
            {
                if (string.IsNullOrEmpty(_src) || !File.Exists(_src)) return;
                string tmp = _dst + ".tmp";
                using (var s = new FileStream(_src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var d = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    var buf = new byte[64 * 1024];
                    int r;
                    while ((r = s.Read(buf, 0, buf.Length)) > 0)
                        d.Write(buf, 0, r);
                }
                if (File.Exists(_dst)) File.Delete(_dst);
                File.Move(tmp, _dst);
            }
            catch { /* file locked mid-write / transient -- retried on the next tick */ }
        }

        // OnApplicationQuit fires on a normal window close / Steam stop -> final complete copy.
        private void OnApplicationQuit() { Copy(); }

        private static void SafeLog(string msg)
        {
            try { Debug.Log("[LogBackup] " + msg); } catch { }
        }
    }
}
