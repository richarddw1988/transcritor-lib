<#
.SYNOPSIS
    Mostra o espaço em disco do projeto, só leitura: livre no disco do repositório, tamanho de cada pasta de dados\, o
    disco do Docker e o que o Docker pode liberar (contêineres parados, imagens, volumes sem uso, cache de build).

.DESCRIPTION
    Rode ao fim de cada rodada de trabalho (dublagem, treino, medida), como pedem o CLAUDE.md e as skills: confira o
    espaço, deixe o que a rodada criou na pasta do assunto dentro de dados\ e liste ao usuário o que sobrou. Este script
    não apaga nada; apagar o que custa horas para refazer, ou um modelo, continua pedindo o OK do usuário.

.EXAMPLE
    .\scripts\checar-espaco.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$dados = Join-Path $raiz 'dados'

function Formatar-Tamanho([double] $bytes) {
    if ($bytes -ge 1GB) { return '{0:N1} GB' -f ($bytes / 1GB) }
    if ($bytes -ge 1MB) { return '{0:N0} MB' -f ($bytes / 1MB) }
    return '{0:N0} KB' -f ($bytes / 1KB)
}

function Medir-Pasta([string] $pasta) {
    $soma = (Get-ChildItem -LiteralPath $pasta -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum
    if ($null -eq $soma) { return 0 }
    return [double] $soma
}

$letra = (Get-Item $raiz).PSDrive.Name
$disco = Get-PSDrive -Name $letra
Write-Host ("Disco {0}: {1} livres de {2}" -f $letra, (Formatar-Tamanho $disco.Free), (Formatar-Tamanho ($disco.Free + $disco.Used)))
Write-Host ''

if (Test-Path $dados) {
    Write-Host 'dados\ por pasta:'
    $linhas = foreach ($p in Get-ChildItem -LiteralPath $dados -Directory -Force) {
        foreach ($sub in @($p) + @(Get-ChildItem -LiteralPath $p.FullName -Directory -Force)) {
            [pscustomobject]@{ Pasta = $sub.FullName.Substring($dados.Length + 1); Bytes = Medir-Pasta $sub.FullName }
        }
    }
    foreach ($l in $linhas) { Write-Host ('  {0,-40} {1,10}' -f $l.Pasta, (Formatar-Tamanho $l.Bytes)) }
    $soltos = Get-ChildItem -LiteralPath $dados -File -Force
    if ($soltos) { Write-Host ('  arquivos soltos em dados\: {0} ({1})' -f $soltos.Count, (Formatar-Tamanho (($soltos | Measure-Object Length -Sum).Sum))) }
    Write-Host ''
}

$docker = Get-Command docker -ErrorAction SilentlyContinue
if ($docker) {
    $config = Join-Path $env:APPDATA 'Docker\settings-store.json'
    if (Test-Path $config) {
        $pasta = (Get-Content $config -Raw | ConvertFrom-Json).CustomWslDistroDir
        if ($pasta -and (Test-Path $pasta)) {
            Write-Host ('Disco do Docker ({0}): {1}' -f $pasta, (Formatar-Tamanho (Medir-Pasta $pasta)))
        }
    }
    Write-Host 'Docker (RECLAIMABLE = o que dá para liberar; depois de apagar, compacte o disco do Docker):'
    docker system df
    Write-Host ''
    Write-Host 'Contêineres parados:'
    docker ps -a --filter status=exited --format '  {{.Names}}  ({{.Image}}, {{.Status}})'
    Write-Host 'Volumes sem contêiner:'
    docker volume ls --filter dangling=true --format '  {{.Name}}'
}
