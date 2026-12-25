# Compare compiled assemblies from two separate Unity imports with Unity's own Cecil reader.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Cecil,
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $After,
    [Parameter(Mandatory)][string] $Report
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Resolve-Path -LiteralPath $Cecil).Path
function Get-UMecariSurface([string] $Folder, [string] $AssemblyName) {
    $path = Join-Path $Folder "$AssemblyName.dll"
    $definition = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $path).Path)
    try {
        if ($definition.Name.Name -cne $AssemblyName) { throw "Assembly identity changed" }
        foreach ($t in $definition.MainModule.GetTypes()) {
            if (!$t.IsPublic -and !$t.IsNestedPublic) { continue }
            "$AssemblyName type $($t.FullName) $($t.BaseType) $($t.IsSealed) $($t.IsAbstract)"
            foreach ($i in $t.Interfaces) { "$AssemblyName interface $($t.FullName) $($i.InterfaceType)" }
            foreach ($f in $t.Fields) {
                if ($f.IsPublic -or $f.IsFamily -or $f.IsFamilyOrAssembly) {
                    "$AssemblyName field $($f.FullName) $($f.IsStatic) $($f.IsInitOnly) $($f.HasConstant) $($f.Constant)"
                }
            }
            foreach ($m in $t.Methods) {
                if (!$m.IsPublic -and !$m.IsFamily -and !$m.IsFamilyOrAssembly) { continue }
                $parameters = foreach ($p in $m.Parameters) { "$($p.Name) $($p.Attributes) $($p.Constant)" }
                "$AssemblyName method $($m.FullName) $($m.IsStatic) $($m.IsVirtual) $($m.IsAbstract) $parameters"
            }
        }
    } finally { $definition.Dispose() }
}
New-Item -ItemType Directory -Path $Report | Out-Null
foreach ($name in 'UMecari.Core','UMecari.Runtime','UMecari.Editor','UMecari.Samples.FuriganaDemo') {
    $old = @(Get-UMecariSurface $Before $name | Sort-Object -CaseSensitive)
    $new = @(Get-UMecariSurface $After $name | Sort-Object -CaseSensitive)
    if (!$old.Count -or !$new.Count) { throw "Empty API $name" }
    Set-Content -LiteralPath (Join-Path $Report "$name.old.txt") -Value $old -Encoding utf8
    Set-Content -LiteralPath (Join-Path $Report "$name.new.txt") -Value $new -Encoding utf8
    $changes = @(Compare-Object $old $new -CaseSensitive)
    $removed = @($changes | Where-Object SideIndicator -eq '<=')
    Write-Output "$name before=$($old.Count) after=$($new.Count) removed=$($removed.Count)"
    if ($removed.Count) {
        $removed | Select-Object -First 5 -ExpandProperty InputObject
        throw "Removed or changed member in $name"
    }
}
