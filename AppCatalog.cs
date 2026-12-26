using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows;

namespace MyDock;

public record AppEntry(string Name, string AppId)
{
    public ImageSource? Ikon => AppCatalog.AmbilIkon(this);
}

public class DataStart
{
    public List<string> Disematkan { get; set; } = new();
    public List<string> Terbaru { get; set; } = new();
}

public static class AppCatalog
{
    private static Task? _tugas;
    private static DataStart _data = new();
    private static readonly Dictionary<string, ImageSource?> _ikon = new();

    private static readonly string FileData = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyDock", "start.json");

    // Nama aplikasi yang disematkan otomatis saat pertama kali dijalankan
    private static readonly string[] NamaDefault =
    {
        "File Explorer", "Microsoft Edge", "Notepad", "Calculator", "Kalkulator",
        "Settings", "Pengaturan", "Microsoft Store", "Spotify", "Notion"
    };

    public static List<AppEntry> Semua { get; private set; } = new();

    public static Task MuatAsync() => _tugas ??= Task.Run(Muat);

    private static void Muat()
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add("[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; " +
                                 "ConvertTo-Json -InputObject @(Get-StartApps) -Compress");

            using var proses = Process.Start(psi)!;
            string json = proses.StandardOutput.ReadToEnd().TrimStart('\uFEFF');
            proses.WaitForExit();

            using var dokumen = JsonDocument.Parse(json);
            var daftar = new List<AppEntry>();
            foreach (var el in dokumen.RootElement.EnumerateArray())
            {
                var nama = el.GetProperty("Name").GetString();
                var id = el.GetProperty("AppID").GetString();
                if (!string.IsNullOrWhiteSpace(nama) && !string.IsNullOrWhiteSpace(id))
                    daftar.Add(new AppEntry(nama!, id!));
            }

            Semua = daftar
                .GroupBy(a => a.AppId)
                .Select(g => g.First())
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }

        MuatData();
    }

    // ---------- Data tersimpan (disematkan & terbaru) ----------
    private static void MuatData()
    {
        try
        {
            if (File.Exists(FileData))
            {
                _data = JsonSerializer.Deserialize<DataStart>(File.ReadAllText(FileData)) ?? new DataStart();
                return;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }

        _data = new DataStart();
        foreach (var nama in NamaDefault)
        {
            var app = Semua.FirstOrDefault(a => a.Name.Equals(nama, StringComparison.OrdinalIgnoreCase));
            if (app != null && !_data.Disematkan.Contains(app.AppId))
                _data.Disematkan.Add(app.AppId);
        }
        Simpan();
    }

    private static void Simpan()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileData)!);
            File.WriteAllText(FileData, JsonSerializer.Serialize(_data));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private static AppEntry? PerId(string id) => Semua.FirstOrDefault(a => a.AppId == id);

    public static List<AppEntry> Disematkan() =>
        _data.Disematkan.Select(PerId).OfType<AppEntry>().ToList();

    public static List<AppEntry> Terbaru() =>
        _data.Terbaru.Select(PerId).OfType<AppEntry>().Take(4).ToList();

    public static bool Tersemat(AppEntry app) => _data.Disematkan.Contains(app.AppId);

    public static void UbahSemat(AppEntry app)
    {
        if (!_data.Disematkan.Remove(app.AppId))
            _data.Disematkan.Add(app.AppId);
        Simpan();
    }

    // ---------- Pencarian & peluncuran ----------
    public static List<AppEntry> Cari(string kata)
    {
        kata = kata.Trim();
        if (kata.Length == 0) return new();

        static int Skor(string nama, string q)
        {
            if (nama.StartsWith(q, StringComparison.CurrentCultureIgnoreCase)) return 3;
            if (nama.Contains(" " + q, StringComparison.CurrentCultureIgnoreCase)) return 2;
            if (nama.Contains(q, StringComparison.CurrentCultureIgnoreCase)) return 1;
            return 0;
        }

        return Semua
            .Select(a => (App: a, Skor: Skor(a.Name, kata)))
            .Where(x => x.Skor > 0)
            .OrderByDescending(x => x.Skor)
            .ThenBy(x => x.App.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(8)
            .Select(x => x.App)
            .ToList();
    }

    public static void Luncurkan(AppEntry app)
    {
        try
        {
            Process.Start(new ProcessStartInfo($@"shell:AppsFolder\{app.AppId}") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }

        _data.Terbaru.Remove(app.AppId);
        _data.Terbaru.Insert(0, app.AppId);
        if (_data.Terbaru.Count > 8) _data.Terbaru.RemoveRange(8, _data.Terbaru.Count - 8);
        Simpan();
    }

    // ---------- Ikon ----------
    public static ImageSource? AmbilIkon(AppEntry app)
    {
        if (_ikon.TryGetValue(app.AppId, out var cache)) return cache;

        ImageSource? hasil = null;
        IntPtr pidl = IntPtr.Zero;
        try
        {
            if (SHParseDisplayName(@"shell:AppsFolder\" + app.AppId, IntPtr.Zero, out pidl, 0, out _) == 0
                && pidl != IntPtr.Zero)
            {
                var info = new SHFILEINFO();
                SHGetFileInfoPidl(pidl, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x108); // ikon dari PIDL
                if (info.hIcon != IntPtr.Zero)
                {
                    var gambar = Imaging.CreateBitmapSourceFromHIcon(
                        info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    gambar.Freeze();
                    DestroyIcon(info.hIcon);
                    hasil = gambar;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
        finally
        {
            if (pidl != IntPtr.Zero) CoTaskMemFree(pidl);
        }

        _ikon[app.AppId] = hasil;
        return hasil;
    }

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

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoPidl(IntPtr pidl, uint attributes,
        ref SHFILEINFO info, uint size, uint flags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string nama, IntPtr bindingContext,
        out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr pointer);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
