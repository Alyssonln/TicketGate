using TicketGate.FakePixGateway.Charges;

namespace TicketGate.FakePixGateway.Tests;

public sealed class BrCodeTests
{
    /// <summary>The dynamic QR example of BCB's "Manual de Padrões para Iniciação do Pix", §2.7.2.</summary>
    private const string ManualExample =
        "00020101021226700014br.gov.bcb.pix2548pix.example.com/8b3da2f39a4140d1a91abd93113bd441"
        + "5204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***630464E4";

    [Fact]
    public void A_dynamic_br_code_matches_the_central_bank_manual_byte_for_byte()
    {
        var brCode = BrCode.Dynamic("pix.example.com/8b3da2f39a4140d1a91abd93113bd441", "Fulano de Tal", "BRASILIA");

        brCode.ShouldBe(ManualExample);
    }

    [Fact]
    public void The_crc_of_the_manual_example_is_the_one_the_manual_prints()
    {
        BrCodeReader.HasValidCrc(ManualExample).ShouldBeTrue();
        BrCodeReader.HasValidCrc(ManualExample[..^4] + "64E5").ShouldBeFalse();
    }

    [Fact]
    public void Names_and_cities_are_cut_to_what_the_standard_allows()
    {
        var brCode = BrCode.Dynamic("pix.example.com/x", "TICKETGATE DEMO COM UM NOME LONGO", "SAO JOSE DOS CAMPOS");

        var fields = BrCodeReader.Parse(brCode);
        fields["59"].ShouldBe("TICKETGATE DEMO COM UM NO");
        fields["60"].ShouldBe("SAO JOSE DOS CA");
        BrCodeReader.HasValidCrc(brCode).ShouldBeTrue();
    }
}
