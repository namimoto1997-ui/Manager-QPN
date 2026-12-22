using System.Windows;
using QpnManager.Infrastructure.Safety;

namespace QpnManager.Presentation.Wpf;

public partial class App : System.Windows.Application
{
    private SingleInstanceLock? _instanceLock;

    protected override void OnStartup(StartupEventArgs e)
    {
        _instanceLock = SingleInstanceLock.TryAcquire(@"Local\QpnManager.SingleInstance");
        if (!_instanceLock.IsAcquired)
        {
            Shutdown();
            return;
        }

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instanceLock?.Dispose();
        base.OnExit(e);
    }
}
