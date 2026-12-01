using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace ClaudeAgents
{
    class Agent
    {
        public string Key;        // session id, or "session/agent" for a subagent
        public string Session;
        public bool IsSub;
        public string Name = "";
        public string Entry = "";  // how the session was started: "claude-desktop", "cli", ...
        public string Tool = "";   // last tool the agent used
        public long Hwnd;          // terminal window of a console session
        public St State;
        public long First, Last, Since;
    }

    class Slot
    {
        public string Context, Device = "";
        public int Row, Col;
        public string LastSig;
        public string AgentKey;
    }

    static class Program
    {
        // Lifetimes, in milliseconds.
        const long SubDoneLinger = 6000;                // finished subagent stays green this long
        const long SubSilentLimit = 30 * 60000L;        // working subagent with no events is dropped
        const long WorkSilentLimit = 60 * 60000L;       // working session with no events goes idle
        const long DoneLimit = 4 * 3600000L;            // unacknowledged green tile expires
        const long IdleLimit = 24 * 3600000L;           // idle session is forgotten

        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static readonly object StateLock = new object(), SendLock = new object(), LogLock = new object();
        static readonly Dictionary<string, Agent> Agents = new Dictionary<string, Agent>();
        static readonly Dictionary<string, Slot> Slots = new Dictionary<string, Slot>();
        static string baseDir, eventsDir, logPath, statePath;
        static ClientWebSocket ws;
        static Timer timer;
        static int inTick, tickN;
        static bool dirty;

        static int Main(string[] args)
        {
            baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude-streamdeck");
            eventsDir = Path.Combine(baseDir, "events");
            logPath = Path.Combine(baseDir, "plugin.log");
            statePath = Path.Combine(baseDir, "state.json");

            if (args.Length >= 2 && args[0] == "--assets") { Render.WriteAssets(args[1]); return 0; }
            if (args.Length >= 2 && args[0] == "--preview") { Render.WritePreview(args[1]); return 0; }
            if (args.Length >= 2 && args[0] == "--strip") { Render.WriteStrip(args[1]); return 0; }
            if (args.Length >= 5 && args[0] == "--demo") { Demo.Write(args[1], int.Parse(args[2]), int.Parse(args[3]), int.Parse(args[4])); return 0; }
            if (args.Length >= 1 && args[0] == "--focus") { Focus.Activate(); return 0; }

            string port = null, uuid = null, reg = null;
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "-port") port = args[i + 1];
                else if (args[i] == "-pluginUUID") uuid = args[i + 1];
                else if (args[i] == "-registerEvent") reg = args[i + 1];
            }
            if (port == null || uuid == null || reg == null) return 1;

            Directory.CreateDirectory(eventsDir);
            try { if (File.Exists(logPath) && new FileInfo(logPath).Length > 1000000) File.Delete(logPath); } catch { }
            Log("starting, port " + port);
            LoadState();
            try
            {
                ws = new ClientWebSocket();
                ws.ConnectAsync(new Uri("ws://127.0.0.1:" + port), CancellationToken.None).Wait();
                Send(new Dictionary<string, object> { { "event", reg }, { "uuid", uuid } });
            }
            catch (Exception e) { Log("connect failed: " + e); return 2; }

            timer = new Timer(Tick, null, 200, 80);
            ReceiveLoop();
            Log("socket closed, exiting");
            return 0;
        }

        public static void Log(string s)
        {
            try { lock (LogLock) File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + s + Environment.NewLine); }
            catch { }
        }

        static long Now()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        // ---- Stream Deck socket -------------------------------------------------

        static void Send(object o)
        {
            byte[] b = Encoding.UTF8.GetBytes(Json.Serialize(o));
            lock (SendLock)
                ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, CancellationToken.None).Wait();
        }

        static void ReceiveLoop()
        {
            var buf = new byte[1 << 16];
            var ms = new MemoryStream();
            while (ws.State == WebSocketState.Open)
            {
                WebSocketReceiveResult r;
                try { r = ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None).Result; }
                catch (Exception e) { Log("receive: " + e.GetBaseException().Message); break; }
                if (r.MessageType == WebSocketMessageType.Close) break;
                ms.Write(buf, 0, r.Count);
                if (!r.EndOfMessage) continue;
                string text = Encoding.UTF8.GetString(ms.ToArray());
                ms.SetLength(0);
                try { OnMessage(text); } catch (Exception e) { Log("message: " + e); }
            }
        }

        static Dictionary<string, object> Obj(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            object v;
            return d != null && d.TryGetValue(key, out v) ? v as Dictionary<string, object> : null;
        }

        static string Str(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            object v;
            return d != null && d.TryGetValue(key, out v) && v != null ? Convert.ToString(v) : "";
        }

        static long Num(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return 0;
            try { return Convert.ToInt64(v); } catch { return 0; }
        }

        static void OnMessage(string text)
        {
            var m = Json.DeserializeObject(text) as Dictionary<string, object>;
            string ev = Str(m, "event"), ctx = Str(m, "context");
            switch (ev)
            {
                case "willAppear":
                {
                    var coords = Obj(Obj(m, "payload"), "coordinates");
                    lock (StateLock)
                        Slots[ctx] = new Slot { Context = ctx, Device = Str(m, "device"), Row = (int)Num(coords, "row"), Col = (int)Num(coords, "column") };
                    break;
                }
                case "willDisappear":
                    lock (StateLock) Slots.Remove(ctx);
                    break;
                case "keyDown":
                    lock (StateLock)
                    {
                        Slot s;
                        Agent a;
                        if (Slots.TryGetValue(ctx, out s) && s.AgentKey != null && Agents.TryGetValue(s.AgentKey, out a) && a.State == St.Done)
                        {
                            // Pressing a green tile acknowledges it.
                            if (a.IsSub) Agents.Remove(a.Key); else SetState(a, St.Idle, Now());
                        }
                        // A tile belongs to a session (a subagent tile to its parent): go where that session lives.
                        Agent owner = null;
                        if (s != null && s.AgentKey != null) Agents.TryGetValue(s.AgentKey.Split('/')[0], out owner);
                        if (owner != null && IsConsole(owner))
                        {
                            long hwnd = owner.Hwnd;
                            ThreadPool.QueueUserWorkItem(delegate { Focus.ActivateTerminal(hwnd); });
                            break;
                        }
                    }
                    ThreadPool.QueueUserWorkItem(delegate { Focus.Activate(); });
                    break;
                case "systemDidWakeUp":
                case "deviceDidConnect":
                    lock (StateLock) foreach (var s in Slots.Values) s.LastSig = null;
                    break;
            }
        }

        // ---- Agent state --------------------------------------------------------

        static void SetState(Agent a, St st, long ts)
        {
            if (a.State != st) { a.State = st; a.Since = ts; }
            dirty = true;
        }

        static Agent Ensure(string key, string session, bool isSub, long ts, St initial)
        {
            Agent a;
            if (!Agents.TryGetValue(key, out a))
            {
                a = new Agent { Key = key, Session = session, IsSub = isSub, State = initial, First = ts, Since = ts };
                Agents[key] = a;
                dirty = true;
            }
            a.Last = ts;
            return a;
        }

        static bool IsConsole(Agent a)
        {
            return a.Entry != "" && a.Entry != "claude-desktop";
        }

        static string BaseName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string[] parts = path.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 0 ? "" : parts[parts.Length - 1];
        }

        static void Apply(Dictionary<string, object> e, long now)
        {
            string ev = Str(e, "event"), sid = Str(e, "session"), aid = Str(e, "agent_id");
            if (sid == "" || ev == "") return;
            long ts = Num(e, "ts");
            if (ts <= 0 || ts > now) ts = now;

            if (ev == "SessionEnd")
            {
                foreach (var k in Agents.Values.Where(x => x.Session == sid).Select(x => x.Key).ToList()) Agents.Remove(k);
                dirty = true;
                return;
            }

            string subKey = sid + "/" + aid;
            if (ev == "SubagentStart" || ev == "SubagentStop")
            {
                if (aid == "") return;
                if (ev == "SubagentStop")
                {
                    Agent s;
                    if (Agents.TryGetValue(subKey, out s)) { s.Last = ts; SetState(s, St.Done, ts); }
                    return;
                }
                Agent sub = Ensure(subKey, sid, true, ts, St.Working);
                SetState(sub, St.Working, ts);
                string type = Str(e, "agent_type");
                sub.Name = type != "" ? type : "subagent";
                return;
            }

            bool fromSub = aid != "" && Agents.ContainsKey(subKey);
            Agent a = fromSub ? Agents[subKey] : Ensure(sid, sid, false, ts, St.Idle);
            a.Last = ts;
            if (!fromSub)
            {
                string title = Str(e, "title");
                // Until Claude has given the session a title the tile just says "Claude".
                if (title != "" && a.Name != title) { a.Name = title; dirty = true; }
                string entry = Str(e, "entry");
                if (entry != "" && a.Entry != entry) { a.Entry = entry; dirty = true; }
                if (IsConsole(a))
                {
                    // Console sessions are rarely titled: name them after their folder.
                    if (a.Name == "") { a.Name = BaseName(Str(e, "cwd")); dirty = true; }
                    // The user has just typed into this session's terminal, so it is the foreground window.
                    if ((ev == "UserPromptSubmit" || ev == "SessionStart") && now - ts < 3000)
                    {
                        long hwnd = Focus.CaptureTerminal();
                        if (hwnd != 0 && hwnd != a.Hwnd) { a.Hwnd = hwnd; dirty = true; }
                    }
                }
            }
            if (ev == "PostToolUse")
            {
                string tool = Str(e, "tool");
                int cut = tool.LastIndexOf("__", StringComparison.Ordinal);
                if (cut >= 0) tool = tool.Substring(cut + 2);
                if (tool != "") a.Tool = tool;
            }

            switch (ev)
            {
                case "UserPromptSubmit":
                case "PostToolUse":
                    SetState(a, St.Working, ts);
                    break;
                case "PermissionRequest":
                    if (a.State != St.Done) SetState(a, St.Waiting, ts);
                    break;
                case "Notification":
                {
                    string kind = Str(e, "ntype");
                    bool asks = kind == "permission_prompt" || kind == "elicitation_dialog"
                        || (kind == "" && Str(e, "message").IndexOf("permission", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (asks && a.State != St.Done) SetState(a, St.Waiting, ts);
                    break;
                }
                case "Stop":
                    if (!fromSub) SetState(a, St.Done, ts);
                    break;
            }
        }

        static void PollEvents(long now)
        {
            string[] files;
            try { files = Directory.GetFiles(eventsDir, "*.json"); } catch { return; }
            if (files.Length == 0) return;
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string f in files)
            {
                try
                {
                    var e = Json.DeserializeObject(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>;
                    if (e != null) Apply(e, now);
                }
                catch (IOException) { continue; }   // still being written; retry next poll
                catch (Exception ex) { Log("bad event " + Path.GetFileName(f) + ": " + ex.Message); }
                try { File.Delete(f); } catch { }
            }
        }

        static void Prune(long now)
        {
            foreach (var a in Agents.Values.ToList())
            {
                long quiet = now - a.Last, inState = now - a.Since;
                if (a.IsSub)
                {
                    if ((a.State == St.Done && inState > SubDoneLinger) || (a.State != St.Done && quiet > SubSilentLimit)) { Agents.Remove(a.Key); dirty = true; }
                }
                else if ((a.State == St.Working || a.State == St.Waiting) && quiet > WorkSilentLimit) SetState(a, St.Idle, now);
                else if (a.State == St.Done && inState > DoneLimit) SetState(a, St.Idle, now);
                else if (a.State == St.Idle && quiet > IdleLimit) { Agents.Remove(a.Key); dirty = true; }
            }
        }

        /// <summary>Agents that deserve a tile: active sessions, each followed by its subagents.</summary>
        static List<Agent> Visible()
        {
            var list = new List<Agent>();
            foreach (var s in Agents.Values.Where(x => !x.IsSub).OrderBy(x => x.First).ThenBy(x => x.Key, StringComparer.Ordinal))
            {
                if (s.State != St.Idle) list.Add(s);
                list.AddRange(Agents.Values.Where(x => x.IsSub && x.Session == s.Key).OrderBy(x => x.First).ThenBy(x => x.Key, StringComparer.Ordinal));
            }
            return list;
        }

        static Tile TileFor(Agent a, long now)
        {
            var t = new Tile { Kind = TileKind.Agent, State = a.State, IsSub = a.IsSub, Since = a.Since, Name = a.Name == "" ? "Claude" : a.Name };
            Agent parent;
            if (a.IsSub && Agents.TryGetValue(a.Session, out parent)) t.Sub = parent.Name == "" ? "Claude" : parent.Name;
            if (a.IsSub && a.State != St.Done)
            {
                // Live activity: last tool used and how long the subagent has been running.
                long secs = Math.Max(0, (now - a.First) / 1000);
                string clock = (secs / 60) + ":" + (secs % 60).ToString("00");
                t.Detail = a.Tool == "" ? clock : a.Tool + " " + clock;
            }
            return t;
        }

        static void Tick(object unused)
        {
            if (Interlocked.Exchange(ref inTick, 1) == 1) return;
            try
            {
                long now = Now();
                tickN++;
                lock (StateLock)
                {
                    if (tickN % 3 == 0) PollEvents(now);
                    Prune(now);
                    var vis = Visible();
                    var slots = Slots.Values.OrderBy(s => s.Device, StringComparer.Ordinal).ThenBy(s => s.Row).ThenBy(s => s.Col).ToList();
                    bool overflow = vis.Count > slots.Count;
                    for (int i = 0; i < slots.Count; i++)
                    {
                        Tile t;
                        string key = null;
                        if (vis.Count == 0) t = new Tile { Kind = i == 0 ? TileKind.Logo : TileKind.Dim };
                        else if (overflow && i == slots.Count - 1 && slots.Count > 1) t = new Tile { Kind = TileKind.More, More = vis.Count - (slots.Count - 1) };
                        else if (i < vis.Count) { t = TileFor(vis[i], now); key = vis[i].Key; }
                        else t = new Tile { Kind = TileKind.Dim };

                        slots[i].AgentKey = key;
                        bool anim = t.Animated(now);
                        string sig = t.Sig();
                        if (!anim && sig == slots[i].LastSig) continue;
                        Send(new Dictionary<string, object>
                        {
                            { "event", "setImage" },
                            { "context", slots[i].Context },
                            { "payload", new Dictionary<string, object> { { "image", Render.DataUri(t, now) }, { "target", 0 } } },
                        });
                        slots[i].LastSig = anim ? "~" : sig;
                    }
                    if (dirty && tickN % 12 == 0) SaveState();
                }
            }
            catch (Exception e) { Log("tick: " + e.GetBaseException().Message); }
            finally { inTick = 0; }
        }

        // ---- Persistence (so green tiles survive a Stream Deck restart) ----------

        static void SaveState()
        {
            dirty = false;
            try
            {
                var list = Agents.Values.Select(a => new Dictionary<string, object>
                {
                    { "key", a.Key }, { "session", a.Session }, { "sub", a.IsSub }, { "name", a.Name },
                    { "state", (int)a.State }, { "first", a.First }, { "last", a.Last }, { "since", a.Since },
                    { "entry", a.Entry }, { "hwnd", a.Hwnd },
                }).ToList();
                File.WriteAllText(statePath, Json.Serialize(list), Encoding.UTF8);
            }
            catch (Exception e) { Log("save: " + e.Message); }
        }

        static void LoadState()
        {
            try
            {
                if (!File.Exists(statePath)) return;
                var list = Json.DeserializeObject(File.ReadAllText(statePath, Encoding.UTF8)) as object[];
                if (list == null) return;
                foreach (var o in list)
                {
                    string key = Str(o, "key");
                    if (key == "") continue;
                    var d = (Dictionary<string, object>)o;
                    Agents[key] = new Agent
                    {
                        Key = key, Session = Str(o, "session"), IsSub = d.ContainsKey("sub") && Convert.ToBoolean(d["sub"]), Name = Str(o, "name"),
                        State = (St)(int)Num(o, "state"), First = Num(o, "first"), Last = Num(o, "last"), Since = Num(o, "since"),
                        Entry = Str(o, "entry"), Hwnd = Num(o, "hwnd"),
                    };
                }
            }
            catch (Exception e) { Log("load: " + e.Message); }
        }
    }
}
