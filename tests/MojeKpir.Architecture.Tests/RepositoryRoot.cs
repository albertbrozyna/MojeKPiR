namespace MojeKpir.Architecture.Tests;

/// <summary>Katalog główny repozytorium (zawiera <c>MojeKpir.slnx</c>), wyszukiwany w górę od katalogu testów.</summary>
internal static class RepositoryRoot
{
    private const string SolutionFile = "MojeKpir.slnx";

    public static string Path { get; } = Find();

    private static string Find()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, SolutionFile)))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"Nie znaleziono {SolutionFile} nad {AppContext.BaseDirectory}.");
    }
}
