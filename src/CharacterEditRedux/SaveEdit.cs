namespace CharacterEditRedux;

internal sealed class SaveEdit
{
    internal readonly string Source;
    internal readonly string Backup;
    private readonly string _directory;

    internal SaveEdit(string directory, string fileName)
    {
        _directory = directory;
        Source = SavePath(fileName);
        var backups = Directory.CreateDirectory(Path.Combine(directory, "CE_Backups"));
        Backup = Path.Combine(backups.FullName, $"{fileName}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.bak");
        File.Copy(Source, Backup);
        VerifyOriginal();
    }

    private string SavePath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            !fileName.EndsWith(".save", StringComparison.OrdinalIgnoreCase) || fileName.Length <= 5)
        {
            throw new IOException("Invalid save filename.");
        }

        return Path.GetFullPath(Path.Combine(_directory, fileName));
    }

    private void VerifyOriginal()
    {
        if (!File.ReadAllBytes(Backup).SequenceEqual(File.ReadAllBytes(Source)))
        {
            throw new IOException("The selected save changed during editing.");
        }
    }

    internal string Commit(string fileName, byte[] bytes, Func<string, bool> validate)
    {
        var target = SavePath(fileName);
        var sameFile = string.Equals(Source, target, StringComparison.OrdinalIgnoreCase);
        if (!sameFile && File.Exists(target))
        {
            throw new IOException("A save already exists with this name.");
        }

        var stage = Path.Combine(_directory, $"{Guid.NewGuid():N}.tmp");
        var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write);
        try
        {
            using (stream)
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }

            if (!validate(stage))
            {
                throw new IOException("Could not verify the edited save.");
            }
            VerifyOriginal();
            if (sameFile)
            {
                File.Replace(stage, Source, null);
                return Path.GetFileName(Source);
            }

            // Move refuses to overwrite a destination created while we were editing.
            File.Move(stage, target);
            VerifyOriginal();
            File.Delete(Source);
            return fileName;
        }
        finally
        {
            if (File.Exists(stage))
            {
                File.Delete(stage);
            }
        }
    }
}
