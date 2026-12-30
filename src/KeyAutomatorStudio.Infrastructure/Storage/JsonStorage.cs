using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.Infrastructure.Storage;

public sealed class JsonStorage(IStoragePaths paths) : IMacroRepository, ISettingsRepository
{
    public bool ReadOnly { get; init; }
    private const int Version = 3, MaxBytes = 16 * 1024 * 1024;
    public const int MaxActions = 50000;
    private sealed record Envelope<T>(int SchemaVersion, T Data);
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 24,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(null, false) }
    };
    public string? Warning { get; private set; }
    private string PathFor(string name) => Path.Combine(paths.Root, name + ".json");
    private string FileFor(bool recovery) => PathFor(recovery ? "recovery" : "library");

    public static void Validate(MacroDocument[] library)
    {
        if (library.Length > 500 || library.Any(d => d == null) ||
            library.DistinctBy(d => d.Id).Count() != library.Length) throw new InvalidDataException("Cantidad o identificadores duplicados.");
        int count = 0;
        foreach (var d in library)
        {
            if (d.Id == Guid.Empty || d.Created == default || d.Modified < d.Created || d.Definition == null ||
                string.IsNullOrWhiteSpace(d.Definition.Name) || d.Definition.Name.Length > 240 ||
                d.Description.Length > 8192 || d.Category.Length > 240 || d.Tags.Length > 100 ||
                d.Tags.Any(t => t == null || t.Length > 120) || d.Definition.Tracks.Count is 0 or > 100)
                throw new InvalidDataException("Metadatos de macro no válidos.");
            foreach (var track in d.Definition.Tracks)
            {
                if (track == null || string.IsNullOrWhiteSpace(track.Name) || track.Name.Length > 240)
                    throw new InvalidDataException("Pista inválida.");
                foreach (var a in track.Actions)
                {
                    if (++count > MaxActions || a == null || a.Inputs?.Count > 32 ||
                        a.Inputs?.Any(i => i == null || i.Code is < 1 or > 254 ||
                            i.Kind == InputKind.MouseButton && i.Code > 5 ||
                            i.RecordedScanCode is < 1 or > 254 || i.RecordedVirtualKey is < 1 or > 254) == true)
                        throw new InvalidDataException("Acciones o entradas fuera de los límites.");
                }
            }
            var duration = d.Definition.Tracks.Any(t => t.Actions.Count > 0) ?
                new MacroCompiler().Compile(d.Definition).Duration : TimeSpan.Zero;
            var options = d.Execution;
            var wait = options.ResolveWait(duration);
            if (!Enum.IsDefined(options.Destination) || !Enum.IsDefined(options.FocusLoss) ||
                options.Cycles is <= 0 || options.Countdown < TimeSpan.Zero || options.Countdown > TimeSpan.FromDays(1)
                || wait < TimeSpan.Zero || wait > TimeSpan.MaxValue - duration ||
                options.Cycles == null && duration == default && wait == default)
                throw new InvalidDataException("Configuración de ejecución inválida.");
        }
    }

    private static void Validate(UserSettings settings)
    {
        settings.Recorder?.Validate(requireInput: false);
        if (settings.Profile is < 0 or > 6 || settings.Shape is < 0 or > 1 || settings.Chord is < 0 or > 2 ||
            settings.Function is < 0 or > 10 || settings.DefaultCountdown is < 0 or > 60 ||
            settings.Window is { } w && (w.Width is < 100 or > 40000 || w.Height is < 100 or > 40000))
            throw new InvalidDataException("Preferencias fuera de rango.");
    }

    private static T Read<T>(string file, Action<T> validate) where T : class
    {
        using var stream = File.OpenRead(file);
        if (stream.Length > MaxBytes) throw new InvalidDataException("Límite de 16 MiB.");
        using var json = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 24, AllowDuplicateProperties = false });
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int v))
            throw new InvalidDataException("Falta schemaVersion.");
        if (v < 1 || v > Version) throw new NotSupportedException($"Esquema incompatible: {v}.");
        // Version 1 predates favorites. Migrate in memory before strict binding.
        if (v == 1)
        {
            var migrated = JsonNode.Parse(root.GetRawText())!.AsObject();
            if (migrated["data"] is JsonArray documents)
                foreach (var item in documents.OfType<JsonObject>()) item.TryAdd("favorite", false);
            migrated["schemaVersion"] = Version;
            root = JsonSerializer.SerializeToElement(migrated, Options);
        }
        var value = root.Deserialize<Envelope<T>>(Options)?.Data ?? throw new InvalidDataException("Datos vacíos.");
        validate(value);
        if (v < 3 && value is MacroDocument[] legacy)
        {
            for (int i = 0; i < legacy.Length; i++)
            {
                var d = legacy[i];
                legacy[i] = d with { Execution = d.Execution with
                {
                    Destination = IsOriginalF15(d) ? DestinationMode.Global : DestinationMode.SpecificWindow,
                    FocusLoss = FocusLossPolicy.Cancel
                }};
            }
        }
        return value;
    }

    // Old samples had random IDs. Never expand the scope of a macro based on its title alone.
    private static bool IsOriginalF15(MacroDocument d) =>
        d.Definition.Name == "F15 cada minuto" && d.Execution.Cycles == null &&
        d.Execution.CyclePeriod == TimeSpan.FromMinutes(1) &&
        d.Definition.Tracks is [{ Name: "Teclado", Actions: [{
            Kind: MacroActionKind.KeyPress, Start.Ticks: 0, Duration.Ticks: 500000,
            Inputs: [{ Kind: InputKind.VirtualKey, Code: 126, Extended: false, Modifier: Modifier.None,
                       RecordedScanCode: null, RecordedVirtualKey: null }]
        }] }];

    private T? Restore<T>(string file, Action<T> validate) where T : class
    {
        var backup = file + ".bak";
        try
        {
            if (File.Exists(file)) return Read(file, validate);
            if (!File.Exists(backup)) return null;
        }
        catch (Exception e) when ((e is JsonException or InvalidDataException or ArgumentException) && File.Exists(backup))
        {
            var copy = Read(backup, validate);
            if (ReadOnly)
            {
                Warning = "Copia de seguridad abierta en modo de solo lectura.";
                return copy;
            }
            var damaged = file + ".damaged-" + Guid.NewGuid().ToString("N");
            File.Move(file, damaged);
            File.Copy(backup, file);
            Warning = $"Copia recuperada. Original conservado en {damaged}";
            return copy;
        }
        var restored = Read(backup, validate);
        if (!ReadOnly) File.Copy(backup, file);
        Warning = "Archivo recuperado desde " + backup;
        return restored;
    }

    private static void Write<T>(string file, T value, Action<T> validate) where T : class
    {
        validate(value);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        bool exists = File.Exists(file);
        if (exists) Read(file, validate);
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, new Envelope<T>(Version, value), Options);
                if (output.Length > MaxBytes) throw new InvalidDataException("Límite de 16 MiB.");
                output.Flush(true);
            }
            if (exists) File.Replace(temp, file, file + ".bak");
            else File.Move(temp, file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public MacroDocument[]? Load(bool recovery = false) => Restore<MacroDocument[]>(FileFor(recovery), Validate);
    private void CheckWritable()
    {
        if (ReadOnly) throw new UnauthorizedAccessException("Almacenamiento de solo lectura.");
    }

    public void Save(MacroDocument[] documents, bool recovery = false)
    {
        CheckWritable();
        Write(FileFor(recovery), documents, Validate);
    }
    public void ClearRecovery()
    {
        CheckWritable();
        var file = FileFor(true);
        if (File.Exists(file)) Read<MacroDocument[]>(file, Validate);
        File.Delete(file + ".bak");
        File.Delete(file);
    }
    public MacroDocument[] Import(string file) => Read<MacroDocument[]>(file, Validate);
    public void Export(string file, MacroDocument[] documents)
    {
        if (Path.GetFullPath(file).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(paths.Root)) +
                Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Exporta fuera del directorio de almacenamiento interno.");
        Write(file, documents, Validate);
    }
    public UserSettings? LoadSettings() => Restore<UserSettings>(PathFor("settings"), Validate);
    public void SaveSettings(UserSettings settings)
    {
        CheckWritable();
        Write(PathFor("settings"), settings, Validate);
    }
}
