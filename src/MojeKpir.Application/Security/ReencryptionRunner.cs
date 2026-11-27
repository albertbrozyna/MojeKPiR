using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Security.Jobs;

/// <summary>Re-szyfrowanie po rotacji DEK: dla każdego tenanta wywołuje zarejestrowane <see cref="IReencryptable"/> aż do wyczerpania.</summary>
public sealed class ReencryptionRunner(IEnumerable<IReencryptable> targets, ITenantContext tenantContext)
{
    public async Task<int> RunAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        tenantContext.Set(tenant, null);
        var total = 0;
        foreach (var target in targets)
        {
            int processed;
            do
            {
                processed = await target.ReencryptAsync(tenant, batchSize, cancellationToken).ConfigureAwait(false);
                total += processed;
            }
            while (processed >= batchSize);
        }

        return total;
    }
}
