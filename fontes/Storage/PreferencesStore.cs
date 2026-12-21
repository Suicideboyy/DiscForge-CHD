
/// <summary>
/// Atomic preference persistence: write a same-directory temporary file, flush,
/// then replace/move it so failures or concurrent writers never truncate the
/// previous valid preferences file.
/// </summary>
static class PreferencesStore
{
    public static void SaveAtomic(string path, string content, Action<Stream> writeOverride = null)
    {
        string full = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(full);
        if (String.IsNullOrEmpty(directory))
            throw new IOException("Preferences path has no directory: " + path);
        Directory.CreateDirectory(directory);
        string temp = Path.Combine(directory, "." + Path.GetFileName(full) + "."
            + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (writeOverride == null)
                {
                    using var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true);
                    writer.Write(content);
                    writer.Flush();
                }
                else
                {
                    writeOverride(stream);
                }
                stream.Flush(true);
            }

            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    if (File.Exists(full))
                    {
                        File.Replace(temp, full, null, true);
                    }
                    else
                    {
                        File.Move(temp, full);
                    }
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                    && attempt < 5 && File.Exists(temp))
                {
                    Thread.Sleep(15 * (attempt + 1));
                }
            }
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
        }
    }
}
