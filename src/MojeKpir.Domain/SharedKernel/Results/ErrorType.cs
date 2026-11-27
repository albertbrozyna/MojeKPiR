namespace MojeKpir.Domain.SharedKernel.Results;

public enum ErrorType
{
    None = 0,
    Validation,
    NotFound,
    Conflict,
    Forbidden,
    Unauthorized,
    BusinessRule,
    Failure,
}
