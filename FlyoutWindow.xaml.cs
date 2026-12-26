using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NAudio.CoreAudioApi;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Devices.WiFi;
using Windows.Networking.Connectivity;
using Windows.Security.Credentials;

namespace MyDock;

public enum JenisFlyout { Volume, Wifi, Bluetooth }

public record JaringanWifi(WiFiAvailableNetwork Network, bool Tersambung)
{
    public string Ssid => Network.Ssid;
    public bool Aman => Network.SecuritySettings.NetworkAuthenticationType != NetworkAuthenticationType.Open80211;
    public string Keterangan => Tersambung ? "Tersambung" : Aman ? "Aman" : "Terbuka";
    public string Centang => Tersambung ? "\uE73E" : "";
    public double Kekuatan => 0.35 + 0.13 * Network.SignalBars;
}

public record PerangkatBluetooth(string Nama, bool Tersambung)
{
    public string Keterangan => Tersambung ? "Tersambung" : "Dipasangkan";
    public string Centang => Tersambung ? "\uE73E" : "";
}

public partial class FlyoutWindow : Window
{
    private readonly JenisFlyout _jenis;
    private readonly Window _jangkar;
    private bool _sedangMemuat;

    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _perangkat;
    private WiFiAdapter? _adapter;
    private Radio? _radioWifi;
    private Radio? _radioBt;
    private JaringanWifi? _jaringanDipilih;

    public FlyoutWindow(JenisFlyout jenis, Window jangkar)
    {
        InitializeComponent();
        _jenis = jenis;
        _jangkar = jangkar;
        Owner = jangkar;

        SizeChanged += (_, _) => AturPosisi();
        Loaded += async (_, _) => await MuatAsync();
        Closed += (_, _) =>
        {
            _perangkat?.Dispose();
            _enumerator?.Dispose();
        };
    }

    // Panel muncul tepat di atas kotak status, rata kanan
    private void AturPosisi()
    {
        Left = _jangkar.Left + _jangkar.ActualWidth - ActualWidth;
        Top = _jangkar.Top - ActualHeight + 16;
    }

    private void Window_Deactivated(object? sender, EventArgs e) => Close();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }

    private async Task MuatAsync()
    {
        switch (_jenis)
        {
            case JenisFlyout.Volume: MuatVolume(); break;
            case JenisFlyout.Wifi: await MuatWifiAsync(); break;
            case JenisFlyout.Bluetooth: await MuatBluetoothAsync(); break;
        }
    }

    private void Pengaturan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string alamat })
            Process.Start(new ProcessStartInfo(alamat) { UseShellExecute = true });
        Close();
    }

    private static async Task<Radio?> AmbilRadioAsync(RadioKind jenis)
    {
        var akses = await Radio.RequestAccessAsync();
        if (akses != RadioAccessStatus.Allowed) return null;
        var radios = await Radio.GetRadiosAsync();
        return radios.FirstOrDefault(r => r.Kind == jenis);
    }

    // ================= VOLUME =================
    private void MuatVolume()
    {
        PanelVolume.Visibility = Visibility.Visible;
        try
        {
            _enumerator = new MMDeviceEnumerator();
            _perangkat = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            NamaPerangkat.Text = _perangkat.FriendlyName;

            _sedangMemuat = true;
            var nilai = (int)Math.Round(_perangkat.AudioEndpointVolume.MasterVolumeLevelScalar * 100);
            SliderVolume.Value = nilai;
            TeksVolume.Text = $"{nilai}%";
            _sedangMemuat = false;
            PerbaruiIkonMute();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            NamaPerangkat.Text = "Perangkat audio tidak ditemukan";
            SliderVolume.IsEnabled = false;
        }
    }

    private void SliderVolume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_sedangMemuat || _perangkat == null) return;
        var nilai = (int)Math.Round(e.NewValue);
        _perangkat.AudioEndpointVolume.MasterVolumeLevelScalar = nilai / 100f;
        if (_perangkat.AudioEndpointVolume.Mute && nilai > 0)
            _perangkat.AudioEndpointVolume.Mute = false;
        TeksVolume.Text = $"{nilai}%";
        PerbaruiIkonMute();
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        if (_perangkat == null) return;
        _perangkat.AudioEndpointVolume.Mute = !_perangkat.AudioEndpointVolume.Mute;
        PerbaruiIkonMute();
    }

    private void PerbaruiIkonMute()
    {
        bool mute = _perangkat?.AudioEndpointVolume.Mute == true;
        IkonMute.Text = mute ? "\uE74F" : "\uE767";
    }

    // ================= WI-FI =================
    private async Task MuatWifiAsync()
    {
        PanelWifi.Visibility = Visibility.Visible;
        try
        {
            _radioWifi = await AmbilRadioAsync(RadioKind.WiFi);
            if (_radioWifi == null)
            {
                StatusWifi.Text = "Wi-Fi tidak ditemukan atau akses ditolak.";
                SaklarWifi.IsEnabled = false;
                return;
            }

            bool nyala = _radioWifi.State == RadioState.On;
            SaklarWifi.IsChecked = nyala;
            if (!nyala)
            {
                StatusWifi.Text = "Wi-Fi mati";
                return;
            }
            await CariJaringanAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusWifi.Text = "Gagal memuat Wi-Fi: " + ex.Message;
        }
    }

    private async Task CariJaringanAsync()
    {
        StatusWifi.Text = "Mencari jaringan...";

        var akses = await WiFiAdapter.RequestAccessAsync();
        if (akses != WiFiAccessStatus.Allowed)
        {
            StatusWifi.Text = "Akses Wi-Fi ditolak. Aktifkan Location di Settings > Privacy & security.";
            return;
        }

        _adapter ??= (await WiFiAdapter.FindAllAdaptersAsync()).FirstOrDefault();
        if (_adapter == null)
        {
            StatusWifi.Text = "Adaptor Wi-Fi tidak ditemukan.";
            return;
        }

        await _adapter.ScanAsync();

        var profil = await _adapter.NetworkAdapter.GetConnectedProfileAsync();
        string? tersambung = profil?.WlanConnectionProfileDetails?.GetConnectedSsid();

        var daftar = _adapter.NetworkReport.AvailableNetworks
            .Where(n => !string.IsNullOrWhiteSpace(n.Ssid))
            .GroupBy(n => n.Ssid)
            .Select(g => g.OrderByDescending(n => n.SignalBars).First())
            .Select(n => new JaringanWifi(n, n.Ssid == tersambung))
            .OrderByDescending(j => j.Tersambung)
            .ThenByDescending(j => j.Network.SignalBars)
            .ToList();

        DaftarWifi.ItemsSource = daftar;
        StatusWifi.Text = tersambung != null ? $"Tersambung ke {tersambung}" : "Tidak tersambung";
    }

    private async void SaklarWifi_Click(object sender, RoutedEventArgs e)
    {
        if (_radioWifi == null) return;
        bool nyala = SaklarWifi.IsChecked == true;
        try
        {
            var hasil = await _radioWifi.SetStateAsync(nyala ? RadioState.On : RadioState.Off);
            if (hasil != RadioAccessStatus.Allowed)
            {
                SaklarWifi.IsChecked = !nyala;
                StatusWifi.Text = "Windows tidak mengizinkan perubahan ini.";
                return;
            }

            PanelSandi.Visibility = Visibility.Collapsed;
            if (nyala)
            {
                StatusWifi.Text = "Menyalakan Wi-Fi...";
                await Task.Delay(2500);
                await CariJaringanAsync();
            }
            else
            {
                DaftarWifi.ItemsSource = null;
                StatusWifi.Text = "Wi-Fi mati";
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusWifi.Text = "Gagal: " + ex.Message;
        }
    }

    private async void Wifi_Item_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not JaringanWifi jaringan) return;
        if (jaringan.Tersambung) return;
        await SambungkanAsync(jaringan, null);
    }

    private async void Sandi_Click(object sender, RoutedEventArgs e) => await KirimSandiAsync();

    private async void KotakSandi_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await KirimSandiAsync();
    }

    private async Task KirimSandiAsync()
    {
        if (_jaringanDipilih == null || string.IsNullOrEmpty(KotakSandi.Password)) return;
        await SambungkanAsync(_jaringanDipilih, KotakSandi.Password);
    }

    private async Task SambungkanAsync(JaringanWifi jaringan, string? sandi)
    {
        if (_adapter == null) return;
        StatusWifi.Text = $"Menghubungkan ke {jaringan.Ssid}...";
        PanelSandi.Visibility = Visibility.Collapsed;

        try
        {
            var hasil = sandi == null
                ? await _adapter.ConnectAsync(jaringan.Network, WiFiReconnectionKind.Automatic)
                : await _adapter.ConnectAsync(jaringan.Network, WiFiReconnectionKind.Automatic,
                    new PasswordCredential { Password = sandi });

            if (hasil.ConnectionStatus == WiFiConnectionStatus.Success)
            {
                KotakSandi.Clear();
                await CariJaringanAsync();
            }
            else if (jaringan.Aman && hasil.ConnectionStatus == WiFiConnectionStatus.InvalidCredential)
            {
                _jaringanDipilih = jaringan;
                LabelSandi.Text = sandi == null
                    ? $"Masukkan kata sandi untuk {jaringan.Ssid}"
                    : "Kata sandi salah, coba lagi";
                StatusWifi.Text = "Perlu kata sandi";
                KotakSandi.Clear();
                PanelSandi.Visibility = Visibility.Visible;
                KotakSandi.Focus();
            }
            else
            {
                StatusWifi.Text = $"Gagal terhubung ({hasil.ConnectionStatus})";
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusWifi.Text = "Gagal: " + ex.Message;
        }
    }

    // ================= BLUETOOTH =================
    private async Task MuatBluetoothAsync()
    {
        PanelBluetooth.Visibility = Visibility.Visible;
        try
        {
            _radioBt = await AmbilRadioAsync(RadioKind.Bluetooth);
            if (_radioBt == null)
            {
                StatusBt.Text = "Bluetooth tidak ditemukan atau akses ditolak.";
                SaklarBt.IsEnabled = false;
                return;
            }

            bool nyala = _radioBt.State == RadioState.On;
            SaklarBt.IsChecked = nyala;
            if (!nyala)
            {
                StatusBt.Text = "Bluetooth mati";
                return;
            }
            await MuatPerangkatBluetoothAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusBt.Text = "Gagal memuat Bluetooth: " + ex.Message;
        }
    }

    private async Task MuatPerangkatBluetoothAsync()
    {
        StatusBt.Text = "Memuat perangkat...";
        var selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
        var info = await DeviceInformation.FindAllAsync(selector);

        var daftar = new List<PerangkatBluetooth>();
        foreach (var item in info)
        {
            try
            {
                using var perangkat = await BluetoothDevice.FromIdAsync(item.Id);
                bool tersambung = perangkat?.ConnectionStatus == BluetoothConnectionStatus.Connected;
                daftar.Add(new PerangkatBluetooth(item.Name, tersambung));
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        DaftarBt.ItemsSource = daftar.OrderByDescending(d => d.Tersambung).ThenBy(d => d.Nama).ToList();
        int jumlah = daftar.Count(d => d.Tersambung);
        StatusBt.Text = daftar.Count == 0 ? "Belum ada perangkat yang dipasangkan"
            : jumlah > 0 ? $"{jumlah} perangkat tersambung" : "Tidak ada perangkat tersambung";
    }

    private async void SaklarBt_Click(object sender, RoutedEventArgs e)
    {
        if (_radioBt == null) return;
        bool nyala = SaklarBt.IsChecked == true;
        try
        {
            var hasil = await _radioBt.SetStateAsync(nyala ? RadioState.On : RadioState.Off);
            if (hasil != RadioAccessStatus.Allowed)
            {
                SaklarBt.IsChecked = !nyala;
                StatusBt.Text = "Windows tidak mengizinkan perubahan ini.";
                return;
            }

            if (nyala)
            {
                StatusBt.Text = "Menyalakan Bluetooth...";
                await Task.Delay(1500);
                await MuatPerangkatBluetoothAsync();
            }
            else
            {
                DaftarBt.ItemsSource = null;
                StatusBt.Text = "Bluetooth mati";
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusBt.Text = "Gagal: " + ex.Message;
        }
    }
}
