"""Texturas pintadas da Iris: rosto, cabelo, pelo, panos, couro, madeira, pedra e saco de estopa.

Tudo é gerado aqui com numpy (nada baixado). As texturas de material repetem nas bordas (tileable),
porque as peças usam UV em escala de mundo. A linha 0 dos arrays é v = 0 (embaixo), como no Blender.
"""
import math

import bpy
import numpy as np


def cor(h):
    return np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)], np.float32) / 255


def salvar(caminho, rgb):
    h, w = rgb.shape[:2]
    img = np.ones((h, w, 4), np.float32)
    img[..., :3] = np.clip(rgb, 0, 1)
    imagem = bpy.data.images.new("tex", w, h, alpha=True)
    imagem.pixels.foreach_set(img.ravel())
    imagem.filepath_raw = caminho
    imagem.file_format = "PNG"
    imagem.save()
    bpy.data.images.remove(imagem)


def ruido(n, escala_u, escala_v=None, semente=0):
    """Ruído suave e periódico (repete nas bordas), normalizado para 0..1.
    escala_* é o tamanho dos detalhes em fração da textura."""
    escala_v = escala_u if escala_v is None else escala_v
    sorte = np.random.default_rng(semente)
    branco = sorte.standard_normal((n, n))
    fu = np.fft.fftfreq(n)[None, :]
    fv = np.fft.fftfreq(n)[:, None]
    filtro = np.exp(-((fu * escala_u * n / 4) ** 2 + (fv * escala_v * n / 4) ** 2))
    r = np.real(np.fft.ifft2(np.fft.fft2(branco) * filtro))
    r -= r.min()
    return r / max(r.max(), 1e-9)


def grade(n):
    v, u = np.meshgrid(np.arange(n) + 0.5, np.arange(n) + 0.5, indexing="ij")
    return u / n, v / n


def misturar(base, tinta, alfa):
    a = np.clip(alfa, 0, 1)[..., None]
    return base * (1 - a) + tinta * a


def disco_periodico(u, v, cu, cv, r):
    """Distância (com sinal) a um disco, contando as cópias vizinhas da textura."""
    du = (u - cu + 0.5) % 1.0 - 0.5
    dv = (v - cv + 0.5) % 1.0 - 0.5
    return np.hypot(du, dv) - r


def floco(u, v, cu, cv, raio, giro, espessura):
    """Floco de neve de seis braços com raminhos: distância aproximada ao desenho."""
    du = (u - cu + 0.5) % 1.0 - 0.5
    dv = (v - cv + 0.5) % 1.0 - 0.5
    d = np.full(u.shape, 1e9, np.float32)

    def segmento(ax, ay, bx, by):
        ex, ey = bx - ax, by - ay
        t = np.clip(((du - ax) * ex + (dv - ay) * ey) / (ex * ex + ey * ey), 0, 1)
        return np.hypot(du - ax - ex * t, dv - ay - ey * t)

    for k in range(6):
        a = giro + k * math.pi / 3
        cx, cy = math.cos(a), math.sin(a)
        d = np.minimum(d, segmento(0, 0, cx * raio, cy * raio))
        for f, l in ((0.55, 0.38), (0.80, 0.25)):
            px, py = cx * raio * f, cy * raio * f
            for s in (1, -1):
                b = a + s * math.radians(50)
                d = np.minimum(d, segmento(px, py, px + math.cos(b) * raio * l, py + math.sin(b) * raio * l))
    return d - espessura


# ---------------------------------------------------------------- materiais repetidos

def tecido(n, base, escura, clara, semente, pontos=0.0, flocos=0):
    u, v = grade(n)
    rgb = np.broadcast_to(cor(base), (n, n, 3)).copy()
    manchas = ruido(n, 0.75, semente=semente)
    rgb = misturar(rgb, cor(escura), np.clip((manchas - 0.50) * 1.4, 0, 0.45))
    luz = ruido(n, 0.45, semente=semente + 1)
    rgb = misturar(rgb, cor(clara), np.clip((luz - 0.66) * 1.4, 0, 0.25))
    # Trama do pano: fios em duas direções, discretos.
    fio_u = 0.5 + 0.5 * np.sin(u * n * math.pi / 4)
    fio_v = 0.5 + 0.5 * np.sin(v * n * math.pi / 4)
    rgb *= (0.96 + 0.04 * (fio_u * 0.5 + fio_v * 0.5))[..., None]
    sorte = np.random.default_rng(semente + 3)
    for _ in range(int(pontos)):
        d = disco_periodico(u, v, sorte.random(), sorte.random(), sorte.uniform(0.006, 0.011))
        rgb = misturar(rgb, cor("#fff8f2"), np.clip(0.5 - d * n / 1.5, 0, 1) * 0.95)
    for _ in range(flocos):
        d = floco(u, v, sorte.random(), sorte.random(), sorte.uniform(0.045, 0.065), sorte.uniform(0, 1),
                  0.0035)
        rgb = misturar(rgb, cor("#fffaf4"), np.clip(0.5 - d * n / 1.5, 0, 1) * 0.95)
    return rgb


def pelo(n):
    """u ao longo da borda, v da raiz (0) até a ponta (1): mechas brancas com sombra azulada."""
    u, v = grade(n)
    rgb = np.broadcast_to(cor("#fbf8f2"), (n, n, 3)).copy()
    fios = ruido(n, 0.012, 0.25, semente=11)
    rgb = misturar(rgb, cor("#c9c3d6"), np.clip((fios - 0.50) * 2.6, 0, 0.85))
    finos = ruido(n, 0.005, 0.10, semente=12)
    rgb = misturar(rgb, cor("#e3dee8"), np.clip((finos - 0.5) * 3, 0, 0.6))
    raiz = np.clip(1 - v / 0.35, 0, 1) ** 1.5
    rgb = misturar(rgb, cor("#cfc8d4"), raiz * 0.55)
    return rgb


def cabelo(n):
    """u em volta da mecha, v da raiz (0) à ponta (1): fios, brilho de anime e pontas mais fortes."""
    u, v = grade(n)
    rgb = np.broadcast_to(cor("#f7a9c8"), (n, n, 3)).copy()
    fios = ruido(n, 0.015, 0.6, semente=21)
    rgb = misturar(rgb, cor("#e486b0"), np.clip((fios - 0.42) * 2.2, 0, 0.9))
    finos = ruido(n, 0.006, 0.3, semente=22)
    rgb = misturar(rgb, cor("#d97aa6"), np.clip((finos - 0.62) * 3.0, 0, 0.8))
    # Faixa de brilho em zigue-zague perto da raiz.
    onda = 0.30 + 0.035 * np.sin(u * math.pi * 12) + 0.02 * (ruido(n, 0.05, 0.3, semente=23) - 0.5)
    faixa = np.exp(-((v - onda) / 0.045) ** 2) * np.clip((ruido(n, 0.02, 0.5, semente=24) - 0.30) * 2.0, 0, 1)
    rgb = misturar(rgb, cor("#ffe0ec"), faixa * 0.9)
    raiz = np.clip(1 - v / 0.18, 0, 1)
    rgb = misturar(rgb, cor("#d8769f"), raiz * 0.6)
    ponta = np.clip((v - 0.75) / 0.25, 0, 1)
    rgb = misturar(rgb, cor("#ef8fb9"), ponta * 0.5)
    return rgb


def couro(n):
    """u ao longo da tira, v atravessando (0..1): grão, bordas escuras e costura."""
    u, v = grade(n)
    rgb = np.broadcast_to(cor("#8b5530"), (n, n, 3)).copy()
    grao = ruido(n, 0.02, semente=31)
    rgb *= (0.85 + 0.28 * grao)[..., None]
    manchas = ruido(n, 0.25, semente=32)
    rgb = misturar(rgb, cor("#5e3519"), np.clip((manchas - 0.55) * 1.8, 0, 0.6))
    borda = np.minimum(v, 1 - v)
    rgb = misturar(rgb, cor("#4a2812"), np.clip(1 - borda / 0.10, 0, 1) * 0.75)
    costura = (np.abs(borda - 0.17) < 0.022) & ((u * 24) % 1.0 < 0.6)
    rgb = misturar(rgb, cor("#d8b080"), costura.astype(np.float32) * 0.9)
    return rgb


def madeira(n):
    """u em volta do cabo, v ao longo: veios compridos."""
    u, v = grade(n)
    torcao = ruido(n, 0.15, 0.5, semente=41) * 3.0
    veio = 0.5 + 0.5 * np.sin((u * 18 + torcao) * math.pi)
    rgb = misturar(np.broadcast_to(cor("#d2a56c"), (n, n, 3)).copy(), cor("#9a6a3a"), veio ** 3 * 0.8)
    nos = ruido(n, 0.08, semente=42)
    rgb = misturar(rgb, cor("#7a4e28"), np.clip((nos - 0.78) * 4, 0, 0.8))
    rgb *= (0.9 + 0.15 * ruido(n, 0.006, 0.12, semente=43))[..., None]
    return rgb


def pedra(n):
    u, v = grade(n)
    rgb = np.broadcast_to(cor("#8f8e96"), (n, n, 3)).copy()
    rgb = misturar(rgb, cor("#78767f"), np.clip((ruido(n, 0.18, semente=51) - 0.45) * 1.6, 0, 0.8))
    rgb = misturar(rgb, cor("#c6c4c8"), np.clip((ruido(n, 0.10, semente=52) - 0.65) * 2.0, 0, 0.6))
    pintas = ruido(n, 0.004, semente=53)
    rgb = misturar(rgb, cor("#5c5a62"), np.clip((pintas - 0.70) * 5, 0, 0.7))
    rgb = misturar(rgb, cor("#e2e0e4"), np.clip((0.22 - pintas) * 5, 0, 0.5))
    return rgb


def estopa(n):
    """Saco de estopa: trama grossa e manchas."""
    u, v = grade(n)
    trama = (0.5 + 0.5 * np.sin(u * n * math.pi / 4)) * 0.5 + (0.5 + 0.5 * np.sin(v * n * math.pi / 4)) * 0.5
    rgb = misturar(np.broadcast_to(cor("#c9a26a"), (n, n, 3)).copy(), cor("#9c7444"), trama ** 2 * 0.6)
    rgb = misturar(rgb, cor("#7d5a32"), np.clip((ruido(n, 0.22, semente=61) - 0.55) * 1.6, 0, 0.55))
    rgb *= (0.9 + 0.15 * ruido(n, 0.01, semente=62))[..., None]
    return rgb


def gerar_todas(pasta, prefixo):
    feitas = {
        "cabelo": cabelo(512),
        "pelo": pelo(512),
        "pano": tecido(512, "#c3282f", "#8e1b22", "#e04a48", 71, pontos=7),
        "pano_escuro": tecido(512, "#9c1c24", "#6e1219", "#c0383a", 72, pontos=3),
        "gorro": tecido(512, "#c8262e", "#8c1a22", "#e24c4c", 73, pontos=10, flocos=3),
        "couro": couro(512),
        "madeira": madeira(512),
        "pedra": pedra(512),
        "estopa": estopa(512),
    }
    nomes = {}
    for nome, rgb in feitas.items():
        arquivo = f"{prefixo}_{nome}.png"
        salvar(f"{pasta}/{arquivo}", rgb)
        nomes[nome] = arquivo
    return nomes
