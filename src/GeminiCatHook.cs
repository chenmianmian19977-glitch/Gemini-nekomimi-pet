using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

class GeminiCatHook
{
    static string ExtractJsonString(string json, string key)
    {
        if (string.IsNullOrEmpty(json)) return "";
        string needle = "\"" + key + "\"";
        int idx = json.IndexOf(needle, StringComparison.Ordinal);
        if (idx < 0) return "";
        idx = json.IndexOf(':', idx + needle.Length);
        if (idx < 0) return "";
        idx++;
        while (idx < json.Length && (json[idx] == ' ' || json[idx] == '\t' || json[idx] == '\r' || json[idx] == '\n')) idx++;
        if (idx >= json.Length || json[idx] != '"') return "";
        idx++;
        int end = idx;
        while (end < json.Length)
        {
            if (json[end] == '\\') { end += 2; continue; }
            if (json[end] == '"') break;
            end++;
        }
        if (end <= idx || end > json.Length) return "";
        return json.Substring(idx, end - idx);
    }

    static void SendState(string state, int port)
    {
        try
        {
            using (UdpClient udp = new UdpClient())
            {
                byte[] data = Encoding.ASCII.GetBytes(state);
                udp.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, port));
            }
        }
        catch { }
    }

    static int Main(string[] args)
    {
        string ev = "";
        string stopReason = "";
        int port = 47829;

        try
        {
            if (args.Length >= 1 && args[0].StartsWith("--state="))
            {
                string direct = args[0].Substring("--state=".Length).Trim();
                if (direct.Length > 0 && direct.Length <= 24) SendState(direct, port);
                return 0;
            }

            // Read stdin safely (only read hookEventName & terminationReason; never store/forward user text!)
            char[] buf = new char[16384];
            int total = 0;
            StringBuilder sb = new StringBuilder();
            while (total < 65536)
            {
                int n = Console.In.Read(buf, 0, buf.Length);
                if (n <= 0) break;
                sb.Append(buf, 0, n);
                total += n;
            }
            string input = sb.ToString();
            ev = ExtractJsonString(input, "hookEventName");
            if (ev == "Stop")
            {
                stopReason = ExtractJsonString(input, "terminationReason");
            }

            string state = "";
            switch (ev)
            {
                case "SessionStart":   state = "session_start"; break;
                case "PreInvocation":  state = "thinking"; break;
                case "PostToolUse":    state = "working"; break;
                case "PostInvocation": state = "thinking"; break;
                case "Stop":
                    state = (stopReason == "ERROR") ? "error" : "done";
                    break;
            }

            if (state.Length > 0) SendState(state, port);
        }
        catch { }

        // Always fail-open, strictly compliant JSON stdout per hooks.md contract
        if (ev == "Stop")
        {
            Console.Out.Write("{\"decision\":\"stop\"}");
        }
        else
        {
            Console.Out.Write("{}");
        }
        return 0;
    }
}
