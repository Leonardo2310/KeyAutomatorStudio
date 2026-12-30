namespace KeyAutomatorStudio.Core;

public sealed record MacroDocument(Guid Id, string Description, string Category, string[] Tags,
    bool Favorite, DateTimeOffset Created, DateTimeOffset Modified, MacroDefinition Definition,
    MacroExecutionOptions Execution);

public sealed record WindowPlacement(double Left, double Top, double Width, double Height);
public sealed record UserSettings(bool Light = false, int Profile = 0, int Shape = 0, bool Automatic = true,
    string? Layout = null, int Chord = 0, int Function = 10, bool Autosave = true,
    int DefaultCountdown = 5, RecordingOptions? Recorder = null, WindowPlacement? Window = null,
    bool MinimizeToTray = false, bool CloseToTray = false, bool TrayNoticeSeen = false);

public interface IStoragePaths
{
    string Root { get; }
    bool Portable => false;
    string Diagnostics => Path.Combine(Root, "Diagnostics");
}
public interface IMacroRepository
{
    MacroDocument[]? Load(bool recovery = false);
    void Save(MacroDocument[] documents, bool recovery = false);
    void ClearRecovery();
    void Export(string file, MacroDocument[] documents);
    MacroDocument[] Import(string file);
}
public interface ISettingsRepository
{
    UserSettings? LoadSettings();
    void SaveSettings(UserSettings settings);
}
