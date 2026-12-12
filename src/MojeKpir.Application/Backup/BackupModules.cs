using System.Text.RegularExpressions;

namespace MojeKpir.Application.Backup;

/// <summary>
/// Rejestr modułów archiwum zbudowany ze wszystkich <see cref="IBackupContributor"/>. Wymusza unikalność modułów i tabel oraz jawny powód
/// dla tabel wyłączonych; kompletność względem katalogu tabel z <c>tenant_id</c> sprawdza test integracyjny.
/// </summary>
public sealed partial class BackupModules
{
    private readonly List<IBackupContributor> _ordered;
    private readonly Dictionary<string, (IBackupContributor Module, BackupTable Table)> _tables = new(StringComparer.Ordinal);

    public BackupModules(IEnumerable<IBackupContributor> contributors)
    {
        ArgumentNullException.ThrowIfNull(contributors);
        _ordered = [.. contributors.OrderBy(c => c.Order).ThenBy(c => c.Module, StringComparer.Ordinal)];
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in _ordered)
        {
            if (!ModuleName().IsMatch(module.Module) || !names.Add(module.Module))
            {
                throw new InvalidOperationException($"Nazwa modułu kopii zapasowej '{module.Module}' jest niepoprawna lub zarejestrowana więcej niż raz.");
            }

            foreach (var table in module.Tables)
            {
                if (!ModuleName().IsMatch(table.Name))
                {
                    throw new InvalidOperationException($"Nazwa tabeli '{table.Name}' (moduł {module.Module}) jest niepoprawna.");
                }

                if (table.Mode == BackupTableMode.Excluded && string.IsNullOrWhiteSpace(table.Reason))
                {
                    throw new InvalidOperationException($"Tabela '{table.Name}' jest wyłączona z archiwum bez podania powodu.");
                }

                if (table.Mode == BackupTableMode.Restore && table.PrimaryKey is null && table.ForeignKeys.Count == 0 && table.Transformer is null)
                {
                    // Dozwolone (np. liczniki): brak PK do mapowania. Tabela musi mieć jednak deterministyczną kolejność.
                    if (table.OrderBy is null)
                    {
                        throw new InvalidOperationException($"Tabela '{table.Name}' bez klucza głównego uuid wymaga jawnego OrderBy.");
                    }
                }

                if (!_tables.TryAdd(table.Name, (module, table)))
                {
                    throw new InvalidOperationException($"Tabela '{table.Name}' jest zadeklarowana w kopii zapasowej więcej niż raz.");
                }
            }
        }
    }

    public IReadOnlyList<IBackupContributor> Contributors => _ordered;

    public IReadOnlyCollection<string> TableNames => _tables.Keys;

    public bool TryGet(string table, out IBackupContributor module, out BackupTable spec)
    {
        if (_tables.TryGetValue(table, out var found))
        {
            (module, spec) = found;
            return true;
        }

        module = null!;
        spec = null!;
        return false;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{0,63}$")]
    private static partial Regex ModuleName();
}
