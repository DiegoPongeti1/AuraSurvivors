"""Modela os inimigos (criaturas originais) e exporta FBX.

Uso: blender --background --factory-startup --python criar_inimigos.py -- <pasta_do_projeto> [pasta_das_previas]

Z é para cima e a criatura olha para -Y. Cada membro é um objeto separado, com a origem na
articulação, para o jogo animar girando a peça (bem mais leve que um esqueleto em hordas).
"""
import json
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector, noise

ARGS = sys.argv[sys.argv.index("--") + 1:]
PROJETO = ARGS[0]
PREVIAS = ARGS[1] if len(ARGS) > 1 else None  # pasta opcional para fotos de conferência
SAIDA = os.path.join(PROJETO, "Assets", "Models", "Enemies")


def V(x, y, z):
    return Vector((x, y, z))


# Materiais de superfície macia (neve, pano): sombreados lisos; o resto fica facetado.
LISOS = {"neve", "cachecol", "cachecol_cinza", "cartola", "balde", "olho", "olho_vermelho", "olho_laranja", "olho_roxo"}


class Peca:
    def __init__(self, nome, pivo=(0, 0, 0)):
        self.nome, self.pivo = nome, V(*pivo)
        self.verts, self.faces, self.face_mat, self.mats = [], [], [], []

    def add(self, verts, faces, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        base = len(self.verts)
        self.verts += [v - self.pivo for v in verts]
        for f in faces:
            self.faces.append([base + i for i in f])
            self.face_mat.append(self.mats.index(mat))

    def tubo(self, pontos, raios, mat, seg=7):
        pontos = [V(*p) for p in pontos]
        verts, faces = [], []
        for i, (p, r) in enumerate(zip(pontos, raios)):
            d = (pontos[min(i + 1, len(pontos) - 1)] - pontos[max(i - 1, 0)]).normalized()
            ref = V(1, 0, 0) if abs(d.x) < 0.9 else V(0, 1, 0)
            u = (ref - d * ref.dot(d)).normalized()
            w = d.cross(u)
            for s in range(seg):
                a = 2 * math.pi * s / seg
                verts.append(p + (u * math.cos(a) + w * math.sin(a)) * r)
        for i in range(len(pontos) - 1):
            a, b = i * seg, (i + 1) * seg
            for s in range(seg):
                faces.append([a + s, a + (s + 1) % seg, b + (s + 1) % seg, b + s])
        faces.append(list(range(seg))[::-1])
        faces.append([(len(pontos) - 1) * seg + s for s in range(seg)])
        self.add(verts, faces, mat)

    def bolha(self, centro, raios, mat, deforma=0.12, subdiv=2, semente=0):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
        verts = []
        for v in bm.verts:
            n = noise.noise(v.co * 1.9 + V(semente * 2.3, semente, -semente))
            p = v.co * (1.0 + n * deforma * 2.0)
            verts.append(V(*centro) + V(p.x * raios[0], p.y * raios[1], p.z * raios[2]))
        faces = [[v.index for v in f.verts] for f in bm.faces]
        bm.free()
        self.add(verts, faces, mat)


    def espinho(self, base, ponta, raio, mat, seg=5):
        """Cone de 'base' a 'ponta', um pouco mais grosso logo acima da base (cristal, dente, garra)."""
        a, b = V(*base), V(*ponta)
        self.tubo([tuple(a), tuple(a.lerp(b, 0.22)), tuple(b)], [raio * 0.8, raio, raio * 0.03], mat, seg)

    def anel(self, centro, raio, grossura, mat, achata=1.0, seg=14, lados=6, inclina=0.0):
        """Rosca deitada em volta do eixo Z (cachecol, aba, arame)."""
        verts, faces = [], []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            d = V(math.cos(a), math.sin(a), 0)
            for j in range(lados):
                b = 2 * math.pi * j / lados
                p = d * (raio + math.cos(b) * grossura) + V(0, 0, math.sin(b) * grossura * achata + d.y * inclina)
                verts.append(V(*centro) + p)
        for i in range(seg):
            for j in range(lados):
                k, l = (i + 1) % seg, (j + 1) % lados
                faces.append([i * lados + j, k * lados + j, k * lados + l, i * lados + l])
        self.add(verts, faces, mat)

    def boca(self, centro, largura, altura, dentes, mat_dente="dente"):
        """Boca aberta escura com uma fileira de dentes em cima e outra embaixo (rosto virado para -Y)."""
        x, y, z = centro
        self.bolha((x, y, z), (largura, 0.05, altura), "boca", 0.05, 2, 3)
        for i in range(dentes):
            u = (i + 0.5) / dentes * 2 - 1
            dx, dy = u * largura * 0.8, 0.035 * u * u
            alto = altura * math.sqrt(max(0.05, 1 - u * u * 0.8))
            r = largura / dentes * 0.85
            self.espinho((x + dx, y - 0.045 + dy, z + alto), (x + dx, y - 0.075 + dy, z + alto * 0.15), r, mat_dente, 4)
            self.espinho((x + dx * 0.9, y - 0.045 + dy, z - alto), (x + dx * 0.9, y - 0.07 + dy, z - alto * 0.2), r * 0.85, mat_dente, 4)


def cinzento():
    """Diabrete de cinzas: pequeno, curvado, braços compridos."""
    corpo = Peca("Corpo")
    corpo.bolha((0, 0.02, 0.62), (0.27, 0.22, 0.30), "cinza", 0.14, 2, 1)
    corpo.bolha((0, -0.10, 0.96), (0.21, 0.20, 0.19), "cinza", 0.08, 2, 2)
    for x in (-0.08, 0.08):
        corpo.bolha((x, -0.285, 0.99), (0.042, 0.03, 0.032), "olho", 0.0, 1)
        corpo.tubo([(x * 1.6, -0.06, 1.08), (x * 2.6, -0.02, 1.24), (x * 2.7, 0.06, 1.34)], [0.05, 0.03, 0.004], "chifre", 5)
    corpo.bolha((0, -0.19, 0.64), (0.10, 0.06, 0.13), "brasa", 0.2, 1, 3)
    corpo.boca((0, -0.27, 0.885), 0.085, 0.03, 5)
    for x in (-0.19, 0.19):  # orelhas pontudas
        corpo.espinho((x, -0.04, 0.99), (x * 1.95, 0.05, 1.10), 0.055, "cinza", 4)
    for z, y in ((0.88, 0.17), (0.72, 0.23), (0.56, 0.22)):  # brasas nas costas
        corpo.espinho((0, y - 0.05, z), (0, y + 0.13, z + 0.09), 0.055, "brasa", 4)
    corpo.tubo([(0, 0.18, 0.44), (0, 0.38, 0.30), (0, 0.55, 0.42)], [0.055, 0.035, 0.02], "cinza", 5)
    corpo.espinho((0, 0.53, 0.40), (0, 0.66, 0.54), 0.06, "brasa", 4)
    pecas = [corpo]
    for nome, x in (("PernaE", 0.14), ("PernaD", -0.14)):
        perna = Peca(nome, (x, 0.02, 0.42))
        perna.tubo([(x, 0.02, 0.44), (x * 1.15, -0.07, 0.22), (x * 1.15, 0.02, 0.04)], [0.085, 0.055, 0.045], "cinza")
        perna.bolha((x * 1.15, -0.06, 0.035), (0.07, 0.12, 0.04), "chifre", 0.05, 1)
        pecas.append(perna)
    for nome, x in (("BracoE", 0.26), ("BracoD", -0.26)):
        braco = Peca(nome, (x, 0.0, 0.78))
        braco.tubo([(x, 0.0, 0.78), (x * 1.5, -0.05, 0.54), (x * 1.45, -0.22, 0.32)], [0.075, 0.05, 0.06], "cinza")
        for d in (-0.05, 0.0, 0.05):
            braco.tubo([(x * 1.45 + d, -0.24, 0.31), (x * 1.45 + d * 1.6, -0.34, 0.20)], [0.022, 0.003], "chifre", 4)
        pecas.append(braco)
    return pecas


def rastejante():
    """Rastejante de brasa: baixo, rápido, quatro patas e abdômen aceso."""
    corpo = Peca("Corpo")
    corpo.bolha((0, 0.20, 0.40), (0.30, 0.36, 0.20), "brasa", 0.10, 2, 4)
    corpo.bolha((0, 0.22, 0.50), (0.32, 0.34, 0.17), "carapaca", 0.20, 2, 5)
    corpo.bolha((0, -0.22, 0.38), (0.23, 0.22, 0.16), "carapaca", 0.12, 2, 6)
    for x in (-0.09, 0.09):
        corpo.bolha((x, -0.43, 0.43), (0.04, 0.028, 0.03), "olho", 0.0, 1)
        corpo.tubo([(x, -0.38, 0.32), (x * 2.0, -0.55, 0.28), (x * 0.8, -0.66, 0.24)], [0.045, 0.03, 0.004], "chifre", 5)
    for i, y in enumerate((0.04, 0.24, 0.44)):
        corpo.tubo([(0, y, 0.62), (0, y + 0.08, 0.80 - i * 0.04)], [0.06, 0.004], "chifre", 5)
    pecas = [corpo]
    # PernaE e PernaD são as duas diagonais, que se movem alternadas.
    for nome, patas in (("PernaE", ((1, -1), (-1, 1))), ("PernaD", ((-1, -1), (1, 1)))):
        perna = Peca(nome, (0, 0.04, 0.36))
        for lado, frente in patas:
            y = 0.04 + frente * 0.24
            perna.tubo([(lado * 0.18, y, 0.36), (lado * 0.48, y + frente * 0.10, 0.48), (lado * 0.60, y + frente * 0.20, 0.0)],
                       [0.065, 0.045, 0.012], "carapaca", 6)
        pecas.append(perna)
    return pecas


def golem():
    """Golem de basalto: grande, lento e resistente."""
    corpo = Peca("Corpo")
    corpo.bolha((0, 0, 1.45), (0.72, 0.52, 0.66), "basalto", 0.20, 2, 7)
    corpo.bolha((0, 0.04, 0.92), (0.42, 0.34, 0.30), "basalto_escuro", 0.16, 2, 8)
    corpo.bolha((0, -0.30, 2.04), (0.27, 0.25, 0.23), "basalto_escuro", 0.12, 2, 9)
    for x in (-0.10, 0.10):
        corpo.bolha((x, -0.545, 2.07), (0.055, 0.035, 0.035), "olho", 0.0, 1)
    corpo.bolha((0, -0.50, 1.46), (0.17, 0.09, 0.22), "brasa", 0.3, 1, 10)
    for x, z in ((-0.32, 1.72), (0.36, 1.30), (-0.30, 1.16)):
        corpo.tubo([(0, -0.55, 1.46), (x * 0.6, -0.55, (z + 1.46) / 2 + 0.05), (x, -0.45, z)], [0.04, 0.03, 0.008], "brasa", 5)
    for x, y, z in ((-0.45, 0.2, 2.0), (0.40, 0.28, 2.05), (0.05, 0.42, 1.85)):
        corpo.bolha((x, y, z), (0.24, 0.22, 0.26), "basalto_escuro", 0.30, 1, int(z * 10))
    pecas = [corpo]
    for nome, x in (("PernaE", 0.36), ("PernaD", -0.36)):
        perna = Peca(nome, (x, 0.02, 0.86))
        perna.tubo([(x, 0.02, 0.88), (x * 1.1, -0.04, 0.46), (x * 1.15, 0, 0.10)], [0.20, 0.17, 0.21], "basalto")
        perna.bolha((x * 1.15, -0.08, 0.12), (0.24, 0.30, 0.13), "basalto_escuro", 0.14, 1, 12)
        pecas.append(perna)
    for nome, x in (("BracoE", 0.74), ("BracoD", -0.74)):
        braco = Peca(nome, (x, 0.0, 1.80))
        braco.bolha((x * 1.08, 0, 1.82), (0.30, 0.30, 0.28), "basalto_escuro", 0.22, 1, 13)
        braco.tubo([(x * 1.1, 0, 1.78), (x * 1.40, -0.06, 1.28), (x * 1.38, -0.22, 0.86)], [0.17, 0.15, 0.20], "basalto")
        braco.bolha((x * 1.38, -0.25, 0.72), (0.28, 0.30, 0.26), "basalto_escuro", 0.18, 2, 14)
        braco.tubo([(x * 1.34, -0.14, 1.08), (x * 1.39, -0.23, 0.86)], [0.175, 0.205], "brasa")
        pecas.append(braco)
    return pecas


def cuspidor():
    """Fornalha de pernas curtas: boca enorme e acesa e chaminés nas costas. Cospe de longe."""
    corpo = Peca("Corpo")
    corpo.bolha((0, 0.04, 0.66), (0.42, 0.38, 0.40), "carapaca", 0.10, 2, 21)
    corpo.bolha((0, 0.02, 0.44), (0.36, 0.33, 0.22), "basalto_escuro", 0.12, 2, 22)
    corpo.bolha((0, -0.30, 0.66), (0.29, 0.10, 0.17), "brasa", 0.05, 2, 23)
    for i in range(7):  # dentes de pedra na borda da boca
        u = (i + 0.5) / 7 * 2 - 1
        alto = 0.17 * math.sqrt(max(0.08, 1 - u * u * 0.85))
        corpo.espinho((u * 0.27, -0.34 + 0.09 * u * u, 0.67 + alto), (u * 0.25, -0.41 + 0.09 * u * u, 0.67 + alto * 0.25), 0.045, "chifre", 4)
        corpo.espinho((u * 0.25, -0.34 + 0.09 * u * u, 0.65 - alto), (u * 0.23, -0.40 + 0.09 * u * u, 0.65 - alto * 0.35), 0.04, "chifre", 4)
    for x in (-0.17, 0.17):
        corpo.bolha((x, -0.25, 0.99), (0.085, 0.08, 0.085), "carapaca", 0.05, 1, 24)
        corpo.bolha((x, -0.325, 1.00), (0.052, 0.03, 0.045), "olho", 0.0, 1)
    for x, y, z, h in ((0.0, 0.26, 0.98, 0.36), (-0.23, 0.18, 0.92, 0.26), (0.23, 0.18, 0.92, 0.26)):
        corpo.tubo([(x, y, z - 0.12), (x * 1.15, y + 0.05, z + h * 0.6), (x * 1.2, y + 0.08, z + h)], [0.11, 0.075, 0.085], "basalto", 7)
        corpo.bolha((x * 1.2, y + 0.08, z + h), (0.06, 0.06, 0.035), "brasa", 0.0, 1)
    pecas = [corpo]
    for nome, x in (("PernaE", 0.20), ("PernaD", -0.20)):
        perna = Peca(nome, (x, 0.04, 0.34))
        perna.tubo([(x, 0.04, 0.36), (x * 1.25, -0.02, 0.18), (x * 1.25, 0.02, 0.05)], [0.13, 0.10, 0.11], "basalto_escuro")
        perna.bolha((x * 1.25, -0.06, 0.05), (0.13, 0.18, 0.06), "chifre", 0.08, 1, 25)
        pecas.append(perna)
    for nome, x in (("BracoE", 0.38), ("BracoD", -0.38)):
        braco = Peca(nome, (x, 0.0, 0.66))
        braco.tubo([(x, 0.0, 0.66), (x * 1.35, -0.08, 0.52), (x * 1.25, -0.22, 0.42)], [0.075, 0.06, 0.07], "carapaca", 6)
        for d in (-0.05, 0.0, 0.05):
            braco.espinho((x * 1.25 + d, -0.25, 0.41), (x * 1.25 + d * 1.5, -0.36, 0.34), 0.028, "chifre", 4)
        pecas.append(braco)
    return pecas


def colosso():
    """Chefe do Vale da Brasa: gigante de basalto com coroa de obsidiana e o peito em chamas."""
    corpo = Peca("Corpo")
    corpo.bolha((0, 0.05, 2.30), (1.05, 0.72, 0.86), "basalto", 0.18, 3, 31)
    corpo.bolha((0, 0.04, 1.46), (0.62, 0.50, 0.46), "basalto_escuro", 0.16, 2, 32)
    corpo.bolha((0, -0.60, 2.28), (0.30, 0.16, 0.36), "brasa", 0.22, 2, 33)
    for x, z in ((-0.62, 2.68), (0.66, 2.62), (-0.56, 1.98), (0.52, 1.88), (0.0, 1.45), (-0.80, 2.32), (0.82, 2.25)):
        corpo.tubo([(x * 0.2, -0.70, 2.28 + (z - 2.28) * 0.25), (x * 0.62, -0.72, 2.28 + (z - 2.28) * 0.7), (x, -0.56, z)],
                   [0.075, 0.05, 0.012], "brasa", 5)
    # cabeça encravada entre os ombros
    corpo.bolha((0, -0.44, 3.10), (0.38, 0.36, 0.34), "basalto_escuro", 0.12, 2, 34)
    corpo.bolha((0, -0.62, 2.90), (0.31, 0.22, 0.14), "basalto", 0.12, 2, 35)
    corpo.boca((0, -0.79, 2.99), 0.21, 0.055, 7, "brasa")
    corpo.bolha((0, -0.72, 3.24), (0.33, 0.12, 0.06), "basalto", 0.15, 1, 36)
    for x in (-0.15, 0.15):
        corpo.bolha((x, -0.785, 3.15), (0.075, 0.04, 0.045), "olho", 0.0, 1)
    for x, y, alto in ((0.0, -0.36, 0.62), (-0.20, -0.36, 0.50), (0.20, -0.36, 0.50), (-0.34, -0.26, 0.34), (0.34, -0.26, 0.34)):
        corpo.espinho((x, y, 3.34 - abs(x) * 0.35), (x * 1.7, y + 0.10, 3.36 + alto), 0.10, "chifre", 5)
    for x in (-1, 1):  # chifres curvados para a frente
        corpo.tubo([(x * 0.30, -0.36, 3.16), (x * 0.66, -0.34, 3.34), (x * 0.86, -0.56, 3.62), (x * 0.76, -0.84, 3.78)],
                   [0.13, 0.11, 0.07, 0.005], "chifre", 6)
    for i, (x, z) in enumerate(((0.0, 2.95), (-0.42, 2.85), (0.42, 2.85), (-0.20, 2.45), (0.22, 2.42), (0.0, 1.98))):
        corpo.espinho((x, 0.50, z), (x * 1.25, 1.15 - 0.06 * i, z + 0.42), 0.17, "chifre" if i % 2 else "basalto_escuro", 5)
    pecas = [corpo]
    for nome, x in (("PernaE", 0.50), ("PernaD", -0.50)):
        perna = Peca(nome, (x, 0.03, 1.32))
        perna.tubo([(x, 0.03, 1.36), (x * 1.12, -0.06, 0.74), (x * 1.18, 0.0, 0.16)], [0.32, 0.27, 0.33], "basalto", 8)
        perna.bolha((x * 1.12, -0.26, 0.78), (0.20, 0.14, 0.20), "basalto_escuro", 0.22, 1, 37)
        perna.bolha((x * 1.18, -0.12, 0.17), (0.40, 0.48, 0.19), "basalto_escuro", 0.14, 2, 38)
        for d in (-0.20, 0.0, 0.20):
            perna.espinho((x * 1.18 + d, -0.50, 0.12), (x * 1.18 + d * 1.25, -0.74, 0.05), 0.09, "chifre", 4)
        pecas.append(perna)
    for nome, x in (("BracoE", 1.08), ("BracoD", -1.08)):
        s = 1 if x > 0 else -1
        braco = Peca(nome, (x, 0.0, 2.72))
        braco.bolha((x * 1.10, 0.02, 2.78), (0.48, 0.46, 0.44), "basalto_escuro", 0.20, 2, 39)
        for dx, dy, h in ((0.05, 0.0, 0.62), (0.30, 0.08, 0.44), (-0.12, 0.14, 0.44)):
            braco.espinho((x * 1.10 + s * dx, dy, 3.06), (x * 1.10 + s * dx * 2.4, dy * 1.8, 3.08 + h), 0.13, "chifre", 5)
        braco.tubo([(x * 1.16, 0, 2.66), (x * 1.42, -0.06, 1.98), (x * 1.42, -0.26, 1.36)], [0.27, 0.24, 0.32], "basalto", 8)
        braco.tubo([(x * 1.40, -0.13, 1.74), (x * 1.425, -0.24, 1.42)], [0.295, 0.335], "brasa", 8)
        braco.bolha((x * 1.42, -0.32, 1.06), (0.46, 0.48, 0.42), "basalto_escuro", 0.18, 2, 40)
        for i in range(4):
            braco.espinho((x * 1.42 + (i - 1.5) * 0.19, -0.66, 1.10), (x * 1.42 + (i - 1.5) * 0.23, -0.94, 1.06), 0.09, "brasa", 4)
        pecas.append(braco)
    return pecas


def espreitador():
    """Boneco de neve sombrio de cartola e braços de galho, com uma lâmina de gelo (Referencias/espreitador.png)."""
    corpo = Peca("Corpo")
    corpo.bolha((0, 0.0, 0.94), (0.335, 0.315, 0.32), "neve", 0.04, 3, 41)
    corpo.bolha((0, 0.0, 1.38), (0.27, 0.25, 0.25), "neve", 0.04, 3, 42)
    corpo.bolha((0, -0.02, 1.73), (0.215, 0.205, 0.20), "neve", 0.03, 3, 43)
    corpo.anel((0, -0.01, 1.555), 0.185, 0.068, "cachecol_cinza", 0.85, 14, 6, 0.02)
    corpo.tubo([(0.10, -0.23, 1.54), (0.135, -0.29, 1.38), (0.12, -0.31, 1.22)], [0.062, 0.058, 0.035], "cachecol_cinza", 5)
    corpo.tubo([(-0.08, 0.19, 1.55), (-0.12, 0.30, 1.38), (-0.10, 0.36, 1.16)], [0.062, 0.058, 0.03], "cachecol_cinza", 5)
    # cartola torta
    corpo.tubo([(0, 0.0, 1.865), (0.004, 0.0, 1.89)], [0.285, 0.275], "cartola", 16)
    corpo.tubo([(0.004, 0.0, 1.88), (0.015, 0.01, 2.02), (0.035, 0.02, 2.19)], [0.175, 0.17, 0.205], "cartola", 14)
    corpo.tubo([(0.004, 0.0, 1.89), (0.009, 0.004, 1.94)], [0.182, 0.18], "cachecol_cinza", 14)
    # rosto
    for x in (-0.082, 0.082):
        corpo.bolha((x, -0.195, 1.775), (0.052, 0.03, 0.040), "boca", 0.0, 2)
        corpo.bolha((x, -0.216, 1.772), (0.032, 0.022, 0.024), "olho_laranja", 0.0, 1)
        corpo.tubo([(x * 1.75, -0.175, 1.845), (x * 0.45, -0.225, 1.795)], [0.018, 0.022], "neve", 5)
    corpo.espinho((0, -0.18, 1.735), (0, -0.46, 1.715), 0.042, "cenoura", 7)
    corpo.boca((0, -0.185, 1.645), 0.118, 0.034, 7)
    for z, y in ((1.46, -0.245), (1.33, -0.255), (1.05, -0.315), (0.90, -0.33)):
        corpo.bolha((0, y, z), (0.034, 0.025, 0.034), "carvao", 0.2, 1, 4)
    # arame farpado cruzado
    for centro, raio in (((0, 0, 0.94), 0.335), ((0, 0, 1.38), 0.268)):
        for inclina in (-0.17, 0.17):
            pontos = []
            for i in range(17):
                a = 2 * math.pi * i / 16
                pontos.append((math.cos(a) * raio * 0.97, math.sin(a) * raio * 0.94, centro[2] + math.cos(a) * inclina * raio / 0.3))
            corpo.tubo(pontos, [0.012] * 17, "madeira", 4)
            for i in range(0, 16, 2):
                p = V(*pontos[i])
                fora = V(p.x, p.y, 0).normalized()
                corpo.espinho(tuple(p), tuple(p + fora * 0.06 + V(0, 0, 0.025)), 0.012, "madeira", 3)
    pecas = [corpo]
    for nome, x in (("PernaE", 0.15), ("PernaD", -0.15)):
        perna = Peca(nome, (x, 0.0, 0.70))
        perna.tubo([(x, 0.0, 0.74), (x * 1.15, -0.05, 0.42), (x * 1.05, 0.03, 0.24), (x * 1.1, 0.0, 0.06)], [0.050, 0.055, 0.036, 0.042], "madeira", 6)
        perna.espinho((x * 1.15, -0.05, 0.42), (x * 1.7, -0.09, 0.55), 0.022, "madeira", 4)
        perna.bolha((x * 1.1, -0.06, 0.05), (0.085, 0.135, 0.055), "neve", 0.06, 2, 44)
        pecas.append(perna)
    for nome, x in (("BracoE", 0.26), ("BracoD", -0.26)):
        s = 1 if x > 0 else -1
        braco = Peca(nome, (x, 0.0, 1.46))
        braco.tubo([(x * 0.85, 0.0, 1.47), (x * 1.55, 0.02, 1.20), (x * 1.72, -0.12, 0.92), (x * 1.74, -0.24, 0.78)],
                   [0.050, 0.042, 0.034, 0.042], "madeira", 6)
        for dx, dz in ((0.16, 0.20), (0.25, 0.11), (0.09, 0.24)):
            braco.espinho((x * 1.05, 0.0, 1.46), (x + s * dx, 0.03, 1.46 + dz), 0.022, "madeira", 4)
        for d in (-0.045, 0.0, 0.045):
            braco.espinho((x * 1.74 + d, -0.26, 0.77), (x * 1.74 + d * 1.7, -0.37, 0.64), 0.020, "madeira", 4)
        if s < 0:  # a lâmina de gelo vai na mão direita
            braco.tubo([(x * 1.74, -0.12, 0.88), (x * 1.74, -0.34, 0.72)], [0.030, 0.034], "madeira", 6)
            braco.tubo([(x * 1.74, -0.32, 0.735), (x * 1.76, -0.58, 0.56), (x * 1.80, -0.98, 0.32)], [0.040, 0.066, 0.004], "gelo", 5)
            braco.espinho((x * 1.75, -0.52, 0.60), (x * 1.75, -0.66, 0.72), 0.03, "gelo", 4)
        pecas.append(braco)
    return pecas


def bruto():
    """Montanha de neve com balde na cabeça e punhos de tronco (Referencias/bruto.png)."""
    corpo = Peca("Corpo")
    corpo.bolha((0, 0.02, 1.06), (0.46, 0.38, 0.36), "neve", 0.05, 3, 51)
    corpo.bolha((0, -0.02, 1.62), (0.64, 0.45, 0.46), "neve", 0.07, 3, 52)
    for x in (-0.24, 0.24):
        corpo.bolha((x, -0.33, 1.72), (0.27, 0.15, 0.21), "neve", 0.03, 2, 53)
    corpo.bolha((0, -0.20, 2.16), (0.27, 0.27, 0.26), "neve", 0.04, 3, 54)
    # cachecol
    corpo.anel((0, -0.14, 1.94), 0.27, 0.085, "cachecol", 0.9, 14, 6, -0.05)
    corpo.tubo([(0.20, -0.42, 1.90), (0.25, -0.50, 1.62), (0.23, -0.47, 1.34)], [0.085, 0.08, 0.04], "cachecol", 5)
    corpo.tubo([(-0.16, 0.16, 1.94), (-0.22, 0.42, 1.66), (-0.20, 0.48, 1.36)], [0.085, 0.08, 0.04], "cachecol", 5)
    # balde
    corpo.tubo([(0, -0.18, 2.31), (0, -0.17, 2.345)], [0.292, 0.288], "balde", 16)
    corpo.tubo([(0, -0.17, 2.34), (0.02, -0.14, 2.68)], [0.272, 0.205], "balde", 16)
    corpo.tubo([(-0.28, -0.19, 2.33), (-0.24, -0.02, 2.12), (0.0, 0.10, 2.05), (0.24, -0.02, 2.12), (0.28, -0.19, 2.33)], [0.014] * 5, "metal", 4)
    # rosto
    for x in (-0.105, 0.105):
        corpo.bolha((x, -0.435, 2.225), (0.066, 0.035, 0.042), "boca", 0.0, 2)
        corpo.bolha((x, -0.458, 2.222), (0.042, 0.025, 0.028), "olho_vermelho", 0.0, 1)
        corpo.tubo([(x * 1.8, -0.40, 2.31), (x * 0.4, -0.475, 2.245)], [0.024, 0.032], "neve", 5)
    corpo.espinho((0, -0.42, 2.17), (0, -0.72, 2.14), 0.052, "cenoura", 7)
    corpo.boca((0, -0.415, 2.045), 0.155, 0.075, 6)
    for z, y in ((1.60, -0.475), (1.42, -0.455), (1.22, -0.415)):
        corpo.bolha((0, y, z), (0.05, 0.035, 0.05), "carvao", 0.2, 1, 5)
    # estacas de gelo nas costas
    for x, y, z, h in ((-0.22, 0.34, 1.86, 0.30), (0.22, 0.34, 1.86, 0.30), (0.0, 0.40, 1.66, 0.34), (-0.18, 0.38, 1.46, 0.22), (0.18, 0.38, 1.46, 0.22)):
        corpo.espinho((x, y, z), (x * 1.5, y + h, z + h * 0.7), 0.075, "gelo", 5)
    pecas = [corpo]
    for nome, x in (("PernaE", 0.27), ("PernaD", -0.27)):
        perna = Peca(nome, (x, 0.02, 0.92))
        perna.bolha((x * 1.05, 0.0, 0.76), (0.23, 0.24, 0.30), "neve", 0.06, 2, 55)
        perna.bolha((x * 1.18, 0.02, 0.36), (0.185, 0.19, 0.27), "neve", 0.06, 2, 56)
        perna.bolha((x * 1.20, -0.09, 0.09), (0.20, 0.28, 0.10), "neve", 0.06, 2, 57)
        for d in (-0.11, 0.0, 0.11):
            perna.bolha((x * 1.20 + d, -0.34, 0.065), (0.06, 0.07, 0.055), "neve", 0.0, 1)
        pecas.append(perna)
    for nome, x in (("BracoE", 0.66), ("BracoD", -0.66)):
        s = 1 if x > 0 else -1
        braco = Peca(nome, (x, 0.0, 1.80))
        braco.bolha((x * 1.06, 0.0, 1.80), (0.29, 0.28, 0.27), "neve", 0.06, 3, 58)
        braco.bolha((x * 1.26, -0.02, 1.46), (0.19, 0.20, 0.28), "neve", 0.06, 2, 59)
        braco.tubo([(x * 1.30, -0.05, 1.36), (x * 1.36, -0.14, 1.05), (x * 1.34, -0.26, 0.82)], [0.155, 0.135, 0.165], "madeira", 7)
        for dx, dy, h in ((0.15, 0.02, 0.30), (0.12, 0.12, 0.24), (0.02, 0.14, 0.26)):
            braco.espinho((x * 1.32 + s * dx * 0.7, -0.06 + dy, 1.24), (x * 1.32 + s * dx * 1.6, dy * 1.5, 1.26 + h), 0.05, "madeira", 4)
        for d in (-0.11, -0.035, 0.045, 0.12):
            braco.tubo([(x * 1.34 + d, -0.30, 0.80), (x * 1.34 + d * 1.35, -0.42, 0.66), (x * 1.34 + d * 1.2, -0.44, 0.50)], [0.055, 0.044, 0.010], "madeira", 5)
        for dx, dy, h in ((0.02, 0.0, 0.46), (0.17, -0.06, 0.32), (0.16, 0.12, 0.34), (-0.11, 0.12, 0.30), (0.05, -0.18, 0.24)):
            braco.espinho((x * 1.06 + s * dx, dy, 1.96), (x * 1.06 + s * dx * 2.6, dy * 2.2, 2.00 + h), 0.085, "gelo", 5)
        pecas.append(braco)
    return pecas


def demonio_de_gelo():
    """Chefe do Vale das Neves: demônio de gelo facetado, galhada escura e núcleo violeta (Referencias/demonio_gelo.png)."""
    corpo = Peca("Corpo")
    corpo.bolha((0, 0.06, 2.36), (0.82, 0.56, 0.60), "gelo", 0.16, 2, 61)
    for x in (-0.33, 0.33):
        corpo.bolha((x, -0.36, 2.46), (0.38, 0.22, 0.29), "gelo_claro", 0.14, 1, 62)
    corpo.bolha((0, 0.02, 1.80), (0.50, 0.38, 0.40), "gelo", 0.12, 2, 63)
    for x in (-0.14, 0.14):
        for z in (1.98, 1.78, 1.60):
            corpo.bolha((x, -0.33, z), (0.13, 0.09, 0.10), "gelo_claro", 0.12, 1, int(z * 10))
    corpo.bolha((0, 0.02, 1.44), (0.46, 0.38, 0.27), "gelo", 0.14, 2, 64)
    # núcleo
    corpo.bolha((0, -0.55, 2.42), (0.085, 0.07, 0.20), "nucleo", 0.1, 1, 65)
    for x, z in ((-0.34, 2.62), (0.34, 2.60), (-0.26, 2.20), (0.28, 2.18), (0.0, 2.02)):
        corpo.tubo([(0, -0.57, 2.42 + (z - 2.42) * 0.2), (x * 0.6, -0.59, (z + 2.42) / 2), (x, -0.54, z)], [0.035, 0.024, 0.004], "nucleo", 4)
    # cabeça: crânio e mandíbula
    corpo.bolha((0, -0.36, 3.12), (0.28, 0.30, 0.29), "gelo_claro", 0.12, 2, 66)
    corpo.bolha((0, -0.50, 2.84), (0.20, 0.21, 0.10), "gelo_claro", 0.12, 1, 67)
    corpo.boca((0, -0.625, 2.94), 0.165, 0.075, 6)
    corpo.bolha((0, -0.64, 3.055), (0.035, 0.03, 0.045), "boca", 0.0, 1)
    for x in (-0.115, 0.115):
        corpo.bolha((x, -0.615, 3.15), (0.075, 0.045, 0.05), "boca", 0.0, 2)
        corpo.bolha((x, -0.645, 3.145), (0.052, 0.03, 0.033), "olho_roxo", 0.0, 1)
        corpo.tubo([(x * 2.0, -0.56, 3.27), (x * 0.35, -0.68, 3.185)], [0.035, 0.045], "gelo_claro", 5)
        s = 1 if x > 0 else -1
        # galhada
        corpo.tubo([(x * 1.4, -0.28, 3.32), (s * 0.40, -0.16, 3.50), (s * 0.44, -0.05, 3.78), (s * 0.32, 0.06, 3.98), (s * 0.42, 0.10, 4.20)],
                   [0.085, 0.075, 0.055, 0.045, 0.006], "galhada", 6)
        corpo.tubo([(s * 0.40, -0.16, 3.50), (s * 0.62, -0.22, 3.60), (s * 0.70, -0.16, 3.84)], [0.055, 0.045, 0.005], "galhada", 5)
        corpo.tubo([(s * 0.43, -0.07, 3.74), (s * 0.60, 0.02, 3.90), (s * 0.62, 0.06, 4.04)], [0.04, 0.03, 0.004], "galhada", 5)
        corpo.espinho((s * 0.25, -0.34, 3.12), (s * 0.42, -0.24, 3.24), 0.06, "gelo", 4)
    # espinhos das costas
    for i, z in enumerate((2.86, 2.60, 2.32, 2.02, 1.72)):
        corpo.espinho((0, 0.46 - 0.04 * i, z), (0, 0.98 - 0.09 * i, z + 0.34), 0.13 - 0.012 * i, "gelo_claro", 5)
        if i < 4:
            for x in (-0.36, 0.36):
                corpo.espinho((x, 0.40 - 0.03 * i, z - 0.06), (x * 1.5, 0.80 - 0.07 * i, z + 0.24), 0.10 - 0.01 * i, "gelo", 5)
    pecas = [corpo]
    for nome, x in (("PernaE", 0.34), ("PernaD", -0.34)):
        perna = Peca(nome, (x, 0.02, 1.34))
        perna.bolha((x * 1.10, -0.02, 1.10), (0.25, 0.27, 0.38), "gelo", 0.16, 2, 68)
        perna.bolha((x * 1.24, 0.04, 0.52), (0.19, 0.21, 0.40), "gelo", 0.16, 2, 69)
        perna.espinho((x * 1.18, -0.20, 0.74), (x * 1.22, -0.36, 1.06), 0.12, "gelo_claro", 5)
        perna.bolha((x * 1.26, -0.12, 0.13), (0.23, 0.33, 0.14), "gelo", 0.16, 1, 70)
        for d in (-0.14, 0.0, 0.14):
            perna.espinho((x * 1.26 + d, -0.38, 0.11), (x * 1.26 + d * 1.35, -0.62, 0.03), 0.075, "gelo_claro", 4)
        pecas.append(perna)
    for nome, x in (("BracoE", 0.86), ("BracoD", -0.86)):
        s = 1 if x > 0 else -1
        braco = Peca(nome, (x, 0.02, 2.62))
        braco.bolha((x * 1.06, 0.02, 2.62), (0.36, 0.35, 0.33), "gelo_claro", 0.18, 2, 71)
        for dx, dy, h, r in ((0.05, 0.0, 0.78, 0.17), (0.28, 0.04, 0.54, 0.13), (-0.06, 0.22, 0.52, 0.13), (0.16, -0.22, 0.34, 0.10)):
            braco.espinho((x * 1.06 + s * dx, dy, 2.80), (x * 1.06 + s * dx * 2.5, dy * 2.2, 2.84 + h), r, "gelo", 5)
        braco.bolha((x * 1.28, 0.0, 2.16), (0.20, 0.22, 0.34), "gelo", 0.16, 2, 72)
        braco.bolha((x * 1.40, -0.12, 1.66), (0.22, 0.23, 0.36), "gelo_claro", 0.16, 2, 73)
        for dy, h in ((0.02, 0.52), (0.16, 0.38)):
            braco.espinho((x * 1.44 + s * 0.08, dy, 1.76), (x * 1.44 + s * 0.24, dy * 2.2 + 0.05, 1.80 + h), 0.10, "gelo", 5)
        braco.bolha((x * 1.40, -0.24, 1.26), (0.17, 0.18, 0.16), "gelo", 0.14, 1, 74)
        for d in (-0.13, -0.045, 0.045, 0.13):
            braco.tubo([(x * 1.40 + d * 0.9, -0.34, 1.22), (x * 1.40 + d * 1.4, -0.48, 1.06), (x * 1.40 + d * 1.2, -0.50, 0.82)], [0.055, 0.05, 0.005], "gelo_claro", 5)
        pecas.append(braco)
    return pecas


def cor(nome, base, sombra="#5c5078", emissao="#000000"):
    return {"name": nome, "color": base, "shade": sombra, "emission": emissao}


CORES = [
    cor("cinza", "#5a4a63"), cor("chifre", "#2b2030"), cor("carapaca", "#7a2f2a", "#6a4a78"),
    cor("basalto", "#55424f"), cor("basalto_escuro", "#392c39"),
    cor("olho", "#ffe27a", "#ffffff", "#c08a10"), cor("brasa", "#ff6a18", "#ffffff", "#a83000"),
    cor("boca", "#1d0f18", "#ffffff"), cor("dente", "#f4ecd8", "#a596b4"),
    # Vale das Neves
    cor("neve", "#f3f8ff", "#93abd8"), cor("gelo", "#86cdf0", "#5d86c8", "#06202e"),
    cor("gelo_claro", "#c3ecfb", "#7fa8dc", "#0a2836"), cor("madeira", "#6e4b36", "#6a5a88"),
    cor("cenoura", "#f28a2c", "#b0607a"), cor("balde", "#a2abb6", "#66709a"), cor("metal", "#5c6470", "#66709a"),
    cor("cachecol", "#5b8fbb", "#5a68a8"), cor("cachecol_cinza", "#6a6470", "#5a5a88"),
    cor("cartola", "#35303c", "#5a5a88"), cor("carvao", "#26242e", "#5a5a88"), cor("galhada", "#41353b", "#5a5a88"),
    cor("olho_vermelho", "#ff4a34", "#ffffff", "#c81c08"), cor("olho_laranja", "#ffb544", "#ffffff", "#c86a08"),
    cor("olho_roxo", "#cbbcff", "#ffffff", "#6a4cff"), cor("nucleo", "#ddd2ff", "#ffffff", "#7050ff"),
    # Os diabretes e rastejantes do gelo usam os modelos do vulcão com estas cores no lugar.
    cor("gelido", "#6f8fc0", "#5a68a8"), cor("gelido_chifre", "#d5effc", "#8aa4d8"),
    cor("gelido_carapaca", "#4a7fb4", "#5462a8"), cor("gelido_brasa", "#7ff0ff", "#ffffff", "#0898c0"),
]

INIMIGOS = {"Cinzento": cinzento, "Rastejante": rastejante, "Golem": golem, "Cuspidor": cuspidor, "Colosso": colosso,
            "Espreitador": espreitador, "Bruto": bruto, "DemonioDeGelo": demonio_de_gelo}


def exportar(nome, pecas):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    faces = 0
    for peca in pecas:
        malha = bpy.data.meshes.new(peca.nome)
        malha.from_pydata(peca.verts, [], peca.faces)
        for nome_mat in peca.mats:
            material = bpy.data.materials.get(nome_mat) or bpy.data.materials.new(nome_mat)
            malha.materials.append(material)
        malha.polygons.foreach_set("material_index", peca.face_mat)
        bm = bmesh.new()
        bm.from_mesh(malha)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(malha)
        bm.free()
        malha.polygons.foreach_set("use_smooth", [peca.mats[m] in LISOS for m in peca.face_mat])
        malha.update()
        objeto = bpy.data.objects.new(peca.nome, malha)
        objeto.location = peca.pivo
        bpy.context.collection.objects.link(objeto)
        faces += len(peca.faces)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(SAIDA, nome + ".fbx"),
        object_types={"MESH"},
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        bake_anim=False,
    )
    print(f"INIMIGO {nome}: {faces} faces")
    if PREVIAS:
        fotografar(nome)


def fotografar(nome):
    """Prévia rápida (frente em 3/4 e costas) para conferir a forma sem abrir o jogo."""
    cores = {c["name"]: c for c in CORES}
    for material in bpy.data.materials:
        c = cores[material.name]["color"].lstrip("#")
        material.diffuse_color = [(int(c[i:i + 2], 16) / 255) ** 2.2 for i in (0, 2, 4)] + [1]
    alto = max((o.matrix_world @ v.co).z for o in bpy.context.scene.objects for v in o.data.vertices)
    cena = bpy.context.scene
    cena.render.engine = "BLENDER_WORKBENCH"
    cena.display.shading.light = "STUDIO"
    cena.display.shading.color_type = "MATERIAL"
    cena.display.shading.show_cavity = True
    cena.display.shading.show_object_outline = True
    cena.view_settings.view_transform = "Standard"
    cena.render.resolution_x = cena.render.resolution_y = 640
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    cena.collection.objects.link(camera)
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = alto * 1.18
    cena.camera = camera
    for lado, angulo in (("frente", 28), ("costas", 205)):
        a = math.radians(angulo)
        onde = V(math.sin(a) * 12, -math.cos(a) * 12, alto * 0.5 + 2.2)
        camera.location = onde
        camera.rotation_euler = (V(0, 0, alto * 0.5) - onde).to_track_quat("-Z", "Y").to_euler()
        cena.render.filepath = os.path.join(PREVIAS, f"{nome}_{lado}.png")
        bpy.ops.render.render(write_still=True)


os.makedirs(SAIDA, exist_ok=True)
for nome_inimigo, criar in INIMIGOS.items():
    exportar(nome_inimigo, criar())
with open(os.path.join(SAIDA, "inimigos.materiais.json"), "w", encoding="utf-8") as arquivo:
    json.dump({"materials": CORES}, arquivo, indent=2)
