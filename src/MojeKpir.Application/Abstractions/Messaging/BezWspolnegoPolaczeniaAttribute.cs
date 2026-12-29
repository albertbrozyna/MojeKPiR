namespace MojeKpir.Application.Abstractions.Messaging;

/// <summary>Zapytanie, które czeka na zewnętrzną usługę — nie trzyma w tym czasie połączenia z bazą (ADR-106).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class BezWspolnegoPolaczeniaAttribute : Attribute;
