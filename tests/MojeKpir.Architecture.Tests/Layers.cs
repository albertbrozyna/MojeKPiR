using System.Reflection;

namespace MojeKpir.Architecture.Tests;

/// <summary>Assembly i przestrzenie nazw warstw Clean Architecture (ADR-002).</summary>
internal static class Layers
{
    public const string DomainNamespace = "MojeKpir.Domain";
    public const string ApplicationNamespace = "MojeKpir.Application";
    public const string InfrastructureNamespace = "MojeKpir.Infrastructure";
    public const string ApiNamespace = "MojeKpir.Api";

    public static readonly Assembly Domain = MojeKpir.Domain.AssemblyReference.Assembly;
    public static readonly Assembly Application = MojeKpir.Application.AssemblyReference.Assembly;
    public static readonly Assembly Infrastructure = MojeKpir.Infrastructure.AssemblyReference.Assembly;
    public static readonly Assembly Api = typeof(Program).Assembly;

    public static Assembly ByName(string layer) => layer switch
    {
        DomainNamespace => Domain,
        ApplicationNamespace => Application,
        InfrastructureNamespace => Infrastructure,
        ApiNamespace => Api,
        _ => throw new ArgumentOutOfRangeException(nameof(layer), layer, "Nieznana warstwa."),
    };
}
