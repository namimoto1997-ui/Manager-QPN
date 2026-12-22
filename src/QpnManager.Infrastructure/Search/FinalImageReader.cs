using DocumentFormat.OpenXml.Packaging;
using Tesseract;

namespace QpnManager.Infrastructure.Search;

internal sealed class FinalImageReader : IDisposable
{
    static FinalImageReader() => TesseractEnviornment.CustomSearchPath = AppContext.BaseDirectory;

    private TesseractEngine? _engine;
    private readonly Dictionary<Uri, string[]> _cache = new();
    public int Recognized { get; private set; }
    public int Unreadable { get; private set; }
    public string? Error { get; private set; }

    public string[] Read(SlidePart slide, string? id)
    {
        try
        {
            if (id == null || slide.GetPartById(id) is not ImagePart image)
            {
                Unreadable++;
                return [];
            }
            if (_cache.TryGetValue(image.Uri, out var result)) return result;
            using var input = image.GetStream(FileMode.Open, FileAccess.Read);
            using var bytes = new MemoryStream();
            var buffer = new byte[81920];
            int n;
            while ((n = input.Read(buffer)) > 0)
            {
                if (bytes.Length + n > 24 * 1024 * 1024) throw new InvalidDataException("Ảnh lớn hơn 24 MB.");
                bytes.Write(buffer, 0, n);
            }
            using var pix = Pix.LoadFromMemory(bytes.ToArray());
            if (pix.Width < 60 || pix.Height < 15) return [];
            _engine ??= new TesseractEngine(Path.Combine(AppContext.BaseDirectory, "ocr"), "vie", EngineMode.LstmOnly);
            using var gray = pix.ConvertTo8(0);
            var scale = Math.Clamp(1440f / pix.Width, 1f, 2f);
            using var normalized = gray.Scale(scale, scale);
            // Avoid amplifying JPEG compression noise around small accents.
            if (image.ContentType == "image/png" && normalized.Width >= 1200 && normalized.Width * (long)normalized.Height < 6000000)
                StrengthenStrokes(normalized);
            using var page = _engine.Process(normalized, PageSegMode.SingleBlock);
            result = page.GetText().Split(['\r','\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(s => s.Any(char.IsLetterOrDigit)).ToArray();
            if (result.Length == 0) Unreadable++;
            else Recognized++;
            _cache[image.Uri] = result;
            return result;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Unreadable++;
            Error ??= ex.GetBaseException().Message;
            return [];
        }
    }

    // A 3x3 minimum filter keeps faint Vietnamese diacritics connected on light backgrounds.
    private static void StrengthenStrokes(Pix gray)
    {
        var data = gray.GetData();
        int stride = data.WordsPerLine * 4;
        var src = new byte[stride * gray.Height];
        data.EndianByteSwap();
        System.Runtime.InteropServices.Marshal.Copy(data.Data, src, 0, src.Length);
        var dst = (byte[])src.Clone();
        for (int y = 1; y < gray.Height - 1; y++)
            for (int x = 1; x < gray.Width - 1; x++)
            {
                int i = y * stride + x;
                for (int j = i - stride; j <= i + stride; j += stride)
                    dst[i] = Math.Min(dst[i], Math.Min(src[j], Math.Min(src[j - 1], src[j + 1])));
            }
        System.Runtime.InteropServices.Marshal.Copy(dst, 0, data.Data, dst.Length);
        data.EndianByteSwap();
    }

    public void Dispose() => _engine?.Dispose();
}
