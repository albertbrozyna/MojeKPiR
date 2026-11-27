using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Domain.UnitTests.Identity;

public sealed class MfaDomainTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static KonfiguracjaMfa Confirmed(params string[] recoveryHashes)
    {
        var mfa = KonfiguracjaMfa.Rozpocznij(new MfaId(Guid.CreateVersion7()), new UserId(Guid.CreateVersion7()), "enc", T0);
        mfa.Potwierdz(100, recoveryHashes, T0).IsSuccess.ShouldBeTrue();
        return mfa;
    }

    [Fact]
    public void Kod_z_tego_samego_lub_wczesniejszego_kroku_jest_odrzucany()
    {
        var mfa = Confirmed();

        mfa.UzyjKodu(100, T0).IsFailure.ShouldBeTrue();
        mfa.UzyjKodu(99, T0).IsFailure.ShouldBeTrue();
        mfa.UzyjKodu(101, T0).IsSuccess.ShouldBeTrue();
        mfa.OstatniKrok.ShouldBe(101);
    }

    [Fact]
    public void Kody_odzyskiwania_sa_jednorazowe()
    {
        var mfa = Confirmed("h1", "h2");

        mfa.UzyjKoduOdzyskiwania("h1", T0).IsSuccess.ShouldBeTrue();
        mfa.UzyjKoduOdzyskiwania("h1", T0).IsFailure.ShouldBeTrue();
        mfa.PozostaleKodyOdzyskiwania.ShouldBe(1);
    }

    [Fact]
    public void Seria_bledow_blokuje_i_blokada_mija()
    {
        var mfa = Confirmed();
        for (var i = 0; i < KonfiguracjaMfa.MaksymalnaLiczbaBledow; i++)
        {
            mfa.ZarejestrujBlad(T0).Error.Code.ShouldBe("mfa.kod_niepoprawny");
        }

        mfa.JestZablokowana(T0.AddMinutes(1)).ShouldBeTrue();
        mfa.UzyjKodu(200, T0.AddMinutes(1)).IsFailure.ShouldBeTrue();
        mfa.JestZablokowana(T0.AddMinutes(16)).ShouldBeFalse();
        mfa.UzyjKodu(200, T0.AddMinutes(16)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Klucz_api_zawsze_wygasa_w_dozwolonym_okresie()
    {
        KluczApi Make(DateTimeOffset expires) => KluczApi.Utworz(
            new KluczApiId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "k", "pref1234", "h", ["a.odczyt"],
            new UserId(Guid.CreateVersion7()), T0, expires, TimeSpan.FromDays(365)).ValueOrNull()!;

        Make(T0.AddDays(1)).ShouldNotBeNull();
        Make(T0).ShouldBeNull();
        Make(T0.AddDays(366)).ShouldBeNull();
        var key = Make(T0.AddDays(10));
        key.JestAktywny(T0.AddDays(9)).ShouldBeTrue();
        key.JestAktywny(T0.AddDays(10)).ShouldBeFalse();
        key.Odwolaj();
        key.JestAktywny(T0).ShouldBeFalse();
    }
}

internal static class ResultTestExtensions
{
    public static T? ValueOrNull<T>(this MojeKpir.Domain.SharedKernel.Results.Result<T> result)
        where T : class => result.IsSuccess ? result.Value : null;
}
