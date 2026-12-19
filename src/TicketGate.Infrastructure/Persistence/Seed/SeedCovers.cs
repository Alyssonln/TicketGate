using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace TicketGate.Infrastructure.Persistence.Seed;

/// <summary>
/// Cover images for the demo's Events: the photo embedded for it (Covers/, credited in Covers/CREDITS.md), or else a
/// vertical gradient between two colours of the visual identity, drawn as a PNG on the fly.
/// </summary>
internal static class SeedCovers
{
    /// <summary>Each seeded Event's photo, by its name.</summary>
    private static readonly Dictionary<string, string> Photos = new(StringComparer.Ordinal)
    {
        ["Festival Aurora"] = "festival-aurora.jpg",
        ["Noite de Jazz no Rio Negro"] = "noite-de-jazz.jpg",
        ["Clássico do Nordeste"] = "classico-do-nordeste.jpg",
        ["Riso Solto"] = "riso-solto.jpg",
        ["Rock na Praça"] = "rock-na-praca.jpg",
        ["Maratona do Acre"] = "maratona-do-acre.jpg",
        ["Comédia na Orla"] = "comedia-na-orla.jpg",
        ["Sunset Eletrônico"] = "sunset-eletronico.jpg",
        ["Vôlei de Praia: Etapa Floripa"] = "volei-de-praia.jpg",
        ["Concerto de Fim de Ano"] = "concerto-de-fim-de-ano.jpg",
        ["Festival de Carimbó"] = "festival-de-carimbo.jpg",
        ["Histórias de Pescador"] = "historias-de-pescador.jpg",
    };

    /// <summary>The cover of the seeded Event <paramref name="eventName"/>: its photo, or the <paramref name="index"/>-th gradient.</summary>
    public static (string ContentType, byte[] Bytes) For(string eventName, int index)
    {
        if (Photos.TryGetValue(eventName, out var file)
            && typeof(SeedCovers).Assembly.GetManifestResourceStream($"covers/{file}") is { } stream)
        {
            using (stream)
            {
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                return ("image/jpeg", bytes.ToArray());
            }
        }

        return ("image/png", Gradient(index));
    }

    public const int Width = 960;
    public const int Height = 540;

    /// <summary>The identity's flat colours (index.css, --event-*), as RGB.</summary>
    public static readonly (byte R, byte G, byte B)[] Palette =
    [
        (0x7C, 0x5C, 0xFF), // violet
        (0xC8, 0xF1, 0x35), // lime
        (0xFF, 0x8F, 0xB1), // pink
        (0x57, 0xD3, 0xFF), // sky
        (0xFF, 0xB5, 0x47), // orange
        (0x2C, 0x2C, 0x34), // graphite
    ];

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>A gradient from one palette colour to the next, picked by <paramref name="index"/>.</summary>
    public static byte[] Gradient(int index) =>
        Png(Palette[index % Palette.Length], Palette[(index + 1) % Palette.Length]);

    private static byte[] Png((byte R, byte G, byte B) top, (byte R, byte G, byte B) bottom)
    {
        // Each scanline: filter type 0 (none), then RGB pixels.
        var raw = new byte[Height * (1 + (Width * 3))];
        for (var y = 0; y < Height; y++)
        {
            var t = y / (double)(Height - 1);
            var row = y * (1 + (Width * 3));
            var r = Mix(top.R, bottom.R, t);
            var g = Mix(top.G, bottom.G, t);
            var b = Mix(top.B, bottom.B, t);
            for (var x = 0; x < Width; x++)
            {
                var pixel = row + 1 + (x * 3);
                raw[pixel] = r;
                raw[pixel + 1] = g;
                raw[pixel + 2] = b;
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        header[8] = 8; // bits per channel
        header[9] = 2; // truecolour (RGB)

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", compressed.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static byte Mix(byte from, byte to, double t) => (byte)Math.Round(from + ((to - from) * t));

    private static void WriteChunk(Stream png, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);

        var typeAndData = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, typeAndData);
        data.CopyTo(typeAndData, 4);
        png.Write(typeAndData);

        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(typeAndData));
        png.Write(number);
    }

    private static uint Crc32(byte[] bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (var n = 0u; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
