#if NETCOREAPP
#nullable disable
#endif
using System.Text;

namespace EEHOffline
{
    // ===========================================================================
    // JsonText: the one JSON string writer of the helper (Flags.Describe, the TestDriver snapshot
    // and its step records), so the lines they build stay valid JSON.
    //
    // PURE: System only, no UnityEngine, no IO, no static state, C# 7.3.
    // ===========================================================================
    public static class JsonText
    {
        // JSON string literal for s (quotes included): " and \ escaped, control characters as
        // \u00XX; null gives the literal null.
        public static string Quote(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
