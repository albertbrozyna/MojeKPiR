using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MojeKpir.Application.Abstractions.Persistence;
using Npgsql;

namespace MojeKpir.Infrastructure.Persistence;

internal sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    private IDbContextTransaction? _transaction;

    public async Task BeginAsync(CancellationToken cancellationToken)
    {
        if (_transaction is not null)
        {
            throw new InvalidOperationException("Transakcja jest już rozpoczęta.");
        }

        _transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
    }

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        var transaction = _transaction ?? throw new InvalidOperationException("Brak aktywnej transakcji.");
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            await DisposeTransactionAsync().ConfigureAwait(false);
            throw new ConcurrencyConflictException("Rekord został zmieniony przez inny proces.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Dwa równoległe zapisy tego samego klucza (np. zatwierdzenie dwóch duplikatów): przegrany dostaje konflikt (409), nie błąd serwera.
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            await DisposeTransactionAsync().ConfigureAwait(false);
            throw new ConcurrencyConflictException("Taki rekord został właśnie zapisany przez inny proces.", ex);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        await DisposeTransactionAsync().ConfigureAwait(false);
    }

    public async Task RollbackAsync(CancellationToken cancellationToken)
    {
        if (_transaction is null)
        {
            return;
        }

        await _transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
        db.ChangeTracker.Clear();
        await DisposeTransactionAsync().ConfigureAwait(false);
    }

    private async Task DisposeTransactionAsync()
    {
        if (_transaction is not null)
        {
            await _transaction.DisposeAsync().ConfigureAwait(false);
            _transaction = null;
        }
    }
}
