"""Sintetiza os efeitos e as músicas do jogo (tudo original) em WAV.

Uso: blender --background --factory-startup --python criar_sons.py -- <pasta_do_projeto>

Usa o Python que vem com o Blender, por causa do NumPy. Os arquivos podem ser trocados por
gravações melhores, mantendo os nomes.
"""
import os
import sys
import wave

import numpy as np

PROJETO = sys.argv[sys.argv.index("--") + 1]
SAIDA = os.path.join(PROJETO, "Assets", "Audio", "Resources", "Audio")
TAXA = 44100
sorte = np.random.default_rng(7)


def tempo(segundos):
    return np.arange(int(segundos * TAXA)) / TAXA


def ruido(n):
    return sorte.uniform(-1.0, 1.0, n)


def passa_baixa(x, corte):
    """Filtro feito no domínio da frequência (rápido e circular: ótimo para laços)."""
    f = np.fft.rfftfreq(len(x), 1.0 / TAXA)
    return np.fft.irfft(np.fft.rfft(x) / (1.0 + (f / corte) ** 4), len(x))


def passa_alta(x, corte):
    return x - passa_baixa(x, corte)


def seno(freq, t):
    """Aceita frequência fixa ou variável (varredura)."""
    if np.isscalar(freq):
        return np.sin(2 * np.pi * freq * t)
    return np.sin(2 * np.pi * np.cumsum(freq) / TAXA)


def queda(t, rapidez, ataque=0.004):
    return np.minimum(1.0, t / ataque) * np.exp(-t * rapidez)


def salvar(nome, x, pico=0.8):
    x = x / max(1e-6, np.max(np.abs(x))) * pico
    with wave.open(os.path.join(SAIDA, nome + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(TAXA)
        w.writeframes((x * 32767).astype(np.int16).tobytes())
    print(f"SOM {nome}: {len(x) / TAXA:.2f} s")


def fim_suave(x, ms=12):
    n = min(len(x), int(TAXA * ms / 1000))
    x[-n:] *= np.linspace(1, 0, n)
    return x


# ------------------------------------------------------------ interface

def interface():
    t = tempo(0.07)
    salvar("ui_passar", fim_suave(seno(880, t) * queda(t, 55)), 0.35)
    t = tempo(0.22)
    salvar("ui_clicar", fim_suave((seno(520, t) + 0.5 * seno(1040, t)) * queda(t, 18)), 0.6)


# ------------------------------------------------------------ personagem

def personagem():
    for i in range(4):
        t = tempo(0.13)
        passo = passa_baixa(ruido(len(t)), 900 + i * 180) * queda(t, 38) + 0.5 * seno(90 - i * 6, t) * queda(t, 45)
        salvar(f"passo{i + 1}", fim_suave(passo), 0.5)
    t = tempo(0.25)
    salvar("pulo", fim_suave(seno(np.linspace(180, 420, len(t)), t) * queda(t, 12)
                             + 0.3 * passa_baixa(ruido(len(t)), 1500) * queda(t, 20)), 0.45)
    t = tempo(0.3)
    salvar("queda", fim_suave(passa_baixa(ruido(len(t)), 500) * queda(t, 18) + seno(70, t) * queda(t, 14)), 0.7)
    t = tempo(0.35)
    salvar("dano", fim_suave(seno(np.linspace(330, 110, len(t)), t) * queda(t, 9)
                             + 0.6 * passa_baixa(ruido(len(t)), 2000) * queda(t, 22)), 0.7)

    t = tempo(1.8)
    sobe = np.clip(t / 1.0, 0, 1)
    carga = (seno(60 + 240 * sobe ** 2, t) + 0.5 * seno(90 + 480 * sobe ** 2, t)
             + passa_baixa(ruido(len(t)), 2500) * 0.8) * sobe ** 2 * (t < 1.0)
    u = np.maximum(0, t - 1.0)
    estouro = (seno(np.where(t < 1.0, 0, 95 * np.exp(-u * 2.5) + 30), t) * 2.0
               + passa_baixa(ruido(len(t)), 1800) * 1.2) * np.exp(-u * 4) * (t >= 1.0)
    salvar("transformar", fim_suave(carga + estouro, 60), 0.9)

    for i in range(3):
        t = tempo(0.4)
        estalos = np.zeros(len(t))
        for _ in range(26):
            p = int(sorte.uniform(0, 0.18) ** 1.0 * TAXA)
            n = int(sorte.uniform(0.002, 0.012) * TAXA)
            estalos[p:p + n] += ruido(n) * sorte.uniform(0.3, 1.0)
        rocha = passa_baixa(estalos, 3200 - i * 500) * np.exp(-t * 6) + 0.5 * seno(65 + i * 9, t) * queda(t, 14)
        salvar(f"rachar{i + 1}", fim_suave(rocha), 0.6)


# ------------------------------------------------------------ combate

def combate():
    t = tempo(0.32)
    chiado = passa_alta(ruido(len(t)), 1800) * (0.4 + 0.6 * (np.sin(2 * np.pi * 55 * t) > 0))
    salvar("raio", fim_suave(chiado * queda(t, 14) + 0.5 * seno(np.linspace(1500, 200, len(t)), t) * queda(t, 18)), 0.55)
    t = tempo(0.9)
    salvar("trovao", fim_suave(passa_alta(ruido(len(t)), 1200) * queda(t, 22) * 0.8
                               + passa_baixa(ruido(len(t)), 260) * 5 * queda(t, 4, 0.03), 80), 0.75)
    t = tempo(0.55)
    salvar("impacto", fim_suave(seno(110 * np.exp(-t * 5) + 35, t) * queda(t, 7)
                                + passa_baixa(ruido(len(t)), 700) * queda(t, 12)), 0.85)
    t = tempo(0.6)
    salvar("magma", fim_suave(passa_baixa(ruido(len(t)), 900) * np.sin(np.pi * np.clip(t / 0.6, 0, 1))
                              + 0.3 * seno(70 + 25 * np.sin(2 * np.pi * 11 * t), t) * queda(t, 4)), 0.6)
    t = tempo(0.09)
    salvar("acerto", fim_suave(passa_baixa(ruido(len(t)), 2600) * queda(t, 45) + 0.6 * seno(170, t) * queda(t, 50)), 0.45)
    t = tempo(0.24)
    salvar("morte", fim_suave(passa_baixa(ruido(len(t)), 1300) * queda(t, 16)
                              + 0.5 * seno(np.linspace(260, 60, len(t)), t) * queda(t, 14)), 0.5)
    t = tempo(0.13)
    salvar("cristal", fim_suave((seno(1320, t) + 0.6 * seno(1980, t)) * queda(t, 30)), 0.3)

    notas = [523.25, 659.25, 783.99, 1046.5]
    t = tempo(0.9)
    nivel = np.zeros(len(t))
    for i, f in enumerate(notas):
        u = np.maximum(0, t - i * 0.09)
        nivel += (seno(f, t) + 0.3 * seno(f * 2, t)) * np.exp(-u * 5) * (t >= i * 0.09)
    salvar("nivel", fim_suave(nivel, 80), 0.6)

    t = tempo(2.2)
    fim = np.zeros(len(t))
    for i, f in enumerate([392.0, 311.13, 261.63, 196.0]):
        u = np.maximum(0, t - i * 0.32)
        fim += (seno(f, t) + 0.4 * seno(f / 2, t)) * np.exp(-u * 2.2) * (t >= i * 0.32)
    salvar("derrota", fim_suave(fim, 200), 0.7)


# ------------------------------------------------------------ ambiente e música

def vale():
    """Vento e ronco do vulcão, em laço (o filtro é circular, então não há emenda)."""
    n = TAXA * 12
    t = np.arange(n) / TAXA
    vento = passa_baixa(ruido(n), 420) * (0.55 + 0.45 * np.sin(2 * np.pi * t * 2 / 12))
    ronco = passa_baixa(ruido(n), 70) * (0.7 + 0.3 * np.sin(2 * np.pi * t * 5 / 12))
    salvar("ambiente", vento / np.std(vento) * 0.5 + ronco / np.std(ronco), 0.5)


def furia():
    """Vulcão em erupção: o estouro, o ronco em laço e a lava batendo no chão."""
    t = tempo(3.0)
    grave = passa_baixa(ruido(len(t)), 120)
    estouro = (grave / np.std(grave) * 0.5 * queda(t, 1.1, 0.04) + seno(70 * np.exp(-t * 1.5) + 24, t) * 1.6 * queda(t, 1.4)
               + passa_baixa(ruido(len(t)), 2200) * 1.5 * queda(t, 3.5))
    salvar("erupcao", fim_suave(estouro, 300), 0.9)

    n = TAXA * 8
    u = np.arange(n) / TAXA
    ronco = passa_baixa(ruido(n), 110) * (0.75 + 0.25 * np.sin(2 * np.pi * u * 9 / 8))
    fogo = passa_baixa(ruido(n), 900) * (0.6 + 0.4 * np.sin(2 * np.pi * u * 3 / 8))
    estalos = np.zeros(n)
    for _ in range(140):
        p = int(sorte.integers(0, n - 800))
        m = int(sorte.integers(80, 700))
        estalos[p:p + m] += ruido(m) * sorte.uniform(0.2, 1.0)
    estalos = passa_baixa(estalos, 3000)
    salvar("vulcao_furia", ronco / np.std(ronco) + fogo / np.std(fogo) * 0.35 + estalos / np.std(estalos) * 0.25, 0.75)

    t = tempo(0.9)
    chiado = passa_alta(ruido(len(t)), 2500) * np.exp(-t * 5) * 0.35
    baque = seno(90 * np.exp(-t * 6) + 30, t) * queda(t, 7) + passa_baixa(ruido(len(t)), 600) * queda(t, 9)
    salvar("lava_cai", fim_suave(baque + chiado, 80), 0.8)


def agua():
    """Passos e quedas no lago: um chiado curto com algumas bolhas."""
    for i in range(3):
        t = tempo(0.34)
        respingo = passa_alta(passa_baixa(ruido(len(t)), 3600 - i * 500), 450) * queda(t, 13, 0.012)
        bolhas = np.zeros(len(t))
        for _ in range(5):
            u = tempo(sorte.uniform(0.02, 0.05))
            bolha = seno(np.linspace(sorte.uniform(350, 700), sorte.uniform(800, 1400), len(u)), u) * queda(u, 70)
            p = int(sorte.uniform(0.02, 0.22) * TAXA)
            bolhas[p:p + len(u)] += bolha * sorte.uniform(0.3, 0.8)
        salvar(f"agua{i + 1}", fim_suave(respingo + bolhas * 0.25, 40), 0.55)


def nota(midi):
    return 440.0 * 2 ** ((midi - 69) / 12)


def somar(mix, inicio, som):
    """Soma com volta ao começo, para a cauda da última nota não ser cortada."""
    idx = (np.arange(len(som)) + int(inicio * TAXA)) % len(mix)
    np.add.at(mix, idx, som)


def bumbo():
    t = tempo(0.28)
    return seno(120 * np.exp(-t * 16) + 42, t) * queda(t, 13)


def caixa():
    t = tempo(0.2)
    return passa_alta(ruido(len(t)), 900) * queda(t, 22) * 0.6 + seno(190, t) * queda(t, 30) * 0.4


def prato():
    t = tempo(0.05)
    return passa_alta(ruido(len(t)), 6000) * queda(t, 90)


def baixo(midi, dur):
    t = tempo(dur)
    f = nota(midi)
    onda = seno(f, t) + 0.45 * seno(f * 2, t) + 0.2 * seno(f * 3, t)
    return fim_suave(onda * queda(t, 3.5, 0.008))


def colchao(midis, dur):
    t = tempo(dur)
    onda = sum(seno(nota(m), t) + seno(nota(m) * 1.004, t) + 0.25 * seno(nota(m) * 2, t) for m in midis)
    return onda * np.minimum(1, t / 0.5) * np.minimum(1, (dur - t) / 0.5)


def sino(midi, dur=0.5):
    t = tempo(dur)
    f = nota(midi)
    return fim_suave((seno(f, t) + 0.35 * seno(f * 2.01, t) + 0.15 * seno(f * 3, t)) * queda(t, 6, 0.01))


def musica(nome, bpm, acordes, melodia, bateria):
    batida = 60.0 / bpm
    mix = np.zeros(int(len(acordes) * 4 * batida * TAXA))
    for c, (raiz, notas_acorde) in enumerate(acordes):
        base = c * 4 * batida
        somar(mix, base, colchao(notas_acorde, 4 * batida) * 0.055)
        for i in range(8):
            oitava = 12 if i in (3, 7) else 0
            if bateria or i % 4 == 0:
                somar(mix, base + i * batida / 2, baixo(raiz + oitava, batida * (0.48 if bateria else 1.8)) * 0.28)
        if bateria:
            for i in range(4):
                somar(mix, base + i * batida, bumbo() * 0.75)
                if i % 2 == 1:
                    somar(mix, base + i * batida, caixa() * 0.45)
            for i in range(16):
                somar(mix, base + i * batida / 4, prato() * (0.14 if i % 2 == 0 else 0.07))
        for passo_, midi in melodia[c % len(melodia)]:
            somar(mix, base + passo_ * batida, sino(midi, batida * 1.4) * 0.16)
    salvar(nome, mix, 0.7)


def musicas():
    # Ré menor: i – VI – III – VII, oito compassos.
    dm, bb, f, c = (38, [62, 65, 69]), (34, [58, 62, 65]), (41, [60, 65, 69]), (36, [60, 64, 67])
    frase = [[(0, 74), (1.5, 77), (2, 76), (3, 74)], [(0, 70), (1, 74), (2.5, 77)],
             [(0, 81), (1.5, 79), (2, 77), (3, 76)], [(0, 76), (1, 72), (2, 74), (3, 69)]]
    musica("musica_batalha", 138, [dm, bb, f, c, dm, bb, f, c], frase, True)
    calma = [[(0, 69), (2, 74)], [(1, 77), (3, 74)], [(0, 72), (2, 76)], [(1, 74)]]
    musica("musica_menu", 76, [dm, f, bb, c], calma, False)


os.makedirs(SAIDA, exist_ok=True)
interface()
personagem()
combate()
vale()
furia()
musicas()
agua()
