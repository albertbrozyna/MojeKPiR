namespace MojeKpir.Api.Endpoints;

/// <summary>Jeden endpoint = jedna klasa (SPEC §9.1). Rejestrowana skanowaniem assembly.</summary>
public interface IEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}
