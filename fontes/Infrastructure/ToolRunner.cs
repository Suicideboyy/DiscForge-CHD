
/// <summary>Runs isolated converters, streams bounded diagnostics, and owns
/// cooperative cancellation without blocking caller/UI threads.</summary>
sealed class ToolRunner(Action<string> report, Func<string> workingDirectory,
    Action<double> percent = null)
{
    public async Task<ProcessResult> RunAsync(string name, string[] args, bool progress)
    {
        CancellationToken runToken = Engine.Token;
        runToken.ThrowIfCancellationRequested();
        using var staging = StagedInvocation.Prepare(name, args, workingDirectory(), runToken);
        var start = new ProcessStartInfo(BundledTools.ResolveExecutable(name))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = staging.WorkingDirectory
        };
        foreach (string argument in staging.Arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        runToken.ThrowIfCancellationRequested();
        using var invocation = ChildProcessJob.Invocation.Create();
        int processId = -1;
        process.Start();
        processId = process.Id;
        // Prefer the per-invocation job (a process cannot belong to two unrelated
        // root jobs); fall back to the app-wide crash-safety job if creation failed.
        if (invocation == null || !invocation.Assign(process))
            ChildProcessJob.Assign(process);
        AppProcessRegistry.Register(process);
        // Cancellation callbacks must never kill a process synchronously on the
        // thread that requested the stop (typically the UI thread). The token
        // only signals this task; termination runs asynchronously below.
        var cancelSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = runToken.Register(() => cancelSignal.TrySetResult(true));
        bool cancellationTerminated = false;
        try
        {
            process.StandardInput.Close();
            var text = new StringBuilder();
            object gate = new();
            bool truncated = false;
            int stdoutEmitted = 0, stderrEmitted = 0;
            const int LogLineLimit = 100;
            void Emit(string value, bool isStderr)
            {
                // A late reader surviving a Stop Now must never leak lines into a
                // new conversion or mutate the restarted run's state.
                if (runToken.IsCancellationRequested) return;
                value = staging.RestorePaths(value);
                lock (gate)
                {
                    if (text.Length + value.Length < 16000000) text.AppendLine(value);
                    else truncated = true;
                }
                if (string.IsNullOrWhiteSpace(value)) return;
                if (progress)
                {
                    var match = Regex.Match(value, @"(?<!\d)(\d{1,3}(?:[.,]\d+)?)\s*%");
                    if (match.Success)
                    {
                        double parsedFraction = double.TryParse(match.Groups[1].Value.Replace(',', '.'),
                            NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedValue)
                            ? Math.Clamp(parsedValue / 100.0, 0, 1) : 0;
                        percent?.Invoke(parsedFraction);
                        report("Etapa: " + match.Groups[1].Value + "%");
                        return;
                    }
                }
                string line = value.Trim();
                if (line.Length > 600) line = line[..600] + " [truncated]";
                if (isStderr)
                {
                    if (stderrEmitted++ < LogLineLimit) report("Tool stderr: " + line);
                }
                else if (stdoutEmitted++ < LogLineLimit)
                {
                    report("Tool stdout: " + line);
                }
            }
            var stdoutTask = ReadLinesAsync(process.StandardOutput, line => Emit(line, false));
            var stderrTask = ReadLinesAsync(process.StandardError, line => Emit(line, true));
            var exitTask = process.WaitForExitAsync();
            if (runToken.IsCancellationRequested) cancelSignal.TrySetResult(true);
            var first = await Task.WhenAny(exitTask, cancelSignal.Task).ConfigureAwait(false);
            if (first == cancelSignal.Task)
            {
                cancellationTerminated = true;
                report("Cancelando: encerrando processos...");
                await StopProcessTreeAsync(process, exitTask, invocation).ConfigureAwait(false);
                await WaitBoundedAsync(Task.WhenAll(stdoutTask, stderrTask), 3000).ConfigureAwait(false);
                // Observe any reader task that could not finish after forced termination.
                _ = Task.WhenAll(stdoutTask, stderrTask).ContinueWith(t => _ = t.Exception,
                    TaskContinuationOptions.OnlyOnFaulted);
                throw new OperationCanceledException(runToken);
            }
            await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);
            await exitTask.ConfigureAwait(false);
            runToken.ThrowIfCancellationRequested();
            if (truncated)
                throw new IOException("Tool output exceeded the limit; "
                    + "operation stopped to prevent an incomplete listing.");
            if (process.ExitCode == 0) staging.Commit(runToken);
            if (progress && process.ExitCode == 0)
            {
                percent?.Invoke(1.0);
                report("Etapa: 100%");
            }
            return new ProcessResult { Code = process.ExitCode, Text = text.ToString() };
        }
        catch (OperationCanceledException) when (!cancellationTerminated)
        {
            // Cancellation requested just after the process exited (for example
            // during staging commit): guarantee the owned tree is gone.
            if (!process.HasExited || invocation != null)
            {
                report("Cancelando: encerrando processos...");
                try { await StopProcessTreeAsync(process, null, invocation).ConfigureAwait(false); } catch (Exception) { }
            }
            throw;
        }
        finally
        {
            if (processId >= 0) AppProcessRegistry.Unregister(processId);
        }
    }

    static async Task StopProcessTreeAsync(Process process, Task exitTask,
        ChildProcessJob.Invocation invocation)
    {
        try { invocation?.Terminate(); } catch (Exception) { }
        bool exited = false;
        try { exited = process.HasExited; } catch (Exception) { exited = true; }
        try
        {
            if (!exited)
            {
                var killTask = Task.Run(() =>
                {
                    try { process.Kill(entireProcessTree: true); } catch (Exception) { }
                });
                await Task.WhenAny(killTask, Task.Delay(5000)).ConfigureAwait(false);
            }
        }
        catch (Exception) { }
        Task wait = exitTask ?? SafeWaitForExit(process);
        try { await wait.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
        catch (TimeoutException)
        {
            _ = wait.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            try { invocation?.Terminate(); } catch (Exception) { }
            try { if (!process.HasExited) process.Kill(); } catch (Exception) { }
            try { await SafeWaitForExit(process).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
            catch (Exception) { }
        }
        catch (Exception) { }
    }

    static async Task SafeWaitForExit(Process process)
    {
        try { await process.WaitForExitAsync().ConfigureAwait(false); } catch (Exception) { }
    }

    static async Task WaitBoundedAsync(Task task, int milliseconds)
    {
        try { await task.WaitAsync(TimeSpan.FromMilliseconds(milliseconds)).ConfigureAwait(false); }
        catch (Exception) { }
    }

    // Native tools redraw progress with carriage returns; ordinary ReadLine misses these updates.
    static async Task ReadLinesAsync(StreamReader reader, Action<string> emit)
    {
        char[] buffer = new char[1024];
        var line = new StringBuilder();
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            foreach (char value in buffer.AsSpan(0, count))
            {
                if (value is '\r' or '\n' or '\b')
                {
                    if (line.Length == 0) continue;
                    emit(line.ToString());
                    line.Clear();
                }
                else if (line.Length < 1000000) line.Append(value);
            }
        }
        if (line.Length > 0) emit(line.ToString());
    }

    public async Task<string> RequireSuccessAsync(string name, bool progress, params string[] args)
    {
        var result = await RunAsync(name, args, progress).ConfigureAwait(false);
        if (result.Code != 0)
            throw new IOException($"{name} (exit code {result.Code}): "
                + result.Text[Math.Max(0, result.Text.Length - 3000)..]);
        return result.Text;
    }
}
