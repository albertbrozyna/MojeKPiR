using System.Diagnostics;

namespace MojeKpir.Architecture.Tests;

/// <summary>
/// Zapobiega „gniciu” szablonów (02e): generuje slice (komenda i zapytanie) oraz moduł do katalogu tymczasowego w repozytorium,
/// buduje je razem z rdzeniem (analizatory jako błędy) — wygenerowany kod musi się kompilować.
/// </summary>
public sealed class TemplateTests
{
    private static string Run(string workingDirectory, string arguments)
    {
        // Wyjście do pliku (nie przez pipe): węzły MSBuild dziedziczą uchwyty i zawiesiłyby odczyt strumienia.
        var logFile = Path.Combine(Path.GetTempPath(), "mojekpir-template-" + Guid.CreateVersion7().ToString("N") + ".log");
        var startInfo = new ProcessStartInfo("/bin/sh", ["-c", $"dotnet {arguments} > \"{logFile}\" 2>&1"])
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
        };
        startInfo.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        startInfo.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        using var process = Process.Start(startInfo)!;
        process.WaitForExit();
        var output = File.Exists(logFile) ? File.ReadAllText(logFile) : string.Empty;
        File.Delete(logFile);
        process.ExitCode.ShouldBe(0, $"dotnet {arguments}\n{output}");
        return output;
    }

    [Fact]
    public void Wygenerowane_slice_i_modul_kompiluja_sie_z_rdzeniem()
    {
        var root = RepositoryRoot.Path;
        var work = Path.Combine(root, "tests", ".template-check", Guid.CreateVersion7().ToString("N"));
        var hive = Path.Combine(Path.GetTempPath(), "mojekpir-hive-" + Guid.CreateVersion7().ToString("N"));
        var generated = Path.Combine(work, "generated");
        Directory.CreateDirectory(generated);
        try
        {
            Run(root, $"new install \"{Path.Combine(root, "tools", "templates", "mojekpir-slice")}\" --debug:custom-hive \"{hive}\"");
            Run(root, $"new install \"{Path.Combine(root, "tools", "templates", "mojekpir-module")}\" --debug:custom-hive \"{hive}\"");
            Run(root, $"new mojekpir-module -n Probki --Resource probki --debug:custom-hive \"{hive}\" -o \"{generated}\"");
            Run(root, $"new mojekpir-slice -n ZatwierdzProbke --Module Probki --Permission probki.edytuj --Route \"probki/{{id:guid}}/zatwierdz\" --Resource probka --Idempotent true --debug:custom-hive \"{hive}\" -o \"{generated}\"");
            Run(root, $"new mojekpir-slice -n PobierzProbke --Module Probki --Kind query --HttpMethod GET --Permission probki.odczyt --Route \"probki/{{id:guid}}\" --Resource probka --debug:custom-hive \"{hive}\" -o \"{generated}\"");
            Run(root, $"new mojekpir-slice -n UsunProbke --Module Probki --HttpMethod DELETE --Permission probki.edytuj --Route \"probki/{{id:guid}}\" --Resource probka --Isolation false --debug:custom-hive \"{hive}\" -o \"{generated}\"");

            File.Exists(Path.Combine(generated, "src", "MojeKpir.Application", "Probki", "ZatwierdzProbke.cs")).ShouldBeTrue();
            File.Exists(Path.Combine(generated, "tests", "MojeKpir.Security.Tests", "Isolation", "UsunProbkeIsolation.cs")).ShouldBeFalse();
            File.ReadAllText(Path.Combine(generated, "src", "MojeKpir.Application", "Probki", "ZatwierdzProbke.cs")).ShouldContain("[RequiresPermission(\"probki.edytuj\")]");

            var projectPath = Path.Combine(work, "TemplateCheck.Tests.csproj");
            File.WriteAllText(projectPath, $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <RestorePackagesWithLockFile>false</RestorePackagesWithLockFile>
                    <RestoreLockedMode>false</RestoreLockedMode>
                    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
                  </PropertyGroup>
                  <ItemGroup>
                    <Compile Include="generated/**/*.cs" />
                    <ProjectReference Include="{Path.Combine(root, "src", "MojeKpir.Api", "MojeKpir.Api.csproj")}" />
                    <ProjectReference Include="{Path.Combine(root, "tests", "MojeKpir.Testing", "MojeKpir.Testing.csproj")}" />
                  </ItemGroup>
                  <ItemGroup>
                    <FrameworkReference Include="Microsoft.AspNetCore.App" />
                    <Using Include="Microsoft.AspNetCore.Builder" />
                    <Using Include="Microsoft.AspNetCore.Http" />
                    <Using Include="Microsoft.AspNetCore.Routing" />
                  </ItemGroup>
                </Project>
                """);
            Run(work, "build -v q --nologo -nodeReuse:false --disable-build-servers");
        }
        finally
        {
            if (Directory.Exists(work))
            {
                Directory.Delete(work, recursive: true);
            }

            if (Directory.Exists(hive))
            {
                Directory.Delete(hive, recursive: true);
            }
        }
    }
}
