using System.Text.Json;

// Diagnostic self-tests for durable preferences, HTTPS redirect validation and
// controlled holder modes used by the permanent test suite.
static class ResilienceTests
{
    static void WriteReport(string path, object report)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(path, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }),
            new UTF8Encoding(false));
    }

    static int Result(string caseName, string output, bool passed, string detail)
    {
        WriteReport(output, new { @case = caseName, passed, detail });
        return passed ? 0 : 1;
    }

    public static int RunCase(string caseName, string output)
    {
        string work = Path.Combine(Path.GetTempPath(), "DiscForgeResilience-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(work);
        try
        {
            switch (caseName)
            {
                case "preferences_atomic":
                {
                    string path = Path.Combine(work, "preferences.json");
                    PreferencesStore.SaveAtomic(path, "{\"value\":\"old\"}");
                    string first = File.ReadAllText(path);
                    PreferencesStore.SaveAtomic(path, "{\"value\":\"new\"}");
                    string second = File.ReadAllText(path);
                    bool ok = first == "{\"value\":\"old\"}" && second == "{\"value\":\"new\"}"
                        && JsonDocument.Parse(second).RootElement.GetProperty("value").GetString() == "new"
                        && Directory.GetFiles(work, "*.tmp").Length == 0;
                    return Result(caseName, output, ok, "atomic write/read valid");
                }
                case "preferences_concurrent":
                {
                    string path = Path.Combine(work, "preferences.json");
                    PreferencesStore.SaveAtomic(path, "{\"writer\":-1}");
                    var tasks = new List<Task>();
                    for (int i = 0; i < 12; i++)
                    {
                        int value = i;
                        tasks.Add(Task.Run(() =>
                            PreferencesStore.SaveAtomic(path, JsonSerializer.Serialize(new
                            { writer = value, payload = new string('x', 4096) }))));
                    }
                    Task.WaitAll(tasks.ToArray());
                    string text = File.ReadAllText(path);
                    using var doc = JsonDocument.Parse(text);
                    bool ok = doc.RootElement.TryGetProperty("writer", out var writer)
                        && writer.GetInt32() >= 0 && Directory.GetFiles(work, "*.tmp").Length == 0;
                    return Result(caseName, output, ok, "valid JSON after 12 concurrent writers");
                }
                case "preferences_write_failure":
                {
                    string path = Path.Combine(work, "preferences.json");
                    PreferencesStore.SaveAtomic(path, "{\"value\":\"preserved\"}");
                    bool threw = false;
                    try
                    {
                        PreferencesStore.SaveAtomic(path, "{\"value\":\"broken\"}", stream =>
                        {
                            byte[] partial = Encoding.UTF8.GetBytes("{\"value\":\"part");
                            stream.Write(partial, 0, partial.Length);
                            throw new IOException("Simulated write failure");
                        });
                    }
                    catch (IOException) { threw = true; }
                    bool unchanged = File.ReadAllText(path) == "{\"value\":\"preserved\"}"
                        && Directory.GetFiles(work, "*.tmp").Length == 0;
                    bool readOnlyThrew = false;
                    File.SetAttributes(path, FileAttributes.ReadOnly);
                    try
                    {
                        try { PreferencesStore.SaveAtomic(path, "{\"value\":\"replace\"}"); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { readOnlyThrew = true; }
                    }
                    finally { File.SetAttributes(path, FileAttributes.Normal); }
                    bool ok = threw && unchanged && readOnlyThrew
                        && File.ReadAllText(path) == "{\"value\":\"preserved\"}";
                    return Result(caseName, output, ok, "partial write and read-only target preserved old file");
                }
                case "preferences_disk_full":
                {
                    string path = Path.Combine(work, "preferences.json");
                    PreferencesStore.SaveAtomic(path, "{\"value\":\"original\"}");
                    bool threw = false;
                    try
                    {
                        PreferencesStore.SaveAtomic(path, "{\"value\":\"new\"}", stream =>
                        {
                            byte[] partial = Encoding.UTF8.GetBytes("{\"value\":");
                            stream.Write(partial, 0, partial.Length);
                            throw new IOException("There is not enough space on the disk. (simulated)",
                                new System.ComponentModel.Win32Exception(0x70));
                        });
                    }
                    catch (IOException ex) { threw = ex.Message.Contains("space"); }
                    bool ok = threw && File.ReadAllText(path) == "{\"value\":\"original\"}"
                        && Directory.GetFiles(work, "*.tmp").Length == 0;
                    return Result(caseName, output, ok, "simulated disk-full preserved old preferences and cleaned temp");
                }
                case "http_redirect_https_allowed":
                {
                    var current = new Uri("https://example.test/dir/a");
                    var target = HttpData.ValidateRedirect(current, "/b");
                    var absolute = HttpData.ValidateRedirect(current, "https://other.test/x");
                    bool ok = target.Scheme == Uri.UriSchemeHttps && target.AbsoluteUri == "https://example.test/b"
                        && absolute.AbsoluteUri == "https://other.test/x";
                    return Result(caseName, output, ok, target.AbsoluteUri);
                }
                case "http_redirect_http_blocked":
                {
                    bool blocked = false;
                    try { HttpData.ValidateRedirect(new Uri("https://example.test/a"), "http://example.test/b"); }
                    catch (IOException ex) { blocked = ex.Message.Contains("non-HTTPS"); }
                    return Result(caseName, output, blocked, "HTTP redirect blocked before request");
                }
                case "http_redirect_file_blocked":
                {
                    bool fileBlocked = false, schemeBlocked = false, credsBlocked = false;
                    try { HttpData.ValidateRedirect(new Uri("https://example.test/a"), "file:///C:/Windows/win.ini"); }
                    catch (IOException) { fileBlocked = true; }
                    try { HttpData.ValidateRedirect(new Uri("https://example.test/a"), "ftp://example.test/b"); }
                    catch (IOException) { schemeBlocked = true; }
                    try { HttpData.ValidateRedirect(new Uri("https://example.test/a"), "https://user:pass@example.test/b"); }
                    catch (IOException) { credsBlocked = true; }
                    return Result(caseName, output, fileBlocked && schemeBlocked && credsBlocked,
                        $"file={fileBlocked} ftp={schemeBlocked} creds={credsBlocked}");
                }
                case "http_initial_non_https_blocked":
                {
                    bool httpBlocked = false, fileBlocked = false;
                    try { HttpData.DownloadAsync("http://example.test/x", 1024).GetAwaiter().GetResult(); }
                    catch (IOException ex) { httpBlocked = ex.Message.Contains("HTTPS"); }
                    try { HttpData.DownloadAsync("file:///C:/Windows/win.ini", 1024).GetAwaiter().GetResult(); }
                    catch (IOException ex) { fileBlocked = ex.Message.Contains("HTTPS"); }
                    return Result(caseName, output, httpBlocked && fileBlocked,
                        $"http={httpBlocked} file={fileBlocked}");
                }
                default:
                    return Result(caseName, output, false, "unknown resilience test case");
            }
        }
        catch (Exception ex)
        {
            return Result(caseName, output, false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (Exception) { }
        }
    }

    public static int RunStagingHolder(string output, int seconds)
    {
        using var lease = StagedInvocation.CreateHeldTestWorkspace(out string rootKind);
        WriteReport(output, new
        {
            root_kind = rootKind,
            root = lease.Root,
            workspace = lease.Workspace,
            ascii = lease.Workspace.All(c => c <= 0x7F),
            exists = Directory.Exists(lease.Workspace)
        });
        Thread.Sleep(Math.Clamp(seconds, 1, 120) * 1000);
        return 0;
    }

    public static int RunJobHolder(string output, int seconds)
    {
        try
        {
            var start = new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Environment.SystemDirectory
            };
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add("ping -n 30 127.0.0.1 >nul");
            using var child = Process.Start(start);
            if (child == null)
            {
                WriteReport(output, new { child_pid = 0, assigned = false, detail = "child did not start" });
                return 1;
            }
            bool assigned = ChildProcessJob.Assign(child);
            WriteReport(output, new { child_pid = child.Id, assigned, detail = "child assigned to job object" });
            Thread.Sleep(Math.Clamp(seconds, 1, 120) * 1000);
            try { if (!child.HasExited) child.Kill(true); } catch (Exception) { }
            return assigned ? 0 : 1;
        }
        catch (Exception ex)
        {
            WriteReport(output, new { child_pid = 0, assigned = false, detail = ex.Message });
            return 1;
        }
    }
}
