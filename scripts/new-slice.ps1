# Generuje slice albo moduł z szablonów dotnet new (odpowiednik new-slice.sh).
# Użycie: scripts/new-slice.ps1 slice <Akcja> --Module <Modul> --Permission <zasob.akcja> --Route "<trasa>" [...]
param([Parameter(Mandatory = $true, Position = 0)][string]$Kind, [Parameter(Mandatory = $true, Position = 1)][string]$Name, [Parameter(ValueFromRemainingArguments = $true)][string[]]$Rest)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
switch ($Kind) {
    'slice'  { $template = 'mojekpir-slice' }
    'module' { $template = 'mojekpir-module' }
    default  { throw "Nieznany rodzaj: $Kind (slice|module)" }
}
dotnet new install (Join-Path $root "tools/templates/$template") --force | Out-Null
dotnet new $template -n $Name -o $root @Rest
Write-Host "Wygenerowano $Kind '$Name'. Uzupełnij handler/testy, potem: dotnet build -v q --nologo; dotnet test --nologo"
