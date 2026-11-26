using System.Text.Json.Serialization;
using MojeKpir.Application.Abstractions.Actions;

namespace MojeKpir.Api.Endpoints;

/// <summary>Zasób z katalogiem dostępnych akcji (<c>_actions</c>).</summary>
public sealed record ResourceResponse<T>(T Data, [property: JsonPropertyName("_actions")] IReadOnlyList<ResourceAction> Actions);
