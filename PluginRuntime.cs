using System.Diagnostics;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.IO.Compression;

namespace CrispDock;

internal sealed class DockPlugin
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string TargetApp { get; set; } = "";
    public string Version { get; set; } = "";
    public string EntryType { get; set; } = "";
    public string ScriptOrPayload { get; set; } = "";
}

internal static class CrispDockPluginRuntime
{
    private static readonly string SuiteDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CrispSuite");
    private static readonly string ActivePath = Path.Combine(SuiteDir, "active-plugins.json");
    private static readonly object _gate = new();
    private static List<DockPlugin> _plugins = new();
    private static FileSystemWatcher? _watcher;
    private static System.Threading.Timer? _debounce;

    public static event Action? Changed;

    public static void Start()
    {
        Reload();
        try
        {
            Directory.CreateDirectory(SuiteDir);
            _watcher = new FileSystemWatcher(SuiteDir, "active-plugins.json") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime, EnableRaisingEvents = true, IncludeSubdirectories = false };
            _watcher.Changed += (_, _) => Debounce();
            _watcher.Created += (_, _) => Debounce();
            _watcher.Renamed += (_, _) => Debounce();
            _watcher.Deleted += (_, _) => Debounce();
        }
        catch { }
    }

    private static void Debounce() { _debounce?.Dispose(); _debounce = new System.Threading.Timer(_ => { Reload(); Changed?.Invoke(); }, null, 250, Timeout.Infinite); }

    public static void Reload()
    {
        try
        {
            if (!File.Exists(ActivePath)) { lock (_gate) _plugins = new(); return; }
            var json = File.ReadAllText(ActivePath);
            var list = JsonSerializer.Deserialize<List<DockPlugin>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
            lock (_gate) _plugins = list.Where(p => string.Equals(p.TargetApp, "CrispDock", StringComparison.OrdinalIgnoreCase)).ToList();
        }
        catch { lock (_gate) _plugins = new(); }
    }

    public static List<DockPlugin> Snapshot() { lock (_gate) return _plugins.ToList(); }
    public static bool Has(string id) => Snapshot().Any(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static bool HasImageConverter => Has("crispdock-webp-convert") || Has("crispdock-image-compressor-pdf");
    public static bool HasPdfMerger => Has("crispdock-pdf-merge") || Has("crispdock-image-compressor-pdf");
    public static bool HasHashBase64 => Has("crispdock-base64-hash");
    public static bool HasSmartCompressorPdf => Has("crispdock-image-compressor-pdf");

    public static string? ConvertImage(string sourcePath, string targetFormat)
    {
        try
        {
            var ext = (targetFormat ?? "webp").ToLowerInvariant();
            if (ext != "png" && ext != "jpg" && ext != "jpeg" && ext != "webp") ext = "png";
            if (ext == "webp") ext = "png"; // GDI+ doesn't encode webp natively; use PNG as safe high-quality fallback
            var dir = Path.GetDirectoryName(sourcePath) ?? Path.GetTempPath();
            var name = Path.GetFileNameWithoutExtension(sourcePath) + "_converted." + ext;
            var outPath = Path.Combine(dir, name);
            int i = 1; while (File.Exists(outPath)) { outPath = Path.Combine(dir, Path.GetFileNameWithoutExtension(sourcePath) + $"_converted_{i}.{ext}"); i++; }
            using var img = Image.FromFile(sourcePath);
            var fmt = ext == "jpg" || ext == "jpeg" ? ImageFormat.Jpeg : ImageFormat.Png;
            if (fmt == ImageFormat.Jpeg)
            {
                var encoder = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
                if (encoder != null)
                {
                    using var ep = new EncoderParameters(1);
                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
                    img.Save(outPath, encoder, ep);
                }
                else img.Save(outPath, fmt);
            }
            else img.Save(outPath, fmt);
            return outPath;
        }
        catch { return null; }
    }

    public static string? CompressImageWebOptimized(string sourcePath, int maxDimension = 1920, long jpegQuality = 82L)
    {
        try
        {
            if (!File.Exists(sourcePath)) return null;
            var ext = Path.GetExtension(sourcePath).ToLowerInvariant();
            if (ext is not ".png" and not ".jpg" and not ".jpeg" and not ".bmp") return null;

            using var src = Image.FromFile(sourcePath);
            int w = src.Width;
            int h = src.Height;
            double scale = 1.0;
            int maxDim = Math.Max(w, h);
            if (maxDim > maxDimension) scale = (double)maxDimension / maxDim;
            int tw = Math.Max(1, (int)Math.Round(w * scale));
            int th = Math.Max(1, (int)Math.Round(h * scale));

            using var bmp = new Bitmap(tw, th);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.Clear(Color.White);
                g.DrawImage(src, 0, 0, tw, th);
            }

            var dir = Path.GetDirectoryName(sourcePath) ?? Path.GetTempPath();
            var baseName = Path.GetFileNameWithoutExtension(sourcePath) + "_web";
            var outPath = Path.Combine(dir, baseName + ".jpg");
            int i = 1; while (File.Exists(outPath)) { outPath = Path.Combine(dir, baseName + "_" + i + ".jpg"); i++; }

            var encoder = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
            if (encoder != null)
            {
                using var ep = new EncoderParameters(1);
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, jpegQuality);
                bmp.Save(outPath, encoder, ep);
            }
            else
            {
                bmp.Save(outPath, ImageFormat.Jpeg);
            }
            return outPath;
        }
        catch { return null; }
    }

    public static List<string> CompressImages(IEnumerable<string> paths)
    {
        var results = new List<string>();
        foreach (var p in paths)
        {
            var outp = CompressImageWebOptimized(p);
            if (!string.IsNullOrWhiteSpace(outp)) results.Add(outp);
        }
        return results;
    }

    public static string? MergeToZip(IEnumerable<string> paths)
    {
        try
        {
            var list = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
            if (list.Count == 0) return null;
            var dir = Path.GetDirectoryName(list[0]) ?? Path.GetTempPath();
            var outPath = Path.Combine(dir, $"CrispDock_Bundle_{DateTime.Now:yyyyMMdd_HHmmss}.zip");
            if (File.Exists(outPath)) File.Delete(outPath);
            using var zip = ZipFile.Open(outPath, ZipArchiveMode.Create);
            foreach (var p in list)
            {
                if (File.Exists(p)) zip.CreateEntryFromFile(p, Path.GetFileName(p), CompressionLevel.Optimal);
                else if (Directory.Exists(p))
                {
                    foreach (var file in Directory.GetFiles(p, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(Path.GetDirectoryName(p) ?? p, file);
                        zip.CreateEntryFromFile(file, rel.Replace('\\','/'), CompressionLevel.Optimal);
                    }
                }
            }
            return outPath;
        }
        catch { return null; }
    }

    public static string? MergeImagesToPdf(IEnumerable<string> imagePaths)
    {
        // Simple PDF: embed each image as a full page using a minimal PDF writer (no external dep)
        try
        {
            var imgs = imagePaths.Where(File.Exists).ToList();
            if (imgs.Count == 0) return null;
            var dir = Path.GetDirectoryName(imgs[0]) ?? Path.GetTempPath();
            var outPath = Path.Combine(dir, $"CrispDock_Merge_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
            using var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write);
            using var bw = new BinaryWriter(fs, Encoding.ASCII, leaveOpen: true);
            var xref = new List<long>();
            void Write(string s) { var bytes = Encoding.ASCII.GetBytes(s); bw.Write(bytes); }
            Write("%PDF-1.4\n");
            int obj = 1;
            var pageObjIds = new List<int>();
            var imageObjIds = new List<(int objId, int w, int h)>();

            // prepare images as JPEG objects
            foreach (var path in imgs)
            {
                using var src = Image.FromFile(path);
                using var ms = new MemoryStream();
                // save as JPEG for compactness
                var encoder = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
                if (encoder != null) { using var ep = new EncoderParameters(1); ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L); src.Save(ms, encoder, ep); }
                else src.Save(ms, ImageFormat.Jpeg);
                var bytes = ms.ToArray();
                xref.Add(fs.Position);
                int imgObj = obj++;
                Write($"{imgObj} 0 obj\n<< /Type /XObject /Subtype /Image /Width {src.Width} /Height {src.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {bytes.Length} >>\nstream\n");
                bw.Write(bytes);
                Write("\nendstream\nendobj\n");
                imageObjIds.Add((imgObj, src.Width, src.Height));
            }

            // pages content + page objects
            int pagesObjId = obj + (imageObjIds.Count * 2);
            for (int i = 0; i < imageObjIds.Count; i++)
            {
                var (imgObj, w, h) = imageObjIds[i];
                // scale to A4-ish points (595x842) keeping aspect
                double pageW = 595, pageH = 842;
                double scale = Math.Min(pageW / w, pageH / h);
                double dw = w * scale; double dh = h * scale;
                double x = (pageW - dw) / 2; double y = (pageH - dh) / 2;
                string content = $"q {dw:0.##} 0 0 {dh:0.##} {x:0.##} {y:0.##} cm /Im{i} Do Q\n";
                var contentBytes = Encoding.ASCII.GetBytes(content);
                xref.Add(fs.Position);
                int contentObj = obj++;
                Write($"{contentObj} 0 obj\n<< /Length {contentBytes.Length} >>\nstream\n");
                bw.Write(contentBytes);
                Write("endstream\nendobj\n");

                xref.Add(fs.Position);
                int pageObj = obj++;
                pageObjIds.Add(pageObj);
                Write($"{pageObj} 0 obj\n<< /Type /Page /Parent {pagesObjId} 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /Im{i} {imgObj} 0 R >> >> /Contents {contentObj} 0 R >>\nendobj\n");
            }

            // pages root
            xref.Add(fs.Position);
            Write($"{pagesObjId} 0 obj\n<< /Type /Pages /Kids [{string.Join(" ", pageObjIds.Select(id => id + " 0 R"))}] /Count {pageObjIds.Count} >>\nendobj\n");
            int catalogId = pagesObjId + 1;
            xref.Add(fs.Position);
            Write($"{catalogId} 0 obj\n<< /Type /Catalog /Pages {pagesObjId} 0 R >>\nendobj\n");

            long xrefPos = fs.Position;
            Write($"xref\n0 {catalogId + 1}\n0000000000 65535 f \n");
            foreach (var pos in xref) Write($"{pos:0000000000} 00000 n \n");
            Write($"trailer\n<< /Size {catalogId + 1} /Root {catalogId} 0 R >>\nstartxref\n{xrefPos}\n%%EOF");
            return outPath;
        }
        catch { return null; }
    }

    public static string? CopyHashOrBase64(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var bytes = File.ReadAllBytes(path);
                var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                var b64 = Convert.ToBase64String(bytes);
                var ext = Path.GetExtension(path).Trim('.').ToLowerInvariant();
                var mime = ext switch { "png" => "image/png", "jpg" or "jpeg" => "image/jpeg", "gif" => "image/gif", "webp" => "image/webp", "svg" => "image/svg+xml", "txt" => "text/plain", "json" => "application/json", "pdf" => "application/pdf", _ => "application/octet-stream" };
                var dataUri = $"data:{mime};base64,{b64}";
                var text = $"SHA256: {sha}\n\nBase64 (Data URI):\n{(dataUri.Length > 8000 ? dataUri[..8000] + "...(truncated)" : dataUri)}";
                Clipboard.SetText(text);
                return sha;
            }
            if (Directory.Exists(path)) { Clipboard.SetText($"SHA256: (Ordner nicht unterstützt)"); return null; }
            return null;
        }
        catch { return null; }
    }

    public static string? CopyHashOrBase64Text(string text)
    {
        try
        {
            var bytes = Encoding.UTF8.GetBytes(text ?? "");
            var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var b64 = Convert.ToBase64String(bytes);
            Clipboard.SetText($"SHA256: {sha}\n\nBase64:\n{b64}");
            return sha;
        }
        catch { return null; }
    }
}

