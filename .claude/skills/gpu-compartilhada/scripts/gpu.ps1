<#
.SYNOPSIS
  Quem está usando a GPU agora: memória e uso, contêineres de GPU ligados, modelos no Ollama, processos da lib
  (transcritor.exe com a pasta de onde rodam, ou seja, qual sessão/worktree) e Python/treino em contêiner.
.EXAMPLE
  powershell -File .claude/skills/gpu-compartilhada/scripts/gpu.ps1
  powershell -File .claude/skills/gpu-compartilhada/scripts/gpu.ps1 -Esperar   # só volta quando ficar livre por 2 min
#>
param([switch]$Esperar, [int]$LivreSegundos = 120)

function Get-UsoGpu {
    $mem = (& nvidia-smi --query-gpu=memory.used,memory.total,utilization.gpu --format=csv,noheader,nounits) -split ',\s*'
    $lib = Get-CimInstance Win32_Process -Filter "Name='transcritor.exe'" | ForEach-Object {
        $pasta = if ($_.ExecutablePath -match 'worktrees\\([^\\]+)') { $Matches[1] } else { Split-Path $_.ExecutablePath }
        $cmd = ($_.CommandLine -replace '^"?[^"]*transcritor\.exe"?\s*', '')
        [pscustomobject]@{ Pid = $_.ProcessId; Inicio = $_.CreationDate; Pasta = $pasta; Comando = $cmd.Substring(0, [Math]::Min(120, $cmd.Length)) }
    }
    $conteineres = @(docker ps --format '{{.Names}} ({{.Image}}, {{.Status}})' 2>$null)
    $ollama = if ($conteineres -match '^ollama ') { @(docker exec ollama ollama ps 2>$null | Select-Object -Skip 1) } else { @() }
    [pscustomobject]@{
        UsadaMiB = [int]$mem[0]; TotalMiB = [int]$mem[1]; UsoPct = [int]$mem[2]
        Lib = @($lib); Conteineres = $conteineres; Ollama = $ollama
    }
}

function Test-Livre($u) { $u.Lib.Count -eq 0 -and $u.UsadaMiB -lt 2000 }

if (-not $Esperar) {
    $u = Get-UsoGpu
    "GPU: $($u.UsadaMiB) de $($u.TotalMiB) MiB, $($u.UsoPct)% de uso"
    "Contêineres ligados: " + ($(if ($u.Conteineres) { $u.Conteineres -join '; ' } else { 'nenhum' }))
    if ($u.Ollama) { "Ollama na memória: " + ($u.Ollama -join '; ') }
    if ($u.Lib) { "Lib rodando:"; $u.Lib | Format-Table -AutoSize | Out-String -Width 250 } else { "Lib rodando: nenhuma" }
    if (Test-Livre $u) { "=> livre" } else { "=> OCUPADA (veja acima de quem é antes de usar)" }
    return
}

$desde = $null
while ($true) {
    $u = Get-UsoGpu
    if (Test-Livre $u) {
        if (-not $desde) { $desde = Get-Date }
        if (((Get-Date) - $desde).TotalSeconds -ge $LivreSegundos) { "GPU livre há $LivreSegundos s ($($u.UsadaMiB) MiB)"; break }
    } else { $desde = $null }
    Start-Sleep -Seconds 20
}
