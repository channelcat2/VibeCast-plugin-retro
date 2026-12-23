<#
Compiles the shaders of the game room whose source changed, a few at a time. The build runs it, see VibeCast.Retro.csproj.

Beside each compiled shader, <name>.from holds a checksum of everything it was made of. Times of files say nothing about that: git gives every file of a
new checkout the time of the checkout, and a merge can bring a compiled shader together with a newer source.
Commit the .cso and the .from together.
#>
param([Parameter(Mandatory)][string]$Shaders, [Parameter(Mandatory)][string]$List, [string]$Fxc)

$ErrorActionPreference = 'Stop'
$sha = [Security.Cryptography.SHA256]::Create()
function Read-Source([string]$Name) { [IO.File]::ReadAllText((Join-Path $Shaders $Name)).Replace("`r", '') }
$compiled = (New-Item -ItemType Directory -Force (Join-Path $Shaders 'compiled')).FullName
$shared = (Read-Source 'room.hlsl') + (Read-Source 'skins\skin.hlsli')

# Each entry is name|kind|source.
$todo = foreach ($entry in $List.Split(';')) {
    $name, $kind, $from = $entry.Trim().Split('|')
    $own = Read-Source "$from.hlsl"
    # What it includes besides the two that all of them have.
    foreach ($m in [regex]::Matches($own, '(?m)^#include "([^"]+)"')) { if ($m.Groups[1].Value -notmatch '(room\.hlsl|skin\.hlsli)$') { $own += Read-Source $m.Groups[1].Value } }
    $all = [Text.Encoding]::UTF8.GetBytes("$name $kind /O3`n$shared$own")
    $sum = [BitConverter]::ToString($sha.ComputeHash($all)).Replace('-', '').ToLowerInvariant()
    $note = Join-Path $compiled "$name.from"
    $cso = Join-Path $compiled "$name.cso"
    if ((Test-Path $cso) -and (Test-Path $note) -and [IO.File]::ReadAllText($note).Trim() -eq $sum) { continue }
    [pscustomobject]@{ Name = $name; Kind = $kind; From = "$from.hlsl"; Sum = $sum; Note = $note; Cso = $cso }
}
if (-not $todo) { exit 0 }
if (-not $Fxc -or -not (Test-Path $Fxc)) {
    Write-Host "tools\shaders.ps1 : warning SHADER1: $(@($todo).Name -join ', ') changed, but there is no Windows SDK to compile them with. The compiled ones are older."
    exit 0
}

$queue = [Collections.Generic.Queue[object]]::new([object[]]@($todo))
$most = [Math]::Max(1, [int]([Environment]::ProcessorCount / 4))
$running = @()
$failed = $false
while ($queue.Count -or $running) {
    while ($queue.Count -and $running.Count -lt $most) {
        $s = $queue.Dequeue()
        $start = [Diagnostics.ProcessStartInfo]::new($Fxc, "/nologo /O3 /WX /T $($s.Kind) /E $($s.Name) /Fo `"$($s.Cso).new`" $($s.From)")
        $start.WorkingDirectory = $Shaders
        $start.UseShellExecute = $false
        $start.CreateNoWindow = $true
        $start.RedirectStandardError = $true
        $start.RedirectStandardOutput = $true
        $p = [Diagnostics.Process]::Start($start)
        try { $p.PriorityClass = 'BelowNormal' } catch { } # It may have ended already.
        $running += [pscustomobject]@{ Shader = $s; Process = $p; Said = $p.StandardError.ReadToEndAsync(); Out = $p.StandardOutput.ReadToEndAsync() }
    }
    Start-Sleep -Milliseconds 20
    foreach ($r in @($running | Where-Object { $_.Process.HasExited })) {
        $r.Process.WaitForExit()
        if ($r.Process.ExitCode -ne 0) { $failed = $true; Write-Host $r.Said.Result }
        else {
            Move-Item "$($r.Shader.Cso).new" $r.Shader.Cso -Force
            [IO.File]::WriteAllText($r.Shader.Note, $r.Shader.Sum + "`n")
            Write-Host "compiled $($r.Shader.Name)"
        }
        $running = @($running | Where-Object { $_ -ne $r })
    }
}
if ($failed) { exit 1 }
