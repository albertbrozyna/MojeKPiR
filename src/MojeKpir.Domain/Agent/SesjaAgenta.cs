using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Agent;

public readonly record struct SesjaAgentaId(Guid Value) : IStronglyTypedId;

[EventContract("agent.sesja-utworzona", 1)]
public sealed record SesjaAgentaUtworzona(Guid TenantId, Guid SesjaId, Guid UserId) : IDomainEvent;

/// <summary>
/// Stan sesji agenta (ADR-058). Zapis „potwierdzony” istnieje dopiero po <see cref="Potwierdzona"/>; do tego czasu wykonane kroki
/// są w bazie, ale oznaczone jako <see cref="OczekujePotwierdzenia"/> i mogą zostać cofnięte kompensacją.
/// </summary>
public enum StatusSesjiAgenta
{
    /// <summary>Rozmowa, bez planu do zatwierdzenia.</summary>
    Rozmowa = 0,

    /// <summary>Agent przedstawił plan; nic nie zostało zapisane.</summary>
    PlanGotowy = 1,

    /// <summary>Użytkownik zatwierdził (część) kroków planu; wykonanie jeszcze nie ruszyło.</summary>
    Zatwierdzona = 2,

    Wykonywanie = 3,

    /// <summary>Kroki wykonane — zapis wymaga potwierdzenia użytkownika.</summary>
    OczekujePotwierdzenia = 4,

    Potwierdzona = 5,

    /// <summary>Trwa cofanie wykonanych kroków (kompensacja).</summary>
    Cofanie = 6,

    /// <summary>Użytkownik odrzucił wynik; kroki cofnięto w możliwym zakresie.</summary>
    Odrzucona = 7,

    Anulowana = 8,
}

public static class ReguliSesjiAgenta
{
    public const int MaksTytul = 120;

    public static bool Koncowy(StatusSesjiAgenta s) => s is StatusSesjiAgenta.Potwierdzona or StatusSesjiAgenta.Odrzucona or StatusSesjiAgenta.Anulowana;
}

/// <summary>
/// Sesja rozmowy z agentem w firmie, należąca do jednego użytkownika. Transkrypt i plan (z obrazami sprzed zmian) są zaszyfrowane
/// przez warstwę aplikacji (envelope encryption); domena trzyma wyłącznie nieprzezroczyste wartości i pilnuje przejść stanów.
/// </summary>
public sealed class SesjaAgenta : AggregateRoot<SesjaAgentaId>, ITenantOwned
{
    private SesjaAgenta()
        : base(new SesjaAgentaId(Guid.AllBitsSet))
    {
    }

    private SesjaAgenta(SesjaAgentaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public string Tytul { get; private set; } = string.Empty;

    public StatusSesjiAgenta Status { get; private set; }

    /// <summary>Zaszyfrowany transkrypt (lista wiadomości).</summary>
    public string Transkrypt { get; private set; } = string.Empty;

    /// <summary>Zaszyfrowany plan z postępem wykonania, obrazami sprzed zmian i dziennikiem kompensacji.</summary>
    public string? Plan { get; private set; }

    /// <summary>SHA-256 (hex) kanonicznego JSON planu — wiąże zatwierdzenie z dokładną treścią widzianą przez użytkownika.</summary>
    public string? PlanHash { get; private set; }

    public int WersjaPlanu { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    public static Result<SesjaAgenta> Utworz(SesjaAgentaId id, TenantId tenantId, Guid userId, string tytul, string transkrypt, DateTimeOffset teraz)
    {
        if (string.IsNullOrWhiteSpace(tytul) || tytul.Length > ReguliSesjiAgenta.MaksTytul)
        {
            return Error.Validation("agent.tytul", $"Tytuł sesji: 1–{ReguliSesjiAgenta.MaksTytul} znaków.");
        }

        var s = new SesjaAgenta(id)
        {
            TenantId = tenantId, UserId = userId, Tytul = tytul.Trim(), Status = StatusSesjiAgenta.Rozmowa, Transkrypt = transkrypt,
            UtworzonoO = teraz, ZmienionoO = teraz,
        };
        s.Raise(new SesjaAgentaUtworzona(tenantId.Value, id.Value, userId));
        return s;
    }

    /// <summary>Dopisuje wynik tury rozmowy. Dozwolone tylko w stanach bez wykonania (rozmowa, plan gotowy, zatwierdzona).</summary>
    public Result ZapiszTure(string transkrypt, string? plan, string? planHash, DateTimeOffset teraz)
    {
        if (Status is not (StatusSesjiAgenta.Rozmowa or StatusSesjiAgenta.PlanGotowy or StatusSesjiAgenta.Zatwierdzona))
        {
            return Blokada();
        }

        Transkrypt = transkrypt;
        if (plan is not null && planHash != PlanHash)
        {
            Plan = plan;
            PlanHash = planHash;
            WersjaPlanu++;
            Status = StatusSesjiAgenta.PlanGotowy;
        }
        else if (plan is null && Status == StatusSesjiAgenta.Zatwierdzona)
        {
            Status = StatusSesjiAgenta.PlanGotowy;
        }

        ZmienionoO = teraz;
        return Result.Success();
    }

    /// <summary>Dopisanie do transkryptu bez zmiany stanu (komunikaty serwera: podsumowanie wykonania, raport cofnięcia).</summary>
    public void ZapiszTranskrypt(string transkrypt, DateTimeOffset teraz)
    {
        Transkrypt = transkrypt;
        ZmienionoO = teraz;
    }

    /// <summary>Podmiana szyfrogramu planu po rotacji klucza (ta sama treść, nowy DEK) — bez zmiany stanu i hasha.</summary>
    public void PodmienPlanZaszyfrowany(string plan) => Plan = plan;

    /// <summary>Edycja planu przez użytkownika (zmiana argumentów kroku): nowa wersja, zatwierdzenia unieważnione.</summary>
    public Result PodmienPlan(string plan, string planHash, DateTimeOffset teraz)
    {
        if (Status is not (StatusSesjiAgenta.PlanGotowy or StatusSesjiAgenta.Zatwierdzona))
        {
            return Blokada();
        }

        Plan = plan;
        PlanHash = planHash;
        WersjaPlanu++;
        Status = StatusSesjiAgenta.PlanGotowy;
        ZmienionoO = teraz;
        return Result.Success();
    }

    /// <summary>Zatwierdzenie: musi dotyczyć dokładnie tej treści planu (hash), którą widział użytkownik.</summary>
    public Result Zatwierdz(string planHash, string planZZatwierdzeniami, string nowyHash, DateTimeOffset teraz)
    {
        if (Status != StatusSesjiAgenta.PlanGotowy)
        {
            return Blokada();
        }

        if (!string.Equals(PlanHash, planHash, StringComparison.Ordinal))
        {
            return Error.Conflict("agent.plan_zmieniony", "Plan zmienił się od chwili, gdy go widziałeś. Odśwież i zatwierdź ponownie.");
        }

        Plan = planZZatwierdzeniami;
        PlanHash = nowyHash;
        Status = StatusSesjiAgenta.Zatwierdzona;
        ZmienionoO = teraz;
        return Result.Success();
    }

    public Result RozpocznijWykonanie(DateTimeOffset teraz)
    {
        if (Status != StatusSesjiAgenta.Zatwierdzona)
        {
            return Blokada();
        }

        Status = StatusSesjiAgenta.Wykonywanie;
        ZmienionoO = teraz;
        return Result.Success();
    }

    /// <summary>Zapis postępu (po każdym kroku) w trakcie wykonania lub cofania.</summary>
    public Result ZapiszPostep(string plan, DateTimeOffset teraz)
    {
        if (Status is not (StatusSesjiAgenta.Wykonywanie or StatusSesjiAgenta.Cofanie))
        {
            return Blokada();
        }

        Plan = plan;
        ZmienionoO = teraz;
        return Result.Success();
    }

    /// <summary>Koniec wykonania. Gdy cokolwiek zapisano — czeka na potwierdzenie; gdy nic — wraca do rozmowy.</summary>
    public Result ZakonczWykonanie(string plan, bool coKolwiekWykonano, DateTimeOffset teraz)
    {
        if (Status != StatusSesjiAgenta.Wykonywanie)
        {
            return Blokada();
        }

        Plan = plan;
        Status = coKolwiekWykonano ? StatusSesjiAgenta.OczekujePotwierdzenia : StatusSesjiAgenta.Rozmowa;
        ZmienionoO = teraz;
        return Result.Success();
    }

    public Result Potwierdz(DateTimeOffset teraz)
    {
        if (Status != StatusSesjiAgenta.OczekujePotwierdzenia)
        {
            return Blokada();
        }

        Status = StatusSesjiAgenta.Potwierdzona;
        ZmienionoO = teraz;
        return Result.Success();
    }

    public Result RozpocznijCofanie(DateTimeOffset teraz)
    {
        if (Status != StatusSesjiAgenta.OczekujePotwierdzenia)
        {
            return Blokada();
        }

        Status = StatusSesjiAgenta.Cofanie;
        ZmienionoO = teraz;
        return Result.Success();
    }

    public Result ZakonczCofanie(string plan, DateTimeOffset teraz)
    {
        if (Status != StatusSesjiAgenta.Cofanie)
        {
            return Blokada();
        }

        Plan = plan;
        Status = StatusSesjiAgenta.Odrzucona;
        ZmienionoO = teraz;
        return Result.Success();
    }

    public Result Anuluj(DateTimeOffset teraz)
    {
        if (Status is not (StatusSesjiAgenta.Rozmowa or StatusSesjiAgenta.PlanGotowy or StatusSesjiAgenta.Zatwierdzona))
        {
            return Blokada();
        }

        Status = StatusSesjiAgenta.Anulowana;
        ZmienionoO = teraz;
        return Result.Success();
    }

    private Error Blokada() => Error.Conflict("agent.zly_stan", $"Operacja niedozwolona w stanie sesji „{Status}”.");
}
