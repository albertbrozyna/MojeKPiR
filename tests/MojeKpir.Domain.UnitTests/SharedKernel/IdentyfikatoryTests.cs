using MojeKpir.Domain.SharedKernel.Identyfikatory;

namespace MojeKpir.Domain.UnitTests.SharedKernel;

public sealed class IdentyfikatoryTests
{
    private static string RandomNip(Random rnd)
    {
        int[] w = [6, 5, 7, 2, 3, 4, 5, 6, 7];
        while (true)
        {
            var d = Enumerable.Range(0, 9).Select(_ => rnd.Next(0, 10)).ToArray();
            var c = d.Select((x, i) => x * w[i]).Sum() % 11;
            if (c != 10)
            {
                return string.Concat(d) + c;
            }
        }
    }

    [Theory]
    [InlineData("5260250274")]
    [InlineData("526-025-02-74")]
    [InlineData("PL 526 025 02 74")]
    public void Nip_normalizes(string input)
    {
        var nip = Nip.Create(input);
        nip.IsSuccess.ShouldBeTrue();
        nip.Value.ToString().ShouldBe("5260250274");
        nip.Value.Formatowany().ShouldBe("526-025-02-74");
    }

    [Fact]
    public void Nip_generated_valid_and_single_digit_change_invalid()
    {
        var rnd = new Random(1);
        for (var i = 0; i < 300; i++)
        {
            var nip = RandomNip(rnd);
            Nip.Create(nip).IsSuccess.ShouldBeTrue();

            var pos = rnd.Next(0, 10);
            var digit = nip[pos] - '0';
            var changed = nip.ToCharArray();
            changed[pos] = (char)('0' + ((digit + rnd.Next(1, 10)) % 10));
            Nip.Create(new string(changed)).IsFailure.ShouldBeTrue();
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("52602502AB")]
    public void Nip_rejects_bad_format(string? input) => Nip.Create(input).Error.Code.ShouldBe("nip.format");

    [Fact]
    public void Regon_valid_and_invalid()
    {
        Regon.Create("123456785").IsSuccess.ShouldBeTrue();
        Regon.Create("12345678512347").IsSuccess.ShouldBeTrue();
        Regon.Create("123456784").Error.Code.ShouldBe("regon.suma");
        Regon.Create("12345678512348").Error.Code.ShouldBe("regon.suma");
        Regon.Create("12345").Error.Code.ShouldBe("regon.format");
        Regon.Create("123456785").Value.ToString().ShouldBe("123456785");
    }

    [Fact]
    public void Iban_valid_forms()
    {
        var iban = Iban.Create("PL61 1090 1014 0000 0712 1981 2874");
        iban.IsSuccess.ShouldBeTrue();
        iban.Value.Nrb.ShouldBe("61109010140000071219812874");
        iban.Value.Maskowany().ShouldEndWith("2874");
        iban.Value.Maskowany().ShouldNotContain("1090");
        Iban.Create("61109010140000071219812874").Value.ToString().ShouldBe("PL61109010140000071219812874");
        Iban.Create("DE89370400440532013000").Value.Nrb.ShouldBeNull();
        Iban.Create("DE89370400440532013000").Value.KodKraju.ShouldBe("DE");
    }

    [Fact]
    public void Iban_invalid()
    {
        Iban.Create("PL61109010140000071219812875").Error.Code.ShouldBe("iban.suma");
        Iban.Create("PL611090101400000712198128").Error.Code.ShouldBe("iban.dlugosc");
        Iban.Create("US64SVBKUS6S3300958879").Error.Code.ShouldBe("iban.dlugosc");
        Iban.Create("??").Error.Code.ShouldBe("iban.format");
    }

    [Fact]
    public void NumerVatUe_validation()
    {
        NumerVatUe.Create("DE 123456789").Value.Prefiks.ShouldBe("DE");
        NumerVatUe.Create("pl5260250274").Value.ToString().ShouldBe("PL5260250274");
        NumerVatUe.Create("US123456").IsFailure.ShouldBeTrue();
        NumerVatUe.Create("DE1").IsFailure.ShouldBeTrue();
        NumerVatUe.Create(null).IsFailure.ShouldBeTrue();
    }
}
