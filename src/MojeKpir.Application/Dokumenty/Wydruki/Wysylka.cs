using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty.Wydruki;

public interface IWysylkaFakturyRepository
{
    void Add(WysylkaFaktury wysylka);

    Task<WysylkaFaktury?> GetAsync(WysylkaFakturyId id, CancellationToken cancellationToken);

    /// <summary>Wysyłki faktury od najnowszej.</summary>
    Task<IReadOnlyList<WysylkaFaktury>> FakturyAsync(Guid fakturaId, int limit, CancellationToken cancellationToken);
}

public sealed record WysylkaFakturyDto(Guid Id, string Adres, string Temat, string Jezyk, string Status, DateTimeOffset ZleconoO, DateTimeOffset? ZakonczonoO, string? Blad);

/// <summary><see cref="Adresy"/> — adresy oddzielone przecinkiem, średnikiem albo nowym wierszem.</summary>
public sealed record WysylkaFakturyDane(string? Adresy, string? Temat, string? Tresc, string? Jezyk = null);

internal static class WysylkaSupport
{
    public const int MaksymalnieAdresow = 5;

    public static readonly Error Nieskonfigurowana = Error.BusinessRule("faktura.wysylka_nieskonfigurowana", "Wysyłka e-mail nie jest skonfigurowana na serwerze.");

    public static IReadOnlyList<string> Adresy(string? tekst) =>
        [.. (tekst ?? string.Empty).Split([',', ';', '\n', '\r'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase)];

    public static WysylkaFakturyDto Dto(WysylkaFaktury w, ITranslator t) =>
        new(w.Id.Value, w.Adres, w.Temat, w.Jezyk, w.Status.ToString(), w.ZleconoO, w.ZakonczonoO, w.KodBledu is { } kod ? t.T(kod) : null);
}

/// <summary>Wartości początkowe formularza wysyłki: adres z kartoteki nabywcy, temat i treść z szablonu firmy.</summary>
[RequiresPermission("faktury.wysylka")]
public sealed record PropozycjaWysylki(Guid Id, string? Jezyk) : IQuery<WysylkaFakturyDane>, ITenantScoped;

public sealed class PropozycjaWysylkiValidator : AbstractValidator<PropozycjaWysylki>
{
    public PropozycjaWysylkiValidator() => RuleFor(x => x.Jezyk).MaximumLength(16);
}

internal sealed class PropozycjaWysylkiHandler(
    IFakturaRepository faktury, IKontrahentRepository kontrahenci, PdfFakturyService pdf, ICustomFieldsService polaWlasne, IRuleSetResolver reguly, ITranslator translator)
    : IRequestHandler<PropozycjaWysylki, Result<WysylkaFakturyDane>>
{
    public async Task<Result<WysylkaFakturyDane>> Handle(PropozycjaWysylki request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        if (request.Jezyk is not null && !pdf.JezykObslugiwany(request.Jezyk))
        {
            return WydrukiSupport.NieznanyJezyk;
        }

        var wyglad = await pdf.WygladAsync(cancellationToken).ConfigureAwait(false);
        var jezyk = pdf.Jezyk(request.Jezyk, wyglad);
        var t = translator.ForLanguage(jezyk);
        var dto = await FakturaOdczyt.DtoAsync(f, polaWlasne, reguly, cancellationToken).ConfigureAwait(false);
        var kontrahent = f.KontrahentId is { } k ? await kontrahenci.GetAsync(new KontrahentId(k), cancellationToken).ConfigureAwait(false) : null;
        return new WysylkaFakturyDane(
            kontrahent?.Email, WydrukiSupport.Tekst(wyglad.EmailTemat, "wydruk.email.temat", dto, t), WydrukiSupport.Tekst(wyglad.EmailTresc, "wydruk.email.tresc", dto, t), jezyk);
    }
}

/// <summary>Zleca wysłanie wystawionej faktury (PDF w załączniku); wiadomości wychodzą z outboxa, a wynik widać w historii wysyłek.</summary>
[RequiresPermission("faktury.wysylka")]
public sealed record WyslijFakture(Guid Id, WysylkaFakturyDane Dane)
    : ICommand<IReadOnlyList<WysylkaFakturyDto>>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class WyslijFaktureValidator() : WysylkaDaneValidator<WyslijFakture>(x => x.Dane);

/// <summary>Zasady danych wiadomości wspólne dla wszystkich wysyłanych dokumentów.</summary>
public abstract class WysylkaDaneValidator<T> : AbstractValidator<T>
{
    protected WysylkaDaneValidator(Func<T, WysylkaFakturyDane> dane)
    {
        RuleFor(x => dane(x)).NotNull().OverridePropertyName("dane");
        When(x => dane(x) is not null, () =>
        {
            RuleFor(x => dane(x).Adresy).NotEmpty().MaximumLength(2000).OverridePropertyName("adresy");
            RuleFor(x => dane(x).Adresy).Must(a => WysylkaSupport.Adresy(a).Count <= WysylkaSupport.MaksymalnieAdresow)
                .WithMessage($"Najwyżej {WysylkaSupport.MaksymalnieAdresow} adresów.").OverridePropertyName("adresy");
            RuleForEach(x => WysylkaSupport.Adresy(dane(x).Adresy)).EmailAddress().MaximumLength(WysylkaFaktury.MaksymalnaDlugoscAdresu)
                .Must(a => !a.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '<' or '>')).WithMessage("Niepoprawny adres e-mail.").OverridePropertyName("adresy");
            RuleFor(x => dane(x).Temat).NotEmpty().MaximumLength(WysylkaFaktury.MaksymalnaDlugoscTematu).OverridePropertyName("temat");
            RuleFor(x => dane(x).Tresc).NotEmpty().MaximumLength(WysylkaFaktury.MaksymalnaDlugoscTresci).OverridePropertyName("tresc");
            RuleFor(x => dane(x).Jezyk).MaximumLength(16).OverridePropertyName("jezyk");
        });
    }
}

internal sealed class WyslijFaktureHandler(
    IFakturaRepository faktury, IWysylkaFakturyRepository wysylki, PdfFakturyService pdf, IEmailSender poczta, ITranslator translator, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<WyslijFakture, Result<IReadOnlyList<WysylkaFakturyDto>>>
{
    public async Task<Result<IReadOnlyList<WysylkaFakturyDto>>> Handle(WyslijFakture request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        if (!poczta.IsConfigured)
        {
            return WysylkaSupport.Nieskonfigurowana;
        }

        if (request.Dane.Jezyk is not null && !pdf.JezykObslugiwany(request.Dane.Jezyk))
        {
            return WydrukiSupport.NieznanyJezyk;
        }

        var jezyk = pdf.Jezyk(request.Dane.Jezyk, await pdf.WygladAsync(cancellationToken).ConfigureAwait(false));
        var wynik = new List<WysylkaFakturyDto>();
        foreach (var adres in WysylkaSupport.Adresy(request.Dane.Adresy))
        {
            var w = WysylkaFaktury.Zlec(
                new WysylkaFakturyId(ids.NewId()), tenantId, f, adres, request.Dane.Temat!.Trim(), request.Dane.Tresc!.Trim(), jezyk, time.GetUtcNow());
            if (w.IsFailure)
            {
                return w.Error;
            }

            wysylki.Add(w.Value);
            wynik.Add(WysylkaSupport.Dto(w.Value, translator));
        }

        return Result<IReadOnlyList<WysylkaFakturyDto>>.Success(wynik);
    }
}

/// <summary>
/// Wysyła zleconą wiadomość. Błąd serwera pocztowego wraca do outboxa (ponowienie z odstępem), a po <see cref="CzasPonawiania"/> kończy wysyłkę niepowodzeniem,
/// żeby użytkownik zobaczył wynik, a nie wieczne „oczekuje”. Dostarczenie co najmniej raz: awaria między wysłaniem a zapisem może powtórzyć wiadomość.
/// </summary>
internal sealed partial class WysylkaFakturyHandler(
    ITenantContext tenant, IWysylkaFakturyRepository wysylki, IFakturaRepository faktury, IFirmaRepository firmy, PdfFakturyService pdf, IEmailSender poczta, TimeProvider time,
    ILogger<WysylkaFakturyHandler> logger)
    : IEventHandler<WysylkaFakturyZlecona>
{
    /// <summary>Krócej niż pełny cykl ponowień outboxa (ok. 10 minut przy ustawieniach domyślnych).</summary>
    internal static readonly TimeSpan CzasPonawiania = TimeSpan.FromMinutes(5);

    public async Task Handle(WysylkaFakturyZlecona domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (await wysylki.GetAsync(new WysylkaFakturyId(domainEvent.WysylkaId), cancellationToken).ConfigureAwait(false) is not { Status: StatusWysylki.Oczekuje } w)
        {
            return;
        }

        if (!poczta.IsConfigured)
        {
            w.OznaczNieudana(WysylkaSupport.Nieskonfigurowana.Code, time.GetUtcNow());
            return;
        }

        var f = await faktury.GetAsync(new FakturaId(w.FakturaId), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Wysyłka wskazuje fakturę, której nie ma.");
        var plik = await pdf.GenerujAsync(f, w.Jezyk, null, cancellationToken).ConfigureAwait(false);
        try
        {
            await poczta.SendAsync(
                new EmailMessage(w.Adres, w.Temat, w.Tresc)
                {
                    ReplyTo = (await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.Email,
                    Attachments = [new EmailAttachment(plik.NazwaPliku, "application/pdf", plik.Tresc)],
                },
                cancellationToken).ConfigureAwait(false);
            w.OznaczWyslana(time.GetUtcNow());
        }
        catch (Exception ex) when (ex is not OperationCanceledException && time.GetUtcNow() - w.ZleconoO >= CzasPonawiania)
        {
            LogNieudana(ex.GetType().Name, w.Id.Value.ToString("D", CultureInfo.InvariantCulture));
            w.OznaczNieudana("faktura.wysylka_blad", time.GetUtcNow());
        }
    }

    // Bez treści wyjątku: odpowiedź serwera poczty zwykle zawiera adres odbiorcy.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Wysyłka faktury {WysylkaId} nie powiodła się ({Blad}).")]
    private partial void LogNieudana(string blad, string wysylkaId);
}

[RequiresPermission("faktury.odczyt")]
public sealed record WysylkiFaktury(Guid Id) : IQuery<IReadOnlyList<WysylkaFakturyDto>>, ITenantScoped;

internal sealed class WysylkiFakturyHandler(IFakturaRepository faktury, IWysylkaFakturyRepository wysylki, ITranslator translator)
    : IRequestHandler<WysylkiFaktury, Result<IReadOnlyList<WysylkaFakturyDto>>>
{
    private const int Limit = 100;

    public async Task<Result<IReadOnlyList<WysylkaFakturyDto>>> Handle(WysylkiFaktury request, CancellationToken cancellationToken) =>
        await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is null
            ? FakturySupport.NieIstnieje
            : Result<IReadOnlyList<WysylkaFakturyDto>>.Success(
                [.. (await wysylki.FakturyAsync(request.Id, Limit, cancellationToken).ConfigureAwait(false)).Select(w => WysylkaSupport.Dto(w, translator))]);
}

// ---------- Metadane formularzy ----------

public static class WydrukiUklady
{
    public const string Wysylka = "faktura.wysylka";
    public const string Ustawienia = "wydruki.ustawienia";
}

internal sealed class WysylkaFormularz(TranslationCatalog jezyki) : IFieldMetadataProvider<WysylkaFakturyDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<WysylkaFakturyDane> context) =>
    [
        new("adresy", FieldTypes.Text, "wydruk.pole.adresy", 10, null, Required: true, MaxLength: 2000),
        new("jezyk", FieldTypes.Enum, "wydruk.pole.jezyk", 20, null, Options: WydrukiMetadane.Jezyki(jezyki)),
        new("temat", FieldTypes.Text, "wydruk.pole.temat", 30, null, Required: true, MaxLength: WysylkaFaktury.MaksymalnaDlugoscTematu),
        new("tresc", FieldTypes.Textarea, "wydruk.pole.tresc", 40, null, Required: true, MaxLength: WysylkaFaktury.MaksymalnaDlugoscTresci),
    ];
}

internal sealed class UstawieniaWydrukowFormularz(TranslationCatalog jezyki) : IFieldMetadataProvider<UstawieniaWydrukowDto>
{
    private const string Wyglad = "wydruk.grupa.wyglad";
    private const string Email = "wydruk.grupa.email";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<UstawieniaWydrukowDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var edycja = context.Permissions.Has("firma.edycja");
        return
        [
            new("jezyk", FieldTypes.Enum, "wydruk.pole.jezyk", 10, Wyglad, Options: WydrukiMetadane.Jezyki(jezyki), Editable: edycja),
            new("kolor", FieldTypes.Text, "wydruk.pole.kolor", 20, Wyglad, MaxLength: 7, Pattern: "^#[0-9A-Fa-f]{6}$", Editable: edycja),
            new("stopka", FieldTypes.Textarea, "wydruk.pole.stopka", 30, Wyglad, MaxLength: UstawieniaWydrukow.MaksymalnaDlugoscStopki, Editable: edycja),
            new("emailTemat", FieldTypes.Text, "wydruk.pole.email_temat", 40, Email, MaxLength: UstawieniaWydrukow.MaksymalnaDlugoscTematu, Editable: edycja),
            new("emailTresc", FieldTypes.Textarea, "wydruk.pole.email_tresc", 50, Email, MaxLength: UstawieniaWydrukow.MaksymalnaDlugoscTresci, Editable: edycja),
        ];
    }
}

internal sealed class WysylkaFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<WysylkaFakturyDane>(katalog)
{
    public override string Klucz => WydrukiUklady.Wysylka;

    public override string Nazwa => "Faktura — wysyłka e-mail";

    public override string WymaganeUprawnienie => "faktury.wysylka";
}

internal sealed class UstawieniaWydrukowUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<UstawieniaWydrukowDto>(katalog)
{
    public override string Klucz => WydrukiUklady.Ustawienia;

    public override string Nazwa => "Wydruki i e-mail — ustawienia";

    public override string WymaganeUprawnienie => "firma.odczyt";
}

public sealed record WydrukiMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

internal sealed class WydrukiMetadane(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
{
    public static IReadOnlyList<FieldOption> Jezyki(TranslationCatalog jezyki) =>
        [.. jezyki.Languages.Select(j => new FieldOption(j.Code, j.Name))];

    public async Task<WydrukiMetadaneFormularza> PobierzAsync<T>(string zasob, CancellationToken ct)
        where T : class
    {
        var kontekst = new ActionContext((await permissions.GetAsync(ct).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(zasob, catalog.Fields(new FormMetadataContext<T>(null, kontekst)), ct).ConfigureAwait(false);
        return new WydrukiMetadaneFormularza(pola, uklad);
    }
}

[RequiresPermission("faktury.wysylka")]
public sealed record MetadaneWysylkiFaktury : IQuery<WydrukiMetadaneFormularza>, ITenantScoped;

[RequiresPermission("firma.odczyt")]
public sealed record MetadaneUstawienWydrukow : IQuery<WydrukiMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneWysylkiFakturyHandler(WydrukiMetadane metadane) : IRequestHandler<MetadaneWysylkiFaktury, Result<WydrukiMetadaneFormularza>>
{
    public async Task<Result<WydrukiMetadaneFormularza>> Handle(MetadaneWysylkiFaktury request, CancellationToken cancellationToken) =>
        await metadane.PobierzAsync<WysylkaFakturyDane>(WydrukiUklady.Wysylka, cancellationToken).ConfigureAwait(false);
}

internal sealed class MetadaneUstawienWydrukowHandler(WydrukiMetadane metadane) : IRequestHandler<MetadaneUstawienWydrukow, Result<WydrukiMetadaneFormularza>>
{
    public async Task<Result<WydrukiMetadaneFormularza>> Handle(MetadaneUstawienWydrukow request, CancellationToken cancellationToken) =>
        await metadane.PobierzAsync<UstawieniaWydrukowDto>(WydrukiUklady.Ustawienia, cancellationToken).ConfigureAwait(false);
}

// ---------- Akcje, uprawnienie, nawigacja ----------

internal sealed class WydrukFakturyActionProvider : IActionProvider<FakturaDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var baza = $"/api/v1/faktury/{resource.Id}";
        yield return new ActionDefinition(new ResourceAction("pdf", "Pobierz PDF", "GET", $"{baza}/pdf"), "faktury.odczyt");
        yield return new ActionDefinition(
            new ResourceAction("duplikat", "Duplikat PDF", "GET", $"{baza}/pdf?duplikat=true"), "faktury.odczyt", resource.Szkic ? "Duplikat dotyczy wystawionej faktury." : null);
        yield return new ActionDefinition(
            new ResourceAction("wyslij_email", "Wyślij e-mailem", "POST", $"{baza}/wyslij-email"), "faktury.wysylka", resource.Szkic ? "Najpierw wystaw fakturę." : null);
    }
}

internal sealed class WydrukFakturyActionExtension : IActionResourceExtension
{
    public string ResourceCode => FakturySupport.TypZasobu;

    public IReadOnlyList<ActionDescriptor> Actions { get; } =
    [
        new("pdf", "Pobierz PDF", "faktury.odczyt"),
        new("duplikat", "Duplikat PDF", "faktury.odczyt"),
        new("wyslij_email", "Wyślij e-mailem", "faktury.wysylka"),
    ];
}

internal sealed class WydrukiPermissionProvider : IPermissionProvider
{
    public string Modul => "Faktury";

    public IEnumerable<PermissionDefinition> Permissions => [new("faktury", "wysylka", "Wysyłanie faktur e-mailem do kontrahentów")];
}

internal sealed class WydrukiNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items => [new("wydruki", "Wydruki i e-mail", "/firma/wydruki", "print", "firma.odczyt", 32, "Dane")];
}
