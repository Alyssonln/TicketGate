using System.Globalization;
using System.Text;

namespace TicketGate.FakePixGateway.Tests;

/// <summary>
/// Reads a BR Code the way a payer's bank app would, independently of the gateway's own code: splits the EMV
/// TLV fields and checks the CRC16-CCITT (polynomial 0x1021, initial 0xFFFF) over everything up to "6304".
/// </summary>
internal static class BrCodeReader
{
    /// <summary>Top-level fields by id; sub-fields of 26 and 62 under "26.00", "26.25", "62.05".</summary>
    public static IReadOnlyDictionary<string, string> Parse(string brCode)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, value) in Tlv(brCode))
        {
            fields[id] = value;
            if (id is "26" or "62")
            {
                foreach (var (subId, subValue) in Tlv(value))
                {
                    fields[$"{id}.{subId}"] = subValue;
                }
            }
        }

        return fields;
    }

    public static bool HasValidCrc(string brCode)
    {
        var crcStart = brCode.Length - 4;
        if (crcStart < 4 || brCode[(crcStart - 4)..crcStart] != "6304")
        {
            return false;
        }

        var expected = Crc16(Encoding.UTF8.GetBytes(brCode[..crcStart])).ToString("X4", CultureInfo.InvariantCulture);
        return string.Equals(expected, brCode[crcStart..], StringComparison.Ordinal);
    }

    private static IEnumerable<(string Id, string Value)> Tlv(string text)
    {
        var position = 0;
        while (position < text.Length)
        {
            var id = text.Substring(position, 2);
            var length = int.Parse(text.AsSpan(position + 2, 2), CultureInfo.InvariantCulture);
            yield return (id, text.Substring(position + 4, length));
            position += 4 + length;
        }
    }

    private static ushort Crc16(byte[] bytes)
    {
        ushort crc = 0xFFFF;
        foreach (var b in bytes)
        {
            crc ^= (ushort)(b << 8);
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
            }
        }

        return crc;
    }
}
