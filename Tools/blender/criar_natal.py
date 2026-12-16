"""Árvores de Natal do mapa de neve, feitas a partir da arte de referência (Referencias/arvores.png).

Uso: blender --background --factory-startup --python criar_natal.py -- <pasta_do_projeto> [pasta_das_previas]

Três árvores:
  ArvoreTradicional  pinheiro de verdade: galhos em andares, agulhas serrilhadas, bolas, festão prateado,
                     pisca-pisca, estrela dourada e presentes numa base branca.
  ArvoreModerna      cone facetado em andares verde-azulados, fitas de neon em espiral, flocos de neve
                     colados nas faces, gemas facetadas e presentes.
  ArvoreGelada       pinheiro carregado de neve, pingentes de gelo, cristais e estrelas que brilham,
                     estrela de gelo no topo e presentes gelados sobre um monte de neve.

Z é para cima. Cada vértice leva uma cor (sombra e variação, multiplicada pela cor do material) e um UV:
U = fase do pisca-pisca (0..1), V = quanto balança no vento. Ver Assets/Shaders/Festive.shader.
"""
import json
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector, noise

ARGS = sys.argv[sys.argv.index("--") + 1:]
PROJETO = ARGS[0]
PREVIAS = ARGS[1] if len(ARGS) > 1 else None
SAIDA = os.path.join(PROJETO, "Assets", "Models", "Natal")

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from natal_base import CIMA, Peca, V, base_redonda, clamp, monte_de_neve, presente, presentes_em_volta  # noqa: E402
import natal_pecas  # noqa: E402


# ============================================================ pinheiro de verdade (tradicional e gelado)

TOPO_COPA, BASE_COPA = 4.40, 0.80


def raio_da_copa(z, rmax):
    t = clamp((z - BASE_COPA) / (TOPO_COPA - BASE_COPA))
    return rmax * (1 - t) ** 1.08 + 0.04


def fronde(p, raiz, rumo, comprimento, largura, mat, cor_fn, dentes=7, queda=0.22, levanta=0.10, neve=None):
    """Raminho de agulhas: uma nervura com dentes serrilhados dos dois lados, em V, caindo na ponta.
    Devolve a ponta. neve = material da camada de neve por cima (ou None)."""
    lado = rumo.cross(CIMA)
    lado = lado.normalized() if lado.length > 1e-4 else V(1, 0, 0)
    cima = lado.cross(rumo).normalized()
    n = dentes * 2 + 1

    def eixo(t):
        return (raiz + rumo * comprimento * t - cima * queda * comprimento * t * t
                + cima * levanta * comprimento * max(0.0, t - 0.75) / 0.25)

    def larg(t):
        return largura * min(1.0, t * 5 + 0.25) * (1 - t ** 1.7)

    espinha, esq, dir_ = [], [], []
    for i in range(n):
        t = i / (n - 1)
        e = eixo(t)
        w = larg(t)
        espinha.append(e + cima * w * 0.18)
        if i % 2 == 0:  # dente: comprido, puxado para a ponta e caindo
            avanco = rumo * w * 0.55
            esq.append(e + lado * w + avanco - cima * w * 0.55)
            dir_.append(e - lado * w + avanco - cima * w * 0.55)
        else:           # entalhe
            esq.append(e + lado * w * 0.42 + cima * w * 0.05)
            dir_.append(e - lado * w * 0.42 + cima * w * 0.05)
    verts = espinha + esq + dir_
    faces = []
    for i in range(n - 1):
        faces.append([i, i + 1, n + i + 1, n + i])
        faces.append([i, 2 * n + i, 2 * n + i + 1, i + 1])
    p.add(verts, faces, mat, cor_fn, 0.0, True)

    if neve:
        # Neve assentada por cima: uma almofada calombenta que cobre o miolo e deixa os dentes de fora.
        m = 9
        topo, borda_e, borda_d = [], [], []
        for i in range(m):
            t = 0.04 + 0.86 * i / (m - 1)
            e = eixo(t)
            w = larg(t) * 0.96
            bolo = 0.55 + 0.45 * abs(noise.noise(e * 7.0))
            topo.append(e + cima * (w * 0.30 + 0.040 * bolo + 0.014))
            borda_e.append(e + lado * w * (0.85 + 0.2 * noise.noise(e * 9.0)) + cima * 0.010)
            borda_d.append(e - lado * w * (0.85 + 0.2 * noise.noise(e * 9.0 + V(3, 0, 0))) + cima * 0.010)
        verts = topo + borda_e + borda_d
        faces = []
        for i in range(m - 1):
            faces.append([i, i + 1, m + i + 1, m + i])
            faces.append([i, 2 * m + i, 2 * m + i + 1, i + 1])
        p.add(verts, faces, neve, lambda v: 1.0, 0.0, True)
    return eixo(1.0)


def galho(p, origem, angulo, comprimento, rng, mat, cor_fn, neve=None, pontas=None):
    """Um galho: raminho principal e raminhos laterais alternados, mais curtos perto da ponta."""
    sobe = rng.uniform(-0.05, 0.12)
    rumo = V(math.cos(angulo), math.sin(angulo), sobe).normalized()
    lado = rumo.cross(CIMA).normalized()
    largura = 0.17 + comprimento * 0.13
    ponta = fronde(p, origem, rumo, comprimento, largura, mat, cor_fn, 8, rng.uniform(0.16, 0.26), 0.12, neve)
    # Raminhos pendurados por baixo do galho: enchem o vão entre um andar e outro.
    for t in (0.45, 0.75):
        if comprimento < 0.35:
            break
        ponto = origem + rumo * comprimento * t - V(0, 0, 0.2 * comprimento * t * t + 0.02)
        desce = (rumo * 0.75 + V(0, 0, -0.65) + lado * rng.uniform(-0.3, 0.3)).normalized()
        fronde(p, ponto, desce, comprimento * (0.42 - 0.12 * t), largura * 0.85, mat, cor_fn, 6, 0.05, 0.25, neve)
    if pontas is not None:
        pontas.append((ponta, rumo))
    laterais = 2 if comprimento > 0.5 else 1
    for k in range(laterais):
        t = 0.30 + 0.38 * k / max(1, laterais - 1) if laterais > 1 else 0.45
        for s in (-1, 1):
            tt = t + (0.06 if s > 0 else 0.0)
            ponto = origem + rumo * comprimento * tt - V(0, 0, 0.2 * comprimento * tt * tt)
            dir_lat = (rumo * 0.55 + lado * s * 0.83 + V(0, 0, rng.uniform(-0.12, 0.05))).normalized()
            comp_lat = comprimento * (0.58 * (1 - tt) + 0.20)
            pl = fronde(p, ponto, dir_lat, comp_lat, largura * 0.85, mat, cor_fn, 6, 0.20, 0.10, neve)
            if pontas is not None and comp_lat > 0.25:
                pontas.append((pl, dir_lat))


def pinheiro_de_natal(p, rng, rmax, agulha, miolo, casca, neve=None):
    """Tronco, cone escuro por dentro (para não ver o céu entre os galhos) e os andares de galhos.
    Devolve as pontas dos galhos (para pendurar gelo)."""
    p.tubo([V(0, 0, -0.05), V(0, 0, 0.6), V(0, 0, 2.4), V(0, 0, TOPO_COPA + 0.10)], [0.15, 0.13, 0.08, 0.02], casca, 10,
           cor=lambda v: 0.75 + 0.25 * noise.noise(v * 9) ** 2)
    # Miolo escuro: cone de faces viradas para fora.
    lados = 14
    verts = []
    for j, z in enumerate((BASE_COPA + 0.05, 1.5, 2.5, 3.4, TOPO_COPA - 0.05)):
        r = raio_da_copa(z, rmax) * 0.50
        for s in range(lados):
            a = 2 * math.pi * (s + 0.5 * j) / lados
            verts.append(V(math.cos(a) * r, math.sin(a) * r, z))
    verts.append(V(0, 0, TOPO_COPA + 0.12))
    faces = []
    for j in range(4):
        a, b = j * lados, (j + 1) * lados
        for s in range(lados):
            faces.append([a + s, a + (s + 1) % lados, b + (s + 1) % lados, b + s])
    for s in range(lados):
        faces.append([4 * lados + s, 4 * lados + (s + 1) % lados, 5 * lados])
    faces.append(list(range(lados))[::-1])
    p.add(verts, faces, miolo, lambda v: 0.75 + 0.25 * noise.noise(v * 4.0), 0.0, True)

    pontas = []
    andares = 21
    for i in range(andares):
        t = i / (andares - 1)
        z = BASE_COPA + 0.08 + (TOPO_COPA - BASE_COPA - 0.32) * t ** 0.95
        comprimento = raio_da_copa(z, rmax) * rng.uniform(0.92, 1.05)
        quantos = max(6, int(round(5 + comprimento * 6.5)))
        giro = rng.uniform(0, 2 * math.pi)
        for k in range(quantos):
            a = giro + 2 * math.pi * k / quantos + rng.uniform(-0.18, 0.18)
            raiz = V(math.cos(a) * 0.08, math.sin(a) * 0.08, z + rng.uniform(-0.06, 0.06))
            galho(p, raiz, a, comprimento * rng.uniform(0.85, 1.05), rng, agulha, p.cor_agulha, neve, pontas)
    # Broto do topo: alguns raminhos subindo.
    for k in range(5):
        a = 2 * math.pi * k / 5
        rumo = V(math.cos(a) * 0.35, math.sin(a) * 0.35, 1.0).normalized()
        fronde(p, V(0, 0, TOPO_COPA - 0.25), rumo, 0.32, 0.09, agulha, p.cor_agulha, 6, 0.05, 0.0, neve)
    return pontas


def no_envelope(rng, rmax, z_de, z_ate, fundo=(0.88, 1.0)):
    z = rng.uniform(z_de, z_ate)
    a = rng.uniform(0, 2 * math.pi)
    r = raio_da_copa(z, rmax) * rng.uniform(*fundo)
    return V(math.cos(a) * r, math.sin(a) * r, z), a


def espalhar(rng, rmax, quantos, distancia, z_de=0.85, z_ate=4.0, fundo=(0.88, 1.0), ja=None):
    """Pontos na casca da copa, longe uns dos outros (e dos já usados)."""
    pontos = []
    usados = list(ja or [])
    tentativas = 0
    while len(pontos) < quantos and tentativas < quantos * 60:
        tentativas += 1
        # Mais pontos embaixo, onde a copa é maior.
        z = z_de + (z_ate - z_de) * (1 - math.sqrt(rng.random()))
        q, a = no_envelope(rng, rmax, z, z, fundo)
        if all((q - u).length > distancia for u in usados):
            pontos.append((q, a))
            usados.append(q)
    return pontos


def bola(p, q, a, raio, mat, tampa_mat, rng):
    """Bola de Natal pendurada: esfera, tampinha e argola."""
    c = q - V(0, 0, raio * 0.6)
    p.esfera(c, raio, mat, 14, 10, lambda v: 0.62 + 0.38 * clamp((v.z - c.z) / raio * 0.5 + 0.5))
    p.cilindro(c + V(0, 0, raio * 0.86), raio * 0.30, raio * 0.26, raio * 0.28, tampa_mat, 8, 0.9)
    argola = [c + V(math.cos(t) * raio * 0.14, 0, raio * 1.22 + math.sin(t) * raio * 0.14)
              for t in [k * math.pi / 5 for k in range(-0, 6)]]
    p.tubo(argola, raio * 0.04, tampa_mat, 4, 0.8, tampas=False)


def pisca(p, rng, rmax, quantos, mat, z_de=0.75, z_ate=4.15, raio=0.024, ja=None):
    """Pisca-pisca: lâmpadas espalhadas pela copa, cada uma com a sua fase."""
    for q, a in espalhar(rng, rmax, quantos, 0.16, z_de, z_ate, (0.82, 1.02), ja):
        fase = rng.random()
        p.esfera(q, raio, mat, 6, 4, 1.0, True, fase)


def festao(p, rng, rmax, mat, alturas, voltas=1.0, caimento=0.16, laços=5):
    """Festão prateado em guirlandas: caído entre pontos presos na copa, descendo em diagonal."""
    for h0 in alturas:
        giro = rng.uniform(0, 2 * math.pi)
        amostras = 220
        caminho = []
        for k in range(amostras + 1):
            u = k / amostras
            ang = giro + 2 * math.pi * voltas * u
            z = h0 - 0.22 * u - caimento * math.sin(math.pi * (u * laços) % math.pi) ** 1.5
            r = raio_da_copa(z, rmax) * 0.96 + 0.03
            caminho.append(V(math.cos(ang) * r, math.sin(ang) * r, z))
        p.tubo(caminho, 0.009, mat, 4, 0.85, tampas=False)
        # Fios do festão: tirinhas finas para todo lado em volta do cordão.
        verts, faces = [], []
        for k in range(0, len(caminho) - 1):
            c = caminho[k]
            d = (caminho[k + 1] - c).normalized()
            for f in range(7):
                rnd = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1)))
                rnd = (rnd - d * rnd.dot(d))
                if rnd.length < 1e-3:
                    continue
                rnd.normalize()
                ponta = c + rnd * rng.uniform(0.030, 0.052) + V(0, 0, -0.006)
                base = len(verts)
                verts += [c + d * 0.006, c - d * 0.006, ponta]
                faces.append([base, base + 1, base + 2])
        p.add(verts, faces, mat, lambda v: 0.75 + 0.25 * abs(noise.noise(v * 31)), lambda v: abs(noise.noise(v * 13)) % 1.0)


def arvore_tradicional():
    rng = random.Random(7)
    rmax = 1.55
    p = Peca(vento=lambda v: clamp(math.hypot(v.x, v.y) / rmax) * clamp((v.z - 0.5) / 3.5) * 0.35)

    def cor_agulha(v):
        r = math.hypot(v.x, v.y) / max(0.2, raio_da_copa(v.z, rmax))
        luz = 0.42 + 0.58 * clamp(r) ** 1.4
        n = noise.noise(v * 3.1) * 0.10
        # Pontas novas puxando para o verde-amarelado.
        ponta = clamp((r - 0.82) / 0.2)
        return (luz + n + 0.10 * ponta, luz + n + 0.06 * ponta, luz * 0.92 + n - 0.05 * ponta)
    p.cor_agulha = cor_agulha

    base_redonda(p, 1.70, "base_branca", 0.10)
    pinheiro_de_natal(p, rng, rmax, "agulha", "agulha_miolo", "casca")

    bolas = espalhar(rng, rmax, 42, 0.40, 0.85, 3.85, (0.96, 1.03))
    cores = ["bola_vermelha", "bola_dourada", "bola_azul", "bola_verde", "bola_vermelha", "bola_dourada"]
    for i, (q, a) in enumerate(bolas):
        raio = rng.uniform(0.085, 0.105) * (1.0 if q.z < 3.0 else 0.82)
        bola(p, q, a, raio, cores[i % len(cores)], "ouro", rng)
    festao(p, rng, rmax, "festao", [1.30, 2.05, 2.80, 3.45], voltas=1.0, caimento=0.13, laços=5)
    pisca(p, rng, rmax, 170, "luz_quente", ja=[q for q, _ in bolas])
    # Estrela dourada no topo, de frente para quem olha a árvore.
    topo = V(0, 0, TOPO_COPA + 0.30)
    p.cilindro(V(0, 0, TOPO_COPA - 0.05), 0.03, 0.025, 0.22, "ouro", 8)
    p.estrela(topo, 0.30, 0.13, 5, 0.085, "estrela_ouro", V(0, -1, 0), lambda v: 0.85 + 0.15 * clamp((v.z - topo.z) * 3 + 0.5))
    presentes_em_volta(p, rng, [("papel_vermelho", "fita_dourada"), ("papel_dourado", "fita_vermelha"),
                                ("papel_azul", "fita_dourada"), ("papel_verde", "fita_dourada"),
                                ("papel_vermelho", "fita_dourada")], 0.75, 1.35, 7, 0.10)
    return p


def arvore_gelada():
    rng = random.Random(23)
    rmax = 1.50
    p = Peca(vento=lambda v: clamp(math.hypot(v.x, v.y) / rmax) * clamp((v.z - 0.5) / 3.5) * 0.25)

    def cor_agulha(v):
        r = math.hypot(v.x, v.y) / max(0.2, raio_da_copa(v.z, rmax))
        luz = 0.40 + 0.60 * clamp(r) ** 1.3
        n = noise.noise(v * 3.1) * 0.08
        # Geada nas pontas: o verde clareia para um azul esbranquiçado.
        geada = clamp((r - 0.75) / 0.25) * 0.35
        return (luz + n + geada, luz + n + geada, luz + n + geada * 1.2)
    p.cor_agulha = cor_agulha

    monte_de_neve(p, 1.70, "neve", 0.17, 3)
    pontas = pinheiro_de_natal(p, rng, rmax, "agulha_gelada", "agulha_gelada_miolo", "casca_fria", neve="neve")

    # Pingentes de gelo nas pontas dos galhos.
    for ponta, rumo in pontas:
        if rng.random() > 0.55 or ponta.z < 0.8:
            continue
        comp = rng.uniform(0.07, 0.20)
        base = ponta - V(0, 0, 0.02)
        p.tubo([base, base - V(0, 0, comp * 0.5), base - V(0, 0, comp)], [0.016, 0.009, 0.001], "gelo", 6,
               lambda v: 0.75 + 0.25 * clamp((v.z - base.z + comp) / comp))

    usados = []
    cristais = espalhar(rng, rmax, 26, 0.40, 0.9, 3.9, (0.90, 0.98))
    for i, (q, a) in enumerate(cristais):
        usados.append(q)
        alto = rng.uniform(0.22, 0.30)
        mat = "cristal_roxo" if i % 2 == 0 else "cristal_azul"
        c = q - V(0, 0, alto * 0.55)
        p.bipiramide(c, alto * 0.22, alto * 0.45, alto * 0.65, mat, 6, lambda v: 0.7 + 0.3 * clamp((v.z - c.z) / alto + 0.5),
                     rng.random(), rng.uniform(0, 1))
        p.tubo([c + V(0, 0, alto * 0.45), q + V(0, 0, 0.02)], 0.003, "prata", 3, 0.8, tampas=False)
    estrelas = espalhar(rng, rmax, 12, 0.45, 1.0, 3.7, (0.96, 1.02), usados)
    for q, a in estrelas:
        usados.append(q)
        frente = V(math.cos(a), math.sin(a), 0)
        p.estrela(q, rng.uniform(0.11, 0.14), 0.045, 6, 0.03, "estrela_gelo", frente, 1.0, rng.random())
    for i, (q, a) in enumerate(espalhar(rng, rmax, 12, 0.42, 0.9, 3.6, (0.90, 0.97), usados)):
        usados.append(q)
        bola(p, q, a, rng.uniform(0.06, 0.075), "bola_prata" if i % 2 == 0 else "bola_lilas", "prata", rng)
    pisca(p, rng, rmax, 150, "luz_fria", ja=usados)

    # Estrela de gelo: oito pontas, quatro compridas, brilhando.
    topo = V(0, 0, TOPO_COPA + 0.34)
    p.cilindro(V(0, 0, TOPO_COPA - 0.05), 0.025, 0.02, 0.24, "prata", 8)
    p.estrela(topo, 0.34, 0.08, 8, 0.07, "estrela_gelo", V(0, -1, 0), 1.0, 0.0, alterna=0.55)
    p.estrela(topo, 0.22, 0.06, 8, 0.05, "estrela_gelo", V(1, 0, 0), 1.0, 0.5, alterna=0.55)
    presentes_em_volta(p, rng, [("papel_gelo", "fita_prata"), ("papel_lilas", "fita_prata"),
                                ("papel_ciano", "fita_branca"), ("papel_gelo", "fita_branca")], 0.75, 1.30, 7, 0.12)
    return p


# ============================================================ árvore moderna (cone facetado)

def arvore_moderna():
    rng = random.Random(5)
    p = Peca(vento=lambda v: 0.0)
    lados = 10
    andares = []
    for i in range(6):
        zb = 0.62 + i * 0.56
        rb = 1.30 * (1 - i / 6.6)
        andares.append((zb, rb, zb + 0.86, rb * 0.36))

    base_redonda(p, 1.75, "base_branca", 0.10)
    p.cilindro(V(0, 0, 0.05), 0.17, 0.14, 0.75, "casca_moderna", 8, 1.0, False)

    def raio_poligono(r, a, giro):
        """Distância do centro até a face do prisma de 'lados' faces na direção a."""
        passo = 2 * math.pi / lados
        local = (a - giro) % passo - passo / 2
        return r * math.cos(math.pi / lados) / math.cos(local)

    faixas = ["neon_verde", "neon_rosa", "neon_amarelo", "neon_ciano", "neon_amarelo", "neon_amarelo"]
    for i, (zb, rb, zt, rt) in enumerate(andares):
        giro = i * 0.31
        ultimo = i == len(andares) - 1
        if ultimo:
            zt, rt = zb + 1.05, 0.0
        # Barra de baixo em zigue-zague: pontas descendo nas quinas.
        barra = []
        for k in range(lados * 2):
            a = giro + math.pi * k / lados
            if k % 2 == 0:
                barra.append(V(math.cos(a) * rb, math.sin(a) * rb, zb - 0.17))
            else:
                r = rb * 0.90
                barra.append(V(math.cos(a) * r, math.sin(a) * r, zb + 0.03))
        topo = [V(math.cos(giro + 2 * math.pi * k / lados) * rt, math.sin(giro + 2 * math.pi * k / lados) * rt, zt)
                for k in range(lados)]
        dentro = [V(math.cos(giro + math.pi * k / lados) * rb * 0.55, math.sin(giro + math.pi * k / lados) * rb * 0.55,
                    zb + 0.16) for k in range(lados * 2)]
        verts = barra + topo + dentro
        n2 = lados * 2
        faces = []
        for k in range(lados):
            c0, m0, c1 = 2 * k, 2 * k + 1, (2 * k + 2) % n2
            t0, t1 = n2 + k, n2 + (k + 1) % lados
            faces.append([c0, m0, t0])
            faces.append([m0, t1, t0])
            faces.append([m0, c1, t1])
        # Por baixo da saia (mais escura, vê-se quando a câmera está baixa).
        for k in range(n2):
            faces.append([k, n2 + lados + k, n2 + lados + (k + 1) % n2, (k + 1) % n2][::-1])
        cor = lambda v, zb=zb, zt=zt: 0.80 + 0.20 * clamp((v.z - zb) / max(0.1, zt - zb))
        p.add(verts, faces, "folha_moderna", cor, 0.0, False)
        p.add(dentro, [list(range(n2))], "folha_moderna_escura", 0.7, 0.0, False)

        # Fita de neon dando uma volta inclinada no andar.
        a0 = rng.uniform(0, 2 * math.pi)
        caminho = []
        for k in range(73):
            u = k / 72
            a = a0 + 2 * math.pi * u
            z = zb + 0.12 + 0.30 * u + 0.03 * math.sin(u * 6.28)
            s = clamp((z - zb) / (zt - zb))
            r_anel = rb * 0.95 + (rt - rb * 0.95) * s
            r = raio_poligono(r_anel, a, giro) + 0.025
            caminho.append(V(math.cos(a) * r, math.sin(a) * r, z))
        p.tubo(caminho, 0.030, faixas[i], 8, 1.0, True, True, rng.random())

        # Flocos de neve colados nas faces.
        for f in range(2 if i < 4 else 1):
            k = (i * 3 + f * 5) % lados
            a = giro + 2 * math.pi * (k + 0.5) / lados
            s = rng.uniform(0.45, 0.62)
            z = zb + 0.03 + (zt - zb - 0.03) * s
            r_anel = rb * 0.92 + (rt - rb * 0.92) * s
            centro = V(math.cos(a) * r_anel * math.cos(math.pi / lados), math.sin(a) * r_anel * math.cos(math.pi / lados), z)
            inclinacao = math.atan2(rb * 0.92 - rt, zt - zb)
            normal = V(math.cos(a) * math.cos(inclinacao), math.sin(a) * math.cos(inclinacao), math.sin(inclinacao))
            floco(p, centro + normal * 0.012, normal, 0.23 - i * 0.02, "floco")

        # Gemas penduradas nas pontas da barra.
        for k in range(0, lados, 2 if i < 3 else 3):
            if rng.random() < 0.35:
                continue
            a = giro + 2 * math.pi * k / lados
            q = V(math.cos(a) * rb * 0.98, math.sin(a) * rb * 0.98, zb - 0.17)
            mat = ["gema_rosa", "gema_dourada", "gema_azul"][(i + k) % 3]
            tam = rng.uniform(0.075, 0.095)
            c = q - V(0, 0, tam * 1.6)
            p.tubo([q, c + V(0, 0, tam)], 0.004, "ouro", 3, 0.8, tampas=False)
            p.cilindro(c + V(0, 0, tam * 0.85), tam * 0.25, tam * 0.20, tam * 0.25, "ouro", 6, 0.9, False)
            p.bipiramide(c, tam * 0.75, tam * 0.95, tam * 1.15, mat, 6, lambda v, c=c, t=tam: 0.7 + 0.3 * clamp((v.z - c.z) / t + 0.5),
                         0.0, rng.uniform(0, 1))

    topo_z = andares[-1][0] + 1.05
    estrela_c = V(0, 0, topo_z + 0.26)
    p.cilindro(V(0, 0, topo_z - 0.08), 0.035, 0.03, 0.18, "ouro", 8, 1.0, False)
    p.estrela(estrela_c, 0.29, 0.13, 5, 0.10, "estrela_ouro", V(0, -1, 0),
              lambda v: 0.85 + 0.15 * clamp((v.z - estrela_c.z) * 3 + 0.5))
    presentes_em_volta(p, rng, [("papel_branco", "fita_dourada"), ("papel_verde_agua", "fita_dourada"),
                                ("papel_marinho", "fita_dourada"), ("papel_menta", "fita_dourada")], 0.95, 1.45, 6, 0.10)
    return p


def floco(p, centro, normal, tamanho, mat):
    """Floco de neve chato de seis braços, cada um com dois pares de raminhos."""
    cima = CIMA - normal * CIMA.dot(normal)
    cima = cima.normalized() if cima.length > 1e-3 else V(0, 1, 0)
    lado = normal.cross(cima)
    esp = tamanho * 0.08

    def barra(a, b, larg):
        d = (b - a).normalized()
        w = normal.cross(d) * larg / 2
        verts = [a - w, a + w, b + w, b - w, a - w + normal * esp, a + w + normal * esp, b + w + normal * esp,
                 b - w + normal * esp]
        faces = [[4, 5, 6, 7], [0, 3, 2, 1], [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7]]
        p.add(verts, faces, mat, 1.0, 0.0, False)

    for k in range(6):
        a = math.pi / 2 + k * math.pi / 3
        d = cima * math.sin(a) + lado * math.cos(a)
        fim = centro + d * tamanho
        barra(centro, fim, tamanho * 0.12)
        for t, comp in ((0.45, 0.42), (0.72, 0.28)):
            m = centro + d * tamanho * t
            for s in (-1, 1):
                b = a + s * math.pi / 3.2
                d2 = cima * math.sin(b) + lado * math.cos(b)
                barra(m, m + d2 * tamanho * comp, tamanho * 0.09)


# ============================================================ materiais

def cor(nome, base, sombra="#5a6a9a", emissao="#000000", brilho=0.0, vento=0.0, dupla=False, pulso=0.0, borda="#000000"):
    return {"name": nome, "color": base, "shade": sombra, "emission": emissao, "gloss": brilho, "wind": vento,
            "twoSided": dupla, "pulse": pulso, "rim": borda}


CORES = [
    cor("agulha", "#3f8a3c", "#3f5f86", vento=0.18, dupla=True, borda="#2a4a30"),
    cor("agulha_miolo", "#173d26", "#2f4a6a"),
    cor("agulha_gelada", "#3a7a66", "#5a7aa8", vento=0.14, dupla=True, borda="#5a8aa8"),
    cor("agulha_gelada_miolo", "#1a3c34", "#34507a"),
    cor("casca", "#6a442c", "#6a5878"), cor("casca_fria", "#5c4434", "#5a5f88"),
    cor("casca_moderna", "#6b4a32", "#6a5878"),
    cor("base_branca", "#eef1f4", "#9aa6c8", brilho=0.25),
    cor("neve", "#f4f8ff", "#9cb2e0", brilho=0.15, dupla=True, borda="#bfe0ff"),
    cor("bola_vermelha", "#c8121f", "#6a1a40", brilho=1.0, borda="#ff8a8a"),
    cor("bola_dourada", "#e0a52a", "#8a5a40", brilho=1.0, borda="#fff0a0"),
    cor("bola_azul", "#2350b8", "#2a2a6a", brilho=1.0, borda="#9ac0ff"),
    cor("bola_verde", "#2d8a62", "#2a4a5a", brilho=1.0, borda="#a0ffd0"),
    cor("bola_prata", "#d4dcef", "#7a86b8", brilho=1.0, borda="#ffffff"),
    cor("bola_lilas", "#b9a4ea", "#6a5aa0", brilho=1.0, borda="#e8dcff"),
    cor("ouro", "#d9a63a", "#8a5a40", brilho=0.8), cor("prata", "#cfd6e4", "#7a86a8", brilho=0.8),
    cor("estrela_ouro", "#ffc93a", "#b07a30", "#7a4a00", brilho=1.0, pulso=0.15),
    cor("estrela_gelo", "#bff0ff", "#7ab0e0", "#3aa8e0", brilho=1.0, pulso=0.35),
    cor("festao", "#d6dde8", "#7a86a8", "#1a1e26", brilho=1.0, pulso=0.6, dupla=True),
    cor("luz_quente", "#fff0b0", "#fff0b0", "#ffb640", pulso=0.6),
    cor("luz_fria", "#fff4d0", "#fff4d0", "#ffc860", pulso=0.6),
    cor("gelo", "#c8eeff", "#7ab4e0", "#1a4a6a", brilho=1.0, borda="#ffffff"),
    cor("cristal_roxo", "#b48cff", "#6a4ab0", "#5a2ab0", brilho=1.0, pulso=0.4),
    cor("cristal_azul", "#8fd6ff", "#4a80c0", "#1a70b0", brilho=1.0, pulso=0.4),
    cor("folha_moderna", "#2f9e83", "#2e5a7a", brilho=0.2, borda="#7affd8"),
    cor("folha_moderna_escura", "#1c5a52", "#243a5a"),
    cor("neon_amarelo", "#fff6b0", "#fff6b0", "#ffd640", pulso=0.25),
    cor("neon_ciano", "#c8ffff", "#c8ffff", "#30e0f0", pulso=0.25),
    cor("neon_rosa", "#ffd0f4", "#ffd0f4", "#e050d0", pulso=0.25),
    cor("neon_verde", "#d0ffe0", "#d0ffe0", "#40f0a0", pulso=0.25),
    cor("floco", "#d8f6ff", "#9ac8e8", "#30586a", brilho=0.4),
    cor("gema_rosa", "#ec8fc0", "#8a4a8a", "#3a0a2a", brilho=1.0),
    cor("gema_dourada", "#e8b04a", "#8a5a3a", "#3a2000", brilho=1.0),
    cor("gema_azul", "#5fd0d8", "#2a6a8a", "#0a2a3a", brilho=1.0),
    cor("papel_vermelho", "#c81e2a", "#6a2a4a", brilho=0.3), cor("papel_dourado", "#e2b048", "#8a6a4a", brilho=0.4),
    cor("papel_azul", "#2a4f9e", "#2a2a5a", brilho=0.3), cor("papel_verde", "#2f7d4a", "#2a4a5a", brilho=0.3),
    cor("papel_branco", "#f0f2f4", "#9aa2c0", brilho=0.3), cor("papel_verde_agua", "#3aa892", "#2a5a6a", brilho=0.3),
    cor("papel_marinho", "#1f4a6e", "#1a2a4a", brilho=0.3), cor("papel_menta", "#8fd8c4", "#4a8a9a", brilho=0.3),
    cor("papel_gelo", "#8fd0f0", "#4a80b0", "#0a2a3a", brilho=0.5), cor("papel_lilas", "#a88ce8", "#5a4a9a", "#1a0a3a", brilho=0.5),
    cor("papel_ciano", "#b8f0ff", "#6aa0c8", "#0a2a3a", brilho=0.5),
    cor("fita_dourada", "#f0c050", "#9a6a3a", brilho=0.9), cor("fita_vermelha", "#d02030", "#6a2040", brilho=0.8),
    cor("fita_prata", "#e8eef8", "#8a96b8", brilho=0.9), cor("fita_branca", "#ffffff", "#a0b0d0", brilho=0.7),
]
CORES += [c for c in natal_pecas.CORES if c["name"] not in {d["name"] for d in CORES}]
CORES_POR_NOME = {c["name"]: c for c in CORES}

ARVORES = {
    "ArvoreTradicional": arvore_tradicional,
    "ArvoreModerna": arvore_moderna,
    "ArvoreGelada": arvore_gelada,
}
PECAS = dict(ARVORES, **natal_pecas.PECAS)


# ============================================================ exportação e prévias

def para_objeto(nome, peca):
    malha = bpy.data.meshes.new(nome)
    malha.from_pydata([tuple(v) for v in peca.verts], [], peca.faces)
    malha.polygons.foreach_set("material_index", peca.face_mat)
    malha.polygons.foreach_set("use_smooth", peca.face_suave)
    # Faces viradas para fora em todas as partes fechadas (o jogo esconde o lado de trás).
    bm = bmesh.new()
    bm.from_mesh(malha)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(malha)
    bm.free()
    for nome_mat in peca.mats:
        malha.materials.append(bpy.data.materials.get(nome_mat) or bpy.data.materials.new(nome_mat))
    malha.polygons.foreach_set("material_index", peca.face_mat)
    malha.polygons.foreach_set("use_smooth", peca.face_suave)
    uv = malha.uv_layers.new(name="fase_vento")
    cores = malha.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    for poligono in malha.polygons:
        for laco in poligono.loop_indices:
            i = malha.loops[laco].vertex_index
            uv.data[laco].uv = peca.uvs[i]
            c = peca.cores[i]
            cores.data[laco].color = (c[0], c[1], c[2], 1.0)
    malha.validate()
    malha.update()
    obj = bpy.data.objects.new(nome, malha)
    bpy.context.collection.objects.link(obj)
    return obj


def exportar(nome, peca):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    obj = para_objeto(nome, peca)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(SAIDA, nome + ".fbx"),
        use_selection=True,
        object_types={"MESH"},
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        colors_type="LINEAR",
        bake_anim=False,
    )
    print(f"PECA {nome}: {len(peca.verts)} vertices, {len(peca.faces)} faces")


def hex_rgb(h):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c]


def material_previa(nome):
    dados = CORES_POR_NOME[nome]
    mat = bpy.data.materials.new(nome)
    mat.use_nodes = True
    nos, ligar = mat.node_tree.nodes, mat.node_tree.links.new
    bsdf = nos["Principled BSDF"]
    atributo = nos.new("ShaderNodeVertexColor")
    atributo.layer_name = "Col"
    mistura = nos.new("ShaderNodeMix")
    mistura.data_type = "RGBA"
    mistura.blend_type = "MULTIPLY"
    mistura.inputs["Factor"].default_value = 1.0
    mistura.inputs[6].default_value = (*hex_rgb(dados["color"]), 1)
    ligar(atributo.outputs["Color"], mistura.inputs[7])
    ligar(mistura.outputs[2], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.85 - 0.6 * dados["gloss"]
    emissao = hex_rgb(dados["emission"])
    if max(emissao) > 0:
        bsdf.inputs["Emission Color"].default_value = (*emissao, 1)
        bsdf.inputs["Emission Strength"].default_value = 4.0
    return mat


def previas(objetos):
    cena = bpy.context.scene
    for motor in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
        try:
            cena.render.engine = motor
            break
        except TypeError:
            continue
    cena.render.resolution_x, cena.render.resolution_y = 1500, 900
    cena.view_settings.view_transform = "Standard"
    mundo = bpy.data.worlds.new("ceu")
    cena.world = mundo
    mundo.use_nodes = True
    mundo.node_tree.nodes["Background"].inputs[0].default_value = (0.62, 0.70, 0.82, 1)
    mundo.node_tree.nodes["Background"].inputs[1].default_value = 0.9
    sol = bpy.data.objects.new("sol", bpy.data.lights.new("sol", "SUN"))
    sol.data.energy = 3.2
    sol.rotation_euler = (math.radians(50), 0, math.radians(-35))
    cena.collection.objects.link(sol)
    chao = bpy.data.meshes.new("chao")
    chao.from_pydata([(-30, -30, 0), (30, -30, 0), (30, 30, 0), (-30, 30, 0)], [], [[0, 1, 2, 3]])
    obj_chao = bpy.data.objects.new("chao", chao)
    cena.collection.objects.link(obj_chao)
    m = bpy.data.materials.new("chao")
    m.diffuse_color = (0.85, 0.88, 0.92, 1)
    chao.materials.append(m)
    camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    cena.collection.objects.link(camera)
    cena.camera = camera
    camera.data.lens = 50

    def olhar(de, para):
        camera.location = de
        camera.rotation_euler = (Vector(para) - Vector(de)).to_track_quat("-Z", "Y").to_euler()

    arvores = [o for o in objetos if o.name in ARVORES]
    pecas = [o for o in objetos if o.name not in ARVORES]
    for o in pecas:
        o.hide_render = True
    if len(arvores) == 3:
        for i, obj in enumerate(arvores):
            obj.location.x = (i - 1) * 4.2
        olhar((0, -15.5, 3.4), (0, 0, 2.35))
        cena.render.filepath = os.path.join(PREVIAS, "natal_arvores.png")
        bpy.ops.render.render(write_still=True)
    for o in arvores:
        o.hide_render = True
    cena.render.resolution_x, cena.render.resolution_y = 640, 520
    quadros = []
    for obj in pecas:
        obj.hide_render = False
        cantos = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
        baixo = Vector((min(c.x for c in cantos), min(c.y for c in cantos), min(c.z for c in cantos)))
        alto = Vector((max(c.x for c in cantos), max(c.y for c in cantos), max(c.z for c in cantos)))
        meio = (baixo + alto) / 2
        tamanho = max((alto - baixo).length, 1.0)
        olhar(meio + Vector((0.55, -1.0, 0.55)).normalized() * tamanho * 1.25, meio)
        arquivo = os.path.join(PREVIAS, f"peca_{obj.name}.png")
        cena.render.filepath = arquivo
        bpy.ops.render.render(write_still=True)
        quadros.append((obj.name, arquivo))
        obj.hide_render = True
    # Folhas de contato 3x3.
    import numpy as np
    for folha in range(0, len(quadros), 9):
        grupo = quadros[folha:folha + 9]
        w, h = 640, 520
        tela = np.ones((h * 3, w * 3, 4), dtype=np.float32)
        for k, (nome, arquivo) in enumerate(grupo):
            img = bpy.data.images.load(arquivo)
            px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
            linha, coluna = 2 - k // 3, k % 3
            tela[linha * h:(linha + 1) * h, coluna * w:(coluna + 1) * w] = px
            bpy.data.images.remove(img)
        saida = bpy.data.images.new("folha", w * 3, h * 3, alpha=True)
        saida.pixels[:] = tela.ravel()
        saida.filepath_raw = os.path.join(PREVIAS, f"folha_{folha // 9 + 1}.png")
        saida.file_format = "PNG"
        saida.save()
        print("FOLHA", folha // 9 + 1, [n for n, _ in grupo])


FILTRO = set(ARGS[2].split(",")) if len(ARGS) > 2 and ARGS[2] else None
os.makedirs(SAIDA, exist_ok=True)
pecas = {nome: criar() for nome, criar in PECAS.items() if FILTRO is None or nome in FILTRO}
for nome_peca, peca in pecas.items():
    exportar(nome_peca, peca)
with open(os.path.join(SAIDA, "natal.materiais.json"), "w", encoding="utf-8") as arquivo:
    json.dump({"materials": CORES}, arquivo, indent=2)

if PREVIAS:
    os.makedirs(PREVIAS, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for nome in CORES_POR_NOME:
        material_previa(nome)
    objetos = [para_objeto(nome, peca) for nome, peca in pecas.items()]
    previas(objetos)
