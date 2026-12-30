using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Infrastructure.Storage;

// Only fixed event codes reach disk. Never persist exception text, paths or input data.
public enum StudioEvent
{
    Startup, Shutdown, InitializationFailed, StorageFailed, ExecutionFailed,
    HotkeyFailed, UnhandledError, CleanupFailed, TrayFailed, SessionInterrupted
}

public sealed class LocalLog(IStoragePaths paths)
{
    public const int MaxBytes = 64 * 1024;
    private readonly object _gate = new();

    public void Write(StudioEvent code)
    {
        if (!Enum.IsDefined(code)) return;
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(paths.Diagnostics);
                var file = Path.Combine(paths.Diagnostics, "studio.log");
                var line = $"{DateTimeOffset.UtcNow:O} {code}\n";
                if (File.Exists(file) && new FileInfo(file).Length + line.Length > MaxBytes)
                {
                    if (File.Exists(file + ".1")) File.Move(file + ".1", file + ".2", true);
                    File.Move(file, file + ".1", true);
                }
                File.AppendAllText(file, line);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
