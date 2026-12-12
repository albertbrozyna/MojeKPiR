using System.Collections;
using System.Globalization;

namespace MojeKpir.Application.Backup;

/// <summary>
/// Minimalne drzewo danych (obiekt/tablica/wartość) dla wierszy archiwum. Application nie używa System.Text.Json (testy architektury),
/// a serializacja JSON jest portem <see cref="IBackupJson"/> implementowanym w Infrastructure. Liczby są przechowywane jako tekst literału
/// (brak utraty precyzji <c>decimal</c>).
/// </summary>
public abstract class DataNode
{
    public abstract DataNode DeepClone();

    public static implicit operator DataNode?(string? value) => value is null ? null : DataValue.Create(value);

    public static implicit operator DataNode(bool value) => DataValue.Create(value);

    public static implicit operator DataNode(long value) => DataValue.Create(value);

    /// <summary>Wartość skalarna jako <typeparamref name="T"/> (string, long, bool); inaczej wyjątek.</summary>
    public T GetValue<T>() => this is DataValue v ? v.GetValue<T>() : throw new InvalidOperationException("Węzeł nie jest wartością skalarną.");

    /// <summary>Zwykłe obiekty CLR (słownik/lista/string/bool/long/decimal) do serializacji w odpowiedzi API.</summary>
    public abstract object? ToPlain();
}

public enum DataKind
{
    Text,
    Number,
    Bool,
}

public sealed class DataValue : DataNode
{
    private DataValue(DataKind kind, string text)
    {
        Kind = kind;
        Text = text;
    }

    public DataKind Kind { get; }

    /// <summary>Tekst (dla liczby: literał, dla bool: <c>true</c>/<c>false</c>).</summary>
    public string Text { get; }

    public static DataValue Create(string value) => new(DataKind.Text, value);

    public static DataValue Create(bool value) => new(DataKind.Bool, value ? "true" : "false");

    public static DataValue Create(long value) => new(DataKind.Number, value.ToString(CultureInfo.InvariantCulture));

    public static DataValue Number(string literal) => new(DataKind.Number, literal);

    public bool TryGetValue<T>([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? value)
    {
        if (typeof(T) == typeof(string) && Kind == DataKind.Text)
        {
            value = (T)(object)Text;
            return true;
        }

        if (typeof(T) == typeof(long) && Kind == DataKind.Number && long.TryParse(Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l))
        {
            value = (T)(object)l;
            return true;
        }

        if (typeof(T) == typeof(bool) && Kind == DataKind.Bool)
        {
            value = (T)(object)(Text == "true");
            return true;
        }

        value = default;
        return false;
    }

    public new T GetValue<T>() => TryGetValue<T>(out var v) ? v! : throw new InvalidOperationException($"Wartość nie jest typu {typeof(T).Name}.");

    public override DataNode DeepClone() => this;

    public override object? ToPlain() => Kind switch
    {
        DataKind.Bool => Text == "true",
        DataKind.Number => long.TryParse(Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l)
            ? l
            : decimal.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : Text,
        _ => Text,
    };

    public override string ToString() => Text;
}

public sealed class DataObject : DataNode, IEnumerable<KeyValuePair<string, DataNode?>>
{
    private readonly List<string> _order = [];
    private readonly Dictionary<string, DataNode?> _items = new(StringComparer.Ordinal);

    public int Count => _items.Count;

    public DataNode? this[string key]
    {
        get => _items.TryGetValue(key, out var v) ? v : null;
        set
        {
            if (!_items.ContainsKey(key))
            {
                _order.Add(key);
            }

            _items[key] = value;
        }
    }

    public bool ContainsKey(string key) => _items.ContainsKey(key);

    public bool Remove(string key)
    {
        if (!_items.Remove(key))
        {
            return false;
        }

        _order.Remove(key);
        return true;
    }

    public IEnumerator<KeyValuePair<string, DataNode?>> GetEnumerator()
    {
        foreach (var key in _order.ToArray())
        {
            yield return new KeyValuePair<string, DataNode?>(key, _items[key]);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override DataNode DeepClone()
    {
        var copy = new DataObject();
        foreach (var (key, value) in this)
        {
            copy[key] = value?.DeepClone();
        }

        return copy;
    }

    public override object? ToPlain()
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in this)
        {
            result[key] = value?.ToPlain();
        }

        return result;
    }
}

public sealed class DataArray : DataNode, IEnumerable<DataNode?>
{
    private readonly List<DataNode?> _items = [];

    public int Count => _items.Count;

    public DataNode? this[int index]
    {
        get => _items[index];
        set => _items[index] = value;
    }

    public void Add(DataNode? item) => _items.Add(item);

    public IEnumerator<DataNode?> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override DataNode DeepClone()
    {
        var copy = new DataArray();
        foreach (var item in _items)
        {
            copy.Add(item?.DeepClone());
        }

        return copy;
    }

    public override object? ToPlain() => _items.Select(i => i?.ToPlain()).ToList();
}

/// <summary>Błąd formatu danych archiwum (niepoprawny JSON, niepoprawny manifest).</summary>
public sealed class BackupFormatException : Exception
{
    public BackupFormatException()
    {
    }

    public BackupFormatException(string message)
        : base(message)
    {
    }

    public BackupFormatException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>Port serializacji JSON dla archiwum (implementacja na System.Text.Json w Infrastructure).</summary>
public interface IBackupJson
{
    string Serialize(DataNode node);

    /// <summary>Parsuje JSON; błąd składni → <see cref="BackupFormatException"/>.</summary>
    DataNode? Parse(string json);

    byte[] SerializeManifest(BackupManifest manifest);

    BackupManifest DeserializeManifest(byte[] json);
}
