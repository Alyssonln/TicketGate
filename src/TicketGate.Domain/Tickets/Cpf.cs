using System.Diagnostics.CodeAnalysis;

namespace TicketGate.Domain.Tickets;

/// <summary>
/// A Brazilian taxpayer number (CPF): eleven digits whose last two are check digits. Kept as its digits; shown only
/// masked (<see cref="Masked"/>), the way the LGPD guidance shows it.
/// </summary>
public sealed record Cpf
{
    private Cpf(string digits) => Digits = digits;

    public string Digits { get; }

    /// <summary>Only the middle six digits, e.g. <c>***.982.247-**</c>.</summary>
    public string Masked => $"***.{Digits[3..6]}.{Digits[6..9]}-**";

    /// <summary>Reads a CPF typed with or without its dots and dash; false if its shape or check digits are wrong.</summary>
    public static bool TryParse(string? typed, [NotNullWhen(true)] out Cpf? cpf)
    {
        cpf = null;
        var digits = (typed ?? "").Trim().Replace(".", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
        if (digits.Length != 11 || !digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        // Eleven equal digits pass the check-digit arithmetic but are no one's CPF.
        if (digits.All(d => d == digits[0]))
        {
            return false;
        }

        if (CheckDigit(digits, 9) != digits[9] - '0' || CheckDigit(digits, 10) != digits[10] - '0')
        {
            return false;
        }

        cpf = new Cpf(digits);
        return true;
    }

    /// <summary>Restores a CPF the database kept, already checked when it was set.</summary>
    public static Cpf FromStored(string digits) =>
        TryParse(digits, out var cpf) ? cpf : throw new DomainException("The stored CPF is not valid.");

    /// <summary>The check digit at <paramref name="position"/> (9 or 10), from the digits before it (mod 11).</summary>
    private static int CheckDigit(string digits, int position)
    {
        var sum = 0;
        for (var i = 0; i < position; i++)
        {
            sum += (digits[i] - '0') * (position + 1 - i);
        }

        var remainder = sum % 11;
        return remainder < 2 ? 0 : 11 - remainder;
    }
}
