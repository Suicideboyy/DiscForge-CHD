using Microsoft.UI.Dispatching;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            CrashReporter.Initialize();
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            // P1.1: bounded extraction dictionary limits, once at startup, before any
            // archive is opened (GUI and every CLI test entry point share this process).
            ExtractionMemoryPolicy.ApplyAtStartup();
            if (Int32.TryParse(Environment.GetEnvironmentVariable("CHDOPT_TEST_EXTRACT_DELAY_MS"),
                out int testDelay))
                ArchiveReader.TestChunkDelayMs = Math.Clamp(testDelay, 0, 1000);
            if (args.Length == 3 && args[0] == "--preview-test")
            {
                string temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[2])), "preview-work");
                var lines = new List<string>();
                var session = new ConversionSession(new EncoderSettings { Online = true }, lines.Add, temporary);
                session.PreviewArchiveAsync(args[1], temporary, new FileInfo(args[1]).Length)
                    .GetAwaiter().GetResult();
                File.WriteAllLines(args[2], lines);
                return Directory.Exists(temporary) ? 1 : 0;
            }
            if (args.Length == 2 && args[0] == "--tools-test")
            {
                BundledTools.Stage(new EncoderSettings { ChdmanPath = args[1] });
                return BundledTools.Selection != null && File.Exists(BundledTools.ActiveExecutablePath) ? 0 : 1;
            }
            if (args.Length == 2 && args[0] == "--tool-selection-test")
                return ChdmanSelectorTests.Run(args[1]);
            if (args.Length == 3 && args[0] == "--resilience-test")
                return ResilienceTests.RunCase(args[1], args[2]);
            if (args.Length == 3 && args[0] == "--staging-holder-test")
                return ResilienceTests.RunStagingHolder(args[1], Int32.Parse(args[2], CultureInfo.InvariantCulture));
            if (args.Length == 3 && args[0] == "--job-holder-test")
                return ResilienceTests.RunJobHolder(args[1], Int32.Parse(args[2], CultureInfo.InvariantCulture));
            if (args.Length == 3 && args[0] == "--archive-test")
            {
                BundledTools.Stage();
                Directory.CreateDirectory(args[2]);
                var messages = new List<string>();
                var reader = new ArchiveReader(messages.Add);
                reader.ListAsync(args[1], args[2]).GetAwaiter().GetResult();
                reader.ExtractAsync(args[1], args[2]).GetAwaiter().GetResult();
                File.WriteAllLines(args[2] + ".log", messages);
                return 0;
            }
            if (args.Length == 3 && args[0] == "--report-test")
            {
                File.Copy(IssueReport.Create(args[1]), args[2], true);
                return new FileInfo(args[2]).Length <= IssueReport.MaxBytes ? 0 : 1;
            }
            if (args.Length >= 3 && args[0] == "--p10-test")
                return P10Tests.Run(args[1], args[2]);
            if (args.Length >= 3 && args[0] == "--p11-test")
                return P11Tests.Run(args[1], args[2], args.Length >= 4 ? args[3] : "");
            if (args.Length >= 3 && args[0] == "--p12-test")
                return P12Tests.Run(args[1], args[2]);
            if (args.Length >= 3 && args[0] == "--p13-test")
                return P13Tests.Run(args[1], args[2]);
            if (args.Length >= 3 && args[0] == "--p15-test")
                return P15Tests.Run(args[1], args[2]);
            if (args.Length >= 3 && args[0] == "--p161-test")
                return P161Tests.Run(args[1], args[2]);
            if (args.Length >= 3 && args[0] == "--p162-test")
                return P162Tests.Run(args[1], args[2]);
            if (args.Length >= 3 && args[0] == "--p17-test")
                return P17Tests.Run(args[1], args[2]);
            if (args.Length >= 3 && args[0] == "--p18-test")
                return P18Tests.Run(args[1], args[2]);
            if (args.Length == 4 && args[0] == "--p12-live")
            {
                int exit = 1;
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    var result = OnlineServices.Metadata.LookupAsync(
                        new GameQuery(args[1], args[2], ""), timeout.Token).GetAwaiter().GetResult();
                    File.WriteAllText(args[3], JsonData.Write(result), new UTF8Encoding(false));
                    exit = result.Status == LookupStatus.Identified ? 0 : 1;
                }
                catch (Exception ex)
                {
                    try
                    {
                        File.WriteAllText(args[3], JsonData.Write(new Dictionary<string, object>
                        {
                            ["status"] = "error", ["detail"] = ex.Message
                        }), new UTF8Encoding(false));
                    }
                    catch (Exception) { }
                    exit = 1;
                }
                finally { OnlineServices.Shutdown(); }
                return exit;
            }
            if (args.Length >= 3 && args[0] == "--queue-test")
                return RunQueueTest(args);
            if (args.Length >= 3 && args[0] == "--queue-files-test")
                return RunQueueFilesTest(args);
            if (args.Length == 4 && args[0] == "--profile-test")
                return RunProfileTest(args[1], args[2], args[3]);
            if (args.Length == 4 && args[0] == "--manual-test")
                return RunManualTest(args[1], args[2], args[3]);
            if (args.Length >= 4 && args[0] == "--run-queue-test")
                return RunExplicitQueueTest(args);
            if (args.Length == 4 && (args[0] is "--run-test" or "--stop-test" or "--delete-test" or "--cancel-test" or "--auto-test" or "--legacy-test"))
                return RunTest(args);
            if (args.Length == 3 && (args[0] is "--cover-test" or "--cover-test-ps1"))
            {
                int exitCode = 3;
                try
                {
                    string platform = args[0] == "--cover-test-ps1" ? "PS1" : "PS2";
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                    var result = OnlineServices.Covers.LoadBySerialAsync(args[1], platform, timeout.Token)
                        .GetAwaiter().GetResult();
                    if (result?.Status == CoverStatus.Loaded && result.Bytes is { Length: > 0 })
                    {
                        File.WriteAllBytes(args[2], result.Bytes);
                        exitCode = 0;
                    }
                }
                catch (Exception)
                {
                    exitCode = 3;
                }
                finally
                {
                    OnlineServices.Shutdown();
                }
                return exitCode;
            }
            using var mutex = new Mutex(true, AppPaths.InstanceMutexName, out bool created);
            if (!created)
                return 1;
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(parameters =>
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
                _ = new DiscForge.DesktopApp(args);
            });
            return 0;
        }
        catch (Exception ex)
        {
            CrashReporter.Record(ex, "Program.Main");
            return 1;
        }
    }

    static int RunQueueTest(string[] args)
    {
        try
        {
            BundledTools.Stage();
            string target = Path.GetFullPath(args[1]);
            List<QueueItem> items;
            if (File.Exists(target))
            {
                items = QueueAnalyzer.AnalyzeFiles(new[] { target }, "", "");
            }
            else
            {
                items = QueueAnalyzer.AnalyzeFolder(target, "", Path.Combine(target, "temp"));
            }
            string profileId = args.Length >= 4 ? args[3] : "";
            var report = new Dictionary<string, object>
            {
                ["count"] = items.Count,
                ["invalid"] = items.Count(i => !i.Valid),
                ["suggestedProfile"] = EncoderProfiles.Id(EncoderProfiles.SuggestProfile(items)),
                ["items"] = items.Select(i => new Dictionary<string, object>
                {
                    ["path"] = i.Path, ["name"] = i.Name, ["kind"] = i.Kind, ["format"] = i.Format,
                    ["size"] = i.Size, ["system"] = i.System, ["media"] = i.Media,
                    ["serial"] = i.Serial, ["valid"] = i.Valid, ["detail"] = i.DetailKey
                }).ToList()
            };
            if (profileId.Length > 0)
            {
                var kind = EncoderProfiles.Parse(profileId)
                    ?? throw new ArgumentException("Unknown profile: " + profileId);
                EncoderSettings manual = null;
                if (kind == EncoderProfileKind.Manual)
                {
                    manual = new EncoderSettings();
                    EncoderProfiles.SetManualSettings(manual, "Auto", "Auto", "v5",
                        "cdzs", "zstd", 19584, 4096, true, 1, 0);
                }
                var check = EncoderProfiles.CheckCompatibility(kind, items, manual);
                report["compatibility"] = new Dictionary<string, object>
                {
                    ["code"] = check.Code, ["blocked"] = check.Blocked,
                    ["recommendationId"] = check.RecommendationId
                };
            }
            string output = Path.GetFullPath(args[2]);
            string dir = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
            return 0;
        }
        catch (Exception ex)
        {
            CrashReporter.Record(ex, "RunQueueTest");
            return 1;
        }
    }

    static int RunQueueFilesTest(string[] args)
    {
        try
        {
            BundledTools.Stage();
            var files = args.Skip(2).ToList();
            var items = QueueAnalyzer.AnalyzeFiles(files, "", "");
            var canonical = QueueAnalyzer.CanonicalQueueFiles(files);
            var report = new Dictionary<string, object>
            {
                ["items"] = items.Select(i => new Dictionary<string, object>
                {
                    ["path"] = i.Path, ["name"] = i.Name, ["kind"] = i.Kind, ["format"] = i.Format,
                    ["size"] = i.Size, ["system"] = i.System, ["media"] = i.Media,
                    ["serial"] = i.Serial, ["valid"] = i.Valid, ["detail"] = i.DetailKey
                }).ToList(),
                ["canonical"] = canonical
            };
            string output = Path.GetFullPath(args[1]);
            string dir = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(output, JsonSerializer.Serialize(report,
                new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            return 0;
        }
        catch (Exception ex)
        {
            CrashReporter.Record(ex, "RunQueueFilesTest");
            return 1;
        }
    }

    static EncoderSettings BuildProfileSettings(string input, string output, string profileId, out string logDir)
    {
        var kind = EncoderProfiles.Parse(profileId) ?? throw new ArgumentException("Unknown profile: " + profileId);
        var settings = new EncoderSettings
        {
            Output = Path.GetFullPath(output),
            Online = false, Delete = false, Profile = EncoderProfiles.Id(kind),
            ChdmanPath = "", ThreadsAuto = true
        };
        string full = Path.GetFullPath(input);
        if (File.Exists(full))
        {
            settings.Input = Path.GetDirectoryName(full) ?? "";
            settings.QueueFiles = new List<string> { full };
            logDir = settings.Input;
        }
        else
        {
            settings.Input = full;
            logDir = full;
        }
        EncoderProfiles.ApplyPreset(settings, kind);
        return settings;
    }

    static int RunProfileTest(string input, string output, string profileId)
    {
        try
        {
            BundledTools.Stage();
            var settings = BuildProfileSettings(input, output, profileId, out string logDir);
            Directory.CreateDirectory(settings.Output);
            var lines = new List<string>();
            int code = Engine.Run(settings, line =>
            {
                lock (lines) lines.Add(line);
            }).GetAwaiter().GetResult();
            File.WriteAllLines(Path.Combine(logDir, "app-test.log"), lines, Encoding.UTF8);
            return code;
        }
        catch (Exception ex)
        {
            CrashReporter.Record(ex, "RunProfileTest");
            try
            {
                var settings = BuildProfileSettings(input, output, profileId, out string logDir);
                File.AppendAllText(Path.Combine(logDir, "app-test.log"), "ERROR: " + ex + Environment.NewLine);
            }
            catch (Exception) { }
            return 1;
        }
    }

    static int RunManualTest(string input, string output, string settingsPath)
    {
        try
        {
            BundledTools.Stage();
            using var doc = JsonDocument.Parse(File.ReadAllText(settingsPath));
            var root = doc.RootElement;
            string GetString(string name, string fallback) =>
                root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
                    ? v.GetString() ?? fallback : fallback;
            int GetInt(string name, int fallback) =>
                root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
                    ? (int)Math.Round(v.GetDouble()) : fallback;
            bool GetBool(string name, bool fallback) =>
                root.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? v.GetBoolean() : fallback;

            var settings = new EncoderSettings { Output = Path.GetFullPath(output), Online = false, Delete = false };
            string full = Path.GetFullPath(input);
            if (File.Exists(full))
            {
                settings.Input = Path.GetDirectoryName(full) ?? "";
                settings.QueueFiles = new List<string> { full };
            }
            else settings.Input = full;
            EncoderProfiles.SetManualSettings(settings, GetString("platform", "PS2"),
                GetString("media", "Auto"), GetString("version", "v5"),
                GetString("cdCodecs", "cdzs"), GetString("dvdCodecs", "zstd"),
                GetInt("cdHunk", 19584), GetInt("dvdHunk", 4096),
                GetBool("threadsAuto", true), GetInt("threads", Math.Max(1, MachineInfo.LogicalProcessors)),
                Math.Max(1, MachineInfo.LogicalProcessors));
            string manualError = EncoderProfiles.ValidateManual(settings);
            if (manualError.Length > 0)
            {
                File.WriteAllText(Path.Combine(settings.Input, "manual-test.log"),
                    "MANUAL_ERROR: " + manualError, Encoding.UTF8);
                return 3;
            }
            Directory.CreateDirectory(settings.Output);
            var lines = new List<string>();
            int code = Engine.Run(settings, line => { lock (lines) lines.Add(line); }).GetAwaiter().GetResult();
            File.WriteAllLines(Path.Combine(settings.Input, "manual-test.log"), lines, Encoding.UTF8);
            return code;
        }
        catch (Exception ex)
        {
            CrashReporter.Record(ex, "RunManualTest");
            return 1;
        }
    }

    static int RunExplicitQueueTest(string[] args)
    {
        try
        {
            BundledTools.Stage();
            string output = Path.GetFullPath(args[1]);
            var kind = EncoderProfiles.Parse(args[2]) ?? throw new ArgumentException("Unknown profile: " + args[2]);
            var files = args.Skip(3).Select(Path.GetFullPath).ToList();
            var settings = new EncoderSettings
            {
                Input = Path.GetDirectoryName(files[0]) ?? "",
                Output = output, Online = false, Delete = false,
                QueueFiles = files, ThreadsAuto = true
            };
            EncoderProfiles.ApplyPreset(settings, kind);
            Directory.CreateDirectory(settings.Output);
            var lines = new List<string>();
            int code = Engine.Run(settings, line => { lock (lines) lines.Add(line); }).GetAwaiter().GetResult();
            File.WriteAllLines(Path.Combine(output, "run-queue.log"), lines, Encoding.UTF8);
            return code;
        }
        catch (Exception ex)
        {
            CrashReporter.Record(ex, "RunExplicitQueueTest");
            return 1;
        }
    }

    static int RunTest(string[] args)
    {
        var settings = new EncoderSettings
        {
            Input = args[1],
            Output = args[2],
            Platform = args[3],
            AutoDetectSystem = args[0] == "--auto-test",
            Online = false,
            LegacyCompatibility = args[0] == "--legacy-test",
            Delete = args[0] == "--delete-test",
            Threads = Math.Min(4, Environment.ProcessorCount),
            ThreadsAuto = false
        };
        var lines = new List<string>();
        int code = Engine.Run(settings, line =>
        {
            lock (lines)
                lines.Add(line);
            if (args[0] == "--cancel-test" && (line.StartsWith("Stage:") || line.StartsWith("Etapa:")))
                Engine.CancelNow();
            if (args[0] == "--stop-test"
                && (line.StartsWith("Entry configuration:", StringComparison.Ordinal)
                    || line.StartsWith("Type:") || line.StartsWith("Tipo:")) && Engine.StopFile != null)
                File.WriteAllText(Engine.StopFile, "");
        }).GetAwaiter().GetResult();
        File.WriteAllLines(Path.Combine(settings.Input, "app-test.log"), lines, Encoding.UTF8);
        return code;
    }
}
