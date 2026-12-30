using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Infrastructure.Storage;

public sealed class LocalPaths : IStoragePaths
{
    public bool Portable { get; }
    public string Root { get; }

    public LocalPaths() : this(AppContext.BaseDirectory,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
    { }

    public LocalPaths(string executableFolder, string localFolder)
    {
        var flag = Path.Combine(executableFolder, "portable.flag");
        try
        {
            if (File.GetAttributes(flag).HasFlag(FileAttributes.Directory))
                throw new IOException("portable.flag debe ser un archivo.");
            Portable = true;
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }

        var folder = Portable ? executableFolder : localFolder;
        if (!Path.IsPathFullyQualified(folder)) throw new IOException("Ruta de datos no disponible.");
        Root = Path.GetFullPath(Path.Combine(folder, Portable ? "Data" : "KeyAutomatorStudio"));
    }

    public static void VerifyWriteAccess(IStoragePaths paths)
    {
        Directory.CreateDirectory(paths.Root);
        var test = Path.Combine(paths.Root, $".write-{Guid.NewGuid():N}.tmp");
        using var file = new FileStream(test, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1,
            FileOptions.DeleteOnClose);
        file.WriteByte(1);
        file.Flush(true);
    }
}
