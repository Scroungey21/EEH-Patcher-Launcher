using System;
using System.Collections.Generic;
using UnityEngine;

namespace EEHOffline
{
    // In-process local "server" that replaces the dead Photon backend.
    //
    // The whole game<->backend protocol funnels through a single static delegate,
    // Zadzen.Operations.CustomOperations.BaseOperation.RequestAction
    //   (Func<byte opCode, Dictionary<byte,object> reqParams, bool encrypted, bool>).
    // It is assigned once in CustomNetwork's static ctor to PhotonPeerListener.SendRequest
    // (permanently dead). We overwrite it with LocalServer.Dispatch and synthesize responses
    // locally via Handlers/Wire, so no sockets / Photon / protocol are needed.
    //
    // Contract: a handler exception, or an op with no handler, NEVER breaks the game -- it
    // just falls back to the original P0 behavior (log the call, route no response). Ops with
    // a real handler get a real, wire-correct response routed back through the game's own
    // Operations.TryGetOperation(...).OnOperationResponse(...) pipeline, so the caller's
    // existing OnResponse/OnFail/PostProcess code runs completely unmodified.
    public static class LocalServer
    {
        private static bool _installed;
        private static Type _baseOpType;
        private static Type _opCodeEnum;

        // File-backed store (see Db). Opened in Install(); reserved for state that has no
        // natural home in the game's own save (LocalData/registry) -- most handlers mutate
        // live AccountState/HeroData directly and persist via GameTypes.SaveAll(), matching
        // the pattern already proven by SaveManager.BuyOffline.
        public static Db Store;

        // Injected at the tail of CustomNetwork..cctor (right after RequestAction = Photon send),
        // so it runs exactly once and our overwrite always wins the ordering race.
        public static void Install()
        {
            if (_installed) return;
            _installed = true;
#if EEH_ANDROID
            try { Flags.Preload(Application.persistentDataPath); }
            catch (Exception ex) { Debug.Log("[EEHFlags] preload skipped: " + ex.Message); }
#else
            LogBackup.Ensure();   // rolling per-session log backup (independent of the choke-point swap)
            // Phase 5 runtime switches: hand Flags the game root (the parent of epic_Data, the same root
            // TestDriver and NetGuard use) and load eeh_flags.json now, so its one [EEHFlags] evidence
            // line is early in the log and no later first call needs Application.dataPath. Own try:
            // Install runs inside CustomNetwork..cctor, where an escaped exception is fatal.
            try { Flags.Preload(System.IO.Directory.GetParent(Application.dataPath).FullName); }
            catch (Exception ex) { Debug.Log("[EEHFlags] preload skipped: " + ex.Message); }
            TestDriver.EnsureIfRequested();   // automated QA only: inert unless eeh_test/scenario.txt exists
#endif
            try
            {
                OpenStore();

                _baseOpType = Reflect.FindType("Zadzen.Operations.CustomOperations.BaseOperation");
                if (_baseOpType == null)
                {
                    Debug.Log("[LocalServer] Install: Zadzen.Operations.BaseOperation not found -- cannot install");
                    return;
                }
                _opCodeEnum = Reflect.FindType("CustomOperationCode");

                var prop = Reflect.Prop(_baseOpType, "RequestAction");
                if (prop == null || !prop.CanWrite)
                {
                    Debug.Log("[LocalServer] Install: RequestAction property missing/readonly");
                    return;
                }

                var del = new Func<byte, Dictionary<byte, object>, bool, bool>(Dispatch);
#if EEH_ANDROID
                AndroidReplyQueue.Initialize();
#endif
                prop.SetValue(null, del, null);
                Debug.Log("[LocalServer] Install: RequestAction -> LocalServer.Dispatch (choke point captured)");
            }
            catch (Exception ex)
            {
                Debug.Log("[LocalServer] Install error: " + ex);
            }
        }

        // Open (or create) the file-backed store under Unity's persistentDataPath. Isolated in
        // its own try so a storage error never blocks the choke-point swap.
        private static void OpenStore()
        {
            try
            {
                string dir = Application.persistentDataPath;
                System.IO.Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, "eeh_local.db");
                Store = Db.Open(path);
                bool wasNew = (Store == null) ? true : (Store.Existed == false);
                Store.EnsureSchema();
                Store.Save();   // materialize the file on first run + persist schema meta
                Debug.Log("[LocalServer] store " + (wasNew ? "created" : "opened") + " at " + path
                    + " heroes=" + Store.Heroes.Count + " items=" + Store.Items.Count
                    + " account=" + (Store.Account != null));
            }
            catch (Exception ex)
            {
                Debug.Log("[LocalServer] OpenStore error: " + ex);
            }
        }

        // Every game->server request lands here.
        public static bool Dispatch(byte code, Dictionary<byte, object> reqParams, bool encrypted)
        {
            string name = OpName(code);
            int n = reqParams == null ? 0 : reqParams.Count;
            // Pre-handle line: printed BEFORE the handler runs, so if a handler hangs or a
            // later frame freezes, the last dispatch we entered is always visible in the log.
            Debug.Log("[LocalServer] >> dispatch op=" + code + " (" + name + ") params=" + n + " enc=" + encrypted + " req={" + Dump(reqParams) + "}");
            try
            {
                HandlerResult result = Handlers.Handle(code, name, reqParams);
                if (result != null)
                {
                    Debug.Log("[LocalServer] << op=" + code + " (" + name + ") -> handled rc=" + result.ReturnCode + " resp={" + Dump(result.Params) + "}");
#if EEH_ANDROID
                    AndroidReplyQueue.Deliver(code, result, name == "Equip" || name == "UnEquip");
#else
                    Wire.Respond(code, result.ReturnCode, result.Params ?? Wire.Empty());
#endif
                    return true;
                }
                Debug.Log("[LocalServer] << op=" + code + " (" + name + ") -> no handler (log-only)");
            }
            catch (Exception ex)
            {
                Debug.Log("[LocalServer] !! handler error for op=" + code + " (" + name + "): " + ex);
            }
            // No handler, or it declined/threw: behave exactly like original P0 -- log and
            // swallow. No response fires, matching the pre-LocalServer dead-Photon behavior, so
            // an unimplemented/broken op can never regress boot or crash play.
            return true;
        }

        // Compact key=type dump of a wire param dict for diagnostics (no huge values).
        private static string Dump(Dictionary<byte, object> d)
        {
            if (d == null || d.Count == 0) return "";
            var sb = new System.Text.StringBuilder();
            bool first = true;
            foreach (var kv in d)
            {
                if (!first) sb.Append(", ");
                first = false;
                sb.Append((int)kv.Key).Append('=');
                if (kv.Value == null) { sb.Append("null"); continue; }
                var s = kv.Value.ToString();
                if (s.Length > 40) s = s.Substring(0, 40) + "..";
                sb.Append(s).Append('(').Append(kv.Value.GetType().Name).Append(')');
            }
            return sb.ToString();
        }

        private static string OpName(byte code)
        {
            try
            {
                if (_opCodeEnum != null && Enum.IsDefined(_opCodeEnum, code))
                    return Enum.GetName(_opCodeEnum, code);
            }
            catch { }
            return "?";
        }

        // IL-injected at the entry of connection / scene / finish-level / alert methods by the
        // patcher (InjectTraceLogging). One frame-timestamped line per call lets a windowed
        // capture reconstruct the exact order of the "Connecting to server" show/hide and the
        // scene/room transitions around a mission -> lobby -> mission cycle, so a freeze or a
        // never-hidden loading alert is pinpointed to the last trace line before it.
        public static void Trace(string tag)
        {
            try { Debug.Log("[trace] " + tag + " | frame=" + Time.frameCount + " loadingAlertShown=" + IsLoadingAlertShownSafe()); }
            catch { Debug.Log("[trace] " + tag); }
        }

        // Like Trace, but also dumps the managed caller chain. Injected only into
        // AlertManager.ShowLoadingAlert so a capture reveals EXACTLY which game-code path raises
        // the stuck "Connecting to server" popup (the plain trace can't show the caller).
        public static void TraceStack(string tag)
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                int shown = 0;
                foreach (var ln in Environment.StackTrace.Split('\n'))
                {
                    var t = ln.Trim();
                    if (t.Length == 0) continue;
                    if (t.Contains("LocalServer.TraceStack") || t.Contains("System.Environment") || t.Contains("get_StackTrace")) continue;
                    sb.Append("\n      ").Append(t);
                    if (++shown >= 9) break;
                }
                Debug.Log("[trace-stack] " + tag + " | frame=" + Time.frameCount + " loadingAlertShown=" + IsLoadingAlertShownSafe() + sb);
            }
            catch (Exception e) { Debug.Log("[trace-stack] " + tag + " (" + e.Message + ")"); }
        }

        private static System.Reflection.MethodInfo _isLoadingAlertShown;
        private static bool _isLoadingAlertShownResolved;
        private static string IsLoadingAlertShownSafe()
        {
            if (!_isLoadingAlertShownResolved)
            {
                _isLoadingAlertShownResolved = true;
                try
                {
                    foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        var amT = a.GetType("AlertManager");
                        if (amT != null)
                        {
                            _isLoadingAlertShown = amT.GetMethod("IsLoadingAlertShown", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                            break;
                        }
                    }
                }
                catch { }
            }
            try { return _isLoadingAlertShown != null ? _isLoadingAlertShown.Invoke(null, null).ToString() : "?"; }
            catch { return "?"; }
        }
    }
}
