
sealed partial class ConversionSession
{
    // Publish the output only after encoding and verifying its integrity.
    async Task<string> Convert(string source, DiscInput media, string root, int index, int total,
        long packed, HashSet<string> outputs)
    {
        var game = Identify(source, media);
        try
        {
            ProgressStage(ProgressTracker.Preparing, null, true);
            Say("Analyzing: " + Path.GetFileName(source));
            string input = media.Path;
            bool ambiguousMedia = false;
            bool chd = MediaFiles.Extension(input) == ".chd";
            long original = new FileInfo(input).Length, oldHunk = 0;
            string folder = Path.Combine(_workingDirectory, "disc-" + (index + 1));
            Directory.CreateDirectory(folder);
            if (!chd)
            {
                ClassifyAndEnrich(game, input, media.CueText, root);
            }

            if (chd)
            {
                string info = await toolRunner.RequireSuccessAsync("chdman.exe", false, "info", "-i",
                    input).ConfigureAwait(false);
                oldHunk = MediaFiles.ReadInfoNumber(info, "Hunk Size");
                game.CurrentFormat = "CHD v" + MediaFiles.ReadInfoNumber(info, "File Version");
                long unit = MediaFiles.ReadInfoNumber(info, "Unit Size");
                game.Type = unit == 2448 || Regex.IsMatch(info, @"CHT2|CHTR|CHCD") ? "CD" : unit == 2048
                    || info.Contains("DVD ") ? "DVD" : "";
                if (game.Type.Length == 0)
                {
                    throw new IOException("CHD type is not recognized as CD/DVD.");
                }

                game.Detection = "CHD metadata";
                Say("Extracting: " + Path.GetFileName(input));
                ProgressStage(ProgressTracker.Extracting, 0);
                SetToolStage(ProgressTracker.Extracting);
                if (game.Type == "CD")
                {
                    input = Path.Combine(folder, "disc.cue");
                    await toolRunner.RequireSuccessAsync("chdman.exe", true, "extractcd", "-i", media.Path,
                        "-o", input, "-ob", Path.Combine(folder, "disc.bin")).ConfigureAwait(false);
                }
                else
                {
                    input = Path.Combine(folder, "disc.iso");
                    await toolRunner.RequireSuccessAsync("chdman.exe", true, "extractdvd", "-i", media.Path,
                        "-o", input).ConfigureAwait(false);
                }
                ClearToolStage();
                ProgressStage(ProgressTracker.Extracting, 1.0);
                ClassifyAndEnrich(game, input, null, folder);
            }
            else if (MediaFiles.Extension(input) == ".cue")
            {
                var refs = MediaFiles.ReadCueReferences(media.CueText, input, root);
                original = 0;
                foreach (string p in refs)
                {
                    FileSystemPaths.EnsureNoLinks(p);
                    var f = new FileInfo(p);
                    if (!f.Exists || f.Length == 0)
                    {
                        throw new IOException("Missing or empty track: " + p);
                    }

                    original += f.Length;
                }

                game.Type = "CD";
                game.CurrentSize = original;
                game.Detection = media.Path.EndsWith(" (reconstructed).cue",
                    StringComparison.OrdinalIgnoreCase)
                    ? "Reconstructed CUE descriptor" : "Original CUE descriptor";
            }
            else
            {
                int rawMode = MediaFiles.ReadRawMode(input);
                string mode;
                if (rawMode > 0)
                {
                    game.Type = "CD";
                    mode = "MODE" + rawMode + "/2352";
                    game.Detection = "RAW CD header: " + mode;
                }
                else if (original > 0 && original % 2048 == 0)
                {
                    mode = "MODE1/2048";
                    // Content detection always wins over provisional catalog metadata.
                    game.Type = QueueAnalyzer.DetectIsoMedia(game.System, 0, original);
                    if (game.Type.Length == 0) game.Type = "CD";
                    ambiguousMedia = game.System == "PS2";
                    game.Detection = "Content media: " + game.Type + " (" + original + " bytes)";
                    if (!string.IsNullOrWhiteSpace(game.Serial) && !string.IsNullOrWhiteSpace(game.Lookup))
                        game.Detection += " · serial " + game.Serial;
                }
                else
                {
                    throw new IOException(("Image has no recognizable 2048/2352-byte sectors. For "
                        + "multitrack/audio BIN images, provide the original CUE."));
                }

                if (!string.IsNullOrEmpty(_settings.ForceMedia) && game.Type != _settings.ForceMedia)
                {
                    if (ambiguousMedia && game.System == "PS2")
                    {
                        game.Type = _settings.ForceMedia;
                        game.Detection += " · manual override: " + game.Type;
                    }
                    else
                    {
                        throw new IOException("Selected media " + _settings.ForceMedia
                            + " does not match detected " + game.Type + ".");
                    }
                }

                if (game.Type == "CD")
                {
                    string relative = Uri.UnescapeDataString(new Uri(folder
                        + "\\").MakeRelativeUri(new Uri(input)).ToString()).Replace('/', '\\');
                    input = Path.Combine(folder, "disc.cue");
                    File.WriteAllText(input, "FILE \"" + relative + "\" BINARY\r\n  TRACK 01 " + mode
                        + "\r\n    INDEX 01 00:00:00\r\n", new UTF8Encoding(false));
                }
            }

            if (!string.IsNullOrEmpty(_settings.ForceMedia) && game.Type != _settings.ForceMedia)
            {
                throw new IOException("Selected media " + _settings.ForceMedia
                    + " does not match detected " + game.Type + ".");
            }

            if (game.System == "PS1" && game.Type != "CD")
            {
                throw new IOException("PS1 accepts only CD CHDs.");
            }

            string output = outputNaming.Build(game, source, media, index, total);
            if (_settings.LegacyCompatibility)
                output = Path.Combine(Path.GetDirectoryName(output),
                    Path.GetFileNameWithoutExtension(output) + " [CHD v4].chd");
            if (!outputs.Add(output))
            {
                throw new IOException("Two discs produced the same output name.");
            }

            if (await ValidExisting(output).ConfigureAwait(false))
            {
                game.Status = "ALREADY EXISTS";
                UpdateOutputFacts(game, output);
                Show(game);
                Say("Already exists: " + Path.GetFileName(output));
                return null;
            }

            int hunk = game.Type == "CD" ? _settings.CdHunk : _settings.DvdHunk;
            string codecs = game.Type == "CD" ? _settings.Cd : _settings.Dvd;
            if (_settings.LegacyCompatibility)
            {
                hunk = game.Type == "CD" ? 9792 : 2048;
                codecs = game.Type == "CD" ? "cdzl" : "zlib";
            }
            string encoderCommand = game.Type == "CD" ? "createcd" : "createdvd";
            int targetVersion = _settings.LegacyCompatibility ? 4 : 5;
            string entryConfiguration = ConfigurationLog.BuildEntry(_settings, game.Type, encoderCommand,
                targetVersion, codecs, hunk, _settings.LegacyCompatibility,
                ExtractionMemoryPolicy.CurrentLimitBytes, BundledTools.Selection);
            if (!string.Equals(entryConfiguration, lastEntryConfiguration, StringComparison.Ordinal))
            {
                lastEntryConfiguration = entryConfiguration;
                Say("Entry configuration: " + entryConfiguration);
            }
            Show(game);
            string candidate = Path.Combine(folder, "encoded.chd");
            Say("Compressing: " + game.Title);
            Say("Encoder: chdman " + encoderCommand + " -i " + Path.GetFileName(input) + " -o "
                + Path.GetFileName(candidate) + " -hs " + hunk + " -c " + codecs + " -np " + _settings.Threads);
            ProgressStage(ProgressTracker.Converting, 0);
            SetToolStage(ProgressTracker.Converting);
            await toolRunner.RequireSuccessAsync("chdman.exe", true, encoderCommand, "-i", input,
                "-o", candidate, "-hs", hunk.ToString(), "-c", codecs, "-np",
                _settings.Threads.ToString()).ConfigureAwait(false);
            ClearToolStage();
            ProgressStage(ProgressTracker.Converting, 1.0);
            // Write a real v4 container before checking and publishing the output.
            if (_settings.LegacyCompatibility)
            {
                string legacy = Path.Combine(folder, "compatible.chd");
                Say("Converting to CHD v4 / zlib: " + game.Title);
                ProgressStage(ProgressTracker.Converting, null, true); // v4 wrapper progress is not assumed
                SetToolStage(ProgressTracker.Converting);
                await toolRunner.RequireSuccessAsync("chd-v4.exe", true, candidate, legacy)
                    .ConfigureAwait(false);
                ClearToolStage();
                ProgressStage(ProgressTracker.Converting, 1.0);
                candidate = legacy;
            }
            if (!_settings.LegacyCompatibility && chd && new FileInfo(media.Path).Length <= new FileInfo(candidate).Length
                && (game.System == "PS1" || oldHunk == hunk))
            {
                candidate = media.Path;
                Say("Original CHD is smaller; keeping it.");
            }

            // Copy into the destination volume, verify there, then publish without overwrite.
            string pending = Path.Combine(_settings.Output, ".chdopt-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                Engine.ThrowIfCancelled();
                ProgressStage(ProgressTracker.Verifying, 0);
                CopyCancellable(candidate, pending, Engine.Token,
                    fraction => ProgressStage(ProgressTracker.Verifying, fraction * 0.25));
                Say("Verifying: " + game.Title);
                ProgressStage(ProgressTracker.Verifying, 0.25);
                SetToolStage(ProgressTracker.Verifying, fraction => 0.25 + fraction * 0.75);
                await toolRunner.RequireSuccessAsync("chdman.exe", true, "verify", "-i",
                    pending).ConfigureAwait(false);
                ClearToolStage();
                Engine.ThrowIfCancelled();
                Say("Promoting: " + game.Title);
                ProgressStage(ProgressTracker.Promoting, 0);
                FileSystemPaths.EnsureNoLinks(output);
                File.Move(pending, output);
                ProgressStage(ProgressTracker.Promoting, 1.0);
            }
            finally
            {
                try
                {
                    for (int attempt = 0; attempt < 5 && File.Exists(pending); attempt++)
                    {
                        if (attempt > 0) Thread.Sleep(50);
                        try { File.Delete(pending); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
                catch (Exception) { }
                if (File.Exists(pending))
                {
                    try { Say("Warning: temporary output could not be removed: " + Path.GetFileName(pending)); }
                    catch (Exception) { }
                }
            }

            long final = new FileInfo(output).Length;
            CoverSidecarWriter.TrySave(_settings, game, output, Say);
            Say("Saved: " + output + " | Original: " + original + " bytes | CHD: " + final + " bytes"
                + (packed > 0 ? " | Archive: " + packed + " bytes" : ""));
            game.Status = "COMPLETED";
            UpdateOutputFacts(game, output);
            game.Detail = "Verified CHD; " + final + " bytes";
            Show(game);
            Say("Done: " + game.Title + " | " + game.CurrentFormat + " | " + final + " bytes");
            return output;
        }
        catch (OperationCanceledException)
        {
            game.Status = "CANCELLED";
            game.Detail = "Conversion stopped; original files preserved.";
            Show(game);
            throw;
        }
        catch (Exception ex)
        {
            game.Status = "ERROR";
            game.Detail = ex.Message;
            Show(game);
            throw;
        }
    }

    // Read the actual container version, including when a smaller original CHD was retained.
    static void UpdateOutputFacts(GameInfo game, string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[16];
        stream.ReadExactly(header);
        uint version = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(header[12..]);
        game.CurrentFormat = "CHD v" + version;
        game.CurrentSize = stream.Length;
    }

    void ClassifyAndEnrich(GameInfo game, string path, string cue, string root)
    {
        var identity = SystemClassifier.DetectIdentity(path, cue, root);
        game.System = identity.System;
        if (!string.IsNullOrWhiteSpace(identity.VolumeLabel)) game.VolumeLabel = identity.VolumeLabel;
        if (string.IsNullOrWhiteSpace(game.Type) && !string.IsNullOrWhiteSpace(identity.Media))
            game.Type = identity.Media;
        if (!string.IsNullOrWhiteSpace(identity.OriginalSerial))
        {
            game.OriginalSerial = identity.OriginalSerial;
            game.Serial = SerialNormalizer.Normalize(identity.OriginalSerial);
        }
        else if (string.IsNullOrEmpty(game.Serial) && !string.IsNullOrEmpty(identity.Serial))
        {
            game.Serial = identity.Serial;
            if (string.IsNullOrEmpty(game.OriginalSerial)) game.OriginalSerial = identity.Serial;
        }
        else if (!string.IsNullOrEmpty(game.Serial))
        {
            game.Serial = SerialNormalizer.Normalize(game.Serial);
            if (string.IsNullOrEmpty(game.OriginalSerial)) game.OriginalSerial = game.Serial;
        }
        if (game.System.Length == 0)
        {
            throw new IOException("PS1/PS2 system is unknown; SYSTEM.CNF could not be verified.");
        }

        if (!_settings.AutoDetectSystem && game.System != _settings.Platform)
        {
            throw new IOException("Disc is " + game.System + ", but " + _settings.Platform
                + " was selected. Enable automatic system detection to convert both.");
        }
        game.Lookup = "";
        game.Status = "PROCESSING";
        Show(game);
    }
}
