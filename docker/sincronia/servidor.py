"""Sincronia labial (LatentSync 1.5) para a Transcritor lib.

API (porta 8004):
  GET  /health       -> 200 "ok"
  POST /sincronizar  -> corpo: vídeo curto (mp4/mkv) com UMA faixa de áudio, a voz que a boca deve seguir (de
                        preferência só a voz, sem música). Parâmetros: fps (ex.: 24000/1001; padrão: o do arquivo),
                        passos (20), guia (1.5), semente (1247), borda (3 quadros de transição com a imagem original
                        em cada ponta de um trecho com rosto), deepcache (0/1), alvo_x (centro horizontal, em pixels,
                        do rosto de quem fala; sem ele, o maior rosto do quadro).
                        Resposta: vídeo MKV (FFV1, sem perdas, sem áudio) com o mesmo número de quadros; quadros sem
                        rosto saem como entraram. Cabeçalhos X-Quadros e X-Quadros-Com-Rosto.
  POST /avaliar      -> corpo: vídeo com áudio. Parâmetro min_quadros (12). Resposta JSON com a sincronia medida pelo
                        SyncNet (o mesmo do LatentSync: s3fd + syncnet_v2): por rosto acompanhado, LSE-C (confiança,
                        maior é melhor), LSE-D (distância, menor é melhor), deslocamento, primeiro quadro, largura
                        e centro do rosto (quadros e pixels do vídeo convertido a 25 fps, como no SyncNet).
  POST /descarregar  -> tira os modelos da GPU.

Os modelos são carregados no 1º pedido e ficam na GPU até /descarregar. Um pedido por vez. A boca é gerada a 256 px
(LatentSync 1.5) e colada de volta no quadro; o modelo foi treinado a 25 fps, mas o áudio é fatiado no fps do vídeo,
então os quadros não são reamostrados.
"""

import gc
import json
import os
import shutil
import subprocess
import tempfile
import threading
import time
from fractions import Fraction
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

import numpy as np
import torch  # antes do onnxruntime: carrega as bibliotecas CUDA/cuDNN que o detector de rosto usa

PORTA = int(os.environ.get("SINCRONIA_PORTA", "8004"))
REPO = os.environ.get("SINCRONIA_REPO", "ByteDance/LatentSync-1.5")
CONFIG = "configs/unet/stage2.yaml"  # 256 px = LatentSync 1.5
ARQUIVOS = ["latentsync_unet.pt", "whisper/tiny.pt"]
ARQUIVOS_AVALIACAO = ["auxiliary/syncnet_v2.model", "auxiliary/sfd_face.pth"]
QUADROS_JANELA = 16

_trava = threading.Lock()
_pipeline = None
_config = None
_avaliador = None


def _baixar(arquivos):
    from huggingface_hub import hf_hub_download

    for arquivo in arquivos:
        if not os.path.exists(os.path.join("checkpoints", arquivo)):
            hf_hub_download(REPO, arquivo, local_dir="checkpoints")


def _carregar():
    global _pipeline, _config
    if _pipeline is not None:
        return _pipeline
    from diffusers import AutoencoderKL, DDIMScheduler
    from omegaconf import OmegaConf

    from latentsync.models.unet import UNet3DConditionModel
    from latentsync.pipelines.lipsync_pipeline import LipsyncPipeline
    from latentsync.whisper.audio2feature import Audio2Feature

    _baixar(ARQUIVOS)
    _config = OmegaConf.load(CONFIG)
    dtype = torch.float16 if torch.cuda.get_device_capability()[0] > 7 else torch.float32
    audio = Audio2Feature(
        model_path="checkpoints/whisper/tiny.pt",
        device="cuda",
        num_frames=_config.data.num_frames,
        audio_feat_length=_config.data.audio_feat_length,
    )
    vae = AutoencoderKL.from_pretrained("stabilityai/sd-vae-ft-mse", torch_dtype=dtype)
    vae.config.scaling_factor = 0.18215
    vae.config.shift_factor = 0
    unet, _ = UNet3DConditionModel.from_pretrained(
        OmegaConf.to_container(_config.model), "checkpoints/latentsync_unet.pt", device="cpu"
    )
    unet = unet.to(dtype=dtype)
    _pipeline = LipsyncPipeline(
        vae=vae, audio_encoder=audio, unet=unet, scheduler=DDIMScheduler.from_pretrained("configs")
    ).to("cuda")
    _pipeline.dtype_pesos = dtype
    _pipeline.set_progress_bar_config(disable=True)
    return _pipeline


def _descarregar():
    global _pipeline, _avaliador
    _pipeline = None
    _avaliador = None
    gc.collect()
    torch.cuda.empty_cache()


def _ffprobe_fps(caminho):
    saida = subprocess.run(
        ["ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=r_frame_rate,width,height",
         "-of", "json", caminho],
        capture_output=True, check=True, text=True,
    ).stdout
    s = json.loads(saida)["streams"][0]
    return Fraction(s["r_frame_rate"]), int(s["width"]), int(s["height"])


def _ler_quadros(caminho, largura, altura):
    bruto = subprocess.run(
        ["ffmpeg", "-v", "error", "-nostdin", "-i", caminho, "-map", "0:v:0", "-f", "rawvideo", "-pix_fmt", "rgb24",
         "-"],
        capture_output=True, check=True,
    ).stdout
    return np.frombuffer(bruto, np.uint8).reshape(-1, altura, largura, 3).copy()


def _gravar_quadros(quadros, fps, caminho):
    n, altura, largura, _ = quadros.shape
    proc = subprocess.Popen(
        ["ffmpeg", "-v", "error", "-nostdin", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s",
         f"{largura}x{altura}", "-r", str(fps), "-i", "-", "-c:v", "ffv1", "-level", "3", "-pix_fmt", "yuv420p",
         caminho],
        stdin=subprocess.PIPE,
    )
    proc.stdin.write(quadros.tobytes())
    proc.stdin.close()
    if proc.wait() != 0:
        raise RuntimeError("ffmpeg falhou ao gravar o vídeo")


def _trechos_com_rosto(tem_rosto, minimo):
    trechos, inicio = [], None
    for i, ok in enumerate(list(tem_rosto) + [False]):
        if ok and inicio is None:
            inicio = i
        elif not ok and inicio is not None:
            if i - inicio >= minimo:
                trechos.append((inicio, i))
            inicio = None
    return trechos


@torch.no_grad()
def sincronizar(corpo, fps=None, passos=20, guia=1.5, semente=1247, borda=3, deepcache=False, alvo_x=None):
    import torchvision
    from torchvision import transforms

    from latentsync.utils.image_processor import ImageProcessor, load_fixed_mask

    pipe = _carregar()
    dtype = pipe.dtype_pesos
    resolucao = _config.data.resolution
    pasta = tempfile.mkdtemp()
    try:
        entrada = os.path.join(pasta, "entrada")
        with open(entrada, "wb") as f:
            f.write(corpo)
        fps_arquivo, largura, altura = _ffprobe_fps(entrada)
        fps = Fraction(fps) if fps else fps_arquivo
        wav = os.path.join(pasta, "voz.wav")
        subprocess.run(["ffmpeg", "-v", "error", "-nostdin", "-y", "-i", entrada, "-vn", "-ac", "1", "-ar", "16000",
                        wav], check=True)
        quadros = _ler_quadros(entrada, largura, altura)
        saida = quadros.copy()

        processador = ImageProcessor(resolucao, device="cuda",
                                     mask_image=load_fixed_mask(resolucao, _config.data.mask_image_path))
        pipe.image_processor = processador
        if alvo_x is not None:
            # só o rosto de quem fala (o mais perto de alvo_x); sem ele no quadro, o quadro fica como está
            achar = processador.face_detector.app.get

            def achar_alvo(quadro):
                perto = []
                for rosto in achar(quadro):
                    x1, _, x2, _ = rosto.bbox
                    distancia = abs((x1 + x2) / 2 - alvo_x)
                    if distancia <= max(0.6 * (x2 - x1), 60):
                        perto.append((distancia, rosto))
                return [min(perto, key=lambda p: p[0])[1]] if perto else []

            processador.face_detector.app.get = achar_alvo
        tempos = {"rosto": 0.0, "difusao": 0.0, "colar": 0.0}
        marca = time.time()
        rostos, caixas, matrizes, tem_rosto = [], [], [], []
        for quadro in quadros:
            try:
                rosto, caixa, matriz = processador.affine_transform(quadro)
                rostos.append(rosto)
                caixas.append(caixa)
                matrizes.append(matriz)
                tem_rosto.append(True)
            except RuntimeError:  # "Face not detected"
                rostos.append(None)
                caixas.append(None)
                matrizes.append(None)
                tem_rosto.append(False)

        tempos["rosto"] = time.time() - marca
        caracteristicas = pipe.audio_encoder.audio2feat(wav)
        pedacos = pipe.audio_encoder.feature2chunks(feature_array=caracteristicas, fps=float(fps))
        while len(pedacos) < len(quadros):
            pedacos.append(pedacos[-1])

        if deepcache:
            from DeepCache import DeepCacheSDHelper

            ajudante = DeepCacheSDHelper(pipe=pipe)
            ajudante.set_params(cache_interval=3, cache_branch_id=0)
            ajudante.enable()

        gerador = torch.Generator(device="cuda").manual_seed(semente)
        pipe.scheduler.set_timesteps(passos, device="cuda")
        cfg = guia > 1.0
        extra = pipe.prepare_extra_step_kwargs(gerador, 0.0)
        canais = pipe.vae.config.latent_channels

        trechos = _trechos_com_rosto(tem_rosto, minimo=max(8, 2 * borda + 1))
        for inicio, fim in trechos:
            marca = time.time()
            faces = torch.stack(rostos[inicio:fim])
            latentes_todos = pipe.prepare_latents(fim - inicio, canais, resolucao, resolucao, dtype,
                                                  torch.device("cuda"), gerador)
            geradas = []
            for j in range(0, fim - inicio, QUADROS_JANELA):
                k = min(j + QUADROS_JANELA, fim - inicio)
                emb = torch.stack(pedacos[inicio + j:inicio + k]).to("cuda", dtype=dtype)
                if cfg:
                    emb = torch.cat([torch.zeros_like(emb), emb])
                ref, mascarada, mascaras = processador.prepare_masks_and_masked_images(faces[j:k],
                                                                                        affine_transform=False)
                mask_lat, mascarada_lat = pipe.prepare_mask_latents(mascaras, mascarada, resolucao, resolucao, dtype,
                                                                    torch.device("cuda"), gerador, cfg)
                ref_lat = pipe.prepare_image_latents(ref, torch.device("cuda"), dtype, gerador, cfg)
                latentes = latentes_todos[:, :, j:k]
                for t in pipe.scheduler.timesteps:
                    entrada_unet = torch.cat([latentes] * 2) if cfg else latentes
                    entrada_unet = pipe.scheduler.scale_model_input(entrada_unet, t)
                    entrada_unet = torch.cat([entrada_unet, mask_lat, mascarada_lat, ref_lat], dim=1)
                    ruido = pipe.unet(entrada_unet, t, encoder_hidden_states=emb).sample
                    if cfg:
                        sem_audio, com_audio = ruido.chunk(2)
                        ruido = sem_audio + guia * (com_audio - sem_audio)
                    latentes = pipe.scheduler.step(ruido, t, latentes, **extra).prev_sample
                decod = pipe.decode_latents(latentes)
                decod = pipe.paste_surrounding_pixels_back(decod, ref, 1 - mascaras, "cuda", dtype)
                geradas.append(decod)
            geradas = torch.cat(geradas)
            torch.cuda.synchronize()
            tempos["difusao"] += time.time() - marca
            marca = time.time()

            n = fim - inicio
            for i in range(n):
                # volta ao tamanho do recorte alinhado (não é quadrado), como no restore_video do LatentSync
                x1, y1, x2, y2 = caixas[inicio + i]
                face = torchvision.transforms.functional.resize(
                    geradas[i], size=(int(y2 - y1), int(x2 - x1)), interpolation=transforms.InterpolationMode.BICUBIC,
                    antialias=True,
                )
                restaurado = processador.restorer.restore_img(quadros[inicio + i], face, matrizes[inicio + i])
                restaurado = np.asarray(restaurado, dtype=np.float32)
                # transição suave com a imagem original nas pontas do trecho
                peso = min(1.0, (i + 1) / (borda + 1), (n - i) / (borda + 1)) if borda > 0 else 1.0
                saida[inicio + i] = np.clip(peso * restaurado + (1 - peso) * quadros[inicio + i], 0, 255).astype(
                    np.uint8)
            tempos["colar"] += time.time() - marca

        if deepcache:
            ajudante.disable()
        arquivo_saida = os.path.join(pasta, "saida.mkv")
        _gravar_quadros(saida, fps, arquivo_saida)
        with open(arquivo_saida, "rb") as f:
            return f.read(), len(quadros), sum(fim - inicio for inicio, fim in trechos), tempos
    finally:
        shutil.rmtree(pasta, ignore_errors=True)


def avaliar(corpo, min_quadros=12):
    global _avaliador
    from eval.syncnet import SyncNetEval
    from eval.syncnet_detect import SyncNetDetector

    _baixar(ARQUIVOS_AVALIACAO)
    if _avaliador is None:
        rede = SyncNetEval(device="cuda")
        rede.loadParameters("checkpoints/auxiliary/syncnet_v2.model")
        _avaliador = (rede, SyncNetDetector(device="cuda", detect_results_dir="/tmp/sincronia_deteccao"))
    rede, detector = _avaliador
    pasta = tempfile.mkdtemp()
    try:
        entrada = os.path.join(pasta, "entrada.mp4")
        with open(entrada, "wb") as f:
            f.write(corpo)
        caixas = {}
        recortar = detector.crop_video

        def recortar_anotando(track, cropfile, *args, **kwargs):
            caixa = np.asarray(track["bbox"])
            caixas[os.path.basename(cropfile)] = {
                "inicio": int(track["frame"][0]),
                "largura": round(float(np.mean(caixa[:, 2] - caixa[:, 0])), 1),
                "centro_x": round(float(np.mean(caixa[:, 0] + caixa[:, 2]) / 2), 1),
            }
            return recortar(track, cropfile, *args, **kwargs)

        detector.crop_video = recortar_anotando
        try:
            detector(video_path=entrada, min_track=min_quadros)
        finally:
            detector.crop_video = recortar
        pasta_cortes = os.path.join(detector.detect_results_dir, "crop")
        faixas = []
        for nome in sorted(os.listdir(pasta_cortes)):
            caminho = os.path.join(pasta_cortes, nome)
            quadros = int(subprocess.run(
                ["ffprobe", "-v", "error", "-count_frames", "-select_streams", "v:0", "-show_entries",
                 "stream=nb_read_frames", "-of", "csv=p=0", caminho], capture_output=True, text=True,
            ).stdout.strip() or 0)
            deslocamento, distancia, confianca = rede.evaluate(video_path=caminho,
                                                                temp_dir=os.path.join(pasta, "tmp"))
            faixas.append({"quadros": quadros, "lse_c": round(confianca, 3), "lse_d": round(distancia, 3),
                           "deslocamento": int(deslocamento), **caixas.get(os.path.splitext(nome)[0], {})})
        return {"faixas": faixas}
    finally:
        shutil.rmtree(pasta, ignore_errors=True)


class Manipulador(BaseHTTPRequestHandler):
    def _responder(self, status, corpo, tipo="text/plain; charset=utf-8", cabecalhos=None):
        self.send_response(status)
        self.send_header("Content-Type", tipo)
        self.send_header("Content-Length", str(len(corpo)))
        for nome, valor in (cabecalhos or {}).items():
            self.send_header(nome, valor)
        self.end_headers()
        self.wfile.write(corpo)

    def do_GET(self):
        if urlparse(self.path).path == "/health":
            self._responder(200, b"ok")
        else:
            self._responder(404, b"nao encontrado")

    def do_POST(self):
        url = urlparse(self.path)
        params = {k: v[-1] for k, v in parse_qs(url.query).items()}
        tamanho = int(self.headers.get("Content-Length") or 0)
        corpo = self.rfile.read(tamanho) if tamanho else b""
        try:
            if url.path == "/descarregar":
                with _trava:
                    _descarregar()
                self._responder(204, b"")
            elif url.path == "/sincronizar":
                with _trava:
                    t0 = time.time()
                    torch.cuda.reset_peak_memory_stats()
                    video, quadros, com_rosto, tempos = sincronizar(
                        corpo,
                        fps=params.get("fps"),
                        passos=int(params.get("passos", 20)),
                        guia=float(params.get("guia", 1.5)),
                        semente=int(params.get("semente", 1247)),
                        borda=int(params.get("borda", 3)),
                        deepcache=params.get("deepcache", "0") == "1",
                        alvo_x=float(params["alvo_x"]) if "alvo_x" in params else None,
                    )
                    pico = torch.cuda.max_memory_allocated() / 2**30
                self._responder(200, video, "video/x-matroska", {
                    "X-Quadros": str(quadros), "X-Quadros-Com-Rosto": str(com_rosto),
                    "X-Segundos": f"{time.time() - t0:.2f}", "X-Pico-GB": f"{pico:.2f}",
                    "X-Tempos": json.dumps({k: round(v, 2) for k, v in tempos.items()}),
                })
            elif url.path == "/avaliar":
                with _trava:
                    resultado = avaliar(corpo, min_quadros=int(params.get("min_quadros", 12)))
                self._responder(200, json.dumps(resultado).encode(), "application/json")
            else:
                self._responder(404, b"nao encontrado")
        except Exception as erro:  # noqa: BLE001 - devolve o erro ao cliente
            self._responder(500, f"{type(erro).__name__}: {erro}".encode())


if __name__ == "__main__":
    ThreadingHTTPServer(("0.0.0.0", PORTA), Manipulador).serve_forever()
