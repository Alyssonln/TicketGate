using TicketGate.Domain.Tickets;

namespace TicketGate.Domain.UnitTests.Tickets;

public sealed class CpfTests
{
    [Theory]
    [InlineData("529.982.247-25", "52998224725")]
    [InlineData("52998224725", "52998224725")]
    [InlineData(" 111.444.777-35 ", "11144477735")]
    public void A_cpf_with_valid_check_digits_is_kept_as_its_eleven_digits(string typed, string digits)
    {
        Cpf.TryParse(typed, out var cpf).ShouldBeTrue();

        cpf!.Digits.ShouldBe(digits);
    }

    [Theory]
    [InlineData("529.982.247-24")]
    [InlineData("529.982.247-52")]
    [InlineData("111.111.111-11")]
    [InlineData("5299822472")]
    [InlineData("529982247255")]
    [InlineData("529.982.247-2x")]
    [InlineData("")]
    public void A_cpf_with_wrong_check_digits_or_shape_is_refused(string typed)
    {
        Cpf.TryParse(typed, out var cpf).ShouldBeFalse();

        cpf.ShouldBeNull();
    }

    [Fact]
    public void A_cpf_is_shown_masked()
    {
        var cpf = Cpf.FromStored("52998224725");

        cpf.Masked.ShouldBe("***.982.247-**");
    }
}
