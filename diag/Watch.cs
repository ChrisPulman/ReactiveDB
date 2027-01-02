#!/usr/bin/env dotnet
#:property TargetFramework=net11.0-windows
#:property UseWPF=true
#:property PublishAot=false
#:property AllowUnsafeBlocks=true
#:property ImplicitUsings=enable
#:property Nullable=enable
#:property RunAnalyzers=false
#:property ManagePackageVersionsCentrally=false
#:include ../scripts/UiFileUsers.cs

// Temporary diagnosis: reports from inside a hosted runner to a check run, because the log is lost with the machine.
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ReactiveDB.Verification;

var output = args[0];
var stop = args[1];
var poll = args[2] == "poll";
string Env(string n) => Environment.GetEnvironmentVariable(n) ?? throw new InvalidOperationException(n);
var gate = new Lock();
var events = new List<string>();
var urgent = new SemaphoreSlim(0);
var dirty = true;
var phase = "start";
var msiTail = "";
void Add(string text, bool now = false)
{
    lock (gate) { events.Add($"{DateTime.UtcNow:HH:mm:ss.fff} {text}"); dirty = true; }
    Console.WriteLine($"{DateTime.UtcNow:HH:mm:ss.fff} {text}");
    if (now) urgent.Release();
}

using var http = new HttpClient { BaseAddress = new($"https://api.github.com/repos/{Env("GITHUB_REPOSITORY")}/"), Timeout = TimeSpan.FromSeconds(10) };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Env("GH_TOKEN"));
http.DefaultRequestHeaders.UserAgent.ParseAdd("installer-diagnosis");
http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
async Task<JsonNode?> Send(HttpMethod method, string path, JsonObject body)
{
    using var request = new HttpRequestMessage(method, path) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
    using var response = await http.SendAsync(request);
    var text = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode) { Console.WriteLine($"HTTP {(int)response.StatusCode} {text}"); return null; }
    return JsonNode.Parse(text);
}

JsonObject Output()
{
    lock (gate)
    {
        var list = string.Join('\n', events);
        if (list.Length > 42000) list = list[..6000] + "\n...\n" + list[^35000..];
        var text = "```\n" + list + "\n```\nMSI log tail\n```\n" + msiTail + "\n```";
        dirty = false;
        return new JsonObject { ["title"] = phase.Length > 200 ? phase[..200] : phase, ["summary"] = $"updated {DateTime.UtcNow:HH:mm:ss.fff}", ["text"] = text };
    }
}

var created = await Send(HttpMethod.Post, "check-runs", new JsonObject
{
    ["name"] = Env("DIAG_NAME"), ["head_sha"] = Env("GITHUB_SHA"), ["status"] = "in_progress", ["output"] = Output(),
});
var id = created?["id"]!.GetValue<long>() ?? 0;

Console.CancelKeyPress += (_, e) => { e.Cancel = true; Add($"CONSOLE {e.SpecialKey} received by the watcher", true); };
var done = new CancellationTokenSource();

// Querying is faster than a subscription, which Windows delivers in batches of one second.
foreach (var (log, filter) in new[]
{
    ("Application", "*[System[Provider[@Name='Microsoft-Windows-RestartManager' or @Name='MsiInstaller' or @Name='Application Error' or @Name='Windows Error Reporting']]]"),
    ("System", "*"),
    ("Microsoft-Windows-Windows Defender/Operational", "*"),
})
{
    new Thread(() =>
    {
        long last = 0;
        try { using var r = new EventLogReader(new EventLogQuery(log, PathType.LogName, "*") { ReverseDirection = true }); using var e = r.ReadEvent(); last = e?.RecordId ?? 0; } catch (Exception x) { Add($"LOG {log}: {x.Message}"); return; }
        while (!done.IsCancellationRequested)
        {
            try
            {
                using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, filter.Replace("*[System[", $"*[System[(EventRecordID > {last}) and ").Replace("RecordIdOnly", "") is var q && q == "*" ? $"*[System[EventRecordID > {last}]]" : q));
                while (reader.ReadEvent() is { } r)
                {
                    using (r)
                    {
                        last = Math.Max(last, r.RecordId ?? 0);
                        string text;
                        try { text = r.FormatDescription() ?? string.Join(" | ", r.Properties.Select(p => p.Value)); } catch (Exception x) { text = x.Message; }
                        text = text.ReplaceLineEndings(" ");
                        Add($"EVENT {r.TimeCreated?.ToUniversalTime():HH:mm:ss.fff} {r.ProviderName} {r.Id}: {(text.Length > 400 && r.Id is not (1116 or 1117) ? text[..200] : text)}", r.Id is 1116 or 1117 || r.ProviderName.Contains("RestartManager") && r.Id > 10001);
                    }
                }
            }
            catch (Exception x) { Add($"LOG {log}: {x.Message}"); Thread.Sleep(2000); }
            Thread.Sleep(50);
        }
    }) { IsBackground = true }.Start();
}

// The exit codes of GitHub's own programs show how they ended. 0xC000013A is Ctrl+C.
foreach (var p in Process.GetProcesses())
{
    var n = p.ProcessName;
    if (!n.StartsWith("prov", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("Runner.") && !n.StartsWith("hosted-compute")) { p.Dispose(); continue; }
    try
    {
        var when = p.StartTime.ToUniversalTime();
        _ = p.SafeHandle;
        Add($"AGENT {n}:{p.Id} session {p.SessionId} started {when:HH:mm:ss}");
        new Thread(() => { p.WaitForExit(); Add($"EXIT {n}:{p.Id} code 0x{p.ExitCode:X8} at {p.ExitTime.ToUniversalTime():HH:mm:ss.fff}", true); }) { IsBackground = true }.Start();
    }
    catch (Exception x) { Add($"AGENT {n}:{p.Id} {x.Message}"); }
}

var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ReactiveDB");
var processes = new Thread(() =>
{
    var known = new Dictionary<int, string>();
    var first = true;
    while (!done.IsCancellationRequested)
    {
        var seen = new Dictionary<int, string>();
        foreach (var p in Process.GetProcesses()) { using (p) { try { seen[p.Id] = p.ProcessName; } catch { } } }
        if (first) Add("PROCESSES " + string.Join(", ", seen.Select(p => $"{p.Value}:{p.Key}")));
        else
        {
            foreach (var (key, name) in known)
                if (!seen.TryGetValue(key, out var n) || n != name)
                    Add($"GONE {name}:{key}", name.StartsWith("provj", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Runner", StringComparison.OrdinalIgnoreCase) || name.Contains("compute", StringComparison.OrdinalIgnoreCase));
            foreach (var (key, name) in seen)
                if (!known.TryGetValue(key, out var n) || n != name) Add($"NEW {name}:{key}");
        }

        first = false;
        known = seen;
        Thread.Sleep(60);
    }
}) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
processes.Start();

if (poll)
{
    new Thread(() =>
    {
        var last = "";
        while (!done.IsCancellationRequested)
        {
            try
            {
                var paths = Directory.Exists(folder) ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories) : [];
                var users = paths.Length == 0 ? "" : string.Join(", ", UiFileUsers.Read(paths).Where(u => u.Id != Environment.ProcessId).Select(u => $"{u.Name}:{u.Id}").Order());
                if (users != last) { Add($"USERS [{users}]"); last = users; }
            }
            catch (Exception x) { Add($"USERS error {x.Message}"); }
            Thread.Sleep(100);
        }
    }) { IsBackground = true }.Start();
}

var logs = new Dictionary<string, int>();
long read = 0;
new Thread(() =>
{
    while (!done.IsCancellationRequested)
    {
        try
        {
            if (File.Exists(output))
            {
                using var s = new FileStream(output, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                s.Position = read;
                var bytes = new byte[s.Length - read];
                s.ReadExactly(bytes);
                var end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
                read += end;
                foreach (var line in Encoding.UTF8.GetString(bytes, 0, end).Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var l = line.TrimEnd();
                    if (l.Length > 260) l = l[..260];
                    if (l.StartsWith('[')) phase = l;
                    Add("CHECK " + l);
                }
            }
        }
        catch (IOException) { }

        try
        {
            foreach (var file in new DirectoryInfo(Path.GetTempPath()).EnumerateFiles("????????.???").Where(f => f.LastWriteTimeUtc > DateTime.UtcNow.AddMinutes(-1)))
            {
                using var s = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(s, Encoding.Unicode);
                var text = reader.ReadToEnd();
                if (!text.Contains("Verbose logging started")) continue;
                var lines = text.Split('\n');
                _ = logs.TryGetValue(file.FullName, out var from);
                for (var i = from; i < lines.Length - 1; i++)
                    if (lines[i].Contains("RESTART MANAGER", StringComparison.OrdinalIgnoreCase) || lines[i].Contains("Doing action: InstallValidate") || lines[i].Contains("Doing action: RemoveExistingProducts") || lines[i].Contains("MainEngineThread is returning"))
                        Add("MSI " + lines[i].Trim());
                logs[file.FullName] = Math.Max(from, lines.Length - 1);
                lock (gate) { var tail = text.Length > 9000 ? text[^9000..] : text; if (tail != msiTail) { msiTail = tail; dirty = true; } }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Thread.Sleep(100);
    }
}) { IsBackground = true }.Start();

while (!File.Exists(stop))
{
    _ = await urgent.WaitAsync(phase.StartsWith("[2027") ? 3000 : 20000);
    while (urgent.Wait(0)) { }
    try { _ = await Send(HttpMethod.Patch, $"check-runs/{id}", new JsonObject { ["output"] = Output() }); } catch (Exception x) { Add($"SEND {x.Message}"); }
}

done.Cancel();
await Task.Delay(300);
var result = File.ReadAllText(stop).Trim();
Add($"RESULT {result}");
var final = Output();
final["title"] = result == "0" ? "PASSED" : $"FAILED {result}";
_ = await Send(HttpMethod.Patch, $"check-runs/{id}", new JsonObject { ["status"] = "completed", ["conclusion"] = result == "0" ? "success" : "failure", ["output"] = final });
return 0;
