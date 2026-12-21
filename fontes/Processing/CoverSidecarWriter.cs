/// <summary>Writes an already-loaded cover beside a successfully promoted CHD.
/// Atomic, no-overwrite, format-preserving; failures are logged and never throw
/// into the conversion pipeline.</summary>
static class CoverSidecarWriter
{
    public static string TargetPath(string chdPath, string format)
    {
        string extension = format == "png" ? ".png" : format == "jpg" ? ".jpg" : "";
        if (extension.Length == 0 || string.IsNullOrWhiteSpace(chdPath)) return "";
        return Path.ChangeExtension(Path.GetFullPath(chdPath), extension);
    }

    public static void TrySave(EncoderSettings settings, GameInfo game, string promotedChd, Action<string> report)
    {
        if (settings == null || !settings.SaveCover || game == null
            || string.IsNullOrWhiteSpace(promotedChd)) return;
        try
        {
            LoadedCover cover = null;
            try { cover = settings.CoverProvider?.Invoke(game); } catch (Exception) { cover = null; }
            if (cover == null || cover.Bytes == null || cover.Bytes.Length == 0
                || cover.Bytes.Length > CoverImageValidator.MaxBytes)
            {
                report("Warning: cover unavailable; cover file was not saved: "
                    + Path.GetFileName(promotedChd));
                return;
            }
            if (!CoverImageValidator.TryInspect(cover.Bytes, out _, out _, out _))
            {
                report("Warning: cover image is invalid; cover file was not saved: "
                    + Path.GetFileName(promotedChd));
                return;
            }
            string format = CoverImageValidator.DetectFormat(cover.Bytes);
            string target = TargetPath(promotedChd, format);
            if (target.Length == 0 || !string.Equals(Path.GetDirectoryName(target),
                    Path.GetDirectoryName(Path.GetFullPath(promotedChd)), StringComparison.OrdinalIgnoreCase))
            {
                report("Warning: cover target path is invalid; cover file was not saved.");
                return;
            }
            FileSystemPaths.EnsureNoLinks(target);
            if (File.Exists(target))
            {
                report("Warning: cover not saved because the destination already exists: "
                    + Path.GetFileName(target));
                return;
            }
            string temp = Path.Combine(Path.GetDirectoryName(target) ?? "",
                ".chdcov-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(cover.Bytes, 0, cover.Bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(target))
                {
                    report("Warning: cover not saved because the destination already exists: "
                        + Path.GetFileName(target));
                    return;
                }
                // File.Move without overwrite avoids accidental replacement if a
                // sidecar appeared between the existence check and publication.
                File.Move(temp, target, false);
                report("Cover saved: " + Path.GetFileName(target)
                    + (string.IsNullOrWhiteSpace(cover.Provider) ? "" : " (" + cover.Provider + ")"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                report("Warning: cover save failed for " + Path.GetFileName(target) + ": " + ex.Message);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
            }
        }
        catch (Exception ex)
        {
            try { report("Warning: cover save failed: " + ex.Message); } catch (Exception) { }
        }
    }
}
