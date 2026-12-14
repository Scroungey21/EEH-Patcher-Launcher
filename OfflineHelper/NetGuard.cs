using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace EEHOffline
{
    // Offline adaptation (ISS-014): every `new WWW(...)` in Assembly-CSharp is rewritten by the
    // patcher (Patch_WWW_OfflineGuard) into a call to the matching Open(...) overload here.
    //
    // http/https requests are never sent: the publisher's backend and CDN are gone (the CDN
    // files return 404). Instead the caller gets a WWW for a local file that does not exist, so
    // www.error is set at once - the same failure path the game already handles when a server
    // is unreachable. Any other scheme (file://, jar:) passes through unchanged.
    // Each blocked URL is logged once with its caller, so the evidence of what tried to go
    // online stays in output_log.
    public static class NetGuard
    {
        private static readonly HashSet<string> _logged = new HashSet<string>();
        private static string _deadUrl;

        private static string DeadUrl()
        {
            if (_deadUrl == null)
            {
#if EEH_ANDROID
                string p = Path.Combine(Application.persistentDataPath, "eeh_offline_no_such_file");
                _deadUrl = "file://" + p;
#else
                string p = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "eeh_offline_no_such_file");
                _deadUrl = "file:///" + p.Replace('\\', '/');
#endif
            }
            return _deadUrl;
        }

        private static string Route(string url)
        {
            if (url == null) return null;
            string u = url.TrimStart();
            bool remote = u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                          u.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            if (!remote) return url;
            try
            {
                if (_logged.Add(url))
                {
                    var caller = new System.Diagnostics.StackTrace(2, false).GetFrame(0);
                    var m = caller == null ? null : caller.GetMethod();
                    string who = m == null ? "?" : (m.DeclaringType == null ? "" : m.DeclaringType.FullName + ".") + m.Name;
                    Debug.Log("[NetGuard] blocked " + url + " (caller " + who + ")");
                }
            }
            catch { }
            return DeadUrl();
        }

        public static WWW Open(string url) { return new WWW(Route(url)); }
        public static WWW Open(string url, WWWForm form) { return new WWW(Route(url), form); }
#if !EEH_ANDROID
        public static WWW Open(string url, byte[] postData) { return new WWW(Route(url), postData); }
        public static WWW Open(string url, byte[] postData, Hashtable headers) { return new WWW(Route(url), postData, headers); }
#endif
    }
}
