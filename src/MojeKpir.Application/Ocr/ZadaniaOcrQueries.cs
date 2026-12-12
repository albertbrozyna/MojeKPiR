using System.Globalization;
using System.Text.Json;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ocr;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ocr;

internal static class SzkicJson
{
    public static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public static string Serializuj(SzkicDokumentu szkic) => JsonSerializer.Serialize(szkic, Opcje);

    public static SzkicDokumentu? Deserializuj(string json) => JsonSerializer.Deserialize<SzkicDokumentu>(json, Opcje);
}

[RequiresPermission("ocr.odczyt")]
[AllowApiKey]
public sealed record PobierzZadanieOcr(Guid Id) : IQuery<ZadanieOcrDto>, ITenantScoped;

internal sealed class PobierzZadanieOcrHandler(IZadanieOcrRepository zadania, IFieldEncryptor encryptor, ITenantContext tenant)
    : IRequestHandler<PobierzZadanieOcr, Result<ZadanieOcrDto>>
{
    public async Task<Result<ZadanieOcrDto>> Handle(PobierzZadanieOcr request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var z = await zadania.GetAsync(new ZadanieOcrId(request.Id), cancellationToken).ConfigureAwait(false);
        if (z is null)
        {
            return OcrSupport.NieIstnieje;
        }

        SzkicDokumentu? szkic = null;
        if (z.WynikZaszyfrowany is { } koperta)
        {
            var json = await encryptor.DecryptAsync(koperta, OcrSupport.Kontekst(tenantId, z.Id.Value), cancellationToken).ConfigureAwait(false);
            szkic = SzkicJson.Deserializuj(json);
        }

        return ZadanieOcrDto.Z(z, szkic);
    }
}

[RequiresPermission("ocr.odczyt")]
[AllowApiKey]
public sealed record ListaZadanOcr(Guid? ZalacznikId, string? Status, int? Limit, string? Kursor) : IQuery<CursorPage<ZadanieOcrDto>>, ITenantScoped;

public sealed class ListaZadanOcrValidator : AbstractValidator<ListaZadanOcr>
{
    public ListaZadanOcrValidator() =>
        RuleFor(x => x.Status).Must(s => Enum.TryParse<StatusZadaniaOcr>(s, true, out var v) && Enum.IsDefined(v)).When(x => !string.IsNullOrEmpty(x.Status))
            .WithMessage("Nieznany status zadania odczytu.");
}

internal sealed class ListaZadanOcrHandler(IZadanieOcrRepository zadania, ICursorCodec cursors) : IRequestHandler<ListaZadanOcr, Result<CursorPage<ZadanieOcrDto>>>
{
    public async Task<Result<CursorPage<ZadanieOcrDto>>> Handle(ListaZadanOcr request, CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null && (!int.TryParse(cursors.Decode(page.Cursor), NumberStyles.None, CultureInfo.InvariantCulture, out przesuniecie) || przesuniecie < 0))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        StatusZadaniaOcr? status = Enum.TryParse<StatusZadaniaOcr>(request.Status, true, out var s) ? s : null;
        var wiersze = await zadania.ListAsync(request.ZalacznikId, status, przesuniecie, page.Limit + 1, cancellationToken).ConfigureAwait(false);
        var next = wiersze.Count > page.Limit ? cursors.Encode((przesuniecie + page.Limit).ToString(CultureInfo.InvariantCulture)) : null;
        return new CursorPage<ZadanieOcrDto>([.. wiersze.Take(page.Limit).Select(z => ZadanieOcrDto.Z(z))], next);
    }
}

/// <summary>Możliwości instalacji: które silniki są dostępne (np. czy skonfigurowano Tesseract), ekstraktory i limity.</summary>
[RequiresPermission("ocr.odczyt")]
[AllowApiKey]
public sealed record MozliwosciOcr : IQuery<MozliwosciOcrDto>, ITenantScoped;

internal sealed class MozliwosciOcrHandler(RejestrSilnikowOcr silniki, RejestrEkstraktorowOcr ekstraktory, IOptions<OcrOptions> options)
    : IRequestHandler<MozliwosciOcr, Result<MozliwosciOcrDto>>
{
    public Task<Result<MozliwosciOcrDto>> Handle(MozliwosciOcr request, CancellationToken cancellationToken)
    {
        var o = options.Value;
        return Task.FromResult<Result<MozliwosciOcrDto>>(new MozliwosciOcrDto(
            o.Wlaczony, [.. silniki.Wszystkie.Select(s => new SilnikOcrDto(s.Kod, s.Dostepny, s.Priorytet))],
            [.. ekstraktory.Wszystkie.Select(e => new EkstraktorOcrDto(e.Kod, e.Priorytet))], o.MaksRozmiarBajtow, o.MaksStron, o.RetencjaDni));
    }
}
