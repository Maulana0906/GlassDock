using System.Windows;

namespace MyDock;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _ = AppCatalog.MuatAsync(); // muat daftar aplikasi di latar belakang
    }
}
