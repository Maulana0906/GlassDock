using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace MyDock;

public partial class MainWindow : Window
{
    private static readonly string Windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static readonly string System32 = Environment.SystemDirectory;

    // Daftar aplikasi: (nama, lokasi). Tambah atau hapus baris sesukamu.
    private readonly (string Nama, string Lokasi)[] _aplikasi =
    {
        ("File Explorer", Path.Combine(Windir, "explorer.exe")),
        ("Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"),
        ("Visual Studio Code", @"C:\Users\Lenovo\AppData\Local\Programs\Microsoft VS Code\Code.exe"),
        ("Notion", @"C:\Users\Lenovo\AppData\Local\Programs\Notion\Notion.exe"),
        ("Git Bash", @"C:\Program Files\Git\git-bash.exe"),
    };

    public MainWindow()
    {
        InitializeComponent();
        MuatIkon();
        TambahTombolStart();
        SizeChanged += (_, _) => AturPosisi();
        Loaded += (_, _) =>
        {
            AturPosisi();
            new StatusWindow { Owner = this }.Show();
        };
    }

    private void AturPosisi()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Bottom - ActualHeight;
    }

    private void MuatIkon()
    {
        foreach (var (nama, lokasi) in _aplikasi)
        {
            if (!File.Exists(lokasi) && !Directory.Exists(lokasi)) continue;

            var tombol = new Button
            {
                ToolTip = nama,
                Content = new Image { Source = AmbilIkon(lokasi), Width = 26, Height = 26 }
            };
            tombol.Click += (_, _) => Buka(lokasi);
            IconPanel.Children.Add(tombol);
        }
    }

    private static void Buka(string lokasi)
    {
        try
        {
            Process.Start(new ProcessStartInfo(lokasi) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Tidak bisa membuka: {ex.Message}", "MyDock");
        }
    }

    private static BitmapSource? AmbilIkon(string lokasi)
    {
        var info = new SHFILEINFO();
        SHGetFileInfo(lokasi, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x100); // ikon besar
        if (info.hIcon == IntPtr.Zero) return null;

        var gambar = Imaging.CreateBitmapSourceFromHIcon(
            info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        DestroyIcon(info.hIcon);
        return gambar;
    }

    private void TambahTombolStart()
    {
        var tombol = new Button
        {
            ToolTip = "Start",
            Content = new TextBlock
            {
                Text = "\uE700", // ikon menu bawaan Windows
                FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                FontSize = 22
            }
        };
       tombol.Click += (_, _) => TampilkanStart();
        IconPanel.Children.Insert(0, tombol); // taruh paling kiri
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    private StartWindow? _start;
    private DateTime _waktuTutupStart;

    private void TampilkanStart()
    {
        if ((DateTime.Now - _waktuTutupStart).TotalMilliseconds < 300) return;

        _start?.Close();
        var start = new StartWindow(this);
        start.Closed += (_, _) =>
        {
            _waktuTutupStart = DateTime.Now;
            if (_start == start) _start = null;
        };
        _start = start;
        start.Show();
    }

    private void Keluar_Click(object sender, RoutedEventArgs e) => Close();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes,
        ref SHFILEINFO info, uint size, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
