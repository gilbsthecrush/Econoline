using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using Econoline;

namespace Econoline.Cli
{
    /// <summary>
    /// Econoline Studio: a tiny local web server (localhost only) that serves an offline page with sliders for
    /// every lever, runs the real engine on demand and returns the report data. Nothing is sent off the machine.
    /// </summary>
    public sealed class Studio : IDisposable
    {
        readonly HttpListener listener = new HttpListener();
        readonly string worldPath;
        string worldJson;
        public int Port { get; }
        public string Url => "http://localhost:" + Port + "/";

        public Studio(string worldPath, int port)
        {
            this.worldPath = worldPath;
            worldJson = worldPath != null ? File.ReadAllText(worldPath) : Resource("samples/riverland/world.json");
            WorldJson.Parse(worldJson); // fail early on a bad file
            Port = port;
            listener.Prefixes.Add(Url);
        }

        public void Start() { listener.Start(); new Thread(Loop) { IsBackground = true, Name = "econoline-studio" }.Start(); }
        public void Dispose() { try { listener.Stop(); listener.Close(); } catch (ObjectDisposedException) { } }

        void Loop()
        {
            while (listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = listener.GetContext(); } catch (HttpListenerException) { return; } catch (ObjectDisposedException) { return; }
                ThreadPool.QueueUserWorkItem(_ => Handle(ctx));
            }
        }

        void Handle(HttpListenerContext ctx)
        {
            var req = ctx.Request; var res = ctx.Response;
            try
            {
                string path = req.Url.AbsolutePath, origin = req.Headers["Origin"];
                if (req.HttpMethod == "POST" && !string.IsNullOrEmpty(origin) && origin + "/" != Url && origin != "http://127.0.0.1:" + Port) { Send(res, 403, "text/plain", "The Studio only answers its own page."); return; }
                if (req.HttpMethod == "GET" && (path == "/" || path == "/index.html")) Send(res, 200, "text/html; charset=utf-8", Page());
                else if (req.HttpMethod == "GET" && path == "/api/world") Send(res, 200, "application/json", WorldJson.Serialize(WorldJson.Parse(worldJson)));
                else if (req.HttpMethod == "GET" && path == "/api/defaults") Send(res, 200, "application/json", Defaults());
                else if (req.HttpMethod == "GET" && path == "/api/samples") Send(res, 200, "application/json", JsonSerializer.Serialize(Samples()));
                else if (req.HttpMethod == "GET" && path == "/api/scenarios") Send(res, 200, "application/json", JsonSerializer.Serialize(Scenarios(), WorldJson.Options));
                else if (req.HttpMethod == "POST" && path == "/api/parse") Send(res, 200, "application/json", WorldJson.Serialize(WorldJson.Parse(Body(req))));
                else if (req.HttpMethod == "POST" && path == "/api/edit") Send(res, 200, "application/json", WorldJson.Serialize(Edit(JsonSerializer.Deserialize<EditRequest>(Body(req), WorldJson.Options))));
                else if (req.HttpMethod == "POST" && (path == "/api/run" || path == "/api/report"))
                {
                    var run = JsonSerializer.Deserialize<RunRequest>(Body(req), WorldJson.Options);
                    int days = Math.Max(1, Math.Min(3650, run.Days)); World world; Ensemble many = null;
                    if (run.Runs > 1) { many = Ensemble.Run(run.World ?? throw new ArgumentException("No world given."), days, Math.Min(100, run.Runs), run.Seed); world = many.First; }
                    else { world = World.FromDefinition(run.World, run.Seed); world.KeepHistory = true; world.Run(days); }
                    if (path == "/api/report") Send(res, 200, "text/html; charset=utf-8", Report.Html(world, many));
                    else Send(res, 200, "application/json", Report.DataJson(world, many));
                }
                else if (req.HttpMethod == "POST" && path.StartsWith("/api/live/")) Send(res, 200, "application/json", JsonSerializer.Serialize(Live(path.Substring(10), JsonSerializer.Deserialize<LiveSession.Request>(Body(req), WorldJson.Options)), WorldJson.Options));
                else Send(res, 404, "text/plain", "not found");
            }
            catch (WorldValidationException e) { Send(res, 400, "application/json", JsonSerializer.Serialize(new { errors = e.Errors })); }
            catch (ConservationException e) { Send(res, 500, "application/json", JsonSerializer.Serialize(new { errors = new[] { "Conservation violated: " + e.Message } })); }
            catch (Exception e) when (e is JsonException || e is ArgumentException || e is KeyNotFoundException || e is InvalidOperationException)
            {
                Send(res, 400, "application/json", JsonSerializer.Serialize(new { errors = new[] { e.Message } }));
            }
        }

        /// <summary>The engine's default settings, and those of every part that can be switched on.</summary>
        static string Defaults()
        {
            var s = new SettingsDefinition();
            return JsonSerializer.Serialize(new
            {
                settings = s,
                modules = new { housing = new HousingSettingsDefinition(), politics = new PoliticsSettingsDefinition(), currencies = new CurrencySettingsDefinition(), knowledge = new KnowledgeSettingsDefinition(), partners = new PartnerSettingsDefinition(), war = s.War, randomEvents = s.RandomEvents },
            }, WorldJson.Options);
        }

        readonly Dictionary<string, LiveSession> live = new Dictionary<string, LiveSession>();

        /// <summary>Starts a live world or passes a request to one. Only the four most recently used are kept.</summary>
        object Live(string action, LiveSession.Request q)
        {
            LiveSession s;
            if (action == "start")
            {
                s = new LiveSession(q.World, q.Seed);
                lock (live) { live[s.Id] = s; while (live.Count > 4) live.Remove(live.Values.OrderBy(x => x.Used).First().Id); }
            }
            else lock (live) if (q?.Id == null || !live.TryGetValue(q.Id, out s)) throw new ArgumentException("This live run has ended. Start it again.");
            return s.Handle(action, q);
        }

        public sealed class RunRequest
        {
            public WorldDefinition World { get; set; }
            public int Days { get; set; } = 365;
            public ulong? Seed { get; set; }
            /// <summary>How many seeds to run at once (1 to 100); more than 1 adds likely ranges to the report.</summary>
            public int Runs { get; set; } = 1;
        }

        /// <summary>A change to the world's shape: add or remove a town or a nation. The generator fills in the rest.</summary>
        public sealed class EditRequest
        {
            public WorldDefinition World { get; set; }
            /// <summary>addTown, addNation, removeTown or removeNation.</summary>
            public string Op { get; set; }
            public string Nation { get; set; }
            public string Town { get; set; }
            public string Name { get; set; }
            public int Population { get; set; }
            public string Template { get; set; }
            public List<WorldGenerator.TownSpec> Towns { get; set; }
        }

        public static WorldDefinition Edit(EditRequest q)
        {
            if (q?.World == null) throw new ArgumentException("No world given.");
            var d = q.World;
            switch (q.Op)
            {
                case "addTown": WorldGenerator.AddTown(d, q.Nation, q.Population, q.Name, q.Template); break;
                case "addNation": WorldGenerator.AddNation(d, q.Name, q.Towns, q.Template); break;
                case "removeTown": WorldGenerator.RemoveTown(d, q.Town); break;
                case "removeNation": WorldGenerator.RemoveNation(d, q.Nation); break;
                default: throw new ArgumentException("op must be addTown, addNation, removeTown or removeNation.");
            }
            WorldGenerator.Check(d);
            return d;
        }

        static string Body(HttpListenerRequest req) { using (var r = new StreamReader(req.InputStream, Encoding.UTF8)) return r.ReadToEnd(); }

        static void Send(HttpListenerResponse res, int code, string type, string body)
        {
            try
            {
                var bytes = Encoding.UTF8.GetBytes(body);
                res.StatusCode = code; res.ContentType = type; res.ContentLength64 = bytes.Length;
                res.Headers["Cache-Control"] = "no-store";
                res.OutputStream.Write(bytes, 0, bytes.Length);
                res.OutputStream.Close();
            }
            catch (Exception e) when (e is HttpListenerException || e is InvalidOperationException || e is ObjectDisposedException || e is ProtocolViolationException) { } // the client went away or the Studio is stopping
        }

        static string Page()
            => Resource("studio.html").Replace("/*REPORT_CSS*/", Report.Css).Replace("/*REPORT_JS*/", Report.Script).Replace("/*LIVE_CSS*/", Resource("live.css")).Replace("/*LIVE_JS*/", Resource("live.js"));

        List<Dictionary<string, string>> Samples()
        {
            var list = new List<Dictionary<string, string>>();
            if (worldPath != null) list.Add(new Dictionary<string, string> { ["id"] = "file", ["name"] = Path.GetFileName(worldPath) + " (your file)", ["json"] = WorldJson.Serialize(WorldJson.Parse(worldJson)) });
            foreach (var name in ResourceNames().Where(n => n.StartsWith("samples/") && n.EndsWith("/world.json")).OrderBy(n => n.Contains("/riverland/") ? 0 : n.Contains("/five-nations/") ? 1 : n.Contains("/border-war/") ? 2 : n.Contains("/oil-shock-1973/") ? 3 : 4))
            {
                string id = name.Split('/')[1];
                list.Add(new Dictionary<string, string> { ["id"] = id, ["name"] = id + " (sample)", ["json"] = WorldJson.Serialize(WorldJson.Parse(Resource(name))) });
            }
            return list;
        }

        /// <summary>Bundled scenarios plus any in a "scenarios" folder next to the loaded world file.</summary>
        List<ScenarioInfo> Scenarios()
        {
            var list = new List<ScenarioInfo>();
            if (worldPath != null)
            {
                string dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(worldPath)) ?? ".", "scenarios");
                if (Directory.Exists(dir))
                    foreach (var f in Directory.GetFiles(dir, "*.json").OrderBy(f => f, StringComparer.Ordinal))
                        list.Add(Info("file", "local/" + Path.GetFileName(f), File.ReadAllText(f)));
            }
            foreach (var name in ResourceNames().Where(n => n.Contains("/scenarios/") && n.EndsWith(".json")))
                list.Add(Info(name.Split('/')[1], name.Split('/')[1] + "/" + Path.GetFileName(name), Resource(name)));
            return list.Where(s => s != null).GroupBy(s => s.World + "|" + s.Name + "|" + s.Description).Select(g => g.First()).ToList();
        }

        public sealed class ScenarioInfo
        {
            public string World { get; set; }
            public string File { get; set; }
            public string Name { get; set; }
            public string Description { get; set; }
            public List<EventDefinition> Events { get; set; }
            public List<GoalDefinition> Goals { get; set; }
        }

        static ScenarioInfo Info(string world, string file, string json)
        {
            try
            {
                var sc = JsonSerializer.Deserialize<ScenarioDefinition>(json, WorldJson.Options);
                return new ScenarioInfo { World = world, File = file, Name = sc.Name ?? file, Description = sc.Description, Events = sc.Events, Goals = sc.Goals };
            }
            catch (JsonException) { return null; }
        }

        static IEnumerable<string> ResourceNames()
            => Assembly.GetExecutingAssembly().GetManifestResourceNames().Select(n => n.Replace('\\', '/')).OrderBy(n => n, StringComparer.Ordinal);

        internal static string Resource(string name)
        {
            var asm = Assembly.GetExecutingAssembly();
            string real = asm.GetManifestResourceNames().FirstOrDefault(n => n.Replace('\\', '/') == name) ?? throw new FileNotFoundException("Embedded resource missing: " + name);
            using (var s = asm.GetManifestResourceStream(real)) using (var r = new StreamReader(s)) return r.ReadToEnd();
        }

        /// <summary>Runs the studio until Enter is pressed (or forever when there is no console input).</summary>
        public static int Command(string[] args, TextWriter o, TextWriter e)
        {
            string path = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
            int port = 5170;
            int i = Array.IndexOf(args, "--port");
            if (i >= 0 && (i + 1 >= args.Length || !int.TryParse(args[i + 1], out port))) { e.WriteLine("--port needs a number."); return 1; }
            if (path != null && !File.Exists(path)) { e.WriteLine("File not found: " + path); return 1; }
            using (var studio = new Studio(path, port))
            {
                try { studio.Start(); }
                catch (HttpListenerException ex) { e.WriteLine("Could not listen on " + studio.Url + ": " + ex.Message + "\nTry another port: econoline studio --port 5171"); return 1; }
                o.WriteLine("Econoline Studio is running at " + studio.Url);
                o.WriteLine("It only listens on this computer. Press Enter (or Ctrl+C) to stop.");
                if (Array.IndexOf(args, "--no-open") < 0) OpenBrowser(studio.Url);
                if (Console.IsInputRedirected) Thread.Sleep(Timeout.Infinite); else Console.ReadLine();
            }
            return 0;
        }

        static void OpenBrowser(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { /* no browser available: the URL is printed */ }
        }
    }
}
