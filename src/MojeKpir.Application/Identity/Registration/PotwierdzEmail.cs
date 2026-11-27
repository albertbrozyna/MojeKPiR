using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Identity.Registration;

public sealed record PotwierdzEmail(string Email, string Token) : ICommand;

public sealed class PotwierdzEmailValidator : AbstractValidator<PotwierdzEmail>
{
    public PotwierdzEmailValidator()
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Token).Required();
    }
}

internal sealed class PotwierdzEmailHandler(IIdentityGateway gateway) : IRequestHandler<PotwierdzEmail, Result>
{
    public Task<Result> Handle(PotwierdzEmail request, CancellationToken cancellationToken) =>
        gateway.ConfirmEmailAsync(request.Email, request.Token, cancellationToken);
}
