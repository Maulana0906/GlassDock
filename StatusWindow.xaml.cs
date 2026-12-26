using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MyDock;

public partial class StatusWindow : Window
{
    public StatusWindow()
    {
        InitializeComponent();

        SizeChanged += (_, _) => AturPosisi();
        Loaded += (_, _) => AturPosisi();

        Perbarui();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Perbarui();
        timer.Start();
    }

    private void AturPosisi()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth;
        Top = area.Bottom - ActualHeight;
    }

    private void Perbarui()
    {
        var sekarang = DateTime.Now;
        TeksJam.Text = sekarang.ToString("HH:mm");
        TombolJam.ToolTip = sekarang.ToString("dddd, d MMMM yyyy");

        // Wi-Fi: redup kalau tidak tersambung
        IkonWifi.Opacity = WifiTersambung() ? 1.0 : 0.35;

        // Baterai: disembunyikan di PC desktop
        if (GetSystemPowerStatus(out var daya) && daya.BatteryFlag != 128)
        {
            TombolBaterai.Visibility = Visibility.Visible;
            bool mengisi = daya.ACLineStatus == 1;
            IkonBaterai.Text = mengisi ? "\uE83E" : "\uE83F";
            TeksBaterai.Text = daya.BatteryLifePercent <= 100 ? $"{daya.BatteryLifePercent}%" : "";
        }
        else
        {
            TombolBaterai.Visibility = Visibility.Collapsed;
        }
    }

    private static bool WifiTersambung() =>
        NetworkInterface.GetAllNetworkInterfaces().Any(n =>
            n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 &&
            n.OperationalStatus == OperationalStatus.Up);

    // ---- Panel kecil (flyout) untuk Wi-Fi, Bluetooth, dan Volume ----
    private FlyoutWindow? _flyout;
    private JenisFlyout? _jenisTutup;
    private DateTime _waktuTutup;

    private void Wifi_Click(object sender, RoutedEventArgs e) => TampilkanFlyout(JenisFlyout.Wifi);
    private void Bluetooth_Click(object sender, RoutedEventArgs e) => TampilkanFlyout(JenisFlyout.Bluetooth);
    private void Volume_Click(object sender, RoutedEventArgs e) => TampilkanFlyout(JenisFlyout.Volume);

    private void TampilkanFlyout(JenisFlyout jenis)
    {
        // Klik tombol yang sama saat panel terbuka = menutup panel
        if (_jenisTutup == jenis && (DateTime.Now - _waktuTutup).TotalMilliseconds < 300)
        {
            _jenisTutup = null;
            return;
        }

        _flyout?.Close();
        var flyout = new FlyoutWindow(jenis, this);
        flyout.Closed += (_, _) =>
        {
            _jenisTutup = jenis;
            _waktuTutup = DateTime.Now;
            if (_flyout == flyout) _flyout = null;
        };
        _flyout = flyout;
        flyout.Show();
    }

    private void Buka_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string alamat })
            Process.Start(new ProcessStartInfo(alamat) { UseShellExecute = true });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
}
