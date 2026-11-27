using System.ComponentModel.DataAnnotations;

namespace MojeKpir.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string Section = "Database";

    /// <summary>Connection string roli aplikacyjnej (<c>mojekpir_app</c>, bez BYPASSRLS).</summary>
    [Required]
    public string ConnectionString { get; set; } = string.Empty;
}
