namespace MojeKpir.Application.Identity.Abstractions;

public interface IClientInfo
{
    string? IpAddress { get; }

    string? UserAgent { get; }
}
