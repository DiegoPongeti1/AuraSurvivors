"""Modela as peças do mapa "Vale da Brasa" (vegetação, rochas e vulcão) e exporta FBX.

Uso: blender --background --factory-startup --python criar_cenario.py -- <pasta_do_projeto>

Z é para cima. A coordenada V da textura guarda o quanto cada vértice balança com o vento.
"""
import json
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector, noise

PROJETO = sys.argv[sys.argv.index("--") + 1]
SAIDA = os.path.join(PROJETO, "Assets", "Models", "Environment")


def V(x, y, z):
    return Vector((x, y, z))


class Peca:
    def __init__(self):
        self.verts, self.faces, self.face_mat, self.vento, self.mats = [], [], [], [], []

    def add(self, verts, faces, mat, vento=0.0):
        """vento: número fixo ou função(posição) entre 0 (parado) e 1 (balança)."""
        if mat not in self.mats:
            self.mats.append(mat)
        base = len(self.verts)
        self.verts += verts
        self.vento += [vento(v) if callable(vento) else vento for v in verts]
        for f in faces:
            self.faces.append([base + i for i in f])
            self.face_mat.append(self.mats.index(mat))

    def tubo(self, pontos, raios, mat, seg=8, vento=0.0):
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
        self.add(verts, faces, mat, vento)

    def bolha(self, centro, raios, mat, deforma=0.18, subdiv=2, vento=0.0, semente=0):
        """Icosfera irregular: copas de árvore, arbustos e pedras."""
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
        verts = []
        for v in bm.verts:
            n = noise.noise(v.co * 1.7 + V(semente * 3.1, semente, -semente))
            p = v.co * (1.0 + n * deforma * 2.0)
            verts.append(centro + V(p.x * raios[0], p.y * raios[1], p.z * raios[2]))
        faces = [[v.index for v in f.verts] for f in bm.faces]
        bm.free()
        self.add(verts, faces, mat, vento)

    def folha(self, base, ponta, largura, mat, curva=0.15):
        meio = base.lerp(ponta, 0.55) + V(0, 0, curva)
        lado = (ponta - base).cross(V(0, 0, 1))
        lado = lado.normalized() * largura if lado.length > 1e-4 else V(largura, 0, 0)
        verts = [base, meio + lado, ponta, meio - lado]
        pesos = {0: 0.0, 1: 0.6, 2: 1.0, 3: 0.6}
        if mat not in self.mats:
            self.mats.append(mat)
        inicio = len(self.verts)
        self.verts += verts
        self.vento += [pesos[i] for i in range(4)]
        self.faces.append([inicio, inicio + 1, inicio + 2, inicio + 3])
        self.face_mat.append(self.mats.index(mat))


def arvore_frondosa():
    p = Peca()
    p.tubo([V(0, 0, -0.2), V(0.05, 0, 1.1), V(-0.08, 0.06, 2.2), V(0.02, 0, 3.1)],
           [0.36, 0.25, 0.20, 0.12], "casca")
    for a, z in ((0.6, 2.0), (2.7, 2.4), (4.6, 2.1)):
        fim = V(math.cos(a) * 1.0, math.sin(a) * 1.0, z + 0.9)
        p.tubo([V(0, 0, z), fim * 0.6 + V(0, 0, z * 0.4), fim], [0.13, 0.09, 0.05], "casca", 6)
    balanco = lambda v: max(0.0, min(1.0, (v.z - 2.4) / 3.0)) * 0.55
    copa = [(0, 0, 3.9, 1.55, "folha_media"), (1.15, 0.2, 3.2, 1.05, "folha_escura"),
            (-1.0, 0.6, 3.35, 1.10, "folha_escura"), (-0.3, -1.05, 3.3, 1.0, "folha_media"),
            (0.3, 0.1, 4.85, 1.0, "folha_clara")]
    for i, (x, y, z, r, mat) in enumerate(copa):
        p.bolha(V(x, y, z), (r, r, r * 0.78), mat, vento=balanco, semente=i + 1)
    return p


def pinheiro():
    p = Peca()
    p.tubo([V(0, 0, -0.2), V(0, 0, 2.0), V(0, 0, 4.4)], [0.24, 0.16, 0.05], "casca")
    camadas = [(1.1, 1.55, 1.7), (2.1, 1.25, 1.6), (3.05, 0.95, 1.45), (3.95, 0.65, 1.3)]
    for i, (z, r, h) in enumerate(camadas):
        seg = 11
        verts = [V(math.cos(2 * math.pi * s / seg) * r * (1.0 if s % 2 else 0.82),
                   math.sin(2 * math.pi * s / seg) * r * (1.0 if s % 2 else 0.82),
                   z - (0.14 if s % 2 else 0.0)) for s in range(seg)]
        verts += [V(0, 0, z + h), V(0, 0, z + 0.18)]
        faces = []
        for s in range(seg):
            faces.append([s, (s + 1) % seg, seg])
            faces.append([(s + 1) % seg, s, seg + 1])
        balanco = lambda v: max(0.0, min(1.0, (v.z - 1.2) / 4.0)) * 0.45
        p.add(verts, faces, "folha_escura" if i % 2 == 0 else "folha_media", balanco)
    return p


def palmeira():
    p = Peca()
    tronco = [V(0, 0, -0.2), V(0.12, 0, 1.2), V(0.38, 0, 2.5), V(0.75, 0, 3.7)]
    p.tubo(tronco, [0.26, 0.19, 0.15, 0.11], "casca_clara")
    topo = tronco[-1]
    for i in range(9):
        a = 2 * math.pi * i / 9
        direcao = V(math.cos(a), math.sin(a), 0)
        meio = topo + direcao * 1.0 + V(0, 0, 0.45)
        fim = topo + direcao * 2.1 - V(0, 0, 0.35 + 0.2 * (i % 2))
        p.folha(topo, meio, 0.20, "folha_clara", 0.10)
        p.folha(meio - direcao * 0.15, fim, 0.30, "folha_clara" if i % 2 else "folha_media", 0.12)
    for a in (0.3, 2.4, 4.5):
        p.bolha(topo + V(math.cos(a) * 0.17, math.sin(a) * 0.17, -0.1), (0.14, 0.14, 0.16), "fruto", 0.05, 1)
    return p


def arbusto():
    p = Peca()
    balanco = lambda v: max(0.0, min(1.0, v.z / 1.2)) * 0.35
    for i, (x, y, z, r, mat) in enumerate(((0, 0, 0.45, 0.62, "folha_media"), (0.5, 0.15, 0.3, 0.42, "folha_escura"),
                                           (-0.45, -0.2, 0.32, 0.46, "folha_clara"))):
        p.bolha(V(x, y, z), (r, r, r * 0.8), mat, 0.24, 2, balanco, i + 7)
    return p


def samambaia():
    p = Peca()
    for i in range(11):
        a = 2 * math.pi * i / 11
        alcance = 0.75 + 0.25 * (i % 3) / 2
        p.folha(V(0, 0, 0.02), V(math.cos(a) * alcance, math.sin(a) * alcance, 0.30), 0.13,
                "folha_clara" if i % 2 else "folha_media", 0.42)
    return p


def moita_de_capim():
    p = Peca()
    sorte = random.Random(4)
    for i in range(16):
        base = V(sorte.uniform(-0.28, 0.28), sorte.uniform(-0.28, 0.28), -0.02)
        topo = base + V(sorte.uniform(-0.17, 0.17), sorte.uniform(-0.17, 0.17), sorte.uniform(0.25, 0.55))
        lado = V(sorte.uniform(-1, 1), sorte.uniform(-1, 1), 0).normalized() * 0.035
        verts = [base - lado, base + lado, topo]
        if "capim" not in p.mats:
            p.mats.append("capim")
        n = len(p.verts)
        p.verts += verts
        p.vento += [0.0, 0.0, 1.0]
        p.faces.append([n, n + 1, n + 2])
        p.face_mat.append(p.mats.index("capim"))
    return p


def flores():
    p = Peca()
    sorte = random.Random(9)
    for i in range(7):
        base = V(sorte.uniform(-0.4, 0.4), sorte.uniform(-0.4, 0.4), 0)
        topo = base + V(0, 0, sorte.uniform(0.2, 0.36))
        p.tubo([base, topo], [0.012, 0.010], "capim", 4, lambda v: min(1.0, max(0.0, v.z * 2)))
        p.bolha(topo, (0.075, 0.075, 0.045), "flor", 0.1, 1, 0.9, i)
    return p


def rocha(semente, raios):
    p = Peca()
    p.bolha(V(0, 0, raios[2] * 0.55), raios, "rocha", 0.30, 2, semente=semente)
    p.bolha(V(raios[0] * 0.7, -raios[1] * 0.3, raios[2] * 0.2), tuple(r * 0.45 for r in raios), "rocha_escura",
            0.28, 1, semente=semente + 5)
    return p


def pedregulho():
    """Pedra solta e arredondada, centrada na origem para rolar corretamente."""
    p = Peca()
    p.bolha(V(0, 0, 0), (0.55, 0.55, 0.52), "rocha_clara", 0.09, 2, semente=21)
    return p


def tronco_queimado():
    p = Peca()
    p.tubo([V(0, 0, -0.2), V(0.06, 0.02, 1.0), V(-0.05, 0, 2.0), V(0.1, 0.05, 2.7)], [0.30, 0.22, 0.17, 0.09], "carvao")
    p.tubo([V(0, 0, 1.5), V(0.55, 0.1, 2.0), V(0.8, 0.15, 2.6)], [0.11, 0.07, 0.02], "carvao", 6)
    p.tubo([V(-0.03, 0, 2.0), V(-0.5, -0.2, 2.3), V(-0.65, -0.3, 2.75)], [0.09, 0.05, 0.02], "carvao", 6)
    return p


def vulcao():
    p = Peca()
    seg, aneis = 128, 46
    base_r, topo_r, altura = 92.0, 17.0, 62.0
    canais = (4.20, 4.95, 5.55, 1.10)  # ângulos; 3π/2 aponta para o mapa (-Y)

    def ponto(i, s):
        t = i / aneis
        a = 2 * math.pi * s / seg
        r = base_r + (topo_r - base_r) * (t ** 0.62)
        z = altura * (t ** 1.45)
        n = noise.noise(V(math.cos(a) * 5.0, math.sin(a) * 5.0, t * 4.0))
        n2 = noise.noise(V(math.cos(a) * 16.0, math.sin(a) * 16.0, t * 14.0))
        r *= 1.0 + 0.10 * n + 0.045 * n2
        z += 3.5 * n * t + 1.6 * n2
        return V(math.cos(a) * r, math.sin(a) * r, z - 1.0)

    def eh_lava(t, a):
        for k, canal in enumerate(canais):
            desvio = 0.16 * noise.noise(V(k * 7.3, t * 9.0, 0.5))
            dif = math.atan2(math.sin(a - canal - desvio), math.cos(a - canal - desvio))
            inicio = 0.30 + 0.14 * k
            if t > inicio and abs(dif) < 0.022 + 0.055 * max(0.0, t - inicio):
                return True
        return False

    verts = [ponto(i, s) for i in range(aneis + 1) for s in range(seg)]
    grupos = {"basalto": [], "basalto_claro": [], "lava": []}
    for i in range(aneis):
        t = (i + 0.5) / aneis
        for s in range(seg):
            a = 2 * math.pi * (s + 0.5) / seg
            face = [i * seg + s, i * seg + (s + 1) % seg, (i + 1) * seg + (s + 1) % seg, (i + 1) * seg + s]
            if i >= aneis - 2 or eh_lava(t, a):
                grupos["lava"].append(face)
            elif noise.noise(V(math.cos(a) * 9.0, math.sin(a) * 9.0, t * 7.0)) > 0.18:
                grupos["basalto_claro"].append(face)
            else:
                grupos["basalto"].append(face)
    todas = []
    materiais = []
    for nome, faces in grupos.items():
        todas += faces
        materiais += [nome] * len(faces)

    # Cratera afundada com o lago de lava.
    topo = aneis * seg
    fundo = len(verts)
    for s in range(seg):
        v = verts[topo + s]
        verts.append(V(v.x * 0.72, v.y * 0.72, altura - 9.0))
    centro = len(verts)
    verts.append(V(0, 0, altura - 9.5))
    for s in range(seg):
        todas.append([topo + s, topo + (s + 1) % seg, fundo + (s + 1) % seg, fundo + s])
        materiais.append("basalto")
        todas.append([fundo + s, fundo + (s + 1) % seg, centro])
        materiais.append("lava")

    p.verts = verts
    p.vento = [0.0] * len(verts)
    for face, mat in zip(todas, materiais):
        if mat not in p.mats:
            p.mats.append(mat)
        p.faces.append(face)
        p.face_mat.append(p.mats.index(mat))
    return p


def cor(nome, base, sombra="#6a5c8a", emissao="#000000", vento=0.0, dupla=False):
    return {"name": nome, "color": base, "shade": sombra, "emission": emissao, "wind": vento, "twoSided": dupla}


CORES = [
    cor("casca", "#6b4530"), cor("casca_clara", "#94704a"),
    cor("folha_escura", "#1f5a3a", "#54709a", vento=0.16, dupla=True),
    cor("folha_media", "#35813f", "#5a729a", vento=0.16, dupla=True),
    cor("folha_clara", "#6aa83f", "#60789a", vento=0.16, dupla=True),
    cor("capim", "#83a63a", "#68789a", vento=0.14, dupla=True),
    cor("flor", "#ff6a3d", "#9a6a90", "#3a0c00", vento=0.10),
    cor("fruto", "#c9741f"),
    cor("rocha", "#6e6570"), cor("rocha_escura", "#4a434f"), cor("rocha_clara", "#8c8089"),
    cor("carvao", "#2a2226", "#605478"),
    cor("basalto", "#3a2b36", "#66548a"), cor("basalto_claro", "#57414a", "#6a5886"),
    cor("lava", "#ff6a14", "#ffffff", "#c43a05"),
]

PECAS = {
    "ArvoreFrondosa": arvore_frondosa, "Pinheiro": pinheiro, "Palmeira": palmeira,
    "Arbusto": arbusto, "Samambaia": samambaia, "Capim": moita_de_capim, "Flores": flores,
    "RochaGrande": lambda: rocha(3, (1.5, 1.2, 1.25)), "RochaMedia": lambda: rocha(11, (0.95, 0.85, 0.7)),
    "Pedregulho": pedregulho, "TroncoQueimado": tronco_queimado, "Vulcao": vulcao,
}

# Peças sólidas e fechadas recebem normais recalculadas; folhas são de face dupla.
FECHADAS = {"RochaGrande", "RochaMedia", "Pedregulho", "TroncoQueimado"}
SUAVES = {"ArvoreFrondosa", "Arbusto"}


def exportar(nome, peca):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    malha = bpy.data.meshes.new(nome)
    malha.from_pydata(peca.verts, [], peca.faces)
    for nome_mat in peca.mats:
        malha.materials.append(bpy.data.materials.new(nome_mat))
    malha.polygons.foreach_set("material_index", peca.face_mat)
    uv = malha.uv_layers.new(name="vento")
    for poligono in malha.polygons:
        for laco in poligono.loop_indices:
            indice = malha.loops[laco].vertex_index
            uv.data[laco].uv = (0.0, peca.vento[indice])
    if nome in FECHADAS:
        bm = bmesh.new()
        bm.from_mesh(malha)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(malha)
        bm.free()
    if nome in SUAVES:
        malha.polygons.foreach_set("use_smooth", [True] * len(malha.polygons))
    malha.update()
    obj = bpy.data.objects.new(nome, malha)
    bpy.context.collection.objects.link(obj)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(SAIDA, nome + ".fbx"),
        object_types={"MESH"},
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        bake_anim=False,
    )
    print(f"PECA {nome}: {len(peca.faces)} faces")


os.makedirs(SAIDA, exist_ok=True)
for nome_peca, criar in PECAS.items():
    exportar(nome_peca, criar())
with open(os.path.join(SAIDA, "cenario.materiais.json"), "w", encoding="utf-8") as arquivo:
    json.dump({"materials": CORES}, arquivo, indent=2)
