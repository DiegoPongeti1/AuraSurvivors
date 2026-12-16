"""Vozes e sons de cada ação dos personagens: vozes gravadas (CC0) e efeitos sintetizados.

Uso: blender --background --factory-startup --python criar_vozes.py -- <pasta_do_projeto>

Os arquivos se chamam <Personagem>_<acao><n>.wav.
"""
import os
import struct
import sys
import wave

import numpy as np

PROJETO = sys.argv[sys.argv.index("--") + 1]
SAIDA = os.path.join(PROJETO, "Assets", "Audio", "Resources", "Audio")
TAXA = 44100
sorte = np.random.default_rng(21)

def tempo(segundos):
    return np.arange(int(segundos * TAXA)) / TAXA


def ruido(n):
    return sorte.uniform(-1.0, 1.0, n)


def passa_baixa(x, corte):
    f = np.fft.rfftfreq(len(x), 1.0 / TAXA)
    return np.fft.irfft(np.fft.rfft(x) / (1.0 + (f / corte) ** 4), len(x))


def passa_alta(x, corte):
    return x - passa_baixa(x, corte)


def seno(freq, t):
    if np.isscalar(freq):
        return np.sin(2 * np.pi * freq * t)
    return np.sin(2 * np.pi * np.cumsum(freq) / TAXA)


def serra(freq):
    fase = np.cumsum(freq) / TAXA
    return 2.0 * (fase % 1.0) - 1.0


def queda(t, rapidez, ataque=0.004):
    return np.minimum(1.0, t / ataque) * np.exp(-t * rapidez)


def suave(x, ms=15):
    n = min(len(x) // 2, int(TAXA * ms / 1000))
    x[:n] *= np.linspace(0, 1, n)
    x[-n:] *= np.linspace(1, 0, n)
    return x


def normal(x, pico=1.0):
    return x / max(1e-6, np.max(np.abs(x))) * pico


def salvar(nome, x, pico=0.8):
    x = normal(x, pico)
    with wave.open(os.path.join(SAIDA, nome + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(TAXA)
        w.writeframes((x * 32767).astype(np.int16).tobytes())
    print(f"SOM {nome}: {len(x) / TAXA:.2f} s")


def misturar(*partes):
    """Cada parte é (inicio_em_segundos, som)."""
    total = max(int(i * TAXA) + len(s) for i, s in partes)
    mix = np.zeros(total)
    for inicio, som in partes:
        a = int(inicio * TAXA)
        mix[a:a + len(som)] += som
    return mix


# ------------------------------------------------------------ voz

# Gravações de uma pessoa (CC0, ver gravacoes/LICENCA.txt).
GRAVACOES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "gravacoes")


def ler(nome):
    """WAV em ponto flutuante de 32 bits ou inteiro de 16 bits, em mono."""
    dados = open(os.path.join(GRAVACOES, nome + ".wav"), "rb").read()
    i = 12
    while i + 8 <= len(dados):
        tipo, tam = dados[i:i + 4], struct.unpack("<I", dados[i + 4:i + 8])[0]
        corpo = dados[i + 8:i + 8 + tam]
        if tipo == b"fmt ":
            formato, canais, taxa = struct.unpack("<HHI", corpo[:8])
            bits = struct.unpack("<H", corpo[14:16])[0]
        elif tipo == b"data":
            break
        i += 8 + tam + (tam & 1)
    x = np.frombuffer(corpo, np.float32 if bits == 32 else np.int16).astype(float)
    return x.reshape(-1, canais).mean(axis=1), taxa


def voz(nome, tom=1.0, sobe=None, dur=None):
    """Uma gravação sem o silêncio das pontas. tom > 1 afina (e encurta); sobe = (de, até) ao longo do som."""
    x, taxa = ler(nome)
    forte = np.flatnonzero(np.abs(x) > 0.02 * np.abs(x).max())
    x = x[forte[0]:forte[-1] + 1]
    de, ate = sobe if sobe else (tom, tom)
    n = int(len(x) * TAXA / taxa / ((de + ate) / 2))
    passo_ = np.linspace(de, ate, n) * taxa / TAXA
    som = np.interp(np.cumsum(passo_) - passo_[0], np.arange(len(x)), x)
    if dur:
        som = som[:int(dur * TAXA)]
    return suave(normal(som), 8 if dur is None else 60)

# ------------------------------------------------------------ energia

def vento_de_golpe(dur, de, ate):
    t = tempo(dur)
    x = ruido(len(t))
    grave, agudo = passa_baixa(x, de), passa_baixa(x, ate)
    mistura = np.linspace(0, 1, len(t))
    return normal(grave * (1 - mistura) + agudo * mistura) * np.sin(np.pi * t / dur) ** 1.5


def faiscas(dur, densidade, corte):
    n = int(dur * TAXA)
    x = np.zeros(n)
    for _ in range(int(dur * densidade)):
        a = int(sorte.integers(0, max(1, n - 500)))
        m = int(sorte.integers(40, 400))
        x[a:a + m] += ruido(len(x[a:a + m])) * sorte.uniform(0.2, 1.0)
    return normal(passa_alta(x, corte))


def carga(dur, base, topo):
    """Energia se acumulando: tons subindo, tremendo cada vez mais rápido."""
    t = tempo(dur)
    sobe = (t / dur) ** 1.6
    f = base + (topo - base) * sobe
    pulso = 0.6 + 0.4 * seno(8 + 30 * sobe, t)
    x = serra(f) * 0.5 + seno(f * 1.5, t) * 0.4 + passa_baixa(ruido(len(t)), 3000) * 1.4
    return normal(passa_baixa(x, 3500)) * pulso * (0.15 + 0.85 * sobe)


def explosao(dur, grave):
    t = tempo(dur)
    x = seno(grave * 2.6 * np.exp(-t * 3) + grave, t) * 1.6 + normal(passa_baixa(ruido(len(t)), 1600)) * 1.3
    return suave(x * queda(t, 3.2 / dur), 30)


def passo(peso, corte, variacao):
    t = tempo(0.16)
    x = normal(passa_baixa(ruido(len(t)), corte + variacao * 120)) * queda(t, 40)
    x += seno(peso - variacao * 4, t) * queda(t, 36) * (1.4 if peso < 80 else 0.5)
    return suave(x, 6)


# ------------------------------------------------------------ personagens

PERFIS = {
    # A mesma voz gravada, mais aguda no Kael e mais grave no Vargo, com golpes diferentes.
    "Kael": {"tom": 1.07, "passo": (120, 2300), "grave": 55, "eletrico": True,
             "ataques": ("lightattack1", "lightattack3", "attack1"), "especial": "heavyattack4",
             "pulo": "hup1", "queda": "hut1", "dano": ("hit1", "hit3"), "morte": "death3",
             "escolher": "hup2", "fim": "hut3"},
    "Vargo": {"tom": 0.86, "passo": (62, 900), "grave": 38, "eletrico": False,
              "ataques": ("attack2", "attack3", "attack4"), "especial": "heavyattack3",
              "pulo": "hut2", "queda": "lightattack2", "dano": ("hit2", "hit4"), "morte": "death1",
              "escolher": "hup3", "fim": "hut2"},
    # Bonk é um garoto: a gravação bem mais aguda, passos leves e energia com som de sino.
    "Bonk": {"tom": 1.26, "passo": (150, 2700), "grave": 75, "eletrico": True, "sino": True,
             "ataques": ("lightattack2", "attack4", "attack3"), "especial": "heavyattack3",
             "pulo": "hup3", "queda": "hut3", "dano": ("hit2", "hit3"), "morte": "death3",
             "escolher": "hup1", "fim": "hut1"},
    # Iris é uma garota baixinha e emburrada: a voz bem aguda e a energia com som de gelo trincando.
    "Iris": {"tom": 1.40, "passo": (140, 2500), "grave": 70, "eletrico": False, "gelo": True,
             "ataques": ("lightattack3", "lightattack1", "attack1"), "especial": "heavyattack4",
             "pulo": "hup2", "queda": "hut1", "dano": ("hit1", "hit3"), "morte": "death3",
             "escolher": "hup2", "fim": "hut3"},
}

def sinos(dur, base=1318.5):
    """Três notas de sino subindo, o brilho da energia dourada."""
    partes = []
    for i, razao in enumerate((1.0, 1.26, 1.5)):
        t = tempo(dur - i * 0.05)
        nota = seno(base * razao, t) + seno(base * razao * 2.76, t) * 0.25
        partes.append((i * 0.05, nota * queda(t, 9)))
    return normal(misturar(*partes))[:int(dur * TAXA)]


def gelo(dur, densidade=60):
    """Cristais trincando: estalos curtos e agudos, cada um com uma nota de vidro."""
    n = int(dur * TAXA)
    x = np.zeros(n)
    for _ in range(max(1, int(dur * densidade))):
        a = int(sorte.integers(0, max(1, n - 4000)))
        t = tempo(sorte.uniform(0.03, 0.09))
        f = sorte.uniform(2200, 5200)
        nota = (seno(f, t) + seno(f * 2.41, t) * 0.35) * queda(t, sorte.uniform(40, 90))
        x[a:a + len(t)] += nota[:len(x[a:a + len(t)])] * sorte.uniform(0.3, 1.0)
    return normal(x + faiscas(dur, densidade * 2, 4000) * 0.25)


def energia(p, dur, intensidade=1.0):
    if p.get("gelo"):
        t = tempo(dur)
        sopro = normal(passa_alta(passa_baixa(ruido(len(t)), 6000), 900)) * np.sin(np.pi * t / dur)
        return gelo(dur, 60 * intensidade) * 0.8 + sopro * 0.35
    if p.get("sino"):
        chiado = faiscas(dur, 150 * intensidade, 2600)
        som = sinos(dur)
        return chiado[:len(som)] * 0.6 + som[:len(chiado)] * 0.7
    if p["eletrico"]:
        return faiscas(dur, 260 * intensidade, 1800)
    t = tempo(dur)
    return normal(passa_baixa(ruido(len(t)), 700) * (0.6 + 0.4 * seno(13, t))) * np.minimum(1, (dur - t) / 0.1)


def personagem(nome, p):
    tom = p["tom"]

    for i in range(3):
        salvar(f"{nome}_passo{i + 1}", passo(p["passo"][0], p["passo"][1], i), 0.55 if nome == "Vargo" else 0.4)

    for i, gravacao in enumerate(p["ataques"]):
        salvar(f"{nome}_ataque{i + 1}",
               misturar((0.02, voz(gravacao, tom)), (0.0, vento_de_golpe(0.22, 600, 4000) * 0.18)), 0.75)

    salvar(f"{nome}_especial1",
           misturar((0.0, carga(0.3, 180, 900) * 0.2), (0.05, voz(p["especial"], tom)), (0.45, energia(p, 0.6) * 0.2),
                    (0.45, explosao(0.55, p["grave"]) * 0.3)), 0.85)

    salvar(f"{nome}_pulo1", misturar((0.0, voz(p["pulo"], tom)), (0.0, vento_de_golpe(0.3, 500, 2600) * 0.25)), 0.55)
    baque = passo(p["passo"][0] * 0.7, p["passo"][1] * 0.6, 0)
    salvar(f"{nome}_queda1", misturar((0.0, baque), (0.01, voz(p["queda"], tom * 0.92) * 0.45)),
           0.75 if nome == "Vargo" else 0.5)

    for i, gravacao in enumerate(p["dano"]):
        salvar(f"{nome}_dano{i + 1}", voz(gravacao, tom), 0.75)

    salvar(f"{nome}_morte1", misturar((0.0, voz(p["morte"], tom, dur=2.2)), (1.6, baque * 0.6)), 0.85)

    # Despertar: o grito longo, subindo de tom e de volume até a explosão de energia.
    grito = voz("death1", sobe=(tom * 0.86, tom * 1.2), dur=1.75)
    grito *= np.interp(np.linspace(0, 1, len(grito)), [0, 0.6, 1], [0.35, 1.0, 1.0])
    salvar(f"{nome}_transformar1",
           misturar((0.0, carga(1.1, 60, 700) * 0.3), (0.1, grito), (0.0, energia(p, 1.1, 0.7) * 0.15),
                    (1.1, explosao(1.0, p["grave"]) * 0.55), (1.1, energia(p, 0.9, 1.4) * 0.25)), 0.95)

    salvar(f"{nome}_destransformar1",
           misturar((0.0, carga(0.6, 90, 600)[::-1] * 0.4), (0.1, voz(p["fim"], tom * 0.9) * 0.6)), 0.5)

    salvar(f"{nome}_escolher1",
           misturar((0.0, voz(p["escolher"], tom)), (0.4, voz(p["ataques"][2], tom) * 0.9)), 0.75)

    # Aura em laço (dois segundos, com ciclos inteiros para não estalar na emenda).
    t = tempo(2.0)
    zumbido = serra(np.full(len(t), p["grave"] * 2.0)) * 0.35 + seno(p["grave"] * 3.0, t) * 0.3
    zumbido = passa_baixa(zumbido, 900) + normal(passa_baixa(ruido(len(t)), 500 if nome == "Vargo" else 1400)) * 0.9
    zumbido *= 0.7 + 0.3 * seno(9.0, t)
    zumbido += faiscas(2.0, 70 if p["eletrico"] else 25, 2500) * (0.55 if p["eletrico"] else 0.3)
    salvar(f"{nome}_aura1", zumbido, 0.6)

    # Amostras de andar e correr, para a tela de seleção.
    salvar(f"{nome}_andar1", misturar(*[(i * 0.42, passo(p["passo"][0], p["passo"][1], i % 3)) for i in range(4)]), 0.5)
    salvar(f"{nome}_correr1", misturar(*[(i * 0.25, passo(p["passo"][0], p["passo"][1], i % 3)) for i in range(6)],
                                       (0.0, vento_de_golpe(1.5, 400, 1800) * 0.25)), 0.6)

def golpes_de_energia():
    t = tempo(0.45)
    salvar("Kael_rastro1", suave(faiscas(0.45, 420, 2200) * queda(t, 6) + seno(np.linspace(900, 250, len(t)), t) * queda(t, 14) * 0.4), 0.45)
    t = tempo(0.6)
    crepitar = faiscas(0.6, 160, 900) * np.sin(np.pi * t / 0.6)
    salvar("Vargo_couraca1", suave(crepitar + normal(passa_baixa(ruido(len(t)), 500)) * np.sin(np.pi * t / 0.6) * 0.8), 0.45)


def orbes(nomes):
    """Golpe padrão: a orbe se forma, sai zunindo e estoura."""
    for nome in nomes:
        p = PERFIS[nome]
        eletrico = p["eletrico"]
        t = tempo(0.5)
        formar = carga(0.16, 300 if eletrico else 120, 1100 if eletrico else 420)
        f = np.linspace(900, 320, len(t)) if eletrico else np.linspace(260, 80, len(t))
        voo = (seno(f * (1 + 0.04 * seno(31, t)), t) * 0.8 + seno(f * 2.01, t) * 0.3) * queda(t, 6, 0.01)
        salvar(f"{nome}_orbe1", suave(misturar((0.0, formar * 0.5), (0.15, voo), (0.15, vento_de_golpe(0.4, 500, 3500) * 0.4),
                                               (0.15, energia(p, 0.3) * 0.3))), 0.6)
        u = tempo(0.45)
        estouro = seno((520 if eletrico else 190) * np.exp(-u * 9) + p["grave"], u) * queda(u, 9)
        salvar(f"{nome}_estouro1", suave(misturar((0.0, estouro), (0.0, explosao(0.35, p["grave"]) * 0.6),
                                                  (0.0, energia(p, 0.3, 1.5) * queda(tempo(0.3), 9) * 0.7))), 0.7)


def golpes_do_bonk():
    """Giro do bastão (dois zunidos e um toque de madeira) e a faísca azul do joinha."""
    t = tempo(0.12)
    madeira = (seno(420, t) + seno(1130, t) * 0.4) * queda(t, 45)
    salvar("Bonk_bastao1", misturar((0.0, vento_de_golpe(0.24, 500, 3200)), (0.2, vento_de_golpe(0.24, 700, 4200) * 0.9),
                                    (0.17, madeira * 0.5), (0.37, madeira * 0.4)), 0.6)
    t = tempo(0.4)
    descida = seno(np.linspace(2400, 500, len(t)), t) * queda(t, 11)
    salvar("Bonk_faisca1", suave(faiscas(0.4, 520, 3000) * queda(t, 7) + descida * 0.45), 0.55)


os.makedirs(SAIDA, exist_ok=True)
for nome_personagem in ("Kael", "Vargo"):
    personagem(nome_personagem, PERFIS[nome_personagem])
golpes_de_energia()
orbes(("Kael", "Vargo"))
# O Bonk vem depois para o sorteio dos ruídos não mudar os sons que já existiam.
personagem("Bonk", PERFIS["Bonk"])
orbes(("Bonk",))
golpes_do_bonk()


def golpes_da_iris():
    """Pancada do tacape no chão congelando tudo, e o redemoinho da nevasca."""
    t = tempo(0.7)
    baque = seno(70 * np.exp(-t * 6) + 45, t) * queda(t, 7) * 1.4
    pedra = normal(passa_baixa(ruido(len(t)), 900)) * queda(t, 14)
    salvar("Iris_pancada1", suave(misturar((0.0, vento_de_golpe(0.18, 500, 2600) * 0.5), (0.15, baque), (0.15, pedra * 0.8),
                                           (0.17, gelo(0.5, 90) * 0.7))), 0.8)
    t = tempo(1.0)
    rodando = passa_alta(passa_baixa(ruido(len(t)), 5000), 500) * (0.6 + 0.4 * seno(5, t))
    salvar("Iris_nevasca1", suave(normal(rodando) * np.sin(np.pi * t / 1.0) + gelo(1.0, 25) * 0.3), 0.5)


# A Iris vem por último para não mudar o sorteio dos sons que já existiam.
personagem("Iris", PERFIS["Iris"])
orbes(("Iris",))
golpes_da_iris()
