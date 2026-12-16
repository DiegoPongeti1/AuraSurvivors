"""Base para as peças do mapa de Natal: malha com cor e UV por vértice, primitivas e presentes.

Z é para cima. Cada vértice leva uma cor (multiplicada pela cor do material) e um UV:
U = fase do pisca-pisca (0..1), V = quanto balança no vento. Ver Assets/Shaders/Festive.shader.
"""
import math
import random

import bmesh
from mathutils import Matrix, Vector, noise

CIMA = Vector((0, 0, 1))

def V(x, y, z):
    return Vector((x, y, z))


def clamp(x, a=0.0, b=1.0):
    return max(a, min(b, x))


# ============================================================ malha com cor e UV por vértice

class Peca:
    def __init__(self, vento=None):
        self.verts, self.faces, self.face_mat, self.face_suave = [], [], [], []
        self.cores, self.uvs, self.mats = [], [], []
        self.vento = vento or (lambda v: 0.0)

    def add(self, verts, faces, mat, cor=1.0, fase=0.0, suave=True, vento=None):
        if mat not in self.mats:
            self.mats.append(mat)
        indice = self.mats.index(mat)
        base = len(self.verts)
        for v in verts:
            v = Vector(v)
            self.verts.append(v)
            c = cor(v) if callable(cor) else cor
            if isinstance(c, (int, float)):
                c = (c, c, c)
            self.cores.append((clamp(c[0]), clamp(c[1]), clamp(c[2])))
            f = fase(v) if callable(fase) else fase
            w = vento(v) if callable(vento) else (self.vento(v) if vento is None else vento)
            self.uvs.append((f, w))
        for f in faces:
            self.faces.append([base + i for i in f])
            self.face_mat.append(indice)
            self.face_suave.append(suave)
        return base

    # ------------------------------------------------ primitivas

    def tubo(self, pontos, raios, mat, seg=8, cor=1.0, tampas=True, suave=True, fase=0.0, achatar=1.0, lado=None):
        n = len(pontos)
        if not isinstance(raios, (list, tuple)):
            raios = [raios] * n
        verts, faces = [], []
        ref = None
        for i, c in enumerate(pontos):
            d = (pontos[min(i + 1, n - 1)] - pontos[max(i - 1, 0)]).normalized()
            if ref is None:
                ref = (lado if lado is not None else d.orthogonal()).normalized()
            ref = (ref - d * ref.dot(d)).normalized()
            outro = d.cross(ref)
            for s in range(seg):
                a = 2 * math.pi * s / seg
                verts.append(c + ref * math.cos(a) * raios[i] + outro * math.sin(a) * raios[i] * achatar)
        for i in range(n - 1):
            a, b = i * seg, (i + 1) * seg
            for s in range(seg):
                faces.append([a + s, a + (s + 1) % seg, b + (s + 1) % seg, b + s])
        if tampas:
            faces.append(list(range(seg))[::-1])
            faces.append([(n - 1) * seg + s for s in range(seg)])
        return self.add(verts, faces, mat, cor, fase, suave)

    def esfera(self, c, r, mat, seg=12, aneis=8, cor=1.0, suave=True, fase=0.0, giro=None):
        rx, ry, rz = (r, r, r) if isinstance(r, (int, float)) else r
        verts = [V(0, 0, -rz)]
        for j in range(1, aneis):
            fi = -math.pi / 2 + math.pi * j / aneis
            for s in range(seg):
                a = 2 * math.pi * s / seg
                verts.append(V(math.cos(fi) * math.cos(a) * rx, math.cos(fi) * math.sin(a) * ry, math.sin(fi) * rz))
        verts.append(V(0, 0, rz))
        if giro is not None:
            verts = [giro @ v for v in verts]
        verts = [c + v for v in verts]
        faces = []
        topo = len(verts) - 1
        for s in range(seg):
            faces.append([0, 1 + (s + 1) % seg, 1 + s])
        for j in range(aneis - 2):
            a, b = 1 + j * seg, 1 + (j + 1) * seg
            for s in range(seg):
                faces.append([a + s, a + (s + 1) % seg, b + (s + 1) % seg, b + s])
        ultimo = 1 + (aneis - 2) * seg
        for s in range(seg):
            faces.append([ultimo + s, ultimo + (s + 1) % seg, topo])
        return self.add(verts, faces, mat, cor, fase, suave)

    def caixa(self, c, tam, mat, giro=0.0, cor=1.0, inclina=None):
        sx, sy, sz = (t / 2 for t in tam)
        m = Matrix.Rotation(giro, 3, "Z")
        if inclina is not None:
            m = m @ inclina
        cantos = [V(x, y, z) for z in (-sz, sz) for y in (-sy, sy) for x in (-sx, sx)]
        verts = [c + m @ p for p in cantos]
        faces = [[0, 2, 3, 1], [4, 5, 7, 6], [0, 1, 5, 4], [2, 6, 7, 3], [0, 4, 6, 2], [1, 3, 7, 5]]
        return self.add(verts, faces, mat, cor, 0.0, False)

    def cilindro(self, c, r_baixo, r_cima, altura, mat, lados=16, cor=1.0, suave=True, chanfro=0.0):
        """Cilindro (ou tronco de cone) em pé, com chanfro opcional na borda de cima."""
        aneis = [(0.0, r_baixo), (altura - chanfro, r_cima)]
        if chanfro > 0:
            aneis.append((altura, r_cima - chanfro))
        verts = []
        for z, r in aneis:
            for s in range(lados):
                a = 2 * math.pi * s / lados
                verts.append(c + V(math.cos(a) * r, math.sin(a) * r, z))
        faces = []
        for i in range(len(aneis) - 1):
            a, b = i * lados, (i + 1) * lados
            for s in range(lados):
                faces.append([a + s, a + (s + 1) % lados, b + (s + 1) % lados, b + s])
        faces.append(list(range(lados))[::-1])
        faces.append([(len(aneis) - 1) * lados + s for s in range(lados)])
        return self.add(verts, faces, mat, cor, 0.0, suave)

    def estrela(self, c, externo, interno, pontas, espessura, mat, frente=None, cor=1.0, fase=0.0, alterna=None):
        """Estrela facetada: as pontas no plano, o miolo saltado para a frente e para trás."""
        frente = (frente or V(0, -1, 0)).normalized()
        cima = CIMA if abs(frente.dot(CIMA)) < 0.9 else V(1, 0, 0)
        lado = cima.cross(frente).normalized()
        cima = frente.cross(lado).normalized()
        borda = []
        for k in range(pontas * 2):
            a = math.pi / 2 + math.pi * k / pontas
            r = externo if k % 2 == 0 else interno
            if alterna and k % 2 == 0 and (k // 2) % 2 == 1:
                r = externo * alterna
            borda.append(c + (cima * math.sin(a) + lado * math.cos(a)) * r)
        verts = borda + [c + frente * espessura, c - frente * espessura]
        n = len(borda)
        faces = []
        for k in range(n):
            faces.append([k, (k + 1) % n, n])
            faces.append([(k + 1) % n, k, n + 1])
        return self.add(verts, faces, mat, cor, fase, False)

    def bipiramide(self, c, raio, alto_cima, alto_baixo, mat, lados=6, cor=1.0, fase=0.0, giro=0.0):
        verts = [c + V(math.cos(giro + 2 * math.pi * s / lados) * raio,
                       math.sin(giro + 2 * math.pi * s / lados) * raio, 0) for s in range(lados)]
        verts += [c + V(0, 0, alto_cima), c - V(0, 0, alto_baixo)]
        faces = []
        for s in range(lados):
            faces.append([s, (s + 1) % lados, lados])
            faces.append([(s + 1) % lados, s, lados + 1])
        return self.add(verts, faces, mat, cor, fase, False)


# ============================================================ peças comuns

def presente(p, centro, tam, giro, papel, fita, rng, laco=True):
    """Caixa embrulhada: papel, duas fitas cruzadas e um laço com duas alças e duas pontas."""
    sx, sy, sz = tam
    base = centro.copy()
    c = base + V(0, 0, sz / 2)
    sombra = lambda v: 0.80 + 0.20 * clamp((v.z - base.z) / sz)
    p.caixa(c, (sx, sy, sz), papel, giro, sombra)
    # Tampa um pouco mais larga, como as caixas de presente.
    p.caixa(c + V(0, 0, sz * 0.40), (sx * 1.04, sy * 1.04, sz * 0.2), papel, giro, 1.0)
    larg = min(sx, sy) * 0.16
    p.caixa(c + V(0, 0, 0.002), (sx * 1.06, larg, sz * 1.04), fita, giro, sombra)
    p.caixa(c + V(0, 0, 0.002), (larg, sy * 1.06, sz * 1.04), fita, giro, sombra)
    if not laco:
        return
    topo = base + V(0, 0, sz * 1.02)
    m = Matrix.Rotation(giro, 3, "Z")
    tamanho = min(sx, sy) * 0.30
    for lado in (-1, 1):
        # Alça: gota achatada num plano quase vertical.
        caminho = []
        for k in range(11):
            t = k / 10
            a = math.pi * t
            x = lado * tamanho * (0.15 + 0.85 * math.sin(a) ** 0.8) * (1 - 0.1 * t)
            z = tamanho * 0.75 * math.sin(a) * (0.5 + 0.5 * t) + 0.01
            caminho.append(topo + m @ V(x, (t - 0.5) * tamanho * 0.25, z))
        p.tubo(caminho, larg * 0.32, fita, 6, cor=lambda v: 0.85 + 0.15 * clamp((v.z - topo.z) / tamanho), achatar=0.35,
               lado=m @ V(0, 1, 0), tampas=False)
        # Ponta solta caindo pela caixa.
        ponta = [topo + m @ V(lado * tamanho * 0.1, -tamanho * 0.1, 0.01),
                 topo + m @ V(lado * tamanho * 0.45, -tamanho * 0.55, -0.01),
                 topo + m @ V(lado * tamanho * 0.65, -tamanho * 0.85, -sz * 0.18)]
        p.tubo(ponta, [larg * 0.30, larg * 0.28, larg * 0.22], fita, 5, cor=0.85, achatar=0.25)
    p.esfera(topo + V(0, 0, larg * 0.25), (larg * 0.45, larg * 0.45, larg * 0.35), fita, 8, 6, 0.95)


def base_redonda(p, raio, mat, altura=0.10):
    """Tablado redondo e baixo, com a borda arredondada."""
    lados = 48
    aneis = [(0.0, raio), (altura * 0.75, raio), (altura, raio - altura * 0.35), (altura, 0.0)]
    verts = []
    for z, r in aneis[:-1]:
        for s in range(lados):
            a = 2 * math.pi * s / lados
            verts.append(V(math.cos(a) * r, math.sin(a) * r, z))
    verts.append(V(0, 0, altura))
    faces = []
    for i in range(2):
        a, b = i * lados, (i + 1) * lados
        for s in range(lados):
            faces.append([a + s, a + (s + 1) % lados, b + (s + 1) % lados, b + s])
    centro = len(verts) - 1
    for s in range(lados):
        faces.append([2 * lados + s, 2 * lados + (s + 1) % lados, centro])
    faces.append(list(range(lados))[::-1])
    p.add(verts, faces, mat, lambda v: 0.86 + 0.14 * clamp(v.z / altura), 0.0, True)


def monte_de_neve(p, raio, mat, altura=0.16, semente=0):
    """Base de neve fofa: um disco abaulado e calombento."""
    aneis, lados = 10, 56
    verts = []
    for j in range(aneis + 1):
        t = j / aneis
        for s in range(lados):
            a = 2 * math.pi * s / lados
            r = raio * (1 - t) * (1 + 0.05 * noise.noise(V(math.cos(a) * 2.3, math.sin(a) * 2.3, semente)))
            z = altura * (1 - (1 - t) ** 2.2) * 0.9 + altura * 0.1
            z += 0.035 * noise.noise(V(math.cos(a) * r * 2.1, math.sin(a) * r * 2.1, semente + 7)) * (1 - t * 0.5)
            if j == 0:
                z = 0.0
            verts.append(V(math.cos(a) * r, math.sin(a) * r, z))
    faces = []
    for j in range(aneis):
        a, b = j * lados, (j + 1) * lados
        for s in range(lados):
            faces.append([a + s, a + (s + 1) % lados, b + (s + 1) % lados, b + s])
    p.add(verts, faces, mat, lambda v: 0.82 + 0.18 * clamp(v.z / altura), 0.0, True)


def presentes_em_volta(p, rng, cores, raio_min, raio_max, quantos, altura_chao, tronco=0.2):
    """Espalha presentes de tamanhos variados em volta do tronco, sem um entrar no outro."""
    postos = []
    tentativas = 0
    while len(postos) < quantos and tentativas < 400:
        tentativas += 1
        a = rng.uniform(0, 2 * math.pi)
        r = rng.uniform(raio_min, raio_max)
        sx, sy = rng.uniform(0.26, 0.42), rng.uniform(0.24, 0.38)
        sz = rng.uniform(0.18, 0.34)
        c = V(math.cos(a) * r, math.sin(a) * r, altura_chao)
        raio_caixa = math.hypot(sx, sy) / 2
        if any((c - q).length < raio_caixa + rq + 0.02 for q, rq in postos):
            continue
        if c.length < tronco + raio_caixa:
            continue
        postos.append((c, raio_caixa))
        papel, fita = cores[len(postos) % len(cores)]
        presente(p, c, (sx, sy, sz), rng.uniform(-0.5, 0.5) + a, papel, fita, rng)
    # Um presente menor empilhado num dos maiores.
    if postos:
        c, rq = max(postos, key=lambda x: x[1])
        papel, fita = cores[0]
        presente(p, c + V(0, 0, 0.0), (0.2, 0.18, 0.16), rng.uniform(0, 3), fita, papel, rng)
