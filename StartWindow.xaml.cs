using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDock;

public partial class StartWindow : Window
{
    private readonly Window _jangkar;
    private List<AppEntry> _hasil = new();
    private DateTime _waktuTutupMenu;

    public StartWindow(Window jangkar)
    {
        InitializeComponent();
        _jangkar = jangkar;
        Owner = jangkar;

        var nama = Environment.UserName;
        TeksPengguna.Text = nama;
        TeksInisial.Text = nama.Length > 0 ? nama[..1].ToUpper() : "?";

        SizeChanged += (_, _) => AturPosisi();
        Loaded += async (_, _) =>
        {
            CariKotak.Focus();
            await AppCatalog.MuatAsync();
            Segarkan();
        };
    }

    // Muncul tepat di atas dock, rata kiri
    private void AturPosisi()
    {
        var area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left, Math.Min(_jangkar.Left, area.Right - ActualWidth));
        Top = _jangkar.Top - ActualHeight + 16;
    }

    private void Window_Deactivated(object? sender, EventArgs e) => Close();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (MenuDaya.IsOpen) MenuDaya.IsOpen = false;
            else if (CariKotak.Text.Length > 0) CariKotak.Clear();
            else Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && PanelCari.Visibility == Visibility.Visible && _hasil.Count > 0)
        {
            Luncurkan(_hasil[0]);
            e.Handled = true;
        }
    }

    // ---------- Isi tampilan utama ----------
    private void Segarkan()
    {
        TeksMemuat.Visibility = Visibility.Collapsed;

        var disematkan = AppCatalog.Disematkan();
        ListDisematkan.ItemsSource = disematkan;
        JudulDisematkan.Visibility = disematkan.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var terbaru = AppCatalog.Terbaru();
        ListTerbaru.ItemsSource = terbaru;
        JudulTerbaru.Visibility = terbaru.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (AppCatalog.Semua.Count == 0)
        {
            TeksMemuat.Text = "Daftar aplikasi tidak bisa dimuat.";
            TeksMemuat.Visibility = Visibility.Visible;
        }
    }

    // ---------- Pencarian ----------
    private void CariKotak_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        Placeholder.Visibility = CariKotak.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var kata = CariKotak.Text.Trim();
        if (kata.Length == 0)
        {
            PanelCari.Visibility = Visibility.Collapsed;
            PanelUtama.Visibility = Visibility.Visible;
            return;
        }

        _hasil = AppCatalog.Cari(kata);
        ListHasil.ItemsSource = _hasil;
        TeksTidakAda.Visibility = _hasil.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TeksPetunjuk.Text = _hasil.Count > 0 ? $"Tekan Enter untuk membuka {_hasil[0].Name}" : "";
        TeksPetunjuk.Visibility = _hasil.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        PanelUtama.Visibility = Visibility.Collapsed;
        PanelCari.Visibility = Visibility.Visible;
    }

    // ---------- Klik aplikasi ----------
    private void Item_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is AppEntry app) Luncurkan(app);
    }

    private void Luncurkan(AppEntry app)
    {
        AppCatalog.Luncurkan(app);
        Close();
    }

    // Klik kanan: sematkan atau lepas sematan
    private void Item_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var elemen = (FrameworkElement)sender;
        if (elemen.DataContext is not AppEntry app) return;

        var menu = new MenuItem { Header = AppCatalog.Tersemat(app) ? "Lepas sematan" : "Sematkan ke Start" };
        menu.Click += (_, _) =>
        {
            AppCatalog.UbahSemat(app);
            Segarkan();
        };
        elemen.ContextMenu = new ContextMenu { Items = { menu } };
    }

    // ---------- Dropdown daya ----------
    private void DayaBuka_Click(object sender, RoutedEventArgs e)
    {
        // Klik tombol saat menu terbuka = menutup menu
        if ((DateTime.Now - _waktuTutupMenu).TotalMilliseconds < 250) return;
        MenuDaya.IsOpen = true;
    }

    private void MenuDaya_Closed(object? sender, EventArgs e) => _waktuTutupMenu = DateTime.Now;

    private void Daya_Click(object sender, RoutedEventArgs e)
    {
        MenuDaya.IsOpen = false;

        switch ((string)((Button)sender).Tag)
        {
            case "lock":
                Close();
                LockWorkStation();
                break;
            case "sleep":
                Close();
                Task.Run(() => SetSuspendState(false, false, false));
                break;
            case "hibernate":
                if (HibernasiAktif())
                {
                    Close();
                    JalankanShutdown("/h");
                }
                else
                {
                    TampilkanPesan("Hibernasi belum aktif. Jalankan 'powercfg /hibernate on' di Command Prompt (admin).");
                }
                break;
            case "restart":
                Close();
                JalankanShutdown("/r /t 0");
                break;
            case "shutdown":
                Close();
                JalankanShutdown("/s /t 0");
                break;
        }
    }

    private void TampilkanPesan(string teks)
    {
        TeksPengguna.Text = teks;
        TeksPengguna.Foreground = new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28));
    }

    private static bool HibernasiAktif() =>
        Microsoft.Win32.Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power",
            "HibernateEnabled", 0) is int nilai && nilai == 1;

    private static void JalankanShutdown(string argumen)
    {
        try
        {
            Process.Start(new ProcessStartInfo("shutdown.exe", argumen)
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();

    [DllImport("powrprof.dll")]
    private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);
}