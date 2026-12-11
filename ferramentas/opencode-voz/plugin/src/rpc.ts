/**
 * Contrato entre a janela (dist/gui-experimental.cjs) e o servidor (src/index.ts). Objeto simples, como o do
 * opencode-voice-dictation: a janela repete a mesma definição sem carregar este módulo.
 */
export const ConversaRpc = {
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
} as const
