import { Plugin } from "@opencode/plugin"
import { appendFile, mkdir } from "node:fs/promises"
import { dirname } from "node:path"
import { falarEdge } from "./edge.js"
import { ConversaRpc } from "./rpc.js"

/**
 * Parte do servidor do plugin "Conversar por voz".
 *
 * A janela do OpenCode Desktop grava o microfone e toca a voz; o serviço de voz (contêiner opencode-voz, só CPU)
 * transcreve e sintetiza. Este pedaço só repassa o áudio, porque o servidor do OpenCode não tem as travas de
 * CORS/CSP da janela.
 */
/** Registro do detector de fala e das transcrições, para ajustar os limiares. */
const REGISTRO = process.env.OPENCODE_VOZ_REGISTRO ?? "F:\\Projeto\\transcritor-lib\\dados\\opencode-voz\\registro.log"

const ENDERECO = (process.env.OPENCODE_VOZ_URL ?? "http://127.0.0.1:8010").replace(/\/$/, "")

function paraBase64(bytes: ArrayBuffer): string {
  return Buffer.from(bytes).toString("base64")
}

export default Plugin.define({
  id: "conversa-voz",
  async setup(ctx) {
    await ctx.rpc.register(ConversaRpc, {
      registro: async (entrada) => {
        const { linha } = entrada as { linha: string }
        try {
          await mkdir(dirname(REGISTRO), { recursive: true })
          await appendFile(REGISTRO, `${new Date().toISOString()} ${linha}\n`, "utf8")
          return true
        } catch {
          return false
        }
      },
      saude: async () => {
        try {
          const r = await fetch(`${ENDERECO}/saude`, { signal: AbortSignal.timeout(3000) })
          return { ok: r.ok, detalhe: r.ok ? await r.text() : `HTTP ${r.status}` }
        } catch (causa) {
          return { ok: false, detalhe: causa instanceof Error ? causa.message : String(causa) }
        }
      },
      ouvir: async (entrada) => {
        const { audio, dica } = entrada as { audio: string; dica?: string }
        const url = `${ENDERECO}/ouvir${dica ? `?dica=${encodeURIComponent(dica)}` : ""}`
        const r = await fetch(url, {
          method: "POST",
          headers: { "Content-Type": "audio/wav" },
          body: Buffer.from(audio, "base64"),
          signal: AbortSignal.timeout(60000),
        })
        if (!r.ok) throw new Error(`serviço de voz: HTTP ${r.status} ${await r.text()}`)
        return (await r.json()) as { texto: string; segundos: number }
      },
      falar: async (entrada) => {
        const { texto, voz, velocidade } = entrada as { texto: string; voz: string; velocidade: number }
        if (voz.startsWith("edge:")) {
          try {
            return await falarEdge(texto, voz.slice(5), velocidade)
          } catch (erro) {
            // Sem internet ou Edge fora do ar: segue com a voz pt-BR local, em vez de calar.
            await mkdir(dirname(REGISTRO), { recursive: true }).catch(() => {})
            await appendFile(REGISTRO, `${new Date().toISOString()} Edge falhou (${String(erro).slice(0, 200)}); usando Piper Cadu\n`, "utf8").catch(() => {})
            return falarLocal(texto, "piper:cadu", velocidade)
          }
        }
        return falarLocal(texto, voz, velocidade)
      },
    })
  },
})

async function falarLocal(texto: string, voz: string, velocidade: number): Promise<string> {
  const r = await fetch(`${ENDERECO}/falar`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ texto, voz, velocidade }),
    signal: AbortSignal.timeout(60000),
  })
  if (!r.ok) throw new Error(`serviço de voz: HTTP ${r.status} ${await r.text()}`)
  return paraBase64(await r.arrayBuffer())
}
