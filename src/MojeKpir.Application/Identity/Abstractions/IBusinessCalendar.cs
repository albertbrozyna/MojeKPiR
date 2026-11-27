namespace MojeKpir.Application.Identity.Abstractions;

/// <summary>Konwersja chwili na datę biznesową w strefie <c>Europe/Warsaw</c> (ADR-007).</summary>
public interface IBusinessCalendar
{
    DateOnly Today();

    DateOnly ToBusinessDate(DateTimeOffset instant);
}
