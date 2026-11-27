using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Infrastructure.Identity;

internal sealed class BusinessCalendar(TimeProvider time) : IBusinessCalendar
{
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    public DateOnly Today() => ToBusinessDate(time.GetUtcNow());

    public DateOnly ToBusinessDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, _zone).DateTime);
}
