// Renders every EW-*.svg in the folder given (default: the current one) to <name>.png (256 px) and
// <name>.ico (16-256 px). Run as `mise run logo`. Windows has no SVG rasteriser of its own, so resvg
// comes from mise.toml. The rendered files are committed; this runs only after an SVG changes.
#:property TreatWarningsAsErrors=true
// AOT would restore its compiler from NuGet, and the user's NuGet config has no sources.
#:property PublishAot=false

using System.Diagnostics;

int[] sizes = [16, 24, 32, 48, 64, 128, 256];
var folder = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
var work = Directory.CreateTempSubdirectory("EWLogo-");
try
{
    foreach (var svg in Directory.GetFiles(folder, "EW-*.svg"))
    {
        var pngs = sizes.ToDictionary(s => s, s => Render(svg, s));
        var stem = Path.Combine(folder, Path.GetFileNameWithoutExtension(svg));
        File.WriteAllBytes(stem + ".png", pngs[256]);
        File.WriteAllBytes(stem + ".ico", Ico(pngs));
        Console.WriteLine($"{Path.GetFileName(stem)}: .png, .ico");
    }
}
finally
{
    work.Delete(recursive: true);
}

byte[] Render(string svg, int size)
{
    var png = Path.Combine(work.FullName, $"{size}.png");
    var start = new ProcessStartInfo("resvg") { ArgumentList = { "-w", $"{size}", "-h", $"{size}", svg, png } };
    using var resvg = Process.Start(start) ?? throw new InvalidOperationException("resvg did not start.");
    resvg.WaitForExit();
    if (resvg.ExitCode != 0) throw new InvalidOperationException($"resvg failed on {svg} at {size} px.");
    return File.ReadAllBytes(png);
}

// PNG-compressed entries, which Windows reads since Vista; they keep the file small.
byte[] Ico(Dictionary<int, byte[]> pngs)
{
    using var ms = new MemoryStream();
    using var w = new BinaryWriter(ms);
    w.Write((ushort)0);
    w.Write((ushort)1);
    w.Write((ushort)pngs.Count);
    var offset = 6 + 16 * pngs.Count;
    foreach (var (size, png) in pngs)
    {
        var edge = (byte)(size % 256);   // 0 means 256
        w.Write(edge);
        w.Write(edge);
        w.Write((byte)0);
        w.Write((byte)0);
        w.Write((ushort)1);
        w.Write((ushort)32);
        w.Write(png.Length);
        w.Write(offset);
        offset += png.Length;
    }
    foreach (var png in pngs.Values) w.Write(png);
    w.Flush();
    return ms.ToArray();
}
