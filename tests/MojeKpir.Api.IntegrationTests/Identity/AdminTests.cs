using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Infrastructure.Messaging.Outbox;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.Identity;

public sealed class AdminTests : IClassFixture<AdminTests.AdminFactory>
{
    private const string AdminEmail = "root@example.test";
    private readonly AdminFactory _factory;

    public AdminTests(AdminFactory factory) => _factory = factory;

    public sealed class AdminFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Identity:BootstrapAdminEmail"] = AdminEmail,
            }));
        }
    }

    [Fact]
    public async Task Dead_letter_jest_dostepny_tylko_dla_administratora_instancji_bez_payloadu()
    {
        var api = new AuthApi(_factory);
        var admin = await api.RegisterAndLoginAsync(AdminEmail);
        var user = await api.RegisterAndLoginAsync();
        var id = Guid.CreateVersion7();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Set<OutboxMessage>().Add(new OutboxMessage
            {
                Id = id, EventType = "test.event", Payload = "{\"sekret\":\"nie-ujawniac\"}", OccurredAt = _factory.TimeProvider.GetUtcNow(),
                NextAttemptAt = _factory.TimeProvider.GetUtcNow(), Attempts = 8, DeadLetteredAt = _factory.TimeProvider.GetUtcNow(), LastError = "InvalidOperationException",
            });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/admin/outbox/dead-letter", user.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/admin/outbox/{id}/ponow", user.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/admin/outbox/dead-letter", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);

        using var list = await api.SendAsync(HttpMethod.Get, "/api/v1/admin/outbox/dead-letter", bearer: admin.AccessToken);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        var text = await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        text.ShouldContain(id.ToString());
        text.ShouldNotContain("nie-ujawniac");
        JsonDocument.Parse(text).RootElement.EnumerateArray().ShouldContain(e => e.GetProperty("id").GetGuid() == id);

        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/admin/outbox/{id}/ponow", admin.AccessToken)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/admin/outbox/{id}/ponow", admin.AccessToken)).ShouldBe(HttpStatusCode.NotFound);
        using var check = _factory.Services.CreateScope();
        (await check.ServiceProvider.GetRequiredService<AppDbContext>().Set<OutboxMessage>().AsNoTracking().FirstAsync(m => m.Id == id, TestContext.Current.CancellationToken))
            .DeadLetteredAt.ShouldBeNull();
    }
}
