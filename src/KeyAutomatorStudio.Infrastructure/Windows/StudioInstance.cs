using System.Runtime.Versioning;
using System.Security.Principal;

namespace KeyAutomatorStudio.Infrastructure.Windows;

[SupportedOSPlatform("windows")]
public sealed class StudioInstance : IDisposable
{
    private readonly EventWaitHandle _activate;
    private RegisteredWaitHandle? _listener;
    public bool IsPrimary { get; }

    public StudioInstance() : this("KeyAutomatorStudio") { }

    internal StudioInstance(string name)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? throw new InvalidOperationException("Usuario no identificado.");
        var scope = new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false };
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, $"{name}.{sid}.Restore",
            scope, out bool created);
        IsPrimary = created;
        if (!created) _activate.Set();
    }

    public void Listen(Action restore)
    {
        if (!IsPrimary || _listener != null) throw new InvalidOperationException();
        _listener = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) => restore(),
            null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        _listener?.Unregister(null);
        _activate.Dispose();
    }
}
