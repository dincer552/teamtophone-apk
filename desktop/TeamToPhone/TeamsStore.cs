using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace TeamToPhone
{
    public class FileRef
    {
        public string Name;
        public string Url;
    }

    public class MsgInfo
    {
        public string Key;
        public string Id;
        public string ConvId;
        public string SenderId;
        public string Sender;
        public string Html;
        public string MsgType;
        public double Time;
        public bool Me;
        public List<FileRef> Files = new List<FileRef>();
    }

    public class ChatInfo
    {
        public string Id;
        public string Title;
        public string Type; // Chat, Meeting, Space
        public string Preview;
        public string LastSender;
        public double LastTime;
        public int Count;
        public int MemberCount;
        public List<string> MemberNames = new List<string>();
    }

    public class Snapshot
    {
        public List<ChatInfo> Chats = new List<ChatInfo>();
        public Dictionary<string, List<MsgInfo>> Messages = new Dictionary<string, List<MsgInfo>>();
        public Dictionary<string, ChatInfo> ChatById = new Dictionary<string, ChatInfo>();
        public string MeMri;
        public string MeName;
        public long UpdatedAt;
        public int TotalMessages;
    }

    /// <summary>Builds a chat/message model from the Teams WebView2 IndexedDB cache.</summary>
    public class TeamsStore
    {
        readonly string dir;
        readonly object fileLock = new object();
        Dictionary<string, List<KeyValuePair<byte[], byte[]>>> fileCache = new Dictionary<string, List<KeyValuePair<byte[], byte[]>>>();
        Dictionary<string, string> fileStamps = new Dictionary<string, string>();
        volatile Snapshot snapshot = new Snapshot();
        public string LastError;

        public TeamsStore(string dir)
        {
            this.dir = dir;
        }

        public Snapshot Current { get { return snapshot; } }
        public string SourceDir { get { return dir; } }

        public static string FindTeamsIndexedDbDir()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string eb = Path.Combine(local, @"Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView");
            if (!Directory.Exists(eb)) return null;
            string best = null;
            int bestCount = -1;
            try
            {
                foreach (string prof in Directory.GetDirectories(eb, "WV2Profile_*"))
                {
                    string idb = Path.Combine(prof, "IndexedDB");
                    if (!Directory.Exists(idb)) continue;
                    foreach (string dbdir in Directory.GetDirectories(idb, "*teams.microsoft.com*.leveldb"))
                    {
                        int c = Directory.GetFiles(dbdir).Length;
                        if (c > bestCount)
                        {
                            bestCount = c;
                            best = dbdir;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                best = null;
            }
            return best;
        }

        static int FileNumber(string name)
        {
            int dot = name.IndexOf('.');
            int n;
            if (dot > 0 && int.TryParse(name.Substring(0, dot), out n)) return n;
            return int.MaxValue;
        }

        static int ExtRank(string name)
        {
            if (name.EndsWith(".ldb", StringComparison.OrdinalIgnoreCase)) return 0;
            if (name.EndsWith(".sst", StringComparison.OrdinalIgnoreCase)) return 1;
            if (name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) return 2;
            return 3;
        }

        /// <summary>Re-reads changed LevelDB files and rebuilds the snapshot.</summary>
        public void Refresh()
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) { LastError = "Teams veri klasörü bulunamadı"; return; }
                string[] all = Directory.GetFiles(dir);
                List<string> names = new List<string>();
                foreach (string f in all)
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".ldb" || ext == ".sst" || ext == ".log") names.Add(Path.GetFileName(f));
                }
                names.Sort(delegate(string a, string b)
                {
                    int na = FileNumber(a), nb = FileNumber(b);
                    if (na != nb) return na.CompareTo(nb);
                    int ra = ExtRank(a), rb = ExtRank(b);
                    if (ra != rb) return ra.CompareTo(rb);
                    return string.CompareOrdinal(a, b);
                });

                lock (fileLock)
                {
                    Dictionary<string, List<KeyValuePair<byte[], byte[]>>> newCache = new Dictionary<string, List<KeyValuePair<byte[], byte[]>>>();
                    Dictionary<string, string> newStamps = new Dictionary<string, string>();
                    foreach (string name in names)
                    {
                        string path = Path.Combine(dir, name);
                        string stamp = "";
                        try
                        {
                            FileInfo fi = new FileInfo(path);
                            stamp = fi.Length + ":" + fi.LastWriteTimeUtc.Ticks;
                        }
                        catch { continue; }
                        List<KeyValuePair<byte[], byte[]>> recs;
                        string oldStamp;
                        if (fileStamps.TryGetValue(name, out oldStamp) && oldStamp == stamp && fileCache.ContainsKey(name))
                        {
                            recs = fileCache[name];
                        }
                        else
                        {
                            recs = new List<KeyValuePair<byte[], byte[]>>();
                            try
                            {
                                if (name.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                                    LevelDb.ReadLog(path, recs);
                                else
                                    LevelDb.ReadTable(path, recs);
                            }
                            catch (Exception)
                            {
                                // partially written file; keep old content if we had it
                                List<KeyValuePair<byte[], byte[]>> old;
                                if (fileCache.TryGetValue(name, out old))
                                {
                                    recs = old;
                                    newCache[name] = recs;
                                    continue; // retry next round (stamp not stored)
                                }
                                recs = new List<KeyValuePair<byte[], byte[]>>();
                            }
                        }
                        newCache[name] = recs;
                        newStamps[name] = stamp;
                    }
                    bool changed = snapshot == null || snapshot.UpdatedAt == 0 || newStamps.Count != fileStamps.Count;
                    if (!changed)
                    {
                        foreach (KeyValuePair<string, string> kv in newStamps)
                        {
                            string old;
                            if (!fileStamps.TryGetValue(kv.Key, out old) || old != kv.Value) { changed = true; break; }
                        }
                    }
                    fileCache = newCache;
                    fileStamps = newStamps;
                    if (changed)
                    {
                        snapshot = Build(names, newCache);
                        GC.Collect();
                    }
                    LastError = null;
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
        }

        static string Str(object o)
        {
            if (o == null) return null;
            string s = o as string;
            if (s != null) return s;
            if (o is bool) return ((bool)o) ? "true" : "false";
            if (o is double) return ((double)o).ToString("R", CultureInfo.InvariantCulture);
            if (o is long) return ((long)o).ToString(CultureInfo.InvariantCulture);
            return Convert.ToString(o, CultureInfo.InvariantCulture);
        }

        static double Num(object o)
        {
            if (o == null) return 0;
            if (o is double) return (double)o;
            if (o is long) return (long)o;
            if (o is string)
            {
                double d;
                if (double.TryParse((string)o, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            }
            return 0;
        }

        static Dictionary<string, object> Dict(object o)
        {
            return o as Dictionary<string, object>;
        }

        static List<object> AsList(object o)
        {
            List<object> l = o as List<object>;
            if (l != null) return l;
            Dictionary<string, object> d = o as Dictionary<string, object>;
            if (d == null) return new List<object>();
            List<KeyValuePair<int, object>> tmp = new List<KeyValuePair<int, object>>();
            foreach (KeyValuePair<string, object> kv in d)
            {
                int k;
                if (int.TryParse(kv.Key, out k)) tmp.Add(new KeyValuePair<int, object>(k, kv.Value));
            }
            tmp.Sort(delegate(KeyValuePair<int, object> a, KeyValuePair<int, object> b) { return a.Key.CompareTo(b.Key); });
            List<object> res = new List<object>(tmp.Count);
            foreach (KeyValuePair<int, object> kv in tmp) res.Add(kv.Value);
            return res;
        }

        static string GetStr(Dictionary<string, object> d, string key)
        {
            object o;
            if (d != null && d.TryGetValue(key, out o)) return Str(o);
            return null;
        }

        static void MergeUser(Dictionary<string, Dictionary<string, object>> users, string mri, Dictionary<string, object> d)
        {
            Dictionary<string, object> cur;
            if (!users.TryGetValue(mri, out cur) || d.Count > cur.Count)
            {
                string dn = GetStr(d, "displayName");
                if (!string.IsNullOrEmpty(dn) || cur == null) users[mri] = d;
            }
        }

        static void MergeUserRecord(Dictionary<string, Dictionary<string, object>> users, Dictionary<string, object> d)
        {
            object mriObj, dnObj;
            if (d.TryGetValue("mri", out mriObj) && mriObj is string && d.TryGetValue("displayName", out dnObj))
            {
                MergeUser(users, (string)mriObj, d);
                return;
            }
            object inner;
            if (d.TryGetValue("user", out inner))
            {
                Dictionary<string, object> u = inner as Dictionary<string, object>;
                if (u != null)
                {
                    object m2, d2;
                    if (u.TryGetValue("mri", out m2) && m2 is string && u.TryGetValue("displayName", out d2))
                    {
                        string dn = Str(d2);
                        if (!string.IsNullOrEmpty(dn)) MergeUser(users, (string)m2, u);
                    }
                }
            }
        }

        static string HtmlDecode(string s)
        {
            if (s.IndexOf('&') < 0) return s;
            s = s.Replace("&nbsp;", " ").Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">")
                 .Replace("&quot;", "\"").Replace("&#39;", "'").Replace("&apos;", "'");
            s = Regex.Replace(s, "&#x([0-9a-fA-F]+);", delegate(Match m)
            {
                int cp;
                if (int.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out cp) && cp > 0 && cp < 0x110000)
                    return char.ConvertFromUtf32(cp);
                return " ";
            });
            s = Regex.Replace(s, "&#([0-9]+);", delegate(Match m)
            {
                int cp;
                if (int.TryParse(m.Groups[1].Value, out cp) && cp > 0 && cp < 0x110000)
                    return char.ConvertFromUtf32(cp);
                return " ";
            });
            return s;
        }

        public static string HtmlToText(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string s = Regex.Replace(html, "(?i)<br\\s*/?>|</p>|</div>|</tr>|</li>|</h[1-6]>", " ");
            s = Regex.Replace(s, "(?i)</td>|</th>", " | ");
            s = Regex.Replace(s, "<[^>]+>", "");
            s = HtmlDecode(s);
            s = Regex.Replace(s, "\\s+", " ");
            return s.Trim();
        }

        static string UnescapeJson(string s)
        {
            try { return Regex.Unescape(s); } catch { return s; }
        }

        static List<FileRef> ParseFiles(Dictionary<string, object> m)
        {
            List<FileRef> res = new List<FileRef>();
            Dictionary<string, object> props = Dict(m != null && m.ContainsKey("properties") ? m["properties"] : null);
            string files = GetStr(props, "files");
            if (string.IsNullOrEmpty(files) || files == "[]") return res;
            try
            {
                Regex rx = new Regex("\"fileName\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"|\"fileUrl\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                FileRef cur = null;
                foreach (Match mm in rx.Matches(files))
                {
                    if (mm.Groups[1].Success)
                    {
                        cur = new FileRef();
                        cur.Name = UnescapeJson(mm.Groups[1].Value);
                        res.Add(cur);
                    }
                    else if (cur != null && cur.Url == null)
                    {
                        cur.Url = UnescapeJson(mm.Groups[2].Value);
                    }
                }
            }
            catch { }
            return res;
        }

        Snapshot Build(List<string> fileOrder, Dictionary<string, List<KeyValuePair<byte[], byte[]>>> cache)
        {
            Dictionary<string, Dictionary<string, object>> users = new Dictionary<string, Dictionary<string, object>>();
            Dictionary<string, Dictionary<string, object>> threads = new Dictionary<string, Dictionary<string, object>>();
            Dictionary<string, double> threadVer = new Dictionary<string, double>();
            Dictionary<string, Dictionary<string, object>> msgsRaw = new Dictionary<string, Dictionary<string, object>>();

            foreach (string fn in fileOrder)
            {
                List<KeyValuePair<byte[], byte[]>> recs;
                if (!cache.TryGetValue(fn, out recs)) continue;
                foreach (KeyValuePair<byte[], byte[]> kv in recs)
                {
                    byte[] v = kv.Value;
                    if (v == null) continue;
                    if (V8Deser.SsvOffset(v) < 0) continue;
                    object decoded;
                    try { decoded = V8Deser.Decode(v); }
                    catch (Exception) { continue; }
                    Dictionary<string, object> d = decoded as Dictionary<string, object>;
                    if (d == null) continue;
                    object tmp;
                    if (d.ContainsKey("mri") || d.ContainsKey("user"))
                    {
                        MergeUserRecord(users, d);
                        continue;
                    }
                    if (d.ContainsKey("chatTitle") && d.ContainsKey("members") && d.ContainsKey("id"))
                    {
                        string id = GetStr(d, "id");
                        if (id == null) continue;
                        double ver = Num(d.ContainsKey("version") ? d["version"] : null);
                        if (ver <= 0) ver = Num(d.ContainsKey("detailsVersion") ? d["detailsVersion"] : null);
                        double oldVer;
                        if (!threadVer.TryGetValue(id, out oldVer) || ver >= oldVer)
                        {
                            threads[id] = d;
                            threadVer[id] = ver;
                        }
                        continue;
                    }
                    if (d.TryGetValue("messageMap", out tmp))
                    {
                        Dictionary<string, object> mm = tmp as Dictionary<string, object>;
                        if (mm != null)
                        {
                            foreach (KeyValuePair<string, object> mk in mm)
                            {
                                Dictionary<string, object> mv = mk.Value as Dictionary<string, object>;
                                if (mv != null) msgsRaw[mk.Key] = mv;
                            }
                        }
                        continue;
                    }
                }
            }

            // find self mri: member present in most "Chat" threads
            string meMri = null;
            {
                Dictionary<string, int> cnt = new Dictionary<string, int>();
                foreach (Dictionary<string, object> t in threads.Values)
                {
                    if (GetStr(t, "type") != "Chat") continue;
                    foreach (object mo in AsList(t.ContainsKey("members") ? t["members"] : null))
                    {
                        Dictionary<string, object> md = mo as Dictionary<string, object>;
                        string mid = GetStr(md, "id");
                        if (mid == null) continue;
                        int c;
                        cnt.TryGetValue(mid, out c);
                        cnt[mid] = c + 1;
                    }
                }
                int best = 0;
                foreach (KeyValuePair<string, int> kv in cnt)
                {
                    if (kv.Value > best) { best = kv.Value; meMri = kv.Key; }
                }
            }

            Func<string, string> UserName = delegate(string mri)
            {
                if (mri == null) return null;
                Dictionary<string, object> u;
                if (users.TryGetValue(mri, out u)) return GetStr(u, "displayName");
                return null;
            };

            // messages
            Dictionary<string, List<MsgInfo>> msgsByConv = new Dictionary<string, List<MsgInfo>>();
            int total = 0;
            foreach (KeyValuePair<string, Dictionary<string, object>> kv in msgsRaw)
            {
                Dictionary<string, object> m = kv.Value;
                if (GetStr(m, "type") != "Message") continue;
                string msgType = GetStr(m, "messageType") ?? "";
                if (msgType.StartsWith("ThreadActivity/", StringComparison.OrdinalIgnoreCase)) continue;
                if (msgType.StartsWith("Event/", StringComparison.OrdinalIgnoreCase)) continue;
                string convId = GetStr(m, "conversationId");
                if (string.IsNullOrEmpty(convId) || convId.StartsWith("48:")) continue;
                string html = GetStr(m, "content") ?? "";
                List<FileRef> files = ParseFiles(m);
                if (html.Trim().Length == 0 && files.Count == 0) continue;
                double t = Num(m.ContainsKey("originalArrivalTime") ? m["originalArrivalTime"] : null);
                if (t <= 0) t = Num(m.ContainsKey("clientArrivalTime") ? m["clientArrivalTime"] : null);
                if (t <= 0)
                {
                    long idn;
                    string idStr = GetStr(m, "id");
                    if (idStr != null && long.TryParse(idStr, out idn)) t = idn;
                }
                string creator = GetStr(m, "creator");
                if (string.IsNullOrEmpty(creator)) creator = GetStr(m, "from");
                string sender = GetStr(m, "imDisplayName");
                if (string.IsNullOrEmpty(sender)) sender = GetStr(m, "fromDisplayNameInToken");
                if (string.IsNullOrEmpty(sender)) sender = UserName(creator);
                if (string.IsNullOrEmpty(sender)) sender = creator ?? "";

                MsgInfo mi = new MsgInfo();
                mi.Key = kv.Key;
                mi.Id = GetStr(m, "dedupeKey") ?? kv.Key;
                mi.ConvId = convId;
                mi.SenderId = creator;
                mi.Sender = sender;
                mi.Html = html;
                mi.MsgType = msgType;
                mi.Time = t;
                mi.Me = (meMri != null && creator == meMri);
                mi.Files = files;
                List<MsgInfo> lst;
                if (!msgsByConv.TryGetValue(convId, out lst))
                {
                    lst = new List<MsgInfo>();
                    msgsByConv[convId] = lst;
                }
                lst.Add(mi);
                total++;
            }

            Snapshot snap = new Snapshot();
            snap.MeMri = meMri;
            snap.MeName = UserName(meMri);
            if (snap.MeName == null)
            {
                Dictionary<string, object> u;
                if (meMri != null && users.TryGetValue(meMri, out u))
                {
                    string gn = GetStr(u, "givenName"), sn = GetStr(u, "surname");
                    snap.MeName = ((gn ?? "") + " " + (sn ?? "")).Trim();
                }
            }
            snap.TotalMessages = total;
            snap.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            foreach (KeyValuePair<string, List<MsgInfo>> kv in msgsByConv)
            {
                List<MsgInfo> lst = kv.Value;
                lst.Sort(delegate(MsgInfo a, MsgInfo b)
                {
                    int c = a.Time.CompareTo(b.Time);
                    if (c != 0) return c;
                    return string.CompareOrdinal(a.Key, b.Key);
                });
                // drop exact duplicate ids (keep first)
                snap.Messages[kv.Key] = lst;

                string convId = kv.Key;
                Dictionary<string, object> th;
                threads.TryGetValue(convId, out th);
                string type = GetStr(th, "type") ?? "Chat";
                if (type == "StreamOfNotes") continue;

                ChatInfo ci = new ChatInfo();
                ci.Id = convId;
                ci.Type = type;
                ci.Count = lst.Count;
                MsgInfo last = lst[lst.Count - 1];
                ci.LastTime = last.Time;
                ci.LastSender = last.Sender;
                string preview = HtmlToText(last.Html);
                if (preview.Length > 160) preview = preview.Substring(0, 160) + "...";
                if (preview.Length == 0 && last.Files.Count > 0)
                {
                    preview = "[Dosya] " + last.Files[0].Name;
                }
                ci.Preview = preview;

                string title = null;
                if (th != null)
                {
                    Dictionary<string, object> ct = Dict(th["chatTitle"]);
                    string shortT = GetStr(ct, "shortTitle");
                    string longT = GetStr(ct, "longTitle");
                    if (!string.IsNullOrEmpty(shortT) && shortT != "(başlık yok)") title = shortT;
                    else if (!string.IsNullOrEmpty(longT)) title = longT;
                    if (string.IsNullOrEmpty(title))
                    {
                        Dictionary<string, object> tp = Dict(th.ContainsKey("threadProperties") ? th["threadProperties"] : null);
                        title = GetStr(tp, "topic");
                    }
                    List<string> names = new List<string>();
                    foreach (object mo in AsList(th.ContainsKey("members") ? th["members"] : null))
                    {
                        Dictionary<string, object> md = mo as Dictionary<string, object>;
                        string mid = GetStr(md, "id");
                        if (mid == null) continue;
                        string nm = UserName(mid);
                        if (string.IsNullOrEmpty(nm)) nm = mid;
                        names.Add(nm);
                    }
                    ci.MemberCount = names.Count;
                    ci.MemberNames = names;
                }
                if (string.IsNullOrEmpty(title))
                {
                    // derive from participants
                    HashSet<string> seen = new HashSet<string>();
                    List<string> parts = new List<string>();
                    foreach (MsgInfo mi in lst)
                    {
                        if (mi.Me || string.IsNullOrEmpty(mi.Sender)) continue;
                        if (seen.Add(mi.Sender)) parts.Add(mi.Sender);
                    }
                    if (parts.Count == 0) title = "Sohbet";
                    else if (parts.Count <= 3) title = string.Join(", ", parts.ToArray());
                    else title = string.Format("{0}, {1} ve {2} kişi daha", parts[0], parts[1], parts.Count - 2);
                }
                ci.Title = title;
                snap.Chats.Add(ci);
                snap.ChatById[convId] = ci;
            }

            snap.Chats.Sort(delegate(ChatInfo a, ChatInfo b) { return b.LastTime.CompareTo(a.LastTime); });
            return snap;
        }
    }
}
