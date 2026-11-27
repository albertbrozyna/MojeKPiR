using MojeKpir.Domain.SharedKernel.Events;

namespace MojeKpir.Domain.Identity;

/// <summary>Wykryto ponowne użycie wykorzystanego refresh tokenu — cała rodzina (sesja) została unieważniona.</summary>
[EventContract("identity.refresh-token-reuse-detected", 1)]
public sealed record WykrytoPonowneUzycieTokenu(Guid UserId, Guid SesjaId) : IDomainEvent;

/// <summary>Żądanie wysłania e-maila z szablonu (konsument wysyła przez <c>IEmailSender</c>; token jednorazowy w ładunku).</summary>
[EventContract("identity.email-requested", 1)]
public sealed record ZazadanoWyslaniaEmaila(string Adres, string Szablon, string? Token, string? Dane) : IDomainEvent;

[EventContract("identity.account-registered", 1)]
public sealed record KontoZarejestrowane(Guid UserId) : IDomainEvent;
