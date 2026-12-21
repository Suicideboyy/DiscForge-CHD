
sealed partial class ConversionSession
{
    // Preview lists archive paths without extracting or contacting online services.
    internal async Task PreviewArchiveAsync(string source, string destination, long packed)
    {
        var files = await archiveReader.ListAsync(source, destination).ConfigureAwait(false);
        var serials = files.Select(f => MediaFiles.NormalizeSerial(Path.GetFileName(f.Path)))
            .Append(MediaFiles.NormalizeSerial(Path.GetFileName(source)))
            .Where(s => s.Length > 0).Distinct().ToArray();
        string format = Path.GetExtension(source).TrimStart('.').ToUpperInvariant();
        var game = new GameInfo
        {
            Source = source, Image = source, Title = MediaFiles.OutputStem(source),
            SourceFormat = format, CurrentFormat = format, SourceSize = packed,
            CurrentSize = packed, Status = "IDENTIFYING"
        };
        if (serials.Length == 1) game.Serial = serials[0];
        Show(game);
        game.Status = "EXTRACTING";
        Show(game);
    }

    GameInfo Identify(string source, DiscInput media)
    {
        var game = new GameInfo
        {
            Source = source,
            Image = media.Path,
            Title = MediaFiles.OutputStem(source),
            SourceFormat = Path.GetExtension(source).TrimStart('.').ToUpperInvariant(),
            SourceSize = new FileInfo(source).Length,
            CurrentFormat = Path.GetExtension(media.Path).TrimStart('.').ToUpperInvariant(),
            CurrentSize = new FileInfo(media.Path).Length
        };
        game.Serial = MediaFiles.NormalizeSerial(Path.GetFileName(media.Path));
        if (game.Serial.Length == 0 && media.CueText != null)
            game.Serial = MediaFiles.NormalizeSerial(media.CueText);
        if (game.Serial.Length == 0)
            game.Serial = MediaFiles.NormalizeSerial(Path.GetFileName(source));
        game.OriginalSerial = game.Serial;
        return game;
    }

    async Task<bool> ValidExisting(string path)
    {
        FileSystemPaths.EnsureNoLinks(path);
        if (!File.Exists(path))
        {
            return false;
        }

        var result = await toolRunner.RunAsync("chdman.exe", new[]{"info", "-i", path},
            false).ConfigureAwait(false);
        if (result.Code != 0)
        {
            throw new IOException("Existing CHD is invalid and was preserved for review: " + path);
        }

        return true;
    }

}
