"use strict"
/**
 * Janela do OpenCode Desktop: "Conversar por voz" (mãos-livres).
 *
 * Liga o microfone, percebe sozinho quando você começa e para de falar (detector de voz por energia, com piso de
 * ruído que se ajusta), transcreve no serviço de voz local (Whisper na CPU), envia a fala como mensagem para a
 * sessão aberta, lê a resposta em voz alta frase a frase enquanto o modelo ainda escreve (Kokoro na CPU) e volta a
 * ouvir. Falar por cima da leitura interrompe a voz.
 *
 * Escrito à mão em CommonJS, sem JSX nem build: o app fornece "@opencode/plugin/gui" e "solid-js".
 */
Object.defineProperty(exports, "__esModule", { value: true })

const W = require("@opencode/plugin/gui")
const { createSignal } = require("solid-js")

const ConversaRpc = {
  id: "conversa-voz.voz",
  methods: {
    saude: {
      input: { type: "object", additionalProperties: false },
      output: {
        type: "object",
        properties: { ok: { type: "boolean" }, detalhe: { type: "string" } },
        required: ["ok", "detalhe"],
        additionalProperties: false,
      },
    },
    ouvir: {
      input: {
        type: "object",
        properties: { audio: { type: "string" }, dica: { type: "string" } },
        required: ["audio"],
        additionalProperties: false,
      },
      output: {
        type: "object",
        properties: { texto: { type: "string" }, segundos: { type: "number" } },
        required: ["texto", "segundos"],
        additionalProperties: false,
      },
    },
    falar: {
      input: {
        type: "object",
        properties: { texto: { type: "string" }, voz: { type: "string" }, velocidade: { type: "number" } },
        required: ["texto", "voz", "velocidade"],
        additionalProperties: false,
      },
      output: { type: "string" },
    },
    registro: {
      input: {
        type: "object",
        properties: { linha: { type: "string" } },
        required: ["linha"],
        additionalProperties: false,
      },
      output: { type: "boolean" },
    },
  },
  events: {},
}

const INSTRUCAO_CHAVE = "conversa-voz"
const INSTRUCAO =
  "Modo de voz ligado: o usuário está falando com você pelo microfone e ouve a sua resposta lida em voz alta. " +
  "Responda em português do Brasil, curto e direto, em frases faladas: sem markdown, tabelas, listas longas ou emojis. " +
  "Não leia código, caminhos longos nem comandos em voz alta: diga o que fez e onde. " +
  "Depois de trabalhar (editar, rodar comandos), resuma o resultado em uma ou duas frases."

// Vozes: Kokoro e Piper rodam no contêiner opencode-voz (CPU); Edge pela internet (o texto vai para a Microsoft).
const VOZES = [
  { id: "edge:pt-BR-FranciscaNeural", nome: "Edge Francisca (internet)" },
  { id: "edge:pt-BR-AntonioNeural", nome: "Edge Antonio (internet)" },
  { id: "edge:pt-BR-ThalitaMultilingualNeural", nome: "Edge Thalita (internet)" },
  { id: "piper:cadu", nome: "Piper Cadu" },
  { id: "piper:faber", nome: "Piper Faber" },
  { id: "piper:jeff", nome: "Piper Jeff" },
  { id: "pf_dora", nome: "Kokoro feminina" },
  { id: "pm_alex", nome: "Kokoro masculina" },
]

// ---------- preferências (localStorage da janela) ----------
// versao 2 (2026-12-11): o usuário escolheu as vozes do Edge; a Francisca vira o padrão, também para quem já tinha prefs.
const PADRAO = { versao: 2, voz: "edge:pt-BR-FranciscaNeural", velocidade: 1.1, silencioMs: 1100, interromper: true, sensibilidade: 15 }
function lerPrefs() {
  try {
    const salvas = JSON.parse(localStorage.getItem("conversa-voz.prefs") || "{}")
    if ((salvas.versao || 1) < PADRAO.versao) {
      salvas.versao = PADRAO.versao
      salvas.voz = PADRAO.voz
    }
    return { ...PADRAO, ...salvas }
  } catch {
    return { ...PADRAO }
  }
}
function gravarPrefs(p) {
  try {
    localStorage.setItem("conversa-voz.prefs", JSON.stringify(p))
  } catch {}
}

// ---------- áudio ----------
const TAXA = 16000
const QUADRO = 1024 // 64 ms

function paraWavBase64(amostras) {
  const n = amostras.length
  const buf = new ArrayBuffer(44 + n * 2)
  const v = new DataView(buf)
  const txt = (o, s) => {
    for (let i = 0; i < s.length; i++) v.setUint8(o + i, s.charCodeAt(i))
  }
  txt(0, "RIFF")
  v.setUint32(4, 36 + n * 2, true)
  txt(8, "WAVE")
  txt(12, "fmt ")
  v.setUint32(16, 16, true)
  v.setUint16(20, 1, true)
  v.setUint16(22, 1, true)
  v.setUint32(24, TAXA, true)
  v.setUint32(28, TAXA * 2, true)
  v.setUint16(32, 2, true)
  v.setUint16(34, 16, true)
  txt(36, "data")
  v.setUint32(40, n * 2, true)
  for (let i = 0; i < n; i++) {
    const s = Math.max(-1, Math.min(1, amostras[i]))
    v.setInt16(44 + i * 2, s < 0 ? s * 0x8000 : s * 0x7fff, true)
  }
  const bytes = new Uint8Array(buf)
  let bin = ""
  for (let i = 0; i < bytes.length; i += 0x8000) bin += String.fromCharCode(...bytes.subarray(i, i + 0x8000))
  return btoa(bin)
}

function base64ParaBuffer(b64) {
  const bin = atob(b64)
  const out = new Uint8Array(bin.length)
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i)
  return out.buffer
}

function reamostrar(x, de, para) {
  if (de === para) return x
  const razao = de / para
  const n = Math.max(1, Math.floor(x.length / razao))
  const y = new Float32Array(n)
  for (let i = 0; i < n; i++) {
    const a = Math.floor(i * razao)
    const b = Math.min(x.length, Math.floor((i + 1) * razao))
    let s = 0
    for (let j = a; j < b; j++) s += x[j]
    y[i] = b > a ? s / (b - a) : 0
  }
  return y
}

// ---------- texto falado ----------
function limparParaFala(t) {
  return t
    .replace(/```[\s\S]*?```/g, " (trecho de código) ")
    .replace(/```/g, " ")
    .replace(/`([^`]*)`/g, "$1")
    .replace(/!\[[^\]]*\]\([^)]*\)/g, " ")
    .replace(/\[([^\]]+)\]\([^)]*\)/g, "$1")
    .replace(/https?:\/\/\S+/g, " link ")
    .replace(/^\s{0,3}#{1,6}\s+/gm, "")
    .replace(/^\s*[-*+]\s+/gm, "")
    .replace(/^\s*\d+\.\s+/gm, "")
    .replace(/^\s*>\s?/gm, "")
    .replace(/\*\*|__|~~/g, "")
    .replace(/(^|\s)[*_]([^*_\n]+)[*_](?=\s|$|[.,;:!?])/g, "$1$2")
    .replace(/^\s*\|?[\s:|-]+\|[\s:|-]*$/gm, " ")
    .replace(/\|/g, ", ")
    .replace(/[\u{1F300}-\u{1FAFF}\u{2600}-\u{27BF}\u{FE0F}]/gu, "")
    .replace(/\s+/g, " ")
    .trim()
}

function normalizar(t) {
  return t
    .toLowerCase()
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .replace(/[^a-z0-9 ]/g, " ")
    .split(/\s+/)
    .filter(Boolean)
}

/** A fala transcrita é quase toda eco do que a voz acabou de ler? */
function pareceEco(ouvido, lido) {
  const a = normalizar(ouvido)
  if (a.length === 0) return true
  const b = new Set(normalizar(lido))
  const comuns = a.filter((p) => b.has(p)).length
  return comuns / a.length >= 0.7
}

const CMD_DESLIGAR = /^(desliga(r)?|encerra(r)?|para(r)?|termina(r)?) (a )?(conversa|voz|o modo de voz|microfone)[.!]*$/i
const CMD_CALAR = /^(pode parar|para de falar|silêncio|chega|cala a boca|pare)[.!]*$/i

// ---------- janela ----------
const setup = (ctx) => {
  const rpc = () => ctx.client.rpc(ConversaRpc)
  const [estado, setEstado] = createSignal("desligado") // desligado | ouvindo | gravando | transcrevendo | pensando | falando
  const [prefs, setPrefsSinal] = createSignal(lerPrefs())
  const mudarPrefs = (p) => {
    const nova = { ...prefs(), ...p }
    gravarPrefs(nova)
    setPrefsSinal(nova)
  }

  const avisar = (titulo, descricao, variante = "default") =>
    ctx.toast.show({ variant: variante, title: titulo, description: descricao })

  // ----- microfone e detector de voz -----
  let mic // { stream, ctx, src, proc }
  let piso = -60
  let acimaSeguidos = 0
  let silencioQuadros = 0
  let gravando = null // Float32Array[]
  let vozQuadros = 0
  const preRolagem = []
  let pensando = false
  let transcrevendo = 0

  let calibrando = [] // níveis do primeiro meio segundo: o piso de ruído real da sala
  let pico = -100
  let semVozQuadros = 0
  let niveisGravacao = []
  let confirmada = false
  let conferindo = false
  let idGravacao = 0

  /**
   * Barulho que não é fala (música, teclado, a própria voz lida pelas caixas) também passa do limiar de energia.
   * Depois de 1,3 s gravando, o Whisper ouve o começo: se for fala, confirma (e cala a voz, se estava lendo); se não
   * for, descarta a gravação e sobe o piso de ruído até o nível desse barulho.
   */
  async function conferirFala() {
    conferindo = true
    const id = idGravacao
    const partes = gravando.slice()
    let total = 0
    for (const p of partes) total += p.length
    const audio = new Float32Array(total)
    let o = 0
    for (const p of partes) {
      audio.set(p, o)
      o += p.length
    }
    let texto = ""
    try {
      texto = ((await rpc().ouvir({ audio: paraWavBase64(audio) })).texto || "").trim()
    } catch {
      return
    }
    if (id !== idGravacao || !gravando) return
    const eco = texto && falador.ativo() && pareceEco(texto, falador.lidoRecente())
    if (texto && !eco) {
      confirmada = true
      registrar(`fala confirmada: ${JSON.stringify(texto)}`)
      if (falador.ativo()) falador.parar()
      return
    }
    const ordenados = [...niveisGravacao].sort((a, b) => a - b)
    const mediana = ordenados[Math.floor(ordenados.length / 2)] ?? piso
    piso = Math.max(piso, mediana - 3)
    registrar(`não é fala (${eco ? "eco: " + JSON.stringify(texto) : "silêncio para o Whisper"}); piso sobe para ${piso.toFixed(1)}`)
    gravando = null
    idGravacao++
    setEstado(falador.ativo() ? "falando" : pensando ? "pensando" : "ouvindo")
  }

  // Registro (dados\\opencode-voz\\registro.log, pelo servidor): níveis a cada ~2 s e eventos.
  let medidas = []
  const registrar = (linha) => void rpc().registro({ linha }).catch(() => {})
  function medirFora(nivel) {
    if (!gravando) medir(nivel)
  }
  function medir(nivel) {
    medidas.push(nivel)
    if (medidas.length >= 32) {
      const m = medidas
      medidas = []
      registrar(`níveis min ${Math.min(...m).toFixed(1)} máx ${Math.max(...m).toFixed(1)} piso ${piso.toFixed(1)} início ${limiteInicio().toFixed(1)} fim ${limiteFim().toFixed(1)} estado ${estado()}`)
    }
  }

  const limiteInicio = () => Math.max(piso + prefs().sensibilidade, -48)
  // Fim da fala: perto do piso, ou bem abaixo do pico desta fala (sala com ruído alto e constante).
  const limiteFim = () => Math.max(piso + 7, pico - 28, -56)

  function processarQuadro(q) {
    let soma = 0
    for (let i = 0; i < q.length; i++) soma += q[i] * q[i]
    const nivel = 20 * Math.log10(Math.sqrt(soma / q.length) + 1e-9)

    medirFora(nivel)
    if (calibrando) {
      calibrando.push(nivel)
      if (calibrando.length >= 10) {
        const ordenados = [...calibrando].sort((a, b) => a - b)
        piso = ordenados[Math.floor(ordenados.length / 2)]
        calibrando = null
      }
      return
    }

    if (!gravando) {
      // piso de ruído: desce rápido, sobe devagar (só fora da fala)
      piso = nivel < piso ? 0.7 * piso + 0.3 * nivel : 0.995 * piso + 0.005 * nivel
      preRolagem.push(q)
      if (preRolagem.length > 6) preRolagem.shift()

      const falandoAgora = falador.ativo()
      const exigido = falandoAgora ? Math.max(piso + 20, -40) : limiteInicio()
      const quadrosPrecisos = falandoAgora ? 8 : 3
      if (nivel > exigido) acimaSeguidos++
      else acimaSeguidos = 0

      if (acimaSeguidos >= quadrosPrecisos) {
        if (falandoAgora && !prefs().interromper) {
          acimaSeguidos = 0
          return
        }
        // A voz só para depois que o Whisper confirmar que é fala (ver conferirFala).
        gravando = [...preRolagem]
        niveisGravacao = []
        confirmada = false
        conferindo = false
        idGravacao++
        preRolagem.length = 0
        vozQuadros = acimaSeguidos
        pico = nivel
        semVozQuadros = 0
        silencioQuadros = 0
        registrar(`início da fala: nível ${nivel.toFixed(1)}, piso ${piso.toFixed(1)}`)
        acimaSeguidos = 0
        setEstado("gravando")
      }
      return
    }

    gravando.push(q)
    niveisGravacao.push(nivel)
    if (nivel > pico) pico = nivel
    if (nivel > limiteInicio()) {
      vozQuadros++
      semVozQuadros = 0
    } else semVozQuadros++
    if (nivel < limiteFim()) silencioQuadros++
    else silencioQuadros = 0
    medir(nivel)

    const duracaoMs = (gravando.length * QUADRO * 1000) / TAXA
    const msQuadro = (QUADRO * 1000) / TAXA
    if (!confirmada && !conferindo && duracaoMs >= 1300) void conferirFala()
    // Acaba no silêncio, ou quando nada passa do limiar de fala por um tempo (ruído de fundo que não baixa).
    if (
      silencioQuadros * msQuadro >= prefs().silencioMs ||
      semVozQuadros * msQuadro >= prefs().silencioMs + 700 ||
      duracaoMs > 45000
    ) {
      registrar(`fim da fala: ${Math.round(duracaoMs)} ms, voz ${vozQuadros} quadros, piso ${piso.toFixed(1)}, pico ${pico.toFixed(1)}`)
      const partes = gravando
      const voz = vozQuadros
      gravando = null
      vozQuadros = 0
      silencioQuadros = 0
      setEstado(pensando ? "pensando" : "ouvindo")
      if (voz >= 5) void finalizarFala(partes)
    }
  }

  async function ligarMicrofone() {
    const stream = await navigator.mediaDevices.getUserMedia({
      audio: { channelCount: 1, echoCancellation: true, noiseSuppression: true, autoGainControl: false },
    })
    const ac = new AudioContext({ sampleRate: TAXA })
    if (ac.state === "suspended") await ac.resume()
    const src = ac.createMediaStreamSource(stream)
    const proc = ac.createScriptProcessor(QUADRO, 1, 1)
    proc.onaudioprocess = (e) => {
      const x = reamostrar(e.inputBuffer.getChannelData(0), ac.sampleRate, TAXA)
      processarQuadro(new Float32Array(x))
    }
    src.connect(proc)
    proc.connect(ac.destination)
    mic = { stream, ac, src, proc }
  }

  function desligarMicrofone() {
    if (!mic) return
    try {
      mic.proc.onaudioprocess = null
      mic.src.disconnect()
      mic.proc.disconnect()
      mic.stream.getTracks().forEach((t) => t.stop())
      void mic.ac.close()
    } catch {}
    mic = undefined
    gravando = null
  }

  // ----- voz (fila de frases, sintetiza a próxima enquanto toca a atual) -----
  const falador = (() => {
    let fila = []
    let tocando = false
    let fonte
    let saida
    let geracao = 0
    let lidoRecente = ""
    let fimDaVez = null

    async function sintetizar(texto) {
      const b64 = await rpc().falar({ texto, voz: prefs().voz, velocidade: prefs().velocidade })
      if (!saida) saida = new AudioContext()
      return saida.decodeAudioData(base64ParaBuffer(b64))
    }

    async function laco() {
      if (tocando) return
      tocando = true
      const minha = geracao
      let proxima = fila.length ? sintetizar(fila.shift()) : null
      try {
        while (proxima && minha === geracao) {
          const buffer = await proxima.catch((e) => {
            avisar("Voz", e instanceof Error ? e.message : String(e), "error")
            return null
          })
          proxima = fila.length ? sintetizar(fila.shift()) : null
          if (!buffer || minha !== geracao) continue
          if (estado() !== "gravando") setEstado("falando")
          await new Promise((fim) => {
            fonte = saida.createBufferSource()
            fonte.buffer = buffer
            fonte.connect(saida.destination)
            fonte.onended = fim
            fonte.start()
          })
          fonte = undefined
          if (!proxima && fila.length) proxima = sintetizar(fila.shift())
        }
      } finally {
        tocando = false
        if (minha === geracao && fila.length) void laco()
        else if (!fila.length) aoTerminar()
      }
    }

    function aoTerminar() {
      if (estado() === "falando") setEstado(pensando ? "pensando" : "ouvindo")
      const f = fimDaVez
      fimDaVez = null
      f?.()
    }

    return {
      ativo: () => tocando || fila.length > 0,
      dizer(texto) {
        const t = limparParaFala(texto)
        if (!t) return
        lidoRecente = (lidoRecente + " " + t).slice(-600)
        registrar("vou falar (" + lerPrefs().voz + "): " + JSON.stringify(t.slice(0, 120)))
        fila.push(t)
        void laco()
      },
      parar() {
        if (tocando || fila.length) registrar("voz interrompida")
        geracao++
        fila = []
        try {
          fonte?.stop()
        } catch {}
        fonte = undefined
        tocando = false
        aoTerminar()
      },
      lidoRecente: () => lidoRecente,
      quandoTerminar(f) {
        if (!tocando && fila.length === 0) f()
        else fimDaVez = f
      },
    }
  })()

  // ----- resposta da sessão, em fluxo -----
  let assinatura // AbortController

  function acompanhar(sessao) {
    assinatura?.abort()
    const ctrl = new AbortController()
    assinatura = ctrl
    const textos = new Map() // chave -> { bruto, pos }

    const soltar = (chave, final) => {
      const t = textos.get(chave)
      if (!t) return
      let resto = t.bruto.slice(t.pos)
      const cercas = [...resto.matchAll(/```/g)].map((m) => m.index)
      let limite = resto.length
      if (cercas.length % 2 === 1 && !final) limite = cercas[cercas.length - 1]
      let parte = resto.slice(0, limite)
      if (!final) {
        let corte = -1
        const re = /[.!?…:;](?=\s)|\n/g
        let m
        while ((m = re.exec(parte))) corte = m.index + m[0].length
        if (corte < 25) return
        parte = parte.slice(0, corte)
        const c2 = [...parte.matchAll(/```/g)]
        if (c2.length % 2 === 1) parte = parte.slice(0, c2[c2.length - 1].index)
        if (!parte.trim()) return
      }
      t.pos += parte.length
      falador.dizer(parte)
    }

    const terminou = () => {
      for (const chave of textos.keys()) soltar(chave, true)
      pensando = false
      ctrl.abort()
      falador.quandoTerminar(() => {
        if (estado() === "pensando" || estado() === "falando") setEstado("ouvindo")
      })
      if (!falador.ativo() && estado() === "pensando") setEstado("ouvindo")
    }

    const tipos = [
      "session.text.delta",
      "session.text.ended",
      "session.idle",
      "session.execution.succeeded",
      "session.execution.failed",
      "session.execution.interrupted",
      "permission.asked",
      "form.created",
    ]

    void (async () => {
      try {
        for await (const ev of sessao.server.client.event.subscribe({ types: tipos, signal: ctrl.signal })) {
          if (ctrl.signal.aborted) break
          const d = ev.data || {}
          if (d.sessionID && d.sessionID !== sessao.id) continue
          switch (ev.type) {
            case "session.text.delta": {
              const chave = `${d.assistantMessageID}:${d.ordinal}`
              const t = textos.get(chave) || { bruto: "", pos: 0 }
              t.bruto += d.delta
              textos.set(chave, t)
              soltar(chave, false)
              break
            }
            case "session.text.ended": {
              const chave = `${d.assistantMessageID}:${d.ordinal}`
              const t = textos.get(chave) || { bruto: "", pos: 0 }
              if (typeof d.text === "string" && d.text.length >= t.bruto.length) t.bruto = d.text
              textos.set(chave, t)
              soltar(chave, true)
              break
            }
            case "permission.asked":
              falador.dizer("O OpenCode está pedindo a sua permissão na tela.")
              break
            case "form.created":
              falador.dizer("O OpenCode fez uma pergunta na tela.")
              break
            case "session.execution.failed":
              falador.dizer("Deu erro na resposta.")
              terminou()
              break
            case "session.idle":
            case "session.execution.succeeded":
            case "session.execution.interrupted":
              terminou()
              break
          }
        }
      } catch (e) {
        if (!ctrl.signal.aborted) {
          avisar("Conversa por voz", "Perdi o fio da resposta: " + (e instanceof Error ? e.message : String(e)), "error")
          pensando = false
          if (estado() === "pensando") setEstado("ouvindo")
        }
      }
    })()
  }

  // ----- fala do usuário -> mensagem -----
  const sessoesComInstrucao = new Map() // sessionID -> client

  async function garantirInstrucao(sessao) {
    if (sessoesComInstrucao.has(sessao.id)) return
    try {
      await sessao.server.client.session.instructions.entry.put({
        sessionID: sessao.id,
        key: INSTRUCAO_CHAVE,
        value: INSTRUCAO,
      })
      sessoesComInstrucao.set(sessao.id, sessao.server.client)
    } catch {
      // API experimental: sem ela, a conversa funciona; só as respostas podem vir mais longas.
    }
  }

  async function finalizarFala(partes) {
    let total = 0
    for (const p of partes) total += p.length
    const audio = new Float32Array(total)
    let o = 0
    for (const p of partes) {
      audio.set(p, o)
      o += p.length
    }

    transcrevendo++
    if (estado() !== "gravando") setEstado("transcrevendo")
    let texto = ""
    try {
      const r = await rpc().ouvir({ audio: paraWavBase64(audio) })
      texto = (r.texto || "").trim()
      registrar(`transcrito em ${r.segundos} s: ${JSON.stringify(texto)}`)
    } catch (e) {
      avisar("Conversa por voz", "Não consegui transcrever: " + (e instanceof Error ? e.message : String(e)), "error")
    } finally {
      transcrevendo--
    }
    if (estado() === "desligado") return
    const voltar = () => {
      if (estado() === "transcrevendo") setEstado(pensando ? "pensando" : "ouvindo")
    }
    if (!texto) return voltar()
    if (CMD_DESLIGAR.test(texto)) return desligar()
    if (CMD_CALAR.test(texto)) {
      falador.parar()
      return voltar()
    }
    if (pareceEco(texto, falador.lidoRecente()) && normalizar(texto).length < 25) return voltar()

    const sessao = ctx.sessions.current()
    if (!sessao) {
      avisar("Conversa por voz", "Abra uma sessão para conversar. Ouvi: " + texto, "error")
      return voltar()
    }
    await garantirInstrucao(sessao)
    pensando = true
    setEstado("pensando")
    acompanhar(sessao)
    try {
      await sessao.server.client.session.prompt({ sessionID: sessao.id, text: texto })
    } catch (e) {
      pensando = false
      assinatura?.abort()
      avisar("Conversa por voz", "Não consegui enviar: " + (e instanceof Error ? e.message : String(e)), "error")
      setEstado("ouvindo")
    }
  }

  // ----- ligar / desligar -----
  async function ligar() {
    if (estado() !== "desligado") return
    if (!ctx.sessions.current()) {
      avisar("Conversa por voz", "Abra uma sessão primeiro.", "error")
      return
    }
    const saude = await rpc()
      .saude({})
      .catch((e) => ({ ok: false, detalhe: e instanceof Error ? e.message : String(e) }))
    if (!saude.ok) {
      avisar(
        "Serviço de voz fora do ar",
        "Ligue o Docker e rode: docker compose -f F:\\Projeto\\transcritor-lib\\ferramentas\\opencode-voz\\docker-compose.yml up -d (" +
          saude.detalhe +
          ")",
        "error",
      )
      return
    }
    try {
      await ligarMicrofone()
    } catch (e) {
      avisar("Conversa por voz", "Microfone indisponível: " + (e instanceof Error ? e.message : String(e)), "error")
      return
    }
    piso = -60
    calibrando = []
    setEstado("ouvindo")
    void garantirInstrucao(ctx.sessions.current())
  }

  function desligar() {
    desligarMicrofone()
    falador.parar()
    assinatura?.abort()
    pensando = false
    setEstado("desligado")
    for (const [id, client] of sessoesComInstrucao) {
      void client.session.instructions.entry.remove({ sessionID: id, key: INSTRUCAO_CHAVE }).catch(() => {})
    }
    sessoesComInstrucao.clear()
  }

  const alternar = () => (estado() === "desligado" ? void ligar() : desligar())

  const ROTULOS = {
    desligado: "Conversar",
    ouvindo: "Ouvindo…",
    gravando: "Escutando você…",
    transcrevendo: "Entendendo…",
    pensando: "Pensando…",
    falando: "Falando…",
  }
  const TONS = { ouvindo: "success", gravando: "danger", falando: "success" }

  ctx.add(W.ComposerPill, () => ({
    id: "conversar",
    order: -1,
    show: () => {
      if (ctx.app.platform !== "desktop") return undefined
      const e = estado()
      if (e === "desligado")
        return {
          label: ROTULOS.desligado,
          icon: "outline-wave-audio",
          title: "Conversar por voz (mãos-livres)",
          run: alternar,
        }
      const p = prefs()
      return {
        label: ROTULOS[e],
        icon: e === "falando" ? "outline-audio" : "outline-wave-audio",
        tone: TONS[e],
        title: "Conversa por voz ligada",
        rows: [
          { id: "desligar", label: "Desligar conversa", icon: "xmark-small", tone: "danger", run: desligar },
          { id: "calar", label: "Parar de falar", icon: "outline-audio", run: () => falador.parar() },
          {
            id: "voz",
            label: `Voz: ${(VOZES.find((v) => v.id === p.voz) || { nome: p.voz }).nome} (trocar)`,
            icon: "outline-reset",
            run: () => {
              const i = VOZES.findIndex((v) => v.id === p.voz)
              const proxima = VOZES[(i + 1) % VOZES.length]
              mudarPrefs({ voz: proxima.id })
              falador.parar()
              falador.dizer("Olá, esta é a voz " + proxima.nome + ".")
            },
          },
          {
            id: "pausa",
            label: `Espera depois da fala: ${(p.silencioMs / 1000).toFixed(1)} s (trocar)`,
            icon: "outline-reset",
            run: () => mudarPrefs({ silencioMs: p.silencioMs >= 2000 ? 700 : p.silencioMs + 300 }),
          },
          {
            id: "interromper",
            label: p.interromper ? "Falar por cima interrompe: sim" : "Falar por cima interrompe: não",
            icon: "outline-reset",
            run: () => mudarPrefs({ interromper: !p.interromper }),
          },
        ],
      }
    },
  }))

  ctx.add(W.Command, () => ({
    id: "alternar",
    title: "Conversar por voz (ligar/desligar)",
    description: "Microfone sempre aberto: envia quando você para de falar e lê a resposta.",
    keywords: "voz conversa conversar microfone falar ouvir voice talk",
    group: "Conversa por voz",
    section: "prompt",
    bind: "mod+shift+space",
    slash: { name: "conversar" },
    editable: true,
    enabled: ctx.app.platform === "desktop",
    run: alternar,
  }))

  ctx.add(W.Command, () => ({
    id: "calar",
    title: "Conversa por voz: parar de falar",
    keywords: "voz parar calar silencio",
    group: "Conversa por voz",
    enabled: ctx.app.platform === "desktop",
    run: () => falador.parar(),
  }))

  return () => desligar()
}

exports.default = W.Plugin.define({ os: ["windows", "linux", "macos"], setup })
