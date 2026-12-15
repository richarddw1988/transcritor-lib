<#
.SYNOPSIS
    Prepara (ou confere) tudo o que a Transcritor lib precisa para rodar nesta máquina.

.DESCRIPTION
    Idempotente: pode rodar quantas vezes quiser; só faz o que falta.
      1. Confere os pré-requisitos: .NET 10, Docker com GPU NVIDIA, ffmpeg/ffprobe, espaço do Docker e memória do WSL.
      2. Constrói as imagens do Speaches (a oficial 0.8.3 com uma correção), do WhisperLiveKit (não há imagem
         publicada), do separador de voz (Demucs, para filmes) e da voz da dublagem (OmniVoice) e sobe os serviços do
         docker-compose.yml; o Ollama sobe pelo compose dele (docker/ollama/docker-compose.yml, projeto "ollama"),
         compartilhado com outros programas da máquina, e fica no ar.
      3. Espera cada serviço responder. No fim, deixa Speaches, separador, dublador e WhisperLiveKit parados: a lib
         liga cada um quando for usá-lo e o desliga depois de 5 min sem uso. O Ollama fica no ar, sem modelo na GPU.
      4. Baixa os modelos que faltam: Whisper no Speaches, os modelos de tradução no Ollama (e o da correção, com
         -ComCorrecao), o do separador de voz (~320 MB) e os da dublagem (OmniVoice + fine-tune pt-BR, ~5,7 GB, e o
         gemma3:12b que encurta a tradução; -SemDublagem pula) e o UTMOS do medidor da dublagem (~400 MB, github.com;
         -SemAvaliador ou -SemDublagem pula).
      5. Compila a solução e roda "transcritor servicos" para confirmar tudo.
      6. Baixa o Wiktionary (kaikki.org, ~600 MB) e as listas de frequência (~1,3 MB) e gera o dicionário local em
         dados/dicionario/ (-SemDicionario pula).
      7. Converte para ONNX, dentro de um contêiner Docker, os dois BERT dos homófonos e da conferência da correção
         (dados/modelos/bert, ~1 GB; não precisa de Python nesta máquina; -SemHomofonos pula).

    Primeira vez: baixa ~53 GB (imagens + modelos + dicionário + BERT; ~61 GB com -ComCorrecao, ~51 GB com
    -SemDicionario -SemHomofonos; o separador de voz soma ~3 GB, -SemSeparadorVoz pula; a dublagem soma ~9 GB de pesos
    mais as bibliotecas da imagem, não medidas, -SemDublagem pula) e leva de 20 a 60 minutos, conforme a internet.

.PARAMETER SoConferir
    Só confere pré-requisitos e serviços; não constrói e não baixa nada. Serviços parados (o normal) são ligados só
    para a conferência e parados de novo no fim.

.PARAMETER SemTempoReal
    Não constrói nem sobe o WhisperLiveKit (economiza ~22 GB). Arquivo e tradução continuam funcionando.

.PARAMETER SemSeparadorVoz
    Não constrói nem sobe o separador de voz (Demucs, ~3 GB). Sem ele, filmes (faixa 5.1/7.1) falham na transcrição
    enquanto Transcritor:Arquivo:SepararVoz não for "Nunca" no appsettings.json.

.PARAMETER SemDublagem
    Não constrói a imagem da voz da dublagem (OmniVoice) nem baixa os pesos (~5,7 GB) e o gemma3:12b que encurta a
    tradução. Só o comando "dublar" precisa deles. Implica -SemAvaliador.

.PARAMETER SemAvaliador
    Não constrói a imagem do medidor da dublagem nem baixa o UTMOS (~400 MB). Sem ele, toda dublagem sai com
    ".revisar" no nome (não avaliada; nada é liberado sem avaliação).

.PARAMETER ModeloTranscricao
    Modelo Whisper do Speaches (mesmo valor de Transcritor:Arquivo:ModeloTranscricao no appsettings.json).

.PARAMETER ModeloFrases
    Modelo do Ollama para as frases de arquivo (Transcritor:Traducao:ModeloFrases).

.PARAMETER ModeloFrasesTempoReal
    Modelo do Ollama para frases no tempo real (Transcritor:Traducao:ModeloFrasesTempoReal).

.PARAMETER ModeloPalavras
    Modelo do Ollama para palavra solta (Transcritor:Traducao:ModeloPalavras).

.PARAMETER ComAnaliseDeSentido
    Também baixa o modelo da análise de sentido (blocos e "o que quis dizer"; ~8 GB).

.PARAMETER ModeloAnalise
    Modelo do Ollama para a análise de sentido (Transcritor:Traducao:ModeloAnalise).

.PARAMETER ComCorrecao
    Também baixa o modelo da correção de palavras ouvidas errado (~8 GB; o mesmo da análise de sentido) e confere os
    serviços com ela ligada. A correção (Transcritor:Traducao:CorrigirTranscricao e ConfirmarHomofonoComModelo) vem
    desligada desde 2026-11-24: quase não muda o WER (docs/modelos.md). Para usá-la, ligue as duas no
    appsettings.json ou passe --corrigir ao "transcritor arquivo".

.PARAMETER ModeloCorrecao
    Modelo do Ollama para a correção da transcrição (Transcritor:Traducao:ModeloCorrecao).

.PARAMETER SemDicionario
    Não baixa os dumps do Wiktionary (kaikki.org, ~600 MB, CC BY-SA) nem as listas de frequência do FrequencyWords
    (en_50k.txt e pt_br_50k.txt, ~0,6 MB cada, CC BY-SA) e não gera dados/dicionario/dicionario.db (dicionário inglês ↔ português
    local, ~60 MB); só informa se ele existe. Sem o dicionário, os homófonos não rodam e a correção perde as sugestões
    de palavras parecidas.

.PARAMETER SemHomofonos
    Não gera dados/modelos/bert (~1 GB: google-bert/bert-base-cased e neuralmind/bert-base-portuguese-cased do huggingface.co,
    convertidos para ONNX num contêiner python:3.12-slim por scripts/exportar-bert.py; baixa ~1,3 GB na 1ª vez, entre
    imagem, PyTorch e modelos); só informa se existem. Sem eles, nem os homófonos (CorrigirHomofonos) nem a correção
    pelo modelo rodam (ela é conferida pelo BERT; Transcritor:Traducao:ConferirCorrecaoComBert).

.EXAMPLE
    .\scripts\preparar-ambiente.ps1
.EXAMPLE
    .\scripts\preparar-ambiente.ps1 -SoConferir
.EXAMPLE
    .\scripts\preparar-ambiente.ps1 -SemTempoReal -ModeloPalavras gemma3:12b
#>
[CmdletBinding()]
param(
    [switch] $SoConferir,
    [switch] $SemTempoReal,
    [string] $ModeloTranscricao = 'Systran/faster-whisper-large-v3',
    [string] $ModeloFrases = 'hy-mt3:7b',
    [string] $ModeloFrasesTempoReal = 'translategemma:4b',
    [string] $ModeloPalavras = 'gemma3:4b',
    [switch] $ComAnaliseDeSentido,
    [string] $ModeloAnalise = 'gemma3:12b',
    [switch] $ComCorrecao,
    [string] $ModeloCorrecao = 'gemma3:12b',
    [switch] $SemDicionario,
    [switch] $SemHomofonos,
    [switch] $SemSeparadorVoz,
    [switch] $SemDublagem,
    [switch] $SemAvaliador,
    [string] $SeparadorUrl = 'http://localhost:8002',
    [string] $SpeachesUrl = 'http://localhost:8000',
    [string] $OllamaUrl = 'http://localhost:11434',
    [string] $WhisperLiveKitUrl = 'http://localhost:8001'
)

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
Set-Location $raiz
$problemas = New-Object System.Collections.Generic.List[string]
$avisos = New-Object System.Collections.Generic.List[string]

function Escrever-Etapa([string] $texto) { Write-Host ''; Write-Host "== $texto" -ForegroundColor Cyan }
function Escrever-Ok([string] $texto) { Write-Host "  [ OK ] $texto" -ForegroundColor Green }
function Escrever-Aviso([string] $texto) { Write-Host "  [AVISO] $texto" -ForegroundColor Yellow; $script:avisos.Add($texto) }
function Escrever-Falha([string] $texto) { Write-Host "  [FALHA] $texto" -ForegroundColor Red; $script:problemas.Add($texto) }

function Testar-Comando([string] $nome) { [bool](Get-Command $nome -ErrorAction SilentlyContinue) }

# Roda um programa que escreve progresso ou avisos no stderr (docker, dotnet, curl). No Windows PowerShell 5.1, com a
# saída do script redirecionada (ex.: *> preparo.log), cada linha do stderr vira erro, e com 'Stop' o script pararia no
# primeiro aviso. Aqui o erro só é mostrado; quem chama confere o resultado em $LASTEXITCODE.
function Rodar-Programa([scriptblock] $blocoPrograma) {
    $ErrorActionPreference = 'Continue'
    & $blocoPrograma
}

function Obter-Json([string] $url) {
    try { Invoke-RestMethod -Uri $url -TimeoutSec 5 -ErrorAction Stop } catch { $null }
}

function Aguardar-Servico([string] $nome, [string] $url, [double] $minutos) {
    Write-Host "  $nome em $url..." -NoNewline
    $limite = (Get-Date).AddMinutes($minutos)
    do {
        if ($null -ne (Obter-Json $url)) { Write-Host ' respondendo.' -ForegroundColor Green; return $true }
        if ((Get-Date) -ge $limite) { break }
        Write-Host '.' -NoNewline
        Start-Sleep -Seconds 5
    } while ($true)
    Write-Host ''
    Escrever-Falha "$nome não respondeu em $url. Veja: docker compose logs $($nome.ToLowerInvariant())"
    return $false
}

# ---------------------------------------------------------------------------
Escrever-Etapa '1. Pré-requisitos'

# .NET 10
if (Testar-Comando 'dotnet') {
    $sdks = & dotnet --list-sdks
    if ($sdks -match '^10\.') { Escrever-Ok ".NET SDK 10 ($((($sdks -match '^10\.') | Select-Object -Last 1).Split(' ')[0]))" }
    else { Escrever-Falha '.NET SDK 10 não encontrado. Instale: winget install Microsoft.DotNet.SDK.10' }
} else { Escrever-Falha 'dotnet não encontrado. Instale: winget install Microsoft.DotNet.SDK.10' }

# ffmpeg / ffprobe (o módulo de arquivo chama os executáveis locais)
foreach ($ferramenta in 'ffmpeg', 'ffprobe') {
    if (Testar-Comando $ferramenta) { Escrever-Ok "$ferramenta no PATH" }
    else { Escrever-Falha "$ferramenta não encontrado. Instale: winget install Gyan.FFmpeg (e abra um terminal novo)" }
}

# GPU NVIDIA
if (Testar-Comando 'nvidia-smi') {
    $gpu = (& nvidia-smi --query-gpu=name,memory.total --format=csv,noheader | Select-Object -First 1)
    Escrever-Ok "GPU: $gpu"
    # A imagem do WhisperLiveKit usa CUDA 12.9, que pede driver 576 ou mais novo no Windows.
    $driver = (& nvidia-smi --query-gpu=driver_version --format=csv,noheader | Select-Object -First 1).Trim()
    if ([int]($driver.Split('.')[0]) -ge 576) { Escrever-Ok "Driver NVIDIA $driver" }
    else { Escrever-Aviso "Driver NVIDIA ${driver}: a imagem do WhisperLiveKit (CUDA 12.9) pede 576 ou mais novo. Atualize pelo NVIDIA App ou nvidia.com." }
} else {
    Escrever-Aviso 'nvidia-smi não encontrado: sem GPU NVIDIA os modelos rodam muito mais devagar (e o compose pede GPU).'
}

# Docker
$dockerOk = $false
if (-not (Testar-Comando 'docker')) {
    Escrever-Falha 'Docker não encontrado. Instale o Docker Desktop (backend WSL2).'
} else {
    & docker info --format '{{.ServerVersion}}' 2>$null | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Escrever-Falha 'O Docker não está rodando. Abra o Docker Desktop e rode o script de novo.'
    } else {
        $dockerOk = $true
        Escrever-Ok "Docker $(& docker info --format '{{.ServerVersion}}')"
    }
}

# Espaço do disco do Docker e memória do WSL
$config = Join-Path $env:APPDATA 'Docker\settings-store.json'
$pastaDocker = Join-Path $env:LOCALAPPDATA 'Docker\wsl'
if (Test-Path $config) {
    $dir = (Get-Content $config -Raw | ConvertFrom-Json).CustomWslDistroDir
    if ($dir) { $pastaDocker = $dir }
}
$unidade = (Split-Path -Qualifier $pastaDocker).TrimEnd(':')
$livre = [math]::Round((Get-PSDrive $unidade).Free / 1GB, 1)
$precisa = if ($SemTempoReal) { 20 } else { 45 }
if ($livre -ge $precisa) { Escrever-Ok "Disco do Docker em $pastaDocker com $livre GB livres" }
else {
    Escrever-Aviso ("Disco do Docker em $pastaDocker tem só $livre GB livres (a 1ª preparação usa ~$precisa GB). " +
        'Mova em Docker Desktop > Settings > Resources > Advanced > Disk image location.')
}

$wslconfig = Join-Path $env:USERPROFILE '.wslconfig'
if (Test-Path $wslconfig) {
    $linhaMemoria = Select-String -Path $wslconfig -Pattern '^\s*memory\s*=\s*(\d+)\s*GB' | Select-Object -First 1
    if ($linhaMemoria -and [int]$linhaMemoria.Matches[0].Groups[1].Value -lt 10) {
        Escrever-Aviso ("$wslconfig limita a VM do Docker a $($linhaMemoria.Matches[0].Groups[1].Value) GB. Com os três serviços, o Ollama " +
            'trava ao trocar de modelo; use memory=16GB (12GB com menos de 32 GB de RAM) e swap=4GB e rode "wsl --shutdown".')
    } else { Escrever-Ok 'Memória da VM do WSL' }
} else { Escrever-Ok 'Memória da VM do WSL (padrão: metade da RAM)' }

if ($problemas.Count -gt 0 -and -not $SoConferir) {
    Write-Host ''
    Write-Host 'Corrija os itens [FALHA] acima e rode o script de novo.' -ForegroundColor Red
    exit 1
}

# ---------------------------------------------------------------------------
$servicos = @('speaches')
if (-not $SemTempoReal) { $servicos += 'whisperlivekit' }
if (-not $SemSeparadorVoz) { $servicos += 'separador' }

if (-not $SoConferir -and $dockerOk) {
    Escrever-Etapa '2. Imagens e contêineres'
    # Speaches 0.8.3 com a correção do descarregar (docker/speaches/Dockerfile): build rápido sobre a imagem oficial.
    $imagemSpeaches = & docker images -q 'transcritor/speaches:0.8.3-descarregar'
    if ($imagemSpeaches) { Escrever-Ok 'Imagem do Speaches já existe' }
    else {
        Write-Host '  Construindo a imagem do Speaches (baixa a oficial, ~8 GB, na 1ª vez)...'
        Rodar-Programa { docker compose build speaches }
        if ($LASTEXITCODE -ne 0) { Escrever-Falha 'Falhou o build do Speaches (veja o log acima).'; exit 1 }
        Escrever-Ok 'Imagem do Speaches construída'
    }
    if (-not $SemTempoReal) {
        $imagem = & docker images -q 'transcritor/whisperlivekit:0.2.27'
        if ($imagem) { Escrever-Ok 'Imagem do WhisperLiveKit já existe' }
        else {
            Write-Host '  Construindo a imagem do WhisperLiveKit (~22 GB, pode levar 20+ min na 1ª vez)...'
            Rodar-Programa { docker compose build whisperlivekit }
            if ($LASTEXITCODE -ne 0) { Escrever-Falha 'Falhou o build do WhisperLiveKit (veja o log acima).'; exit 1 }
            Escrever-Ok 'Imagem do WhisperLiveKit construída'
        }
    }

    if (-not $SemSeparadorVoz) {
        $imagem = & docker images -q 'transcritor/separador:demucs-4.0.1'
        if ($imagem) { Escrever-Ok 'Imagem do separador de voz já existe' }
        else {
            Write-Host '  Construindo a imagem do separador de voz (PyTorch + Demucs, ~3 GB na 1ª vez)...'
            Rodar-Programa { docker compose build separador }
            if ($LASTEXITCODE -ne 0) { Escrever-Falha 'Falhou o build do separador de voz (veja o log acima).'; exit 1 }
            Escrever-Ok 'Imagem do separador de voz construída'
        }
    }

    if (-not $SemDublagem) {
        # A imagem da dublagem parte da do separador (reaproveita o PyTorch): constrói o separador antes, se faltar.
        if (-not (& docker images -q 'transcritor/separador:demucs-4.0.1')) {
            Rodar-Programa { docker compose build separador }
            if ($LASTEXITCODE -ne 0) { Escrever-Falha 'Falhou o build do separador de voz, base da dublagem (veja o log acima).'; exit 1 }
        }
        $imagem = & docker images -q 'transcritor/dublador:omnivoice-0.2.4'
        if ($imagem) {
            # Imagem anterior ao estimador de acústica (POST /acustica) ou ao nível da fala do ator (v22): constrói de novo.
            $null = & docker run --rm --entrypoint python transcritor/dublador:omnivoice-0.2.4 -c "import os,sys; sys.exit(0 if os.path.exists('/app/acustica/modelo.pt') and 'nivel' in open('/app/curva.py', encoding='utf-8').read() else 1)" 2>$null
            if ($LASTEXITCODE -ne 0) { $imagem = $null; Write-Host '  A imagem da voz da dublagem é antiga.' }
        }
        if ($imagem) { Escrever-Ok 'Imagem da voz da dublagem já existe' }
        else {
            Write-Host '  Construindo a imagem da voz da dublagem (OmniVoice sobre a do separador)...'
            Rodar-Programa { docker compose build dublador }
            if ($LASTEXITCODE -ne 0) { Escrever-Falha 'Falhou o build da voz da dublagem (veja o log acima).'; exit 1 }
            Escrever-Ok 'Imagem da voz da dublagem construída'
        }
        # Cria o contêiner (fica parado: a lib liga ao dublar).
        Rodar-Programa { docker compose create dublador }
    }

    if (-not $SemDublagem -and -not $SemAvaliador) {
        # O medidor também parte da imagem do separador (já construída acima, para a dublagem).
        $imagem = & docker images -q 'transcritor/avaliador:utmos22'
        if ($imagem) { Escrever-Ok 'Imagem do medidor da dublagem já existe' }
        else {
            Write-Host '  Construindo a imagem do medidor da dublagem (UTMOS sobre a do separador)...'
            Rodar-Programa { docker compose build avaliador }
            if ($LASTEXITCODE -ne 0) { Escrever-Falha 'Falhou o build do medidor da dublagem (veja o log acima).'; exit 1 }
            Escrever-Ok 'Imagem do medidor da dublagem construída'
        }
        # Cria o contêiner (fica parado: a lib liga ao avaliar).
        Rodar-Programa { docker compose create avaliador }
    }

    Rodar-Programa { docker compose up -d @servicos }
    if ($LASTEXITCODE -ne 0) { Escrever-Falha 'docker compose up falhou (veja o log acima).'; exit 1 }
    Escrever-Ok "Contêineres no ar: $($servicos -join ', ')"

    # Ollama compartilhado (projeto compose "ollama"): um contêiner "ollama" de antes, do projeto "transcritor", ocupa o nome.
    $rotulosOllama = & docker inspect -f '{{json .Config.Labels}}' ollama 2>$null
    if ($LASTEXITCODE -eq 0 -and "$rotulosOllama" -match '"com\.docker\.compose\.project":"transcritor"') {
        Escrever-Falha 'O contêiner ollama ainda é o antigo, do projeto transcritor: rode "docker rm -f ollama" (os modelos ficam na pasta D:\Projetos\ollama\models) e este script de novo.'
        exit 1
    }
    Rodar-Programa { docker compose -f (Join-Path $raiz 'docker/ollama/docker-compose.yml') up -d }
    if ($LASTEXITCODE -ne 0) { Escrever-Falha 'Não consegui subir o Ollama (docker/ollama/docker-compose.yml; veja o log acima).'; exit 1 }
    Escrever-Ok 'Ollama no ar (compartilhado, projeto ollama)'
}

# ---------------------------------------------------------------------------
Escrever-Etapa '3. Serviços respondendo'
# Speaches e separador ficam parados até a lib precisar deles (GerenciadorConteineres liga na hora do uso e
# desliga depois de 5 min sem uso): para conferir, liga os que estiverem parados e os para de novo no fim.
$gerenciados = @('speaches')
if (-not $SemSeparadorVoz) { $gerenciados += 'separador' }
$ligados = @()
if ($dockerOk) {
    foreach ($c in $gerenciados) {
        if ((& docker inspect -f '{{.State.Running}}' $c 2>$null) -eq 'false') {
            $null = & docker start $c 2>$null
            if ($LASTEXITCODE -eq 0) { $ligados += $c }
        }
    }
    # O Ollama é compartilhado e fica no ar: parado, liga e deixa ligado.
    if ((& docker inspect -f '{{.State.Running}}' ollama 2>$null) -eq 'false') { $null = & docker start ollama 2>$null }
    if ($ligados) { Escrever-Ok "Ligados para conferir: $($ligados -join ', ')" }
}
$espera = if ($SoConferir -and -not $ligados) { 0 } else { 10 }
$speachesNoAr = Aguardar-Servico 'Speaches' "$SpeachesUrl/health" $espera
$ollamaNoAr = Aguardar-Servico 'Ollama' "$OllamaUrl/api/version" $espera
$separadorNoAr = if ($SemSeparadorVoz) { $false } else { Aguardar-Servico 'Separador de voz' "$SeparadorUrl/health" $espera }
$wlkParado = $SoConferir -and -not $SemTempoReal -and ((& docker inspect -f '{{.State.Running}}' whisperlivekit 2>$null) -eq 'false')
if ($wlkParado) {
    # Normal: a lib liga o contêiner quando uma sessão de tempo real abre.
    Escrever-Ok 'WhisperLiveKit parado (liga sozinho quando uma sessão de tempo real abrir)'
}
elseif (-not $SemTempoReal) {
    # Na 1ª subida o WhisperLiveKit baixa o modelo (~1,5 GB) e aquece antes de responder.
    $null = Aguardar-Servico 'WhisperLiveKit' "$WhisperLiveKitUrl/health" ($(if ($SoConferir) { 0 } else { 15 }))
}

# A imagem do projeto (docker/speaches/Dockerfile) marca o /health com este cabeçalho; sem ele, a lib não consegue
# tirar o Whisper da GPU entre as etapas e espera o tempo ocioso do Speaches.
if ($speachesNoAr) {
    $cabecalho = $null
    try { $cabecalho = (Invoke-WebRequest "$SpeachesUrl/health" -UseBasicParsing -TimeoutSec 5).Headers['X-Transcritor-Descarregar'] } catch { }
    if ($cabecalho) { Escrever-Ok 'Speaches com a correção do descarregar (imagem do projeto)' }
    else {
        Escrever-Aviso ('O Speaches no ar não é a imagem do projeto: a lib não tira o Whisper da GPU entre as etapas. ' +
            'Rode: docker compose up -d --build speaches')
    }
}

# A GPU precisa aparecer dentro dos contêineres; sem isso os modelos rodariam em CPU (ou nem subiriam).
foreach ($servico in $servicos) {
    if ($servico -eq 'whisperlivekit' -and $wlkParado) { continue }
    # Captura tudo antes de olhar o código de saída (cortar o pipeline no meio dá código de erro falso).
    $nomeGpu = $null
    try { $nomeGpu = @(& docker exec $servico nvidia-smi --query-gpu=name --format=csv,noheader 2>$null) } catch { $nomeGpu = $null }
    if ($LASTEXITCODE -eq 0 -and $nomeGpu -and $nomeGpu[0]) { Escrever-Ok "GPU visível no contêiner $servico ($($nomeGpu[0]))" }
    else {
        Escrever-Falha ("O contêiner $servico não enxerga a GPU. Confira: driver NVIDIA atualizado, Docker Desktop com backend WSL2 " +
            "e 'docker run --rm --gpus all ubuntu nvidia-smi' funcionando.")
    }
}

# O tempo real fica parado até uma sessão abrir: a lib liga o contêiner sob demanda e o desliga depois de 5 min sem
# sessão (GerenciadorTempoReal). Conferido acima que ele sobe e enxerga a GPU, sai da placa (~2 GB).
if (-not $SemTempoReal -and -not $SoConferir) {
    $null = & docker stop whisperlivekit 2>$null
    if ($LASTEXITCODE -eq 0) { Escrever-Ok 'WhisperLiveKit parado; liga sozinho quando uma sessão de tempo real abrir' }
}

# ---------------------------------------------------------------------------
Escrever-Etapa '4. Modelos'
if ($speachesNoAr) {
    $instalados = (Obter-Json "$SpeachesUrl/v1/models").data.id
    if ($instalados -contains $ModeloTranscricao) { Escrever-Ok "Speaches: $ModeloTranscricao" }
    elseif ($SoConferir) { Escrever-Falha "Speaches sem o modelo $ModeloTranscricao" }
    else {
        Write-Host "  Baixando $ModeloTranscricao no Speaches (~3 GB)..."
        try {
            Invoke-RestMethod -Method Post -Uri "$SpeachesUrl/v1/models/$ModeloTranscricao" -TimeoutSec 3600 | Out-Null
            Escrever-Ok "Speaches: $ModeloTranscricao baixado"
        } catch { Escrever-Falha "Não consegui baixar $ModeloTranscricao no Speaches: $($_.Exception.Message)" }
    }
}

# Separador de voz: a 1ª separação baixa o modelo (htdemucs_ft, ~320 MB); 1 s de silêncio basta, e o modelo sai da GPU.
if ($separadorNoAr -and -not $SoConferir) {
    try {
        $silencio = [byte[]]::new(44 + 88200)
        [Text.Encoding]::ASCII.GetBytes('RIFF').CopyTo($silencio, 0); [BitConverter]::GetBytes([int](36 + 88200)).CopyTo($silencio, 4)
        [Text.Encoding]::ASCII.GetBytes('WAVEfmt ').CopyTo($silencio, 8); [BitConverter]::GetBytes([int]16).CopyTo($silencio, 16)
        [BitConverter]::GetBytes([int16]1).CopyTo($silencio, 20); [BitConverter]::GetBytes([int16]1).CopyTo($silencio, 22)
        [BitConverter]::GetBytes([int]44100).CopyTo($silencio, 24); [BitConverter]::GetBytes([int]88200).CopyTo($silencio, 28)
        [BitConverter]::GetBytes([int16]2).CopyTo($silencio, 32); [BitConverter]::GetBytes([int16]16).CopyTo($silencio, 34)
        [Text.Encoding]::ASCII.GetBytes('data').CopyTo($silencio, 36); [BitConverter]::GetBytes([int]88200).CopyTo($silencio, 40)
        Write-Host '  Separador de voz: baixando o modelo htdemucs_ft na 1ª vez (~320 MB)...'
        $null = Invoke-WebRequest -Method Post -Uri "$SeparadorUrl/separar" -Body $silencio -ContentType 'audio/wav' -UseBasicParsing -TimeoutSec 900
        $null = Invoke-WebRequest -Method Post -Uri "$SeparadorUrl/descarregar" -UseBasicParsing -TimeoutSec 60
        Escrever-Ok 'Separador de voz: modelo htdemucs_ft pronto'
    } catch { Escrever-Falha "O separador de voz não conseguiu separar: $($_.Exception.Message)" }
}

# Dublagem: os pesos do OmniVoice (base, ~3,3 GB, e o fine-tune pt-BR, ~2,5 GB) vão para o volume
# transcritor-dublador-hf, baixados por um contêiner descartável (sem GPU).
if (-not $SemDublagem -and $dockerOk -and (& docker images -q 'transcritor/dublador:omnivoice-0.2.4')) {
    # speechbrain/spkrec-ecapa-voxceleb (~89 MB): impressão da voz, para separar os personagens dos filmes.
    # audeering/wav2vec2-large-robust-24-ft-age-gender (~1,3 GB, só o safetensors): gênero e idade de cada personagem.
    $idade = "s('audeering/wav2vec2-large-robust-24-ft-age-gender', allow_patterns=['*.json', '*.safetensors', '*.txt']"
    $baixar = "from huggingface_hub import snapshot_download as s; [s(r) for r in ('k2-fsa/OmniVoice', 'edwixx/omnivoice-brpt-v15', 'speechbrain/spkrec-ecapa-voxceleb')]; $idade)"
    $conferir = "from huggingface_hub import snapshot_download as s; [s(r, local_files_only=True) for r in ('k2-fsa/OmniVoice', 'edwixx/omnivoice-brpt-v15', 'speechbrain/spkrec-ecapa-voxceleb')]; $idade, local_files_only=True)"
    $null = & docker run --rm -v transcritor-dublador-hf:/root/.cache/huggingface transcritor/dublador:omnivoice-0.2.4 python -c $conferir 2>$null
    if ($LASTEXITCODE -eq 0) { Escrever-Ok 'Dublagem: pesos do OmniVoice (base e pt-BR), da impressão da voz e de idade e gênero' }
    elseif ($SoConferir) { Escrever-Falha 'Dublagem sem os pesos do OmniVoice (rode o script sem -SoConferir).' }
    else {
        Write-Host '  Dublagem: baixando os pesos do OmniVoice, da impressão da voz e de idade e gênero (~7,1 GB, huggingface.co)...'
        Rodar-Programa { docker run --rm -v transcritor-dublador-hf:/root/.cache/huggingface transcritor/dublador:omnivoice-0.2.4 python -c $baixar }
        if ($LASTEXITCODE -eq 0) { Escrever-Ok 'Dublagem: pesos do OmniVoice baixados' }
        else { Escrever-Falha 'Não consegui baixar os pesos do OmniVoice.' }
    }
    # Adaptador de voz v22 (curva do ator e emoção; 41 MB, treinado aqui): vem no repositório (modelos/emocao-v22) e é copiado
    # para o volume, na pasta que o DUBLADOR_LORA do docker-compose.yml aponta, quando não está lá.
    $null = & docker run --rm --entrypoint sh -v transcritor-dublador-hf:/root/.cache/huggingface transcritor/dublador:omnivoice-0.2.4 -c 'test -f /root/.cache/huggingface/emocao/v22/lora.safetensors' 2>$null
    if ($LASTEXITCODE -eq 0) { Escrever-Ok 'Dublagem: adaptador de voz v22' }
    elseif ($SoConferir) { Escrever-Falha 'Dublagem sem o adaptador de voz v22 no volume (rode o script sem -SoConferir).' }
    else {
        $origem = Join-Path $raiz 'modelos\emocao-v22'
        Rodar-Programa { docker run --rm --entrypoint sh -v transcritor-dublador-hf:/root/.cache/huggingface -v "${origem}:/origem:ro" transcritor/dublador:omnivoice-0.2.4 -c 'mkdir -p /root/.cache/huggingface/emocao/v22 && cp /origem/lora.safetensors /origem/lora.json /root/.cache/huggingface/emocao/v22/' }
        if ($LASTEXITCODE -eq 0) { Escrever-Ok 'Dublagem: adaptador de voz v22 copiado para o volume' }
        else { Escrever-Falha 'Não consegui copiar o adaptador de voz (modelos\emocao-v22) para o volume do dublador.' }
    }
}

# Medidor da dublagem: os pesos do UTMOS (411 MB, github.com, conferidos pelo SHA-256; o código vem na imagem) vão para o volume transcritor-avaliador-cache,
# baixados por um contêiner descartável (sem GPU).
if (-not $SemDublagem -and -not $SemAvaliador -and $dockerOk -and (& docker images -q 'transcritor/avaliador:utmos22')) {
    $baixar = "import servidor; servidor.pesos_utmos()"
    $conferir = "import os, sys, servidor; c = os.path.join(servidor.PASTA, os.path.basename(servidor.URL_PESOS)); sys.exit(0 if os.path.isfile(c) and servidor.pesos_utmos() else 1)"
    $null = & docker run --rm -v transcritor-avaliador-cache:/root/.cache/medidor transcritor/avaliador:utmos22 python -c $conferir 2>$null
    if ($LASTEXITCODE -eq 0) { Escrever-Ok 'Medidor da dublagem: UTMOS' }
    elseif ($SoConferir) { Escrever-Falha 'Medidor da dublagem sem o UTMOS (rode o script sem -SoConferir).' }
    else {
        Write-Host '  Medidor da dublagem: baixando o UTMOS (~400 MB, github.com)...'
        Rodar-Programa { docker run --rm -v transcritor-avaliador-cache:/root/.cache/medidor transcritor/avaliador:utmos22 python -c $baixar }
        if ($LASTEXITCODE -eq 0) { Escrever-Ok 'Medidor da dublagem: UTMOS baixado' }
        else { Escrever-Falha 'Não consegui baixar o UTMOS.' }
    }
}

if ($ollamaNoAr) {
    $instalados = (Obter-Json "$OllamaUrl/api/tags").models.name
    $modelosOllama = @($ModeloFrases, $ModeloFrasesTempoReal, $ModeloPalavras)
    if ($ComAnaliseDeSentido) { $modelosOllama += $ModeloAnalise }
    if ($ComCorrecao) { $modelosOllama += $ModeloCorrecao }
    if (-not $SemDublagem) { $modelosOllama += 'gemma3:12b' } # encurta a tradução que não cabe no tempo (ModeloDublagem)
    foreach ($modelo in $modelosOllama | Select-Object -Unique) {
        $nome = if ($modelo.Contains(':')) { $modelo } else { "${modelo}:latest" }
        if ($instalados -contains $nome) { Escrever-Ok "Ollama: $modelo" }
        elseif ($SoConferir) { Escrever-Falha "Ollama sem o modelo $modelo" }
        else {
            Write-Host "  Baixando $modelo no Ollama..."
            if ($modelo -eq 'hy-mt3:7b') {
                # Não está na biblioteca do Ollama: vem do Hugging Face (GGUF da Tencent, Q4_K_M, 5,15 GB; o template de
                # conversa vem no próprio arquivo) e ganha o nome curto que a lib usa.
                $origemHy = 'hf.co/tencent/Hy-MT3-7B-GGUF:Q4_K_M'
                Rodar-Programa { docker exec ollama ollama pull $origemHy }
                if ($LASTEXITCODE -eq 0) { Rodar-Programa { docker exec ollama ollama cp $origemHy $modelo } }
                if ($LASTEXITCODE -eq 0) { $null = & docker exec ollama ollama rm $origemHy 2>$null; $global:LASTEXITCODE = 0 }
            }
            else { Rodar-Programa { docker exec ollama ollama pull $modelo } }
            if ($LASTEXITCODE -eq 0) { Escrever-Ok "Ollama: $modelo baixado" }
            else { Escrever-Falha "Não consegui baixar $modelo no Ollama." }
        }
    }
}

# ---------------------------------------------------------------------------
if (-not $SoConferir -and $problemas.Count -eq 0) {
    Escrever-Etapa '5. Compilação e conferência final'
    Rodar-Programa { dotnet build "$raiz\Transcritor.slnx" -nologo -v q }
    if ($LASTEXITCODE -ne 0) { Escrever-Falha 'A solução não compilou.' }
    else {
        Escrever-Ok 'Solução compilada'
        $env:TRANSCRITOR_Transcritor__Arquivo__ModeloTranscricao = $ModeloTranscricao
        $env:TRANSCRITOR_Transcritor__Traducao__ModeloFrases = $ModeloFrases
        $env:TRANSCRITOR_Transcritor__Traducao__ModeloFrasesTempoReal = $ModeloFrasesTempoReal
        $env:TRANSCRITOR_Transcritor__Traducao__ModeloPalavras = $ModeloPalavras
        if ($ComAnaliseDeSentido) {
            $env:TRANSCRITOR_Transcritor__Traducao__AnalisarSentido = 'true'
            $env:TRANSCRITOR_Transcritor__Traducao__ModeloAnalise = $ModeloAnalise
        }
        if ($ComCorrecao) {
            $env:TRANSCRITOR_Transcritor__Traducao__CorrigirTranscricao = 'true'
            $env:TRANSCRITOR_Transcritor__Traducao__ConfirmarHomofonoComModelo = 'true'
            $env:TRANSCRITOR_Transcritor__Traducao__ModeloCorrecao = $ModeloCorrecao
        } else {
            $env:TRANSCRITOR_Transcritor__Traducao__CorrigirTranscricao = 'false'
            $env:TRANSCRITOR_Transcritor__Traducao__ConfirmarHomofonoComModelo = 'false'
        }
        if ($SemSeparadorVoz) {
            $env:TRANSCRITOR_Transcritor__Arquivo__SepararVoz = 'Nunca'
            Escrever-Aviso 'Sem o separador de voz (-SemSeparadorVoz): ponha "SepararVoz": "Nunca" em Transcritor:Arquivo no appsettings.json, senão filmes 5.1 falham.'
        }
        Rodar-Programa { dotnet run --project "$raiz\src\Transcritor.Cli" --no-build -- servicos }
        if ($LASTEXITCODE -ne 0) { Escrever-Falha 'transcritor servicos apontou problemas (acima).' }
    }
}

# ---------------------------------------------------------------------------
# Dicionário local: usado pela correção e pelos homófonos; -SemDicionario pula.
Escrever-Etapa '6. Dicionário inglês-português'
$pastaDados = Join-Path $raiz 'dados/dicionario'
$banco = Join-Path $pastaDados 'dicionario.db'
$arquivosDicionario = @(
    @{ Nome = 'kaikki-en.jsonl.gz'; Url = 'https://kaikki.org/dictionary/English/kaikki.org-dictionary-English.jsonl.gz' },
    @{ Nome = 'kaikki-pt.jsonl.gz'; Url = 'https://kaikki.org/dictionary/Portuguese/kaikki.org-dictionary-Portuguese.jsonl.gz' },
    # Listas de frequência (OpenSubtitles 2018, CC BY-SA 4.0): escolhem as palavras raras que ganham dica na tradução.
    @{ Nome = 'en_50k.txt'; Url = 'https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018/en/en_50k.txt' },
    @{ Nome = 'pt_br_50k.txt'; Url = 'https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018/pt_br/pt_br_50k.txt' }
)
$faltamListas = @('en_50k.txt', 'pt_br_50k.txt' | Where-Object { -not (Test-Path (Join-Path $pastaDados $_)) })

# Banco gerado por versão anterior da lib (ex.: sem frequência) é recusado e a lib segue sem dicionário, em silêncio.
$bancoValido = $false
$temHomofonos = $false
if (Test-Path $banco) {
    # Via cmd: no Windows PowerShell, a saída de erro de um programa vira erro do script.
    & cmd.exe /c "dotnet run --project `"$raiz\src\Transcritor.Cli`" -- dicionario procurar house --de en --para pt >nul 2>&1"
    $bancoValido = $LASTEXITCODE -eq 0
    # Gerado antes de 2026-11-23: funciona, mas sem a lista de homófonos (a correção de homófonos fica parada).
    & cmd.exe /c "dotnet run --project `"$raiz\src\Transcritor.Cli`" --no-build -- dicionario homofonos cela --idioma pt >nul 2>&1"
    $temHomofonos = $LASTEXITCODE -eq 0
}

if ($bancoValido -and $faltamListas.Count -eq 0 -and $temHomofonos) {
    Escrever-Ok "Dicionário: $banco ($([math]::Round((Get-Item $banco).Length / 1MB)) MB), com listas de frequência e homófonos"
}
elseif ($SemDicionario) {
    if ($bancoValido -and $faltamListas.Count -eq 0) { Escrever-Aviso "Dicionário sem a lista de homófonos (gerado antes de 2026-11-23). Para completar, rode o script sem -SemDicionario" }
    elseif ($bancoValido) { Escrever-Aviso "Dicionário sem listas de frequência ($($faltamListas -join ', ')). Para completar, rode o script sem -SemDicionario" }
    elseif (Test-Path $banco) { Escrever-Aviso "Dicionário de versão anterior em $banco (a lib não usa). Para gerar de novo, rode o script sem -SemDicionario" }
    else { Write-Host '  Não gerado (-SemDicionario): sem ele, os homófonos não rodam e a correção fica sem as palavras parecidas.' }
}
elseif ($SoConferir) {
    if (-not $bancoValido) { Escrever-Falha "Dicionário ausente ou de versão anterior em $banco" }
    elseif (-not $temHomofonos) { Escrever-Falha "Dicionário sem a lista de homófonos em $banco" }
    if ($faltamListas.Count -gt 0) { Escrever-Falha "Listas de frequência ausentes em ${pastaDados}: $($faltamListas -join ', ')" }
}
else {
    New-Item -ItemType Directory -Force $pastaDados | Out-Null
    foreach ($d in $arquivosDicionario) {
        $destino = Join-Path $pastaDados $d.Nome
        if (Test-Path $destino) { Escrever-Ok "Já baixado: $($d.Nome)"; continue }
        Write-Host "  Baixando $($d.Url)..."
        Rodar-Programa { curl.exe -sSfL -o "$destino.tmp" $d.Url }
        if ($LASTEXITCODE -eq 0) { Move-Item -Force "$destino.tmp" $destino; Escrever-Ok "Baixado: $($d.Nome)" }
        else { Escrever-Falha "Não consegui baixar $($d.Url)" }
    }
    if (@($arquivosDicionario | Where-Object { -not (Test-Path (Join-Path $pastaDados $_.Nome)) }).Count -eq 0) {
        Rodar-Programa { dotnet run --project "$raiz\src\Transcritor.Cli" -- dicionario importar }
        if ($LASTEXITCODE -eq 0) { Escrever-Ok "Dicionário gerado: $banco" }
        else { Escrever-Falha 'transcritor dicionario importar falhou (acima).' }
    }
}

# ---------------------------------------------------------------------------
# Modelos BERT dos homófonos e da conferência da correção: convertidos para ONNX num contêiner, sem Python aqui.
Escrever-Etapa '7. BERT dos homófonos e da correção'
$pastaBert = Join-Path $raiz 'dados/modelos/bert'
$faltamBert = @('en', 'pt' | Where-Object {
        -not (Test-Path (Join-Path $pastaBert "$_\model.onnx")) -or -not (Test-Path (Join-Path $pastaBert "$_\vocab.txt")) })
if ($faltamBert.Count -eq 0) {
    Escrever-Ok "Modelos BERT em $pastaBert (en, pt)"
}
elseif ($SemHomofonos) {
    Write-Host '  Não gerados (-SemHomofonos): sem eles, nem os homófonos nem a correção pelo modelo rodam.'
}
elseif ($SoConferir) {
    Escrever-Falha "Modelos BERT ausentes em ${pastaBert}: $($faltamBert -join ', ')"
}
else {
    New-Item -ItemType Directory -Force $pastaBert | Out-Null
    Write-Host '  Convertendo os BERT para ONNX num contêiner python:3.12-slim (1ª vez: baixa ~1,3 GB, leva alguns minutos)...'
    # O volume transcritor-hf-bert guarda os modelos baixados: rodar de novo não baixa outra vez.
    $comando = 'pip install --no-cache-dir -q --root-user-action=ignore torch --index-url https://download.pytorch.org/whl/cpu' +
        ' && pip install --no-cache-dir -q --root-user-action=ignore transformers onnx onnxscript onnxruntime' +
        ' && python /scripts/exportar-bert.py /saida'
    Rodar-Programa {
        docker run --rm -e PIP_DISABLE_PIP_VERSION_CHECK=1 -v "${pastaBert}:/saida" -v "$raiz\scripts:/scripts:ro" -v 'transcritor-hf-bert:/root/.cache/huggingface' `
            python:3.12-slim sh -c $comando
    }
    if ($LASTEXITCODE -eq 0) { Escrever-Ok "Modelos BERT gerados em $pastaBert" }
    else { Escrever-Falha 'A conversão dos BERT falhou (veja o log acima).' }
}

# ---------------------------------------------------------------------------
# A lib liga cada serviço quando for usá-lo; parados, não ocupam memória.
if ($dockerOk) {
    $paraParar = if ($SoConferir) { $ligados } else { $gerenciados }
    foreach ($c in $paraParar) { $null = & docker stop $c 2>$null }
    if ($paraParar) { Escrever-Ok "Parados até a lib precisar: $($paraParar -join ', ')" }
}

Write-Host ''
if ($problemas.Count -eq 0) {
    Write-Host 'Ambiente pronto.' -ForegroundColor Green
    if ($ModeloTranscricao -ne 'Systran/faster-whisper-large-v3' -or $ModeloFrases -ne 'hy-mt3:7b' -or $ModeloFrasesTempoReal -ne 'translategemma:4b' -or $ModeloPalavras -ne 'gemma3:4b') {
        Write-Host 'Lembre de pôr os mesmos modelos em src/Transcritor.Cli/appsettings.json (ou na configuração do seu app).' -ForegroundColor Yellow
    }
    Write-Host 'Teste:  dotnet run --project src/Transcritor.Cli -- arquivo C:\caminho\video.mp4 --saida Ambos'
    exit 0
}

Write-Host "Faltam $($problemas.Count) item(ns):" -ForegroundColor Red
$problemas | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
exit 1
