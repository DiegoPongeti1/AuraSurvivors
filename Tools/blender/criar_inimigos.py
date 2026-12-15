"""Modela os inimigos (criaturas originais) e exporta FBX.

Uso: blender --background --factory-startup --python criar_inimigos.py -- <pasta_do_projeto>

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

PROJETO = sys.argv[sys.argv.index("--") + 1]
SAIDA = os.path.join(PROJETO, "Assets", "Models", "Enemies")


def V(x, y, z):
    return Vector((x, y, z))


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


def cinzento():
    """Diabrete de cinzas: pequeno, curvado, braços compridos."""
    corpo = Peca("Corpo")
    corpo.bolha((0, 0.02, 0.62), (0.27, 0.22, 0.30), "cinza", 0.14, 2, 1)
    corpo.bolha((0, -0.10, 0.96), (0.21, 0.20, 0.19), "cinza", 0.08, 2, 2)
    for x in (-0.08, 0.08):
        corpo.bolha((x, -0.285, 0.99), (0.042, 0.03, 0.032), "olho", 0.0, 1)
        corpo.tubo([(x * 1.6, -0.06, 1.08), (x * 2.6, -0.02, 1.24), (x * 2.7, 0.06, 1.34)], [0.05, 0.03, 0.004], "chifre", 5)
    corpo.bolha((0, -0.19, 0.64), (0.10, 0.06, 0.13), "brasa", 0.2, 1, 3)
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


def cor(nome, base, sombra="#5c5078", emissao="#000000"):
    return {"name": nome, "color": base, "shade": sombra, "emission": emissao}


CORES = [
    cor("cinza", "#5a4a63"), cor("chifre", "#2b2030"), cor("carapaca", "#7a2f2a", "#6a4a78"),
    cor("basalto", "#55424f"), cor("basalto_escuro", "#392c39"),
    cor("olho", "#ffe27a", "#ffffff", "#c08a10"), cor("brasa", "#ff6a18", "#ffffff", "#a83000"),
]

INIMIGOS = {"Cinzento": cinzento, "Rastejante": rastejante, "Golem": golem}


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


os.makedirs(SAIDA, exist_ok=True)
for nome_inimigo, criar in INIMIGOS.items():
    exportar(nome_inimigo, criar())
with open(os.path.join(SAIDA, "inimigos.materiais.json"), "w", encoding="utf-8") as arquivo:
    json.dump({"materials": CORES}, arquivo, indent=2)
