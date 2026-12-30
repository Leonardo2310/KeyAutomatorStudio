using System.Security.AccessControl;
using System.Security.Principal;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Storage;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Tests.UI;
using KeyAutomatorStudio.Tests.Windows;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.Tests;

public sealed class DesktopTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("KAS-").FullName;
    public void Dispose() => Directory.Delete(_directory, true);

    private LocalPaths Paths(bool portable)
    {
        var bin = Directory.CreateDirectory(Path.Combine(_directory, "Mi equipo á 漢 字")).FullName;
        if (portable) File.WriteAllText(Path.Combine(bin, "portable.flag"), "");
        return new(bin, Path.Combine(_directory, "perfil local"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PathsAndPreferencesAreIndependent(bool portable)
    {
        var paths = Paths(portable);
        Assert.Equal(portable, paths.Portable);
        Assert.Equal(Path.Combine(_directory, portable ? "Mi equipo á 漢 字" : "perfil local",
            portable ? "Data" : "KeyAutomatorStudio"), paths.Root);
        LocalPaths.VerifyWriteAccess(paths);
        Assert.Empty(Directory.GetFiles(paths.Root));
        var settings = new UserSettings(TrayNoticeSeen: true, MinimizeToTray: true, CloseToTray: true);
        var store = new JsonStorage(paths);
        store.SaveSettings(settings);
        Assert.Equal(settings, store.LoadSettings());
        Assert.Equal(!portable, Directory.Exists(Path.Combine(_directory, "perfil local")));
    }

    [Fact]
    public void DeniedAccessNeverSwitchesToLocalStorage()
    {
        var paths = Paths(true);
        var folder = Directory.CreateDirectory(paths.Root);
        var original = folder.GetAccessControl();
        var acl = folder.GetAccessControl();
        using var identity = WindowsIdentity.GetCurrent();
        acl.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.CreateFiles,
            AccessControlType.Deny));
        try
        {
            folder.SetAccessControl(acl);
            Assert.Throws<UnauthorizedAccessException>(() => LocalPaths.VerifyWriteAccess(paths));
            Assert.True(paths.Portable);
            Assert.False(Directory.Exists(Path.Combine(_directory, "perfil local")));
        }
        finally { folder.SetAccessControl(original); }
    }

    [Fact]
    public void ReadOnlyRecoveryKeepsFilesAndAllowsExternalExport()
    {
        var paths = Paths(true);
        var store = new JsonStorage(paths);
        store.Save([]);
        store.Save([]);
        var file = Path.Combine(paths.Root, "library.json");
        File.WriteAllText(file, "!");
        var reader = new JsonStorage(paths) { ReadOnly = true };
        Assert.Empty(reader.Load()!);
        Assert.Equal("!", File.ReadAllText(file));
        Assert.Throws<UnauthorizedAccessException>(() => reader.Save([]));
        Assert.Throws<UnauthorizedAccessException>(() => reader.SaveSettings(new()));
        Assert.Throws<UnauthorizedAccessException>(() => reader.ClearRecovery());
        var exported = Path.Combine(_directory, "copia.json");
        reader.Export(exported, []);
        Assert.Empty(reader.Import(exported));
    }

    [Fact]
    public void InvalidFlagIsReported()
    {
        var bin = Directory.CreateDirectory(Path.Combine(_directory, "bin"));
        bin.CreateSubdirectory("portable.flag");
        Assert.Throws<IOException>(() => new LocalPaths(bin.FullName, _directory));
    }

    [Fact]
    public async Task SecondInstanceSignalsRestoreAndReleasesNameOnExit()
    {
        var name = "KAS-Test-" + Guid.NewGuid().ToString("N");
        var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var first = new StudioInstance(name))
        {
            Assert.True(first.IsPrimary);
            using var second = new StudioInstance(name);
            Assert.False(second.IsPrimary);
            first.Listen(() => restored.TrySetResult());
            await restored.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        using var next = new StudioInstance(name);
        Assert.True(next.IsPrimary);
    }

    [Fact]
    public void LogRotatesAndPersistsOnlyFixedCodes()
    {
        IStoragePaths paths = Paths(true);
        var log = new LocalLog(paths);
        var folder = Directory.CreateDirectory(paths.Diagnostics);
        var file = Path.Combine(paths.Diagnostics, "studio.log");
        for (int i = 0; i < 4; i++)
        {
            File.WriteAllText(file, new string('x', LocalLog.MaxBytes));
            log.Write(StudioEvent.ExecutionFailed);
        }
        log.Write((StudioEvent)9999);
        Assert.Equal(3, folder.GetFiles().Length);
        Assert.All(folder.GetFiles(), f => Assert.InRange(f.Length, 1, LocalLog.MaxBytes));
        Assert.EndsWith(" ExecutionFailed", Assert.Single(File.ReadAllLines(file)));
    }

    [Theory]
    [InlineData(0x2b1, 7, true)]
    [InlineData(0x2b1, 4, true)]
    [InlineData(0x218, 4, true)]
    [InlineData(0x218, 18, true)]
    [InlineData(0x2b1, 8, false)]
    [InlineData(0x51, 0, false)]
    public void SuspendAndLockMessagesInterruptAutomation(int message, int reason, bool expected)
        => Assert.Equal(expected, DesktopGuard.Interrupted(message, reason));

    [Fact]
    public async Task TrayAndRestoringPortableLibraryNeverStartOperations()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api, api, api, api);
        var store = new JsonStorage(Paths(true));
        using var model = new MainWindowViewModel(session, new(api), new FakeLayouts());
        model.AttachStorage(store, () => true);
        model.ApplySettings(new(MinimizeToTray: true, CloseToTray: true, TrayNoticeSeen: true));
        Assert.False(model.ShouldHide(true));
        model.TrayAvailable = true;
        Assert.True(model.ShouldHide(true));
        Assert.True(model.ShouldHide(false));
        store.SaveSettings(model.Settings(null));
        using var restored = new MainWindowViewModel(session, new(api), new FakeLayouts());
        restored.ApplySettings(store.LoadSettings()!);
        restored.AttachStorage(store, () => true);
        Assert.True(restored.TrayNoticeSeen);
        Assert.Equal(TrayState.Idle, restored.State);
        Assert.False(restored.Busy);
        Assert.Null(restored.Target);
        Assert.False(api.Sink);
        Assert.Empty(api.Calls);
        Assert.Null(api.Registered);
        restored.Error = true;
        Assert.Equal(TrayState.Error, restored.State);
    }

    [Fact]
    public async Task ClosingRecorderReleasesRegistrationAndKeepsUnsavedEventsUntilDecision()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api, api, api, api);
        using var vm = new MainWindowViewModel(session, new(api), new FakeLayouts());
        vm.Recorder.Target = new(200, 1, "Test");
        vm.Recorder.Countdown = 0;
        await vm.Recorder.StartAsync();
        Assert.Equal(TrayState.Recording, vm.State);
        api.Packet = new(7, DeviceKind.Keyboard, 0, 35, 72, 0);
        api.Raise(255, 1);
        vm.Recorder.Pause();
        Assert.Contains("pausa", vm.StateText);
        await vm.DrainAsync().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(vm.Recorder.Stopped);
        Assert.False(api.Sink);
        Assert.Equal(TrayState.Idle, vm.State);
        vm.Dispose();
        Assert.Empty(vm.Recorder.Preview);
        Assert.Empty(api.Calls);
    }

    private sealed class Consent : IEditorConsent
    {
        public bool Confirm(string name, string target, TimeSpan delay, string stop) => true;
    }

    [Fact]
    public async Task DrainCancelsMacroReleasesKeyAndUnregistersHotkey()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api, api, api, api);
        using var vm = new MainWindowViewModel(session, new(api), new FakeLayouts());
        vm.OpenMacro(vm.Library[2]);
        vm.Target = new(200, 1, "Test");
        vm.Editor.Countdown = "0";
        var down = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        api.Result = _ => { down.TrySetResult(); return (1, 0); };
        var run = vm.ExecuteEditorCommand.ExecuteAsync(new Consent());
        await down.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(TrayState.Running, vm.State);
        await vm.DrainAsync().WaitAsync(TimeSpan.FromSeconds(3));
        await run;
        Assert.False(vm.Busy);
        Assert.Null(api.Registered);
        Assert.Equal(KeyFlags.Up, api.Calls.Last().Single().Data.Keyboard.Flags);
    }
}
