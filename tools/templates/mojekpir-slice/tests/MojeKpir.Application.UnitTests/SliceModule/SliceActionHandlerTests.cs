using MojeKpir.Application.SliceModule;

namespace MojeKpir.Application.UnitTests.SliceModule;

/// <summary>Testy jednostkowe slice'a SliceAction (wygenerowane): uzupełnij o przypadki biznesowe handlera.</summary>
public sealed class SliceActionHandlerTests
{
    [Fact]
    public void Walidator_odrzuca_pusty_identyfikator()
    {
        var result = new SliceActionValidator().Validate(new SliceAction(Guid.Empty));

        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Walidator_akceptuje_poprawny_identyfikator() =>
        new SliceActionValidator().Validate(new SliceAction(Guid.CreateVersion7())).IsValid.ShouldBeTrue();

    [Fact(Skip = "Zaimplementuj handler SliceAction i uzupełnij testy przypadków biznesowych")]
    public void Handler_wykonuje_logike_biznesowa()
    {
    }
}
