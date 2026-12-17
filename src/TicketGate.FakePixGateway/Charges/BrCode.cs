using System.Globalization;
using System.Text;

namespace TicketGate.FakePixGateway.Charges;

/// <summary>
/// The Pix "copia e cola" string, also what the QR code encodes: EMV MPM fields (2-digit id, 2-digit length,
/// value) closed by a CRC16-CCITT. Dynamic codes carry only the payload's URL; the amount and txid come from
/// that payload, never from the code (BCB, Manual de Padrões para Iniciação do Pix, §2.7).
/// </summary>
internal static class BrCode
{
    private const int MaxMerchantName = 25;
    private const int MaxMerchantCity = 15;

    public static string Dynamic(string location, string merchantName, string merchantCity)
    {
        var text = new StringBuilder()
            .Append(Field("00", "01")) // payload format
            .Append(Field("01", "12")) // dynamic: meant to be paid once
            .Append(Field("26", Field("00", "br.gov.bcb.pix") + Field("25", location)))
            .Append(Field("52", "0000")) // merchant category code
            .Append(Field("53", "986")) // BRL
            .Append(Field("58", "BR"))
            .Append(Field("59", Cut(merchantName, MaxMerchantName)))
            .Append(Field("60", Cut(merchantCity, MaxMerchantCity)))
            .Append(Field("62", Field("05", "***"))) // txid: in the payload, not here
            .Append("6304")
            .ToString();

        return text + Crc16(Encoding.UTF8.GetBytes(text)).ToString("X4", CultureInfo.InvariantCulture);
    }

    private static string Field(string id, string value) =>
        id + value.Length.ToString("D2", CultureInfo.InvariantCulture) + value;

    private static string Cut(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];

    /// <summary>CRC16-CCITT-FALSE: polynomial 0x1021, initial value 0xFFFF, no reflection.</summary>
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
