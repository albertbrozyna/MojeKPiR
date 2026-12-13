using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.UkladyUI;

// ---------- Katalog zasobów ----------

[RequiresPermission(UkladySupport.UprawnienieOdczyt)]
public sealed record KatalogZasobowUkladow : IQuery<IReadOnlyList<UkladZasobDto>>, ITenantScoped;

internal sealed class KatalogZasobowUkladowHandler(UkladZasoby zasoby, ICurrentPermissions permissions)
    : IRequestHandler<KatalogZasobowUkladow, Result<IReadOnlyList<UkladZasobDto>>>
{
    public async Task<Result<IReadOnlyList<UkladZasobDto>>> Handle(KatalogZasobowUkladow request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return zasoby.All.Where(z => efektywne?.Has(z.WymaganeUprawnienie) == true)
            .Select(z => new UkladZasobDto(z.Klucz, z.Rodzaj, z.Nazwa, z.WymaganeUprawnienie)).ToList();
    }
}

// ---------- Rozwiązanie układu zasobu ----------

/// <summary>Układ obowiązujący bieżącego użytkownika (użytkownik &gt; firma &gt; domyślny) + katalog pól widocznych dla niego — wejście edytora układu.</summary>
[RequiresPermission(UkladySupport.UprawnienieOdczyt)]
public sealed record RozwiazUklad(string Zasob) : IQuery<UkladRozwiazanyDto>, ITenantScoped;

internal sealed class RozwiazUkladHandler(UkladZasoby zasoby, IUkladyUiApplier applier, ICurrentPermissions permissions)
    : IRequestHandler<RozwiazUklad, Result<UkladRozwiazanyDto>>
{
    public async Task<Result<UkladRozwiazanyDto>> Handle(RozwiazUklad request, CancellationToken cancellationToken)
    {
        if (zasoby.Find(request.Zasob) is not { } zasob)
        {
            return UkladySupport.ZasobNieznany;
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        if (efektywne?.Has(zasob.WymaganeUprawnienie) != true)
        {
            return UkladySupport.BrakUprawnieniaZasobu;
        }

        var katalog = await zasob.KatalogAsync(new ActionContext(efektywne.Codes), cancellationToken).ConfigureAwait(false);
        UkladZastosowanyDto? zastosowany = null;
        if (await applier.RozwiazAsync(zasob.Klucz, cancellationToken).ConfigureAwait(false) is { } r)
        {
            var model = zasob.Rodzaj == RodzajeUkladu.Formularz ? UkladOczyszczanie.Formularz(r.Model, katalog) : UkladOczyszczanie.Lista(r.Model, katalog);
            zastosowany = new UkladZastosowanyDto(r.Uklad.Id.Value, UkladySupport.Zrodlo(r.Uklad), r.Uklad.Wersja, r.Uklad.Nazwa, model);
        }

        return new UkladRozwiazanyDto(zasob.Klucz, zasob.Rodzaj, zastosowany, katalog);
    }
}

// ---------- Lista / szczegóły / historia ----------

[RequiresPermission(UkladySupport.UprawnienieOdczyt)]
public sealed record ListaUkladow(string? Zasob) : IQuery<IReadOnlyList<UkladDto>>, ITenantScoped;

internal sealed class ListaUkladowHandler(IUkladInterfejsuRepository repo, IUkladSerializer serializer, ITenantContext tenant, UkladZasoby zasoby, ICurrentPermissions permissions)
    : IRequestHandler<ListaUkladow, Result<IReadOnlyList<UkladDto>>>
{
    public async Task<Result<IReadOnlyList<UkladDto>>> Handle(ListaUkladow request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var lista = await repo.ListAsync(tenant.User?.Value, request.Zasob, cancellationToken).ConfigureAwait(false);
        return lista
            .Where(u => zasoby.Find(u.Zasob) is { } z && efektywne?.Has(z.WymaganeUprawnienie) == true)
            .OrderBy(u => u.Zasob, StringComparer.Ordinal).ThenBy(u => u.UzytkownikId is null ? 1 : 0).ThenBy(u => u.Nazwa, StringComparer.Ordinal)
            .Select(u => UkladySupport.Dto(u, serializer)).ToList();
    }
}

[RequiresPermission(UkladySupport.UprawnienieOdczyt)]
public sealed record PobierzUklad(Guid Id) : IQuery<UkladDto>, ITenantScoped;

internal sealed class PobierzUkladHandler(IUkladInterfejsuRepository repo, IUkladSerializer serializer, ITenantContext tenant, UkladZasoby zasoby, ICurrentPermissions permissions)
    : IRequestHandler<PobierzUklad, Result<UkladDto>>
{
    public async Task<Result<UkladDto>> Handle(PobierzUklad request, CancellationToken cancellationToken)
    {
        var u = await UkladySupport.ZaladujDoOdczytuAsync(repo, request.Id, tenant, cancellationToken).ConfigureAwait(false);
        if (u.IsFailure)
        {
            return u.Error;
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return zasoby.Find(u.Value.Zasob) is { } z && efektywne?.Has(z.WymaganeUprawnienie) == true ? UkladySupport.Dto(u.Value, serializer) : UkladySupport.BrakUprawnieniaZasobu;
    }
}

[RequiresPermission(UkladySupport.UprawnienieOdczyt)]
public sealed record HistoriaUkladu(Guid Id) : IQuery<IReadOnlyList<UkladWersjaDto>>, ITenantScoped;

internal sealed class HistoriaUkladuHandler(IUkladInterfejsuRepository repo, IUkladSerializer serializer, ITenantContext tenant, UkladZasoby zasoby, ICurrentPermissions permissions)
    : IRequestHandler<HistoriaUkladu, Result<IReadOnlyList<UkladWersjaDto>>>
{
    public async Task<Result<IReadOnlyList<UkladWersjaDto>>> Handle(HistoriaUkladu request, CancellationToken cancellationToken)
    {
        var u = await UkladySupport.ZaladujDoOdczytuAsync(repo, request.Id, tenant, cancellationToken).ConfigureAwait(false);
        if (u.IsFailure)
        {
            return u.Error;
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        if (zasoby.Find(u.Value.Zasob) is not { } z || efektywne?.Has(z.WymaganeUprawnienie) != true)
        {
            return UkladySupport.BrakUprawnieniaZasobu;
        }

        var wersje = await repo.ListWersjeAsync(u.Value.Id, cancellationToken).ConfigureAwait(false);
        return wersje.OrderByDescending(w => w.Numer)
            .Select(w => new UkladWersjaDto(w.Numer, w.Nazwa, w.Autor, w.Powod, w.UtworzonoO, UkladJson.Parse(serializer, w.Tresc))).ToList();
    }
}
