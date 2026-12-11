/**
 * Vozes neurais do Edge ("Ler em voz alta") sem pacotes: o OpenCode não resolve dependências de um plugin local
 * (msedge-tts e o axios dele davam "Cannot find module"). Mesmo protocolo do msedge-tts 2.1 (MIT): WebSocket,
 * cabeçalho Sec-MS-GEC v2, speech.config e SSML; devolve o MP3 inteiro.
 */

const TOKEN = "6A5AA1D4EAFF4E9FB37E23D68491D6F4"
const WSS = "wss://speech.platform.bing.com/consumer/speech/synthesize/readaloud/edge/v1"
const VERSAO_GEC = "2-143.0.3650.96"
const FORMATO = "audio-24khz-96kbitrate-mono-mp3"
const CABECALHOS = {
  "User-Agent":
    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36 Edg/143.0.0.0",
  Origin: "chrome-extension://jdiccldimpdaibmpdkjnbmckianbfold",
}

export async function falarEdge(texto: string, voz: string, velocidade: number): Promise<string> {
  const url = `${WSS}?TrustedClientToken=${TOKEN}&Sec-MS-GEC=${await secMsGec()}&Sec-MS-GEC-Version=${VERSAO_GEC}&ConnectionId=${hex(16)}`
  // Bun (o OpenCode) e o Node aceitam cabeçalhos na abertura do WebSocket.
  const ws = new (WebSocket as unknown as new (u: string, o: unknown) => WebSocket)(url, { headers: CABECALHOS })
  ws.binaryType = "arraybuffer"
  const pedido = hex(16)
  const partes: Uint8Array[] = []
  const porcento = Math.round((velocidade - 1) * 100)
  const local = /^[a-z]{2}-[A-Z]{2}/.exec(voz)?.[0] ?? "pt-BR"

  await new Promise<void>((ok, erro) => {
    const prazo = setTimeout(() => erro(new Error("Edge: sem resposta em 20 s")), 20000)
    const fim = (e?: Error) => {
      clearTimeout(prazo)
      try {
        ws.close()
      } catch {}
      e ? erro(e) : ok()
    }
    ws.onerror = () => fim(new Error("Edge: falha na conexão"))
    ws.onclose = (ev) => fim(new Error(`Edge: conexão fechada (${ev.code}) antes do fim`))
    ws.onopen = () => {
      ws.send(
        `Content-Type:application/json; charset=utf-8\r\nPath:speech.config\r\n\r\n` +
          JSON.stringify({
            context: {
              synthesis: {
                audio: {
                  metadataoptions: { sentenceBoundaryEnabled: "false", wordBoundaryEnabled: "false" },
                  outputFormat: FORMATO,
                },
              },
            },
          }),
      )
      ws.send(
        `X-RequestId:${pedido}\r\nContent-Type:application/ssml+xml\r\nPath:ssml\r\n\r\n` +
          `<speak version="1.0" xmlns="http://www.w3.org/2001/10/synthesis" xmlns:mstts="https://www.w3.org/2001/mstts" xml:lang="${local}">` +
          `<voice name="${voz}"><prosody pitch="+0Hz" rate="${porcento >= 0 ? "+" : ""}${porcento}%" volume="+0%">` +
          escaparXml(texto) +
          `</prosody></voice></speak>`,
      )
    }
    ws.onmessage = (m) => {
      if (typeof m.data === "string") {
        if (m.data.includes("Path:turn.end")) fim()
        return
      }
      // Binário: 2 bytes com o tamanho do cabeçalho, o cabeçalho e depois o áudio.
      const bytes = new Uint8Array(m.data as ArrayBuffer)
      const tamanho = (bytes[0] << 8) | bytes[1]
      const cabecalho = new TextDecoder().decode(bytes.subarray(2, 2 + tamanho))
      if (cabecalho.includes("Path:audio")) partes.push(bytes.subarray(2 + tamanho))
    }
  })

  if (!partes.length) throw new Error("Edge: nenhum áudio recebido")
  return Buffer.concat(partes).toString("base64")
}

function escaparXml(t: string): string {
  return t.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;").replace(/'/g, "&apos;")
}

function hex(bytes: number): string {
  return Array.from(crypto.getRandomValues(new Uint8Array(bytes)), (b) => b.toString(16).padStart(2, "0")).join("")
}

// ---------- Sec-MS-GEC v2 (copiado do msedge-tts, que se baseou em rany2/edge-tts#492) ----------

const COPYRIGHT = "Copyright (C) Microsoft Corporation. All rights reserved."
const TROCA1 = { palavra: 0xef0569fb, soma: 0x76f50f34, produto: 0xc3efea97 }
const TROCA2 = { palavra: 0xc31713db, soma: 0x1881ce3c, produto: 0x35bd1ec9 }
const MISTURA1 = [0xcf98b111, 0x87085b9f, 0x12ceb96d, 0x257e1d83]
const MISTURA2 = [0xa27416f5, 0xd38396ff, 0x7c932b89, 0xbfa49f69]

async function secMsGec(): Promise<string> {
  const segundos = Math.floor(Date.now() / 1000) + 11644473600
  const ticks = (segundos - (segundos % 300)) * 10000000
  const mensagem = new TextEncoder().encode(COPYRIGHT + `${ticks}${TOKEN}`)
  const resumo = new Uint8Array(await crypto.subtle.digest("SHA-256", mensagem))
  return `${hexMaiusculo(cs64(mensagem, resumo))}-${hexMaiusculo(resumo)}`
}

function cs64(mensagem: Uint8Array, resumo: Uint8Array): Uint8Array {
  const r = new DataView(resumo.buffer, resumo.byteOffset, resumo.byteLength)
  const chave1 = (r.getUint32(0, true) | 1) >>> 0
  const chave2 = (r.getUint32(4, true) | 1) >>> 0
  const preenchida = new Uint8Array(Math.ceil(mensagem.length / 8) * 8)
  preenchida.set(mensagem)
  const p = new DataView(preenchida.buffer)
  let somaTroca = 0
  let ultimaTroca = 0
  let mistura = 0
  let somaMistura = 0
  for (let i = 0; i < preenchida.length; i += 8) {
    const a = p.getUint32(i, true)
    const b = p.getUint32(i + 4, true)
    const trocaA = termoTroca(a, chave1, TROCA1)
    ultimaTroca = termoTroca(b, chave2, TROCA2)
    somaTroca = (somaTroca + trocaA + ultimaTroca) >>> 0
    mistura = trocarEMultiplicar(Math.imul(mistura + a, chave1), MISTURA1)
    somaMistura = (somaMistura + mistura) >>> 0
    mistura = trocarEMultiplicar(Math.imul(mistura + b, chave2), MISTURA2)
    somaMistura = (somaMistura + mistura) >>> 0
  }
  const saida = new Uint8Array(8)
  const s = new DataView(saida.buffer)
  s.setUint32(0, ultimaTroca ^ mistura, true)
  s.setUint32(4, somaTroca ^ somaMistura, true)
  return saida
}

function termoTroca(palavra: number, chave: number, m: { palavra: number; soma: number; produto: number }): number {
  const soma = Math.imul(palavra, chave) + Math.imul(metades(palavra), m.palavra)
  const produto = Math.imul(metades(soma), m.soma) >>> 0
  return (Math.imul(metades(produto), m.produto) + produto) >>> 0
}

function trocarEMultiplicar(valor: number, multiplicadores: number[]): number {
  for (const m of multiplicadores) valor = Math.imul(metades(valor), m) >>> 0
  return valor
}

function metades(v: number): number {
  return ((v << 16) | (v >>> 16)) >>> 0
}

function hexMaiusculo(bytes: Uint8Array): string {
  return Array.from(bytes, (b) => b.toString(16).padStart(2, "0")).join("").toUpperCase()
}
