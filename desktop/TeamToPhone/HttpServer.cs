using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;

namespace TeamToPhone
{
    /// <summary>Tiny HTTP/1.1 server on a raw TcpListener (no admin URL ACL needed).</summary>
    public class HttpServer
    {
        public const string AppVersion = "1.0.2";

        TeamsStore store;
        public readonly string Token;
        public int Port;
        TcpListener listener;
        Thread acceptThread;
        volatile bool running;
        string webHtml;
        public string StartError;

        public HttpServer(TeamsStore store, string token)
        {
            this.store = store;
            this.Token = token;
            webHtml = LoadWebUi();
        }

        static string LoadWebUi()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("index.html"))
                {
                    if (s == null) return "<h1>TeamToPhone</h1><p>index.html bulunamad\u0131.</p>";
                    using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                    {
                        return sr.ReadToEnd();
                    }
                }
            }
            catch (Exception ex)
            {
                return "<h1>TeamToPhone</h1><p>" + ex.Message + "</p>";
            }
        }

        public bool Running { get { return running; } }

        public bool Start(int preferredPort)
        {
            Stop();
            for (int p = preferredPort; p < preferredPort + 20; p++)
            {
                try
                {
                    TcpListener l = new TcpListener(IPAddress.Any, p);
                    l.Start();
                    listener = l;
                    Port = p;
                    break;
                }
                catch (Exception)
                {
                    listener = null;
                }
            }
            if (listener == null)
            {
                StartError = "Port " + preferredPort + "-" + (preferredPort + 19) + " aral\u0131\u011f\u0131 kullan\u0131lam\u0131yor";
                return false;
            }
            StartError = null;
            running = true;
            acceptThread = new Thread(AcceptLoop);
            acceptThread.IsBackground = true;
            acceptThread.Start();
            return true;
        }

        public void Stop()
        {
            running = false;
            try { if (listener != null) listener.Stop(); } catch { }
            listener = null;
        }

        void AcceptLoop()
        {
            while (running)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch (Exception)
                {
                    if (!running) break;
                    continue;
                }
                ThreadPool.QueueUserWorkItem(delegate(object o) { Handle((TcpClient)o); }, client);
            }
        }

        public static string JsonStr(string s)
        {
            if (s == null) return "null";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20 || c == '\u2028' || c == '\u2029')
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        static string NumStr(double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return "0";
            return ((long)Math.Round(d)).ToString(CultureInfo.InvariantCulture);
        }

        static Dictionary<string, string> ParseQuery(string q)
        {
            Dictionary<string, string> res = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(q)) return res;
            foreach (string part in q.Split('&'))
            {
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                string k, v;
                if (eq < 0) { k = part; v = ""; }
                else { k = part.Substring(0, eq); v = part.Substring(eq + 1); }
                try { k = Uri.UnescapeDataString(k.Replace('+', ' ')); v = Uri.UnescapeDataString(v.Replace('+', ' ')); } catch { }
                res[k] = v;
            }
            return res;
        }

        static readonly object logLock = new object();

        public static string LogFilePath
        {
            get
            {
                return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TeamToPhone"), "access.log");
            }
        }

        /// <summary>Appends one line to access.log so incoming phone requests can be diagnosed.</summary>
        public static void LogAccess(string line)
        {
            try
            {
                lock (logLock)
                {
                    string p = LogFilePath;
                    string dirName = Path.GetDirectoryName(p);
                    if (!Directory.Exists(dirName)) Directory.CreateDirectory(dirName);
                    FileInfo fi = new FileInfo(p);
                    if (fi.Exists && fi.Length > 512 * 1024)
                    {
                        string old = p + ".old";
                        try
                        {
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(p, old);
                        }
                        catch { }
                    }
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + "\r\n", new UTF8Encoding(false));
                }
            }
            catch { }
        }

        void Handle(TcpClient client)
        {
            string ip = "?";
            string method = "-";
            string path = "-";
            int status = 0;
            try
            {
                using (client)
                {
                    try { ip = ((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString(); } catch { }
                    client.ReceiveTimeout = 5000;
                    client.SendTimeout = 10000;
                    NetworkStream ns = client.GetStream();
                    byte[] buf = new byte[16384];
                    int len = 0;
                    DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                    while (len < buf.Length)
                    {
                        int n;
                        try { n = ns.Read(buf, len, buf.Length - len); }
                        catch { break; }
                        if (n <= 0) break;
                        len += n;
                        string cur = Encoding.ASCII.GetString(buf, 0, len);
                        if (cur.Contains("\r\n\r\n")) break;
                        if (DateTime.UtcNow > deadline) break;
                    }
                    if (len <= 0) return;
                    string head = Encoding.ASCII.GetString(buf, 0, len);
                    int lineEnd = head.IndexOf("\r\n");
                    string requestLine = lineEnd > 0 ? head.Substring(0, lineEnd) : head;
                    string[] parts = requestLine.Split(' ');
                    if (parts.Length < 2) { status = Send(ns, 400, "text/plain", "bad request"); return; }
                    method = parts[0];
                    string target = parts[1];
                    string query = "";
                    int qi = target.IndexOf('?');
                    if (qi >= 0) { path = target.Substring(0, qi); query = target.Substring(qi + 1); }
                    else { path = target; }
                    Dictionary<string, string> q = ParseQuery(query);

                    if (path == "/api/ping")
                    {
                        status = Send(ns, 200, "application/json; charset=utf-8", "{\"ok\":true,\"app\":\"TeamToPhone\",\"version\":\"" + AppVersion + "\"}");
                        return;
                    }

                    string t;
                    bool hasToken = q.TryGetValue("t", out t) && t == Token;

                    if (path == "/api/state")
                    {
                        if (!hasToken) { status = Send(ns, 401, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"token\"}"); return; }
                        status = Send(ns, 200, "application/json; charset=utf-8", BuildState());
                        return;
                    }
                    if (path == "/api/messages")
                    {
                        if (!hasToken) { status = Send(ns, 401, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"token\"}"); return; }
                        string chat, before, lim;
                        q.TryGetValue("chat", out chat);
                        q.TryGetValue("before", out before);
                        q.TryGetValue("limit", out lim);
                        int limit = 60;
                        int.TryParse(lim, out limit);
                        if (limit <= 0) limit = 60;
                        if (limit > 300) limit = 300;
                        status = Send(ns, 200, "application/json; charset=utf-8", BuildMessages(chat, before, limit));
                        return;
                    }
                    if (path == "/" || path == "/index.html")
                    {
                        if (!hasToken)
                        {
                            status = Send(ns, 401, "text/html; charset=utf-8",
                                "<html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>TeamToPhone</title></head><body style=\"font-family:sans-serif;padding:24px\"><h3>TeamToPhone</h3><p>Eri\u015fim anahtar\u0131 (token) gerekli. Telefon uygulamas\u0131ndaki adresi kullan\u0131n.</p></body></html>");
                            return;
                        }
                        status = Send(ns, 200, "text/html; charset=utf-8", webHtml);
                        return;
                    }
                    if (path == "/favicon.ico")
                    {
                        status = Send(ns, 204, "text/plain", "");
                        return;
                    }
                    status = Send(ns, 404, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"not found\"}");
                }
            }
            catch (Exception)
            {
            }
            finally
            {
                LogAccess(ip + "  " + method + " " + path + " -> " + status);
            }
        }

        static int Send(NetworkStream ns, int status, string contentType, string body)
        {
            byte[] bodyBytes = Encoding.UTF8.GetBytes(body ?? "");
            string statusText = status == 200 ? "OK" : status == 204 ? "No Content" : status == 400 ? "Bad Request" : status == 401 ? "Unauthorized" : status == 404 ? "Not Found" : "Error";
            StringBuilder sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(statusText).Append("\r\n");
            sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
            sb.Append("Content-Length: ").Append(bodyBytes.Length).Append("\r\n");
            sb.Append("Cache-Control: no-store\r\n");
            sb.Append("Connection: close\r\n\r\n");
            byte[] headBytes = Encoding.ASCII.GetBytes(sb.ToString());
            ns.Write(headBytes, 0, headBytes.Length);
            if (bodyBytes.Length > 0) ns.Write(bodyBytes, 0, bodyBytes.Length);
            ns.Flush();
            return status;
        }

        string BuildState()
        {
            Snapshot s = store.Current;
            StringBuilder sb = new StringBuilder(4096);
            sb.Append("{\"ok\":true,\"version\":\"").Append(AppVersion).Append("\",");
            sb.Append("\"updatedAt\":").Append(s.UpdatedAt.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"totalMessages\":").Append(s.TotalMessages).Append(',');
            sb.Append("\"me\":{\"name\":").Append(JsonStr(s.MeName ?? "")).Append("},");
            sb.Append("\"chats\":[");
            bool first = true;
            foreach (ChatInfo c in s.Chats)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"id\":").Append(JsonStr(c.Id));
                sb.Append(",\"title\":").Append(JsonStr(c.Title ?? ""));
                sb.Append(",\"type\":").Append(JsonStr(c.Type ?? ""));
                sb.Append(",\"lastTime\":").Append(NumStr(c.LastTime));
                sb.Append(",\"lastSender\":").Append(JsonStr(c.LastSender ?? ""));
                sb.Append(",\"preview\":").Append(JsonStr(c.Preview ?? ""));
                sb.Append(",\"count\":").Append(c.Count);
                sb.Append(",\"memberCount\":").Append(c.MemberCount);
                sb.Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        string BuildMessages(string chatId, string beforeKey, int limit)
        {
            Snapshot s = store.Current;
            List<MsgInfo> list;
            if (chatId == null || !s.Messages.TryGetValue(chatId, out list)) list = new List<MsgInfo>();
            int end = list.Count;
            if (!string.IsNullOrEmpty(beforeKey))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Key == beforeKey) { end = i; break; }
                }
            }
            int start = Math.Max(0, end - limit);
            bool hasMore = start > 0;
            StringBuilder sb = new StringBuilder(8192);
            sb.Append("{\"ok\":true,\"chat\":{");
            ChatInfo ci;
            if (s.ChatById.TryGetValue(chatId ?? "", out ci))
            {
                sb.Append("\"id\":").Append(JsonStr(ci.Id));
                sb.Append(",\"title\":").Append(JsonStr(ci.Title ?? ""));
                sb.Append(",\"type\":").Append(JsonStr(ci.Type ?? ""));
                sb.Append(",\"memberCount\":").Append(ci.MemberCount);
                sb.Append(",\"memberNames\":[");
                for (int i = 0; i < ci.MemberNames.Count && i < 30; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(JsonStr(ci.MemberNames[i]));
                }
                sb.Append("]");
            }
            else
            {
                sb.Append("\"id\":").Append(JsonStr(chatId ?? "")).Append(",\"title\":\"Sohbet\",\"type\":\"Chat\",\"memberCount\":0,\"memberNames\":[]");
            }
            sb.Append("},\"hasMore\":").Append(hasMore ? "true" : "false").Append(",\"messages\":[");
            for (int i = start; i < end; i++)
            {
                MsgInfo m = list[i];
                if (i > start) sb.Append(',');
                sb.Append("{\"key\":").Append(JsonStr(m.Key));
                sb.Append(",\"t\":").Append(NumStr(m.Time));
                sb.Append(",\"sender\":").Append(JsonStr(m.Sender ?? ""));
                sb.Append(",\"me\":").Append(m.Me ? "true" : "false");
                sb.Append(",\"html\":").Append(JsonStr(m.Html ?? ""));
                sb.Append(",\"files\":[");
                for (int fi = 0; fi < m.Files.Count; fi++)
                {
                    FileRef f = m.Files[fi];
                    if (fi > 0) sb.Append(',');
                    sb.Append("{\"name\":").Append(JsonStr(f.Name ?? "")).Append(",\"url\":").Append(JsonStr(f.Url ?? "")).Append('}');
                }
                sb.Append("]}");
            }
            sb.Append("]}");
            return sb.ToString();
        }
    }
}
