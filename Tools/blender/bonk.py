"""Bonk: lutador baixinho de cabeça grande, modelado a partir da arte enviada pelo dono do projeto.

Ele olha para -Y, Z é para cima e o lado esquerdo dele é +X (o lado direito de quem vê de frente).
O rosto é uma textura pintada aqui mesmo; o resto é geometria.
"""
import math
import os

import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector
from mathutils.bvhtree import BVHTree

from malha import Malha, V, esculpir, hex_rgba, mistura

PELE = "#f4ba90"

def angulos(de, para, lado_de=None, lado_para=None, pai=None):
    """Ângulos (graus) que levam um membro da direção `de` para `para`, controlando a torção.

    `pai` é a rotação que o osso de cima já aplicou. Devolve os ângulos e a rotação total.
    """
    de, para = Vector(de).normalized(), Vector(para).normalized()
    if lado_de is None:
        total = de.rotation_difference(para)
    else:
        def base(eixo, lado):
            lado = Vector(lado)
            lado = (lado - eixo * lado.dot(eixo)).normalized()
            return Matrix((eixo, lado, eixo.cross(lado))).transposed()
        total = (base(para, lado_para) @ base(de, lado_de).transposed()).to_quaternion()
    local = pai.inverted() @ total if pai else total
    return tuple(math.degrees(a) for a in local.to_euler("XYZ")), total


def pose_parada():
    """Como na arte: a mão direita oferece energia e a esquerda faz joinha ao lado do rosto."""
    braco_e, giro_e = angulos((0.085, 0, -0.17), (0.84, -0.30, -0.36))
    antebraco_e, _ = angulos((0.06, 0, -0.17), (0.05, -0.70, 0.71), (0, -1, 0), (-0.05, 0.70, 0.71), giro_e)
    braco_d, giro_d = angulos((-0.085, 0, -0.17), (-0.66, -0.08, -0.75))
    antebraco_d, _ = angulos((-0.06, 0, -0.17), (-0.34, -0.93, 0.10), (0, -1, 0), (0.0, 0.1, 1.0), giro_d)
    return {"upperarm.L": braco_e, "forearm.L": antebraco_e, "upperarm.R": braco_d, "forearm.R": antebraco_d,
            "thigh.L": (-7, -13, 0), "shin.L": (11, 0, 0), "foot.L": (-4, 13, 0),
            "thigh.R": (3, 13, 0), "shin.R": (9, 0, 0), "foot.R": (-11, -13, 0)}


def onda(pose, g):
    """Onda de energia: gira o tronco e junta as mãos em concha ao lado do quadril direito, carrega,
    e empurra os dois braços para a frente, palmas juntas, segurando o feixe (tremendo) até soltar.
    Quadros (30 por segundo): carga até 34, disparo em 38, feixe até 70, volta à guarda em 80.
    As direções dos braços são no espaço do personagem (frente -Y, esquerda +X, cima +Z)."""
    def rot(*angs):
        q = Euler((0, 0, 0)).to_quaternion()
        for a in angs:
            q = q @ Euler([math.radians(x) for x in a], "XYZ").to_quaternion()
        return q

    def braco(lado, cima, ante, mao=None, pai=None):
        s = 1 if lado == "L" else -1
        sup, giro = angulos((s * 0.085, 0, -0.17), cima, pai=pai)
        ant, giro2 = angulos((s * 0.06, 0, -0.17), ante, pai=giro)
        pose_ = {"upperarm." + lado: sup, "forearm." + lado: ant}
        if mao:
            pose_["hand." + lado] = angulos((s * 0.02, 0, -0.115), mao, pai=giro2)[0]
        return pose_

    pernas = {"thigh.L": (-34, -22, 0), "shin.L": (52, 0, 0), "foot.L": (-14, 0, 0),
              "thigh.R": (14, 24, 0), "shin.R": (40, 0, 0), "foot.R": (-30, 0, 0)}

    # Carga: tronco virado para a direita (ombro direito para trás), mãos em concha no quadril direito.
    tronco = {"spine": (8, 0, -24), "chest": (6, 0, -22), "head": (-8, 0, 48), "hair": (10, 0, 0)}
    peito = rot(tronco["spine"], tronco["chest"])
    carga = dict(pernas, **tronco)
    carga.update(braco("R", (-0.25, 0.25, -0.93), (-0.28, -0.68, -0.68), (0.30, -0.55, -0.40), peito))
    carga.update(braco("L", (-0.45, 0.05, -0.89), (-0.83, 0.33, -0.45), (-0.35, 0.70, -0.30), peito))
    aperto = dict(carga, chest=(8, 0, -26), head=(-10, 0, 52), hair=(16, 0, 0))

    # Disparo: inclina para a frente e estica os dois braços, palmas juntas e viradas para a frente.
    tronco = {"spine": (12, 0, 0), "chest": (6, 0, 0), "head": (-16, 0, 0), "hair": (30, 0, 0)}
    peito = rot(tronco["spine"], tronco["chest"])
    disparo = dict(pernas, **tronco)
    disparo.update({"thigh.L": (-46, -14, 0), "shin.L": (54, 0, 0), "thigh.R": (30, 18, 0), "shin.R": (20, 0, 0)})
    disparo.update(braco("R", (0.36, -0.91, -0.20), (0.22, -0.97, -0.08), (0.10, -0.25, 0.96), peito))
    disparo.update(braco("L", (-0.36, -0.91, -0.20), (-0.22, -0.97, -0.08), (-0.10, -0.25, 0.96), peito))
    treme = dict(disparo, chest=(8, 0, 3), head=(-18, 0, 2), hair=(36, 0, 4))

    quadros = [
        (1, pose(g, subir=-0.035)),
        (12, pose(g, carga, subir=-0.14)),
        (34, pose(g, aperto, subir=-0.16)),
        (38, pose(g, disparo, subir=-0.13, frente=0.10)),
    ]
    quadros += [(38 + 4 * i, pose(g, treme if i % 2 else disparo, subir=-0.13, frente=0.10)) for i in range(1, 9)]
    quadros += [(80, pose(g, subir=-0.035))]
    return quadros


CFG = {
    "ombro": 0.170, "escala": 1.08, "alcance": 0.65, "previa": (3.9, 0.87),
    "medidas": {
        "quadril": 0.62, "coluna": 0.70, "peito": 0.82, "pescoco": 0.99, "cabeca": 1.05, "topo": 1.50,
        "ombro_z": 0.945, "cotovelo_z": 0.775, "pulso_z": 0.605, "mao_z": 0.49,
        "cotovelo_x": 0.085, "pulso_x": 0.145, "mao_x": 0.165,
        "quadril_x": 0.095, "joelho_x": 0.125, "joelho_z": 0.36, "tornozelo_x": 0.155, "tornozelo_z": 0.095,
        "pe_y": -0.14, "pe_z": 0.035,
        "cabelo_de": (0.21, 0.06, 1.40), "cabelo_ate": (0.44, 0.16, 1.32),
    },
    # Onde a orbe flutua, na pose de descanso (com a palma virada para cima ela fica acima da mão).
    "orbe": (-0.334, -0.128, 0.548),
    "parado": pose_parada(),
    # Cabeça grande não pode tombar tanto quanto a dos adultos.
    "correcoes": {"Hurt": {"head": (20, 0, -6), "chest": (6, 0, 0)}, "Transform": {"head": (-9, 0, 0)}},
    "extras": {"Wave": onda},
}

def mat(nome, cor, sombra="#8a7ba8", emissao="#000000", brilho="#000000", contorno=0.0, textura="",
        borda="#4c4030"):
    """contorno: 0 usa o padrão, negativo tira o contorno. borda: cor da luz de contorno."""
    return {"name": nome, "color": cor, "shade": sombra, "emission": emissao, "gloss": brilho,
            "outline": contorno, "texture": textura, "rim": borda}


MATERIAIS = [
    mat("rosto", "#ffffff", "#dc9c9c", contorno=0.006, textura="Bonk_rosto.png"),
    mat("pele", PELE, "#dc9c9c", contorno=0.006),
    mat("cabelo", "#261917", "#6c5260", brilho="#34231c", contorno=0.0065, borda="#221a20"),
    mat("faixa_testa", "#2a3a72", "#7a70a8", contorno=0.004),
    mat("placa", "#c4343a", "#9c5a80", brilho="#3a1a1a", contorno=0.004),
    mat("fita_azul", "#2f4f9e", "#7a70a8", contorno=0.004),
    mat("colete", "#1a8d8c", "#66789e", contorno=0.006),
    mat("colete_dentro", "#12615f", "#66789e", contorno=-1),
    mat("camisa", "#283a6c", "#70689c", contorno=0.005),
    mat("saiote", "#b0303a", "#90506e", contorno=0.005),
    mat("calca", "#15595f", "#586c94", contorno=0.007),
    mat("pano", "#f3eee2", "#b4a8c4", contorno=0.004),
    mat("luva", "#38282a", "#78648c", brilho="#1c1414", contorno=0.004),
    mat("couro", "#a8743a", "#a47884", contorno=0.004),
    mat("sapato", "#332528", "#74608a", brilho="#241c22", contorno=0.006),
    mat("sola", "#96704c", "#8c6878", contorno=0.004),
    mat("madeira", "#7c4a2a", "#8a6080", contorno=0.005),
    mat("ouro", "#f0bc45", "#c0806a", "#1c1000", brilho="#6a5420", contorno=0.004),
    mat("ouro_escuro", "#a8782a", "#a06c6c", contorno=-1),
    mat("orbe_mao", "#ffd23a", "#ffffff", contorno=-1),
    mat("halo_mao", "#ffbe1e", "#ffffff", contorno=-1),
    mat("raio_mao", "#fff6b0", "#ffffff", "#c8a020", contorno=-1),
]

# ------------------------------------------------------------ utilidades


def catmull(pontos, por_trecho=8, fechado=False):
    """Curva suave que passa por todos os pontos (tuplas ou Vectors)."""
    p = [np.array(x, float) for x in pontos]
    n = len(p)
    saida = []
    trechos = n if fechado else n - 1
    for i in range(trechos):
        p0 = p[(i - 1) % n] if fechado else p[max(i - 1, 0)]
        p1, p2 = p[i], p[(i + 1) % n]
        p3 = p[(i + 2) % n] if fechado else p[min(i + 2, n - 1)]
        for k in range(por_trecho):
            t = k / por_trecho
            saida.append(0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t +
                                (3 * p1 - p0 - 3 * p2 + p3) * t ** 3))
    if not fechado:
        saida.append(p[-1])
    return saida


def curva(pontos, por_trecho=8, fechado=False):
    return [Vector(x) for x in catmull(pontos, por_trecho, fechado)]


def cano(m, pontos, raios, mat_, peso, seg=10, achatar=1.0):
    """Tubo por um caminho, sem torcer; raios pode ser um número ou um por ponto."""
    n = len(pontos)
    if not isinstance(raios, (list, tuple)):
        raios = [raios] * n
    lado = None
    aneis = []
    for i, c in enumerate(pontos):
        d = (pontos[min(i + 1, n - 1)] - pontos[max(i - 1, 0)]).normalized()
        if lado is None:
            lado = d.orthogonal().normalized()
        else:
            lado = (lado - d * lado.dot(d)).normalized()
        outro = d.cross(lado)
        w = peso(c) if callable(peso) else peso
        aneis.append([m._vert(c + lado * math.cos(2 * math.pi * s / seg) * raios[i] +
                              outro * math.sin(2 * math.pi * s / seg) * raios[i] * achatar, w) for s in range(seg)])
    for a, b in zip(aneis, aneis[1:]):
        for s in range(seg):
            m._face([a[s], a[(s + 1) % seg], b[(s + 1) % seg], b[s]], mat_)
    for anel, c in ((aneis[0], pontos[0]), (aneis[-1], pontos[-1])):
        centro = m._vert(c, peso(c) if callable(peso) else peso)
        for s in range(seg):
            m._face([anel[s], anel[(s + 1) % seg], centro], mat_)


def argola(m, centro, eixo, raio, grossura, mat_, peso, seg=28, achatar=1.0):
    """Um aro (toro) em volta de um eixo."""
    eixo = Vector(eixo).normalized()
    u = eixo.orthogonal().normalized()
    v = eixo.cross(u)
    aneis = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        radial = u * math.cos(a) + v * math.sin(a)
        aneis.append([m._vert(centro + radial * (raio + math.cos(b) * grossura) +
                              eixo * math.sin(b) * grossura * achatar, peso)
                      for b in (2 * math.pi * k / 8 for k in range(8))])
    for i in range(seg):
        a, b = aneis[i], aneis[(i + 1) % seg]
        for k in range(8):
            m._face([a[k], a[(k + 1) % 8], b[(k + 1) % 8], b[k]], mat_)


def casca(m, fora, dentro, mat_, peso, mat_dentro=None, fechada=False):
    """Uma peça de pano com espessura, a partir de duas grades de pontos (linhas x colunas)."""
    w = peso if callable(peso) else (lambda _: peso)
    ve = [[m._vert(p, w(p)) for p in linha] for linha in fora]
    vi = [[m._vert(p, w(p)) for p in linha] for linha in dentro]
    linhas, colunas = len(ve), len(ve[0])
    ultima = colunas if fechada else colunas - 1
    for i in range(linhas - 1):
        for j in range(ultima):
            k = (j + 1) % colunas
            m._face([ve[i][j], ve[i][k], ve[i + 1][k], ve[i + 1][j]], mat_)
            m._face([vi[i][j], vi[i + 1][j], vi[i + 1][k], vi[i][k]], mat_dentro or mat_)
    for i in (0, linhas - 1):
        for j in range(ultima):
            k = (j + 1) % colunas
            m._face([ve[i][j], vi[i][j], vi[i][k], ve[i][k]], mat_)
    if not fechada:
        for j in (0, colunas - 1):
            for i in range(linhas - 1):
                m._face([ve[i][j], ve[i + 1][j], vi[i + 1][j], vi[i][j]], mat_)


def loft(m, aneis, mat_, peso):
    """Liga anéis de pontos (mesma quantidade) e fecha as pontas."""
    w = peso if callable(peso) else (lambda _: peso)
    ids = [[m._vert(p, w(p)) for p in anel] for anel in aneis]
    n = len(ids[0])
    for a, b in zip(ids, ids[1:]):
        for s in range(n):
            m._face([a[s], a[(s + 1) % n], b[(s + 1) % n], b[s]], mat_)
    for anel, pontos in ((ids[0], aneis[0]), (ids[-1], aneis[-1])):
        meio = sum(pontos, Vector()) / len(pontos)
        c = m._vert(meio, w(meio))
        for s in range(n):
            m._face([anel[s], anel[(s + 1) % n], c], mat_)


def suave(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


# ------------------------------------------------------------ cabeça

CENTRO = V(0, 0, 1.285)
LADO, FRENTE, ATRAS, CIMA, BAIXO = 0.212, 0.200, 0.222, 0.232, 0.232
CABECA = {"head": 1}
VAO_UV = math.radians(220)
UV_BASE, UV_ALTURA = 1.02, 0.52


def ponto_cabeca(direcao):
    """Deforma uma esfera unitária na cabeça: bochechas cheias, queixo pequeno, nariz arrebitado."""
    dx, dy, dz = direcao

    def p(v, e):
        return math.copysign(abs(v) ** e, v)

    x = LADO * p(dx, 0.90)
    y = (FRENTE if dy < 0 else ATRAS) * p(dy, 0.90)
    z = (CIMA if dz > 0 else BAIXO) * dz
    if dz < 0:
        t = -dz
        x *= 1 - 0.29 * t ** 2.6
        if dy < 0:
            y *= 1 - 0.07 * t * t
            y -= 0.024 * suave((t - 0.55) / 0.35) * -dy
        else:
            y *= 1 - 0.38 * t * t
            z *= 1 - 0.32 * t * dy
    d = Vector((dx, dy, dz))

    def bossa(alvo, largura):
        return math.exp(-((d - Vector(alvo).normalized()).length / largura) ** 2)

    extra = 0.0
    for s in (1, -1):
        extra += 0.008 * bossa((s * 0.64, -0.70, -0.34), 0.26)
        extra -= 0.006 * bossa((s * 0.38, -0.92, -0.10), 0.20)
    extra += 0.019 * bossa((0, -0.915, -0.40), 0.072)
    pos = V(x, y, z)
    return CENTRO + pos + pos.normalized() * extra


def raio_da_cabeca(arvore, angulo, z):
    """Distância do eixo até a pele, na altura z e no ângulo dado (0 = frente)."""
    rumo = V(math.sin(angulo), -math.cos(angulo), 0)
    origem = V(0, 0, z) + rumo * 0.8
    ponto = arvore.ray_cast(origem, -rumo, 0.8)[0]
    return math.hypot(ponto.x, ponto.y) if ponto else 0.02


def na_cabeca(arvore, angulo, z, folga=0.0):
    r = raio_da_cabeca(arvore, angulo, z) + folga
    return V(math.sin(angulo) * r, -math.cos(angulo) * r, z)


def cabeca(m):
    """A pele da cabeça, com as coordenadas da textura do rosto. Devolve a árvore para assentar peças."""
    voltas, faixas = 128, 80
    pontos = [ponto_cabeca((0, 0, -1))]
    for i in range(1, faixas):
        lat = -math.pi / 2 + math.pi * i / faixas
        for j in range(voltas):
            lon = 2 * math.pi * j / voltas
            pontos.append(ponto_cabeca((math.cos(lat) * math.sin(lon), -math.cos(lat) * math.cos(lon),
                                        math.sin(lat))))
    pontos.append(ponto_cabeca((0, 0, 1)))

    def indice(i, j):
        return 1 + (i - 1) * voltas + j % voltas

    faces = []
    for j in range(voltas):
        faces.append([0, indice(1, j + 1), indice(1, j)])
        faces.append([len(pontos) - 1, indice(faixas - 1, j), indice(faixas - 1, j + 1)])
    for i in range(1, faixas - 1):
        for j in range(voltas):
            faces.append([indice(i, j), indice(i, j + 1), indice(i + 1, j + 1), indice(i + 1, j)])

    base = len(m.verts)
    for co in pontos:
        m._vert(co, CABECA)
    for face in faces:
        angulos = []
        for v in face:
            co = pontos[v]
            angulos.append(math.atan2(co.x, -co.y) if math.hypot(co.x, co.y) > 1e-4 else None)
        validos = [a for a in angulos if a is not None]
        if max(validos) - min(validos) > math.pi:  # costura de trás
            angulos = [a + 2 * math.pi if a is not None and a < 0 else a for a in angulos]
            validos = [a for a in angulos if a is not None]
        media = sum(validos) / len(validos)
        uv = [(0.5 + (media if a is None else a) / VAO_UV, (pontos[v].z - UV_BASE) / UV_ALTURA)
              for v, a in zip(face, angulos)]
        m._face([base + v for v in face], "rosto", uv)
    return BVHTree.FromPolygons(pontos, faces), (pontos, faces)


def pescoco(m):
    cano(m, [V(0, 0.014, 0.955), V(0, 0.010, 1.015), V(0, 0.010, 1.085)], [0.064, 0.055, 0.058], "pele",
         lambda p: {"chest": 1} if p.z < 0.97 else {"neck": 1} if p.z < 1.05 else CABECA, seg=20)


def orelhas(m):
    for s in (1, -1):
        parte = Malha([])
        c = V(s * 0.209, 0.020, 1.255)
        parte.elipsoide(c, (0.016, 0.030, 0.044), None, {}, seg=16, pilhas=12)
        aro = curva([(c.x + s * 0.012, c.y + dy, c.z + dz) for dy, dz in
                     ((-0.010, 0.036), (0.012, 0.046), (0.030, 0.022), (0.028, -0.010), (0.012, -0.040),
                      (-0.008, -0.034))], 4)
        cano(parte, aro, 0.011, None, {}, seg=10)
        cano(parte, curva([(c.x + s * 0.014, c.y + 0.008, c.z + 0.018), (c.x + s * 0.016, c.y + 0.014, c.z - 0.004),
                           (c.x + s * 0.016, c.y - 0.006, c.z - 0.018)], 5), 0.006, None, {}, seg=8)
        verts, faces = esculpir(parte, 0.004, 2, 0.35)
        m.juntar(verts, faces, "pele", CABECA)


# ------------------------------------------------------------ pintura do rosto

def cor(h):
    return np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)], np.float32) / 255


def pintar_rosto(geometria, destino):
    """Pinta olhos, sobrancelhas, boca e marcas olhando o rosto de frente (em metros)."""
    pontos, faces = geometria
    lado_px = 1024
    px = np.full((lado_px, lado_px), np.nan, np.float32)
    pz = np.full((lado_px, lado_px), np.nan, np.float32)

    # Para cada pixel da textura, onde ele cai na cabeça (só a metade da frente).
    co = np.array([tuple(p) for p in pontos], np.float64)
    angulo = np.arctan2(co[:, 0], -co[:, 1])
    uv = np.stack([0.5 + angulo / VAO_UV, (co[:, 2] - UV_BASE) / UV_ALTURA], axis=1) * lado_px
    for face in faces:
        for k in range(1, len(face) - 1):
            tri = [face[0], face[k], face[k + 1]]
            if co[tri, 1].mean() > 0.02:
                continue
            a, b, c = uv[tri]
            det = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
            if abs(det) < 1e-9:
                continue
            x0, y0 = np.floor(np.minimum(np.minimum(a, b), c) - 1).astype(int)
            x1, y1 = np.ceil(np.maximum(np.maximum(a, b), c) + 1).astype(int)
            x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, lado_px - 1), min(y1, lado_px - 1)
            if x1 < x0 or y1 < y0:
                continue
            gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
            l1 = ((b[1] - c[1]) * (gx - c[0]) + (c[0] - b[0]) * (gy - c[1])) / det
            l2 = ((c[1] - a[1]) * (gx - c[0]) + (a[0] - c[0]) * (gy - c[1])) / det
            l3 = 1 - l1 - l2
            dentro = (l1 >= -0.02) & (l2 >= -0.02) & (l3 >= -0.02)
            iy, ix = np.nonzero(dentro)
            for destino_, eixo in ((px, 0), (pz, 2)):
                valores = l1 * co[tri[0], eixo] + l2 * co[tri[1], eixo] + l3 * co[tri[2], eixo]
                destino_[iy + y0, ix + x0] = valores[dentro]

    valido = ~np.isnan(px)
    X, Z = px[valido], pz[valido]
    tela = np.tile(cor(PELE), (len(X), 1))
    AA = 0.0009

    def pintar(sdf, tinta, alfa=1.0, borda=AA):
        a = np.clip(0.5 - sdf / borda, 0, 1) * alfa
        a = a[:, None] if np.ndim(a) else a
        tela[:] = tela * (1 - a) + tinta * a

    def poligono(x, z, pts):
        """Distância com sinal (negativa dentro) a um polígono."""
        d2 = np.full(x.shape, 1e9, np.float32)
        dentro = np.zeros(x.shape, bool)
        for (ax, az), (bx, bz) in zip(pts, pts[1:] + pts[:1]):
            ex, ez = bx - ax, bz - az
            t = np.clip(((x - ax) * ex + (z - az) * ez) / max(ex * ex + ez * ez, 1e-12), 0, 1)
            d2 = np.minimum(d2, (x - ax - ex * t) ** 2 + (z - az - ez * t) ** 2)
            if abs(ez) > 1e-12:
                cruza = ((az > z) != (bz > z)) & (x < ax + ex * (z - az) / ez)
                dentro ^= cruza
        return np.where(dentro, -1.0, 1.0) * np.sqrt(d2)

    def traco(x, z, pts, larguras):
        d = np.full(x.shape, 1e9, np.float32)
        n = len(pts)
        for i in range(n - 1):
            (ax, az), (bx, bz) = pts[i], pts[i + 1]
            ex, ez = bx - ax, bz - az
            t = np.clip(((x - ax) * ex + (z - az) * ez) / max(ex * ex + ez * ez, 1e-12), 0, 1)
            la, lb = (np.interp((i + k) / (n - 1), np.linspace(0, 1, len(larguras)), larguras) for k in (0, 1))
            d = np.minimum(d, np.hypot(x - ax - ex * t, z - az - ez * t) - (la + (lb - la) * t) / 2)
        return d

    def elipse(x, z, cx, cz, rx, rz, giro=0.0):
        c, s = math.cos(math.radians(giro)), math.sin(math.radians(giro))
        u = (x - cx) * c + (z - cz) * s
        v = -(x - cx) * s + (z - cz) * c
        return (np.hypot(u / rx, v / rz) - 1) * min(rx, rz)

    def liso(pts, fechado=False, n=8):
        return [(float(p[0]), float(p[1])) for p in catmull(pts, n, fechado)]

    sombra_pele = cor("#d98f72")

    # Rubor das bochechas e sombra sob a franja.
    for s in (1, -1):
        d = np.hypot((X - s * 0.122) / 0.040, (Z - 1.180) / 0.024)
        tela[:] += (cor("#ee7a6a") - tela) * (np.exp(-d * d) * 0.45)[:, None]
    topo = np.clip((Z - 1.350) / 0.040, 0, 1)
    tela[:] += (sombra_pele - tela) * (topo * 0.45)[:, None]

    olho_x, olho_z = 0.079, 1.262
    for s in (1, -1):
        x, z = s * (X - s * olho_x), Z - olho_z  # x local cresce para fora do rosto
        contorno = liso([(-0.043, -0.009), (-0.030, 0.018), (0.000, 0.025), (0.033, 0.034), (0.049, 0.022),
                         (0.043, -0.016), (0.012, -0.033), (-0.027, -0.028)], True)
        dentro = poligono(x, z, contorno)
        pintar(dentro, cor("#fffdfa"))
        pintar(np.maximum(dentro, 0.012 - z), cor("#c3c2dc"), 0.85, 0.006)  # sombra da pálpebra
        iris = np.maximum(elipse(x, z, -0.005, -0.003, 0.0255, 0.0315), dentro)
        pintar(iris, cor("#43200c"))
        miolo = np.maximum(elipse(x, z, -0.005, -0.004, 0.0215, 0.0270), dentro)
        grau = np.clip((0.012 - z) / 0.038, 0, 1)[:, None]
        pintar(miolo, cor("#7a3a10") * (1 - grau) + cor("#f4b23c") * grau)
        pintar(np.maximum(elipse(x, z, -0.005, 0.000, 0.0115, 0.0160), dentro), cor("#1b0b04"))
        pintar(elipse(x, z, -0.016, 0.009, 0.0085, 0.0095), cor("#ffffff"))
        pintar(elipse(x, z, 0.006, -0.019, 0.0042, 0.0042), cor("#fff6e0"), 0.95)

        cima = liso([(-0.045, -0.007), (-0.031, 0.019), (0.000, 0.026), (0.033, 0.035), (0.051, 0.022)])
        pintar(traco(x, z, cima, [0.0035, 0.0075, 0.0095, 0.0095, 0.0040]), cor("#2a1414"))
        pintar(traco(x, z, liso([(0.046, -0.012), (0.034, -0.026), (0.012, -0.034)]), [0.0034, 0.0024, 0.0006]),
               cor("#7a4032"), 0.85)

        sobrancelha = liso([(-0.055, 0.024), (-0.052, 0.054), (-0.024, 0.065), (0.022, 0.077), (0.058, 0.078),
                            (0.074, 0.064), (0.040, 0.056), (0.006, 0.047), (-0.030, 0.031)], True, 6)
        pintar(poligono(x, z, sobrancelha), cor("#1d1216"))

    # Ruga de concentração entre as sobrancelhas.
    for s in (1, -1):
        pintar(traco(X, Z, [(s * 0.006, 1.290), (s * 0.012, 1.306)], [0.0028, 0.0008]), sombra_pele)

    # Nariz: só a sombra de um lado e um brilho.
    pintar(traco(X, Z, liso([(0.004, 1.214), (0.014, 1.190), (0.002, 1.185)]), [0.001, 0.0048, 0.001]), cor("#c9755c"))
    pintar(elipse(X, Z, -0.005, 1.200, 0.0045, 0.0075), cor("#ffd9bd"), 0.8, 0.004)

    # Sorriso de dentes cerrados.
    boca = liso([(-0.062, 1.160), (-0.034, 1.150), (0.000, 1.148), (0.036, 1.153), (0.068, 1.170),
                 (0.050, 1.128), (0.016, 1.108), (-0.022, 1.110), (-0.048, 1.130)], True)
    forma = poligono(X, Z, boca)
    pintar(forma, cor("#6c1f26"))
    dentes = np.maximum(forma + 0.0036, (1.115 + 2.6 * (X - 0.004) ** 2) - Z)
    pintar(dentes, cor("#fffdf6"))
    meio = liso([(-0.056, 1.152), (-0.022, 1.130), (0.012, 1.128), (0.044, 1.142), (0.064, 1.163)])
    pintar(np.maximum(traco(X, Z, meio, [0.0030, 0.0030, 0.0030]), dentes), cor("#a89aa8"))
    for x, z0, z1 in ((-0.026, 1.112, 1.150), (0.004, 1.108, 1.150), (0.034, 1.116, 1.155)):
        pintar(np.maximum(traco(X, Z, [(x, z0), (x + 0.002, z1)], [0.0014, 0.0014]), dentes), cor("#cfc3cc"), 0.8)
    pintar(np.abs(forma) - 0.0022, cor("#471318"))
    pintar(traco(X, Z, liso([(-0.024, 1.092), (0.004, 1.087), (0.030, 1.093)]), [0.001, 0.0045, 0.001]),
           sombra_pele)
    pintar(traco(X, Z, [(0.070, 1.172), (0.080, 1.181)], [0.0035, 0.001]), cor("#7a3428"))

    # Marcas de briga: arranhões na bochecha direita e na testa.
    for ax, az, bx, bz in ((-0.152, 1.196, -0.128, 1.180), (-0.148, 1.180, -0.130, 1.168),
                           (0.026, 1.372, 0.044, 1.354), (0.018, 1.366, 0.032, 1.352)):
        pintar(traco(X, Z, [(ax, az), ((ax + bx) / 2, (az + bz) / 2 + 0.002), (bx, bz)],
                     [0.0008, 0.0042, 0.0008]), cor("#b04438"))

    # Curativo na bochecha esquerda.
    c, sn = math.cos(math.radians(28)), math.sin(math.radians(28))
    u = (X - 0.138) * c + (Z - 1.182) * sn
    v = -(X - 0.138) * sn + (Z - 1.182) * c

    def caixa(meia_u, meia_v, canto):
        qu, qv = np.abs(u) - meia_u + canto, np.abs(v) - meia_v + canto
        return np.hypot(np.maximum(qu, 0), np.maximum(qv, 0)) + np.minimum(np.maximum(qu, qv), 0) - canto

    pintar(caixa(0.040, 0.019, 0.010) - 0.0028, cor("#a8604c"), 0.6)
    pintar(caixa(0.040, 0.019, 0.010), cor("#efd3a6"))
    pintar(caixa(0.015, 0.0145, 0.003), cor("#fbeed2"))
    for du in (-0.029, -0.022, 0.022, 0.029):
        for dv in (-0.007, 0.006):
            pintar(np.hypot(u - du, v - dv) - 0.0022, cor("#b98a62"))

    imagem = np.zeros((lado_px, lado_px, 4), np.float32)
    imagem[..., :3] = cor(PELE)
    imagem[..., 3] = 1
    imagem[valido, :3] = np.clip(tela, 0, 1)
    img = bpy.data.images.new("rosto", lado_px, lado_px, alpha=True)
    img.pixels.foreach_set(imagem.ravel())
    img.filepath_raw = destino
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


# ------------------------------------------------------------ cabelo

def linha_do_cabelo(angulo):
    """Altura mais baixa da calota de cabelo em cada direção (0 = frente)."""
    graus = abs(math.degrees(math.atan2(math.sin(angulo), math.cos(angulo))))
    return float(np.interp(graus, [0, 45, 68, 80, 100, 115, 135, 180], [1.420, 1.405, 1.335, 1.345, 1.345,
                                                                        1.215, 1.150, 1.120]))


def mecha(m, inicio, meio, fim, largura, peso=CABECA, achatar=0.55, passos=12):
    """Mecha de desenho: corte com quina no meio e nas bordas, afinando até a ponta."""
    inicio, meio, fim = Vector(inicio), Vector(meio), Vector(fim)
    aneis = []
    for i in range(passos - 1):
        t = i / (passos - 1)
        c = inicio * (1 - t) ** 2 + meio * 2 * t * (1 - t) + fim * t * t
        d = ((meio - inicio) * (1 - t) + (fim - meio) * t).normalized()
        fora = c - V(0, 0.01, 1.30)
        fora = (fora - d * fora.dot(d)).normalized()
        lado = d.cross(fora).normalized()
        w = largura * 0.5 * (1 - t ** 2.1) * (0.88 + 0.42 * math.sin(math.pi * min(t * 1.2, 1)))
        h = w * achatar
        perfil = (lado * -w, lado * (-0.52 * w) + fora * (0.72 * h), fora * h,
                  lado * (0.52 * w) + fora * (0.72 * h), lado * w, fora * (-0.55 * h))
        aneis.append([m._vert(c + p, peso) for p in perfil])
    ponta = m._vert(fim, peso)
    n = 6
    for a, b in zip(aneis, aneis[1:]):
        for k in range(n):
            m._face([a[k], a[(k + 1) % n], b[(k + 1) % n], b[k]], "cabelo")
        for k in (0, 2, 4):
            m.quinas.add(tuple(sorted((a[k], b[k]))))
    for k in range(n):
        m._face([aneis[-1][k], aneis[-1][(k + 1) % n], ponta], "cabelo")
    for k in (0, 2, 4):
        m.quinas.add(tuple(sorted((aneis[-1][k], ponta))))
    base = m._vert(inicio, peso)
    for k in range(n):
        m._face([aneis[0][(k + 1) % n], aneis[0][k], base], "cabelo")


def cabelo(m, arvore):
    # Calota: cobre o couro cabeludo por baixo das mechas.
    voltas, faixas = 72, 30
    grade = []
    for i in range(faixas + 1):
        linha = []
        for j in range(voltas):
            ang = 2 * math.pi * j / voltas - math.pi
            base = linha_do_cabelo(ang)
            alto = CENTRO.z + CIMA - 0.004
            z = base + (alto - base) * math.sin(math.pi / 2 * i / faixas)
            linha.append(na_cabeca(arvore, ang, min(z, alto), 0.012))
        grade.append(linha)
    ids = [[m._vert(p, CABECA) for p in linha] for linha in grade]
    for a, b in zip(ids, ids[1:]):
        for j in range(voltas):
            m._face([a[j], a[(j + 1) % voltas], b[(j + 1) % voltas], b[j]], "cabelo")
    topo = m._vert(CENTRO + V(0, 0.01, CIMA + 0.022), CABECA)
    for j in range(voltas):
        m._face([ids[-1][j], ids[-1][(j + 1) % voltas], topo], "cabelo")

    # Volume por baixo dos espetos, para não aparecer o fundo entre eles.
    m.elipsoide(V(0, 0.022, 1.492), (0.208, 0.200, 0.105), "cabelo", CABECA, seg=48, pilhas=20)

    # Copa: mechas largas e curvas que se sobrepõem, seguindo a silhueta da arte.
    for inicio, meio, fim, largura in (
            ((-0.150, 0.010, 1.375), (-0.285, -0.005, 1.375), (-0.338, 0.015, 1.338), 0.105),
            ((-0.160, 0.000, 1.420), (-0.300, -0.015, 1.455), (-0.385, 0.005, 1.438), 0.135),
            ((-0.145, -0.025, 1.460), (-0.280, -0.050, 1.560), (-0.382, -0.030, 1.560), 0.155),
            ((-0.110, -0.050, 1.485), (-0.200, -0.095, 1.625), (-0.292, -0.070, 1.668), 0.160),
            ((-0.050, -0.070, 1.495), (-0.075, -0.135, 1.665), (-0.198, -0.105, 1.705), 0.165),
            ((0.025, -0.068, 1.495), (0.040, -0.128, 1.668), (-0.070, -0.098, 1.738), 0.140),
            ((0.070, -0.055, 1.490), (0.085, -0.112, 1.660), (0.165, -0.090, 1.712), 0.145),
            ((0.110, -0.038, 1.478), (0.205, -0.085, 1.625), (0.292, -0.055, 1.652), 0.155),
            ((0.140, -0.012, 1.455), (0.285, -0.040, 1.540), (0.355, -0.015, 1.610), 0.145),
            ((0.160, 0.005, 1.420), (0.305, -0.015, 1.465), (0.388, 0.015, 1.488), 0.130),
            ((0.150, 0.020, 1.385), (0.272, 0.000, 1.385), (0.342, 0.025, 1.372), 0.105),
            # Mechas menores preenchendo os vãos.
            ((-0.150, -0.050, 1.445), (-0.275, -0.085, 1.490), (-0.330, -0.060, 1.505), 0.095),
            ((-0.100, -0.075, 1.475), (-0.180, -0.130, 1.570), (-0.245, -0.100, 1.600), 0.100),
            ((0.000, -0.090, 1.480), (-0.028, -0.160, 1.580), (-0.090, -0.140, 1.650), 0.095),
            ((0.085, -0.075, 1.475), (0.140, -0.140, 1.565), (0.155, -0.115, 1.645), 0.095),
            ((0.140, -0.055, 1.450), (0.240, -0.095, 1.500), (0.305, -0.065, 1.545), 0.095),
            # Segunda fileira.
            ((0.000, 0.035, 1.500), (0.010, 0.055, 1.670), (-0.075, 0.070, 1.745), 0.165),
            ((-0.085, 0.050, 1.485), (-0.165, 0.090, 1.645), (-0.268, 0.100, 1.668), 0.160),
            ((0.085, 0.050, 1.485), (0.150, 0.090, 1.645), (0.170, 0.110, 1.722), 0.155),
            ((-0.120, 0.080, 1.450), (-0.265, 0.140, 1.525), (-0.352, 0.160, 1.508), 0.145),
            ((0.120, 0.080, 1.450), (0.250, 0.140, 1.560), (0.322, 0.165, 1.602), 0.145),
            # Atrás.
            ((0.000, 0.115, 1.470), (0.000, 0.265, 1.560), (0.015, 0.320, 1.620), 0.175),
            ((-0.095, 0.125, 1.440), (-0.190, 0.262, 1.500), (-0.245, 0.305, 1.560), 0.165),
            ((0.095, 0.125, 1.440), (0.190, 0.262, 1.500), (0.245, 0.305, 1.560), 0.165),
            ((-0.125, 0.105, 1.370), (-0.255, 0.215, 1.375), (-0.325, 0.235, 1.405), 0.140),
            ((0.125, 0.105, 1.370), (0.255, 0.215, 1.375), (0.325, 0.235, 1.405), 0.140),
            ((0.000, 0.160, 1.390), (0.000, 0.325, 1.385), (0.025, 0.388, 1.420), 0.170),
            ((-0.085, 0.145, 1.320), (-0.170, 0.290, 1.290), (-0.230, 0.335, 1.295), 0.150),
            ((0.085, 0.145, 1.320), (0.170, 0.290, 1.290), (0.230, 0.335, 1.295), 0.150),
            ((0.000, 0.165, 1.285), (0.000, 0.290, 1.220), (0.020, 0.315, 1.140), 0.150),
            ((-0.095, 0.135, 1.245), (-0.155, 0.235, 1.185), (-0.205, 0.235, 1.110), 0.115),
            ((0.095, 0.135, 1.245), (0.155, 0.235, 1.185), (0.205, 0.235, 1.110), 0.115)):
        mecha(m, inicio, meio, fim, largura, achatar=0.50)
    # Franja que cai por cima da faixa e costeletas na frente das orelhas.
    for inicio, meio, fim, largura in (
            ((-0.030, -0.140, 1.500), (-0.090, -0.212, 1.505), (-0.128, -0.200, 1.392), 0.084),
            ((0.025, -0.140, 1.512), (0.010, -0.215, 1.532), (-0.040, -0.205, 1.458), 0.064),
            ((0.045, -0.135, 1.505), (0.110, -0.212, 1.515), (0.132, -0.200, 1.405), 0.074),
            ((-0.080, -0.115, 1.495), (-0.160, -0.180, 1.495), (-0.182, -0.172, 1.350), 0.078),
            ((0.100, -0.105, 1.488), (0.180, -0.175, 1.478), (0.196, -0.162, 1.375), 0.072),
            ((-0.172, -0.085, 1.425), (-0.228, -0.105, 1.320), (-0.196, -0.135, 1.195), 0.062),
            ((0.172, -0.085, 1.425), (0.228, -0.105, 1.325), (0.200, -0.132, 1.205), 0.058)):
        mecha(m, inicio, meio, fim, largura, achatar=0.45)


# ------------------------------------------------------------ faixa da testa

def faixa_testa(m, arvore):
    voltas = 88
    fora, dentro = [], []
    for z, folga in ((1.388, 0.018), (1.394, 0.026), (1.420, 0.028), (1.448, 0.026), (1.455, 0.018)):
        linha_f, linha_d = [], []
        for j in range(voltas):
            ang = 2 * math.pi * j / voltas
            queda = 0.022 * (1 - math.cos(ang)) / 2
            dobra = 0.0014 * math.sin(ang * 17 + z * 400)
            linha_f.append(na_cabeca(arvore, ang, z - queda, folga + dobra))
            linha_d.append(na_cabeca(arvore, ang, z - queda, 0.008))
        fora.append(linha_f)
        dentro.append(linha_d)
    casca(m, fora, dentro, "faixa_testa", CABECA, fechada=True)

    def frente(x, z, folga):
        ang = math.asin(max(-0.95, min(0.95, x / 0.19)))
        for _ in range(3):
            r = raio_da_cabeca(arvore, ang, z)
            ang = math.asin(max(-0.95, min(0.95, x / r)))
        return na_cabeca(arvore, ang, z, folga)

    # Placa vermelha em forma de escudo, curvada junto com a testa.
    xs = [-0.088, -0.060, -0.030, 0.0, 0.030, 0.060, 0.088]
    xs = list(np.linspace(-0.088, 0.088, 23))
    alto = lambda x: float(np.interp(x, [-0.088, -0.070, 0, 0.070, 0.088], [1.445, 1.474, 1.480, 1.474, 1.445]))
    baixo = lambda x: float(np.interp(x, [-0.088, -0.055, 0, 0.055, 0.088], [1.437, 1.394, 1.372, 1.394, 1.437]))
    placa_f = [[frente(x, baixo(x) + (alto(x) - baixo(x)) * k / 6, 0.040) for x in xs] for k in range(7)]
    placa_d = [[frente(x, baixo(x) + (alto(x) - baixo(x)) * k / 6, 0.024) for x in xs] for k in range(7)]
    casca(m, placa_f, placa_d, "placa", CABECA)
    borda = [frente(x, alto(x), 0.042) for x in xs] + [frente(x, baixo(x), 0.042) for x in reversed(xs)]
    cano(m, borda + [borda[0]], 0.0062, "ouro", CABECA, seg=8)

    def risco(pts, raio=0.0042):
        cano(m, [frente(x, z, 0.043) for x, z in curva_reta(pts)], raio, "ouro", CABECA, seg=8)

    risco(((0.0, 1.462), (0.022, 1.428), (0.0, 1.394), (-0.022, 1.428), (0.0, 1.462)))
    for s in (1, -1):
        risco(((s * 0.070, 1.452), (s * 0.038, 1.428), (s * 0.052, 1.406)), 0.0038)
    m.elipsoide(frente(0, 1.428, 0.046), (0.010, 0.008, 0.010), "ouro", CABECA, seg=12, pilhas=8)

    # Nó do lado esquerdo e as duas pontas ao vento.
    no = na_cabeca(arvore, math.radians(105), 1.406, 0.040)
    m.elipsoide(no, (0.030, 0.038, 0.032), "faixa_testa", CABECA, seg=16, pilhas=12)
    argola(m, no + V(0.012, 0.004, 0.004), (1, 0.3, 0.2), 0.024, 0.012, "placa", CABECA, seg=20)
    solta = {"head": 0.4, "hair": 0.6}
    for material, pontos, larguras in (
            ("placa", ((no.x, no.y + 0.01, no.z + 0.012), (0.300, 0.085, 1.458), (0.372, 0.105, 1.418),
                       (0.452, 0.122, 1.440), (0.535, 0.135, 1.468)), (0.018, 0.028, 0.032, 0.036, 0.030)),
            ("fita_azul", ((no.x, no.y + 0.02, no.z - 0.012), (0.285, 0.110, 1.352), (0.355, 0.135, 1.348),
                           (0.430, 0.150, 1.292), (0.495, 0.168, 1.262)), (0.018, 0.028, 0.032, 0.034, 0.028))):
        tira(m, curva(pontos, 6), larguras, 0.0055, (0, 0, 1), material,
             lambda p, x0=no.x: CABECA if p.x < x0 + 0.04 else solta, rabo=0.045)


def curva_reta(pontos, por_trecho=6):
    saida = []
    for (ax, az), (bx, bz) in zip(pontos, pontos[1:]):
        saida += [(ax + (bx - ax) * k / por_trecho, az + (bz - az) * k / por_trecho) for k in range(por_trecho)]
    return saida + [pontos[-1]]


def tira(m, pontos, larguras, espessura, lado, material, peso, rabo=0.0):
    """Tira de pano com espessura; rabo recorta a ponta em V (rabo de andorinha)."""
    w = peso if callable(peso) else (lambda _: peso)
    n = len(pontos)
    aneis = []
    for i, c in enumerate(pontos):
        d = (pontos[min(i + 1, n - 1)] - pontos[max(i - 1, 0)]).normalized()
        u = Vector(lado)
        u = (u - d * u.dot(d)).normalized()
        v = d.cross(u).normalized()
        meia = float(np.interp(i / (n - 1), np.linspace(0, 1, len(larguras)), larguras)) / 2 * 1.5
        recuo = d * -rabo if i == n - 1 else Vector()
        cantos = (u * -meia - v * (espessura / 2), -v * (espessura * 0.9) + recuo, u * meia - v * (espessura / 2),
                  u * meia + v * (espessura / 2), v * (espessura * 0.9) + recuo, u * -meia + v * (espessura / 2))
        aneis.append([m._vert(c + p, w(c)) for p in cantos])
    for a, b in zip(aneis, aneis[1:]):
        for k in range(6):
            m._face([a[k], a[(k + 1) % 6], b[(k + 1) % 6], b[k]], material)
    for anel in (aneis[0], aneis[-1]):
        m._face([anel[0], anel[1], anel[4], anel[5]], material)
        m._face([anel[1], anel[2], anel[3], anel[4]], material)


# ------------------------------------------------------------ tronco

# Altura, centro em y, meia largura, frente e costas.
TRONCO = ((0.590, 0.000, 0.112, 0.084, 0.084), (0.660, 0.000, 0.108, 0.082, 0.082),
          (0.720, 0.000, 0.110, 0.084, 0.084), (0.800, -0.002, 0.130, 0.098, 0.090),
          (0.870, -0.004, 0.155, 0.112, 0.096), (0.930, -0.002, 0.162, 0.106, 0.094),
          (0.965, 0.002, 0.140, 0.088, 0.084), (0.990, 0.006, 0.090, 0.070, 0.070),
          (1.008, 0.008, 0.052, 0.050, 0.050))


def perfil(z):
    zs = [a[0] for a in TRONCO]
    z = max(zs[0], min(zs[-1], z))
    i = max(0, min(len(zs) - 2, int(np.searchsorted(zs, z, "right")) - 1))
    p = [np.array(TRONCO[max(0, min(len(zs) - 1, i + k))][1:]) for k in (-1, 0, 1, 2)]
    t = (z - zs[i]) / (zs[i + 1] - zs[i])
    return 0.5 * (2 * p[1] + (p[2] - p[0]) * t + (2 * p[0] - 5 * p[1] + 4 * p[2] - p[3]) * t * t +
                  (3 * p[1] - p[0] - 3 * p[2] + p[3]) * t ** 3)


def torso(ang, z, folga=0.0):
    """Ponto na superfície do tronco (ang 0 = frente, positivo para o lado esquerdo dele)."""
    cy, rx, frente, costas = perfil(z)
    s, c = math.sin(ang), math.cos(ang)
    e = 2 / 2.4
    ry = (frente if c > 0 else costas) + folga
    return V((rx + folga) * math.copysign(abs(s) ** e, s), cy - ry * math.copysign(abs(c) ** e, c), z)


def angulo_de_x(x, z, folga=0.0):
    rx = perfil(z)[1] + folga
    u = max(-0.999, min(0.999, x / rx))
    return math.asin(math.copysign(abs(u) ** 1.2, u))


def peso_tronco(p):
    z = p.z
    if z < 0.66:
        return {"hips": 1}
    if z < 0.74:
        return mistura("hips", "spine", suave((z - 0.66) / 0.08))
    if z < 0.86:
        return mistura("spine", "chest", suave((z - 0.76) / 0.10))
    return {"chest": 1}


def camisa(m):
    zs = np.linspace(0.595, 1.004, 30)
    loft(m, [[torso(2 * math.pi * j / 48 - math.pi, z) for j in range(48)] for z in zs], "camisa", peso_tronco)
    argola(m, V(0, 0.006, 0.994), (0, -0.25, 1), 0.066, 0.009, "camisa", {"chest": 1})


def cava(z):
    """Quanto a cava (buraco do braço) entra no colete em cada altura."""
    t = (z - 0.935) / 0.100
    return math.radians(36) * math.sqrt(max(0.0, 1 - t * t))


def colete(m):
    z0, z1 = 0.665, 0.986
    linhas, colunas = 34, 18
    meia = math.pi / 2

    def borda_v(s, z):
        """x da borda da frente: a aba esquerda cruza por cima, a direita some por baixo."""
        if s > 0:
            return float(np.interp(z, [0.665, 0.986], [-0.062, 0.084]))
        return float(np.interp(z, [0.665, 0.800, 0.986], [0.012, 0.012, -0.084]))

    def peca(angulos, folga, material, bordas):
        fora, dentro = [], []
        for i in range(linhas):
            z = z0 + (z1 - z0) * i / (linhas - 1)
            a, b = angulos(z, folga)
            fora.append([torso(a + (b - a) * j / (colunas - 1), z, folga) for j in range(colunas)])
            dentro.append([torso(a + (b - a) * j / (colunas - 1), z, folga - 0.008) for j in range(colunas)])
        casca(m, fora, dentro, material, peso_tronco, "colete_dentro")
        # Debrum dourado nas bordas escolhidas.
        for j in bordas:
            cano(m, [linha[j] for linha in fora], 0.0095, "ouro", peso_tronco, seg=8)
        cano(m, fora[0], 0.0085, "ouro", peso_tronco, seg=8)

    peca(lambda z, f: (angulo_de_x(borda_v(1, z), z, f), meia - cava(z)), 0.019, "colete", (0, colunas - 1))
    peca(lambda z, f: (-meia + cava(z), angulo_de_x(borda_v(-1, z), z, f)), 0.013, "colete", (0, colunas - 1))
    colunas = 44
    peca(lambda z, f: (meia + cava(z), 3 * meia - cava(z)), 0.015, "colete", (0, colunas - 1))
    # Costuras dos ombros ligando frente e costas.
    for s in (1, -1):
        cano(m, [torso(s * a, z1, 0.015) for a in np.linspace(math.radians(52), math.radians(128), 10)],
             0.0095, "ouro", {"chest": 1}, seg=8)

    # Emblema no peito.
    z = 0.890
    p = torso(angulo_de_x(0.090, z, 0.019), z, 0.022)
    normal = V(0.45, -1, 0.05).normalized()
    argola(m, p, normal, 0.024, 0.0062, "ouro", {"chest": 1})
    m.elipsoide(p - normal * 0.002, (0.022, 0.008, 0.022), "camisa", {"chest": 1}, seg=20, pilhas=8)
    topo, esq, dire = p + V(0, -0.010, 0.014), p + V(-0.012, -0.008, -0.009), p + V(0.012, -0.012, -0.009)
    cano(m, [topo, esq, dire, topo], 0.0032, "ouro", {"chest": 1}, seg=6)


# ------------------------------------------------------------ cintura

def saiote(m):
    def peso_de(lado):
        def peso(p):
            t = suave((0.690 - p.z) / 0.12)
            return {"hips": 1 - 0.55 * t, "thigh." + lado: 0.55 * t}
        return peso

    z_alto, z_baixo = 0.695, 0.545
    linhas, colunas = 12, 16
    # Quatro abas: frente e costas de cada lado, com aberturas que crescem para baixo.
    for ini, fim, lado, gira in ((2, 82, "L", 1), (98, 178, "L", 1), (-82, -2, "R", -1), (-178, -98, "R", -1)):
        fora, dentro = [], []
        for i in range(linhas):
            k = i / (linhas - 1)  # 0 = barra, 1 = cintura
            abre = (1 - k) * 7
            linha_f, linha_d = [], []
            for j in range(colunas):
                u = j / (colunas - 1)
                ang = math.radians(ini + abre + (fim - ini - 2 * abre) * u)
                barra = z_baixo - 0.030 * abs(2 * u - 1) ** 3
                z = barra + (z_alto - barra) * k
                folga = 0.026 + 0.050 * (1 - k) ** 1.3 + 0.004 * math.sin(u * 14 + gira) * (1 - k)
                linha_f.append(torso(ang, max(z, 0.60), folga) + V(0, 0, z - max(z, 0.60)))
                linha_d.append(torso(ang, max(z, 0.60), folga - 0.010) + V(0, 0, z - max(z, 0.60)))
            fora.append(linha_f)
            dentro.append(linha_d)
        casca(m, fora, dentro, "saiote", peso_de(lado))
        cano(m, fora[0], 0.0100, "ouro", peso_de(lado), seg=8)
        for j in (0, colunas - 1):
            cano(m, [linha[j] for linha in fora], 0.0085, "ouro", peso_de(lado), seg=8)


def faixa_cintura(m):
    voltas = 72
    for z0, z1, folga, giro in ((0.668, 0.718, 0.036, 0.0), (0.694, 0.740, 0.040, 1.0)):
        fora, dentro = [], []
        for i in range(8):
            k = i / 7
            linha_f, linha_d = [], []
            for j in range(voltas):
                ang = 2 * math.pi * j / voltas
                z = z0 + (z1 - z0) * k + giro * 0.010 * math.sin(ang + 0.6)
                ruga = 0.0035 * math.sin(k * math.pi * 3 + ang * 2) + 0.004 * math.sin(math.pi * k)
                linha_f.append(torso(ang, z, folga + ruga))
                linha_d.append(torso(ang, z, 0.016))
            fora.append(linha_f)
            dentro.append(linha_d)
        casca(m, fora, dentro, "pano", peso_tronco, fechada=True)

    quadril = {"hips": 1}
    no = torso(math.radians(-16), 0.704, 0.052)
    m.elipsoide(no, (0.034, 0.026, 0.030), "pano", quadril, seg=18, pilhas=12)
    argola(m, no + V(0.004, -0.004, 0.002), (0.9, -0.5, 0.4), 0.026, 0.013, "pano", quadril)
    argola(m, no + V(-0.006, -0.002, -0.004), (-0.5, -0.6, 0.9), 0.022, 0.011, "pano", quadril)

    def pendura(p):
        return {"hips": 1} if p.z > 0.58 else {"hips": 0.7, "thigh.R": 0.3}

    tira(m, curva([(no.x - 0.012, no.y - 0.006, no.z - 0.012), (-0.085, -0.190, 0.610), (-0.095, -0.186, 0.515),
                   (-0.132, -0.184, 0.405)], 6), (0.026, 0.034, 0.042, 0.050), 0.011, (1, 0, 0), "pano", pendura,
         rabo=0.028)
    tira(m, curva([(no.x + 0.008, no.y - 0.008, no.z - 0.012), (-0.020, -0.196, 0.590), (-0.036, -0.192, 0.470)], 6),
         (0.026, 0.034, 0.044), 0.011, (1, 0, 0), "pano", pendura, rabo=0.028)

    # Corrente de contas e moeda, do lado esquerdo.
    de, ate = torso(math.radians(8), 0.700, 0.052), torso(math.radians(62), 0.706, 0.056)
    for i in range(13):
        t = i / 12
        p = de.lerp(ate, t) + V(0.004, -0.030, -0.080) * math.sin(math.pi * t)
        r = 0.0135 if i % 2 == 0 else 0.0105
        m.elipsoide(p, (r, r, r), "ouro", quadril, seg=12, pilhas=8)
    alto = de.lerp(ate, 0.62) + V(0.004, -0.034, -0.076)
    moeda = alto + V(0.004, -0.010, -0.070)
    cano(m, [alto, moeda + V(0, 0, 0.026)], 0.0045, "ouro", quadril, seg=6)
    normal = V(0.3, -1, 0).normalized()
    m.elipsoide(moeda, (0.028, 0.008, 0.028), "ouro", quadril, seg=22, pilhas=8)
    argola(m, moeda - V(0, 0.008, 0), normal, 0.019, 0.004, "ouro_escuro", quadril)
    m.elipsoide(moeda - V(0, 0.009, 0), (0.007, 0.005, 0.007), "ouro_escuro", quadril, seg=10, pilhas=8)


# ------------------------------------------------------------ pernas

def pernas(m):
    parte = Malha([])
    parte.elipsoide(V(0, 0.002, 0.605), (0.118, 0.090, 0.088), None, {}, seg=32, pilhas=20)
    for s in (1, -1):
        caminho = curva([(s * 0.070, 0.0, 0.625), (s * 0.108, -0.004, 0.500), (s * 0.133, -0.006, 0.370),
                         (s * 0.148, 0.002, 0.270), (s * 0.152, 0.004, 0.232)], 10)
        aneis = []
        for i, c in enumerate(caminho):
            r = float(np.interp(c.z, [0.232, 0.250, 0.290, 0.360, 0.440, 0.540, 0.625],
                                [0.052, 0.078, 0.114, 0.112, 0.100, 0.082, 0.064]))
            anel = []
            for j in range(48):
                a = 2 * math.pi * j / 48
                dobra = (0.085 * math.sin(c.z * 92 + 2 * a + s) * math.exp(-((c.z - 0.300) / 0.050) ** 2) +
                         0.075 * math.sin(c.z * 66 - 3 * a * s) * math.exp(-((c.z - 0.430) / 0.070) ** 2) +
                         0.060 * math.sin(a * 9 + s) * math.exp(-((c.z - 0.262) / 0.035) ** 2))
                rr = r * (1 + dobra)
                anel.append(c + V(math.cos(a) * rr, math.sin(a) * rr * 1.04, 0))
            aneis.append(anel)
        loft(parte, aneis, None, {})
    verts, faces = esculpir(parte, 0.0062, 2, 0.45)

    def peso(p):
        if p.z > 0.615:
            return {"hips": 1}
        lado = "L" if p.x > 0 else "R"
        if p.z > 0.50:
            t = suave((0.615 - p.z) / 0.115)
            meio = suave(abs(p.x) / 0.06)
            return {"hips": 1 - t * meio, "thigh." + lado: t * meio}
        t = suave((0.405 - p.z) / 0.09)
        return {"thigh." + lado: 1 - t, "shin." + lado: t}

    m.juntar(verts, faces, "calca", peso)

    for s in (1, -1):
        lado = "L" if s > 0 else "R"
        canela = {"shin." + lado: 1}
        # Ataduras em espiral.
        grade = []
        for i in range(30):
            z = 0.098 + (0.242 - 0.098) * i / 29
            cx = s * float(np.interp(z, [0.095, 0.242], [0.155, 0.150]))
            r = float(np.interp(z, [0.098, 0.170, 0.225, 0.242], [0.047, 0.054, 0.062, 0.058]))
            linha = []
            for j in range(36):
                a = 2 * math.pi * j / 36
                espiral = ((z / 0.030 + s * a / (2 * math.pi)) % 1.0)
                rr = r + 0.0065 * espiral
                linha.append(V(cx + math.cos(a) * rr, 0.004 + math.sin(a) * rr * 1.05, z))
            grade.append(linha)
        loft(m, grade, "pano", canela)
        sapato(m, s, lado)


def sapato(m, s, lado):
    pe = {"foot." + lado: 1}
    base = V(s * 0.155, 0.0, 0.0)
    abre = math.radians(9 * s)

    def girar(p):
        x, y = p.x - base.x, p.y
        return V(base.x + x * math.cos(abre) - y * math.sin(abre), x * math.sin(abre) + y * math.cos(abre), p.z)

    def anel(y, largura, altura, centro, chao, n=28):
        pontos = []
        for j in range(n):
            a = 2 * math.pi * j / n
            c, sn = math.cos(a), math.sin(a)
            x = largura * math.copysign(abs(c) ** 0.8, c)
            z = max(centro + altura * math.copysign(abs(sn) ** 0.8, sn), chao)
            pontos.append(girar(V(base.x + x, y, z)))
        return pontos

    forma = ((0.074, 0.028, 0.026, 0.052), (0.058, 0.050, 0.044, 0.054), (0.020, 0.060, 0.052, 0.058),
             (-0.030, 0.064, 0.046, 0.052), (-0.080, 0.067, 0.040, 0.046), (-0.122, 0.060, 0.034, 0.042),
             (-0.148, 0.038, 0.022, 0.036), (-0.156, 0.012, 0.008, 0.034))
    suaves = catmull(forma, 4)
    loft(m, [anel(y, w, h, c, 0.020) for y, w, h, c in suaves], "sapato", pe)
    loft(m, [anel(y - 0.001, w * 1.06 + 0.001, 0.010, 0.012, 0.003) for y, w, h, c in suaves], "sola", pe)
    # Tira no peito do pé e a boca do sapato.
    cano(m, [girar(V(base.x + 0.067 * math.cos(a), -0.050, 0.046 + 0.048 * math.sin(a)))
             for a in np.linspace(0.05, math.pi - 0.05, 18)], 0.0075, "couro", pe, seg=8)
    argola(m, girar(V(base.x, 0.006, 0.098)), (0, -0.12, 1), 0.052, 0.009, "sapato",
           {"foot." + lado: 0.5, "shin." + lado: 0.5})
    m.elipsoide(girar(V(base.x + 0.052 * s, -0.050, 0.058)), (0.008, 0.008, 0.008), "ouro", pe, seg=10, pilhas=8)


# ------------------------------------------------------------ braços e mãos

def bracos(m):
    for s, lado in ((1, "L"), (-1, "R")):
        ombro, cotovelo, pulso = V(s * 0.170, 0.004, 0.945), V(s * 0.255, 0.0, 0.775), V(s * 0.315, -0.002, 0.605)
        sup, ant, mao = "upperarm." + lado, "forearm." + lado, "hand." + lado
        alto, baixo = cotovelo - ombro, pulso - cotovelo

        def braco(t):
            """Posição, raio e pesos ao longo do braço; 0 ombro, 1 cotovelo, 2 pulso."""
            if t <= 1:
                p = ombro + alto * t
                r = float(np.interp(t, [0, 0.22, 0.52, 0.80, 1.0], [0.054, 0.069, 0.066, 0.049, 0.045]))
            else:
                p = cotovelo + baixo * (t - 1)
                r = float(np.interp(t, [1.0, 1.22, 1.50, 1.80, 2.0], [0.045, 0.059, 0.052, 0.037, 0.033]))
            if t < 0.3:
                w = mistura("chest", sup, 0.7 + 0.3 * suave(t / 0.3))
            elif t < 1.78:
                w = mistura(sup, ant, suave((t - 0.82) / 0.36))
            else:
                w = mistura(ant, mao, suave((t - 1.82) / 0.30))
            return p, r, w

        def luva_de_tubo(t0, t1, extra, material, n=14, seg=24, espiral=0.0):
            aneis = []
            for i in range(n):
                t = t0 + (t1 - t0) * i / (n - 1)
                p, r, w = braco(t)
                d = (braco(min(t + 0.02, 2))[0] - braco(max(t - 0.02, 0))[0]).normalized()
                u = d.orthogonal().normalized()
                if aneis:
                    u = (ultimo - d * ultimo.dot(d)).normalized()
                ultimo = u
                v = d.cross(u)
                anel = []
                for j in range(seg):
                    a = 2 * math.pi * j / seg
                    degrau = espiral * ((t * 9.0 + s * j / seg) % 1.0)
                    anel.append(m._vert(p + (u * math.cos(a) + v * math.sin(a)) * (r + extra + degrau), w))
                aneis.append(anel)
            for a, b in zip(aneis, aneis[1:]):
                for j in range(seg):
                    m._face([a[j], a[(j + 1) % seg], b[(j + 1) % seg], b[j]], material)
            for anel, t in ((aneis[0], t0), (aneis[-1], t1)):
                p, _, w = braco(t)
                c = m._vert(p, w)
                for j in range(seg):
                    m._face([anel[j], anel[(j + 1) % seg], c], material)

        luva_de_tubo(0.34, 2.02, 0.0, "pele", n=36)
        m.elipsoide(ombro + V(s * 0.004, 0, -0.012), (0.074, 0.068, 0.066), "camisa", mistura("chest", sup, 0.68),
                    seg=24, pilhas=16)
        luva_de_tubo(0.02, 0.52, 0.009, "camisa", n=12)
        p, r, w = braco(0.52)
        argola(m, p, alto, r + 0.008, 0.0065, "camisa", w)
        luva_de_tubo(1.28, 1.86, 0.004, "pano", n=34, espiral=0.0055)
        luva_de_tubo(1.82, 2.02, 0.011, "couro", n=8)
        for t in (1.84, 2.00):
            p, r, w = braco(t)
            argola(m, p, baixo, r + 0.012, 0.0052, "luva", w)
        maos(m, s, lado, pulso, baixo.normalized())


def maos(m, s, lado, pulso, desce):
    """Mão esquerda em joinha; direita aberta em concha, segurando a energia."""
    frente = V(0, -1, 0)
    frente = (frente - desce * frente.dot(desce)).normalized()
    dentro = V(-s, 0, 0)
    dentro = (dentro - desce * dentro.dot(desce) - frente * dentro.dot(frente)).normalized()

    def p(d, f, i):
        return pulso + desce * d + frente * f + dentro * i

    parte = Malha([])

    def dedo(pontos, raios):
        caminho = curva(pontos, 5)
        r = [float(np.interp(k / (len(caminho) - 1), np.linspace(0, 1, len(raios)), raios))
             for k in range(len(caminho))]
        cano(parte, caminho, r, None, {}, seg=10)
        ponta = caminho[-1]
        parte.elipsoide(ponta, (r[-1] * 0.99,) * 3, None, {}, seg=10, pilhas=8)

    if s > 0:  # punho fechado, polegar esticado para a frente (vira "para cima" com o braço erguido)
        parte.elipsoide(p(0.048, 0.002, 0.0), (0.030, 0.044, 0.042), None, {}, expoente=0.7, seg=18, pilhas=12)
        for k, f in enumerate((0.030, 0.008, -0.014, -0.035)):
            r = (0.0150, 0.0150, 0.0145, 0.0130)[k]
            dedo([p(0.060, f, -0.004), p(0.098, f, 0.004), p(0.094, f, 0.040), p(0.060, f, 0.036)],
                 (r, r, r * 0.9))
        dedo([p(0.026, 0.028, 0.006), p(0.058, 0.062, 0.014), p(0.096, 0.090, 0.012)], (0.024, 0.0185, 0.0168))
    else:  # palma voltada para a frente (para cima com o braço erguido), dedos em concha
        d = desce
        parte.elipsoide(p(0.048, 0.0, 0.0), (0.040, 0.030, 0.044), None, {}, expoente=0.7, seg=18, pilhas=12)
        for k, i in enumerate((-0.032, -0.011, 0.011, 0.031)):
            r = (0.0125, 0.0140, 0.0145, 0.0138)[k]
            dedo([p(0.062, 0.000, i), p(0.098, 0.006, i * 1.12), p(0.118, 0.028, i * 1.2),
                  p(0.122, 0.052, i * 1.2)], (r, r * 0.95, r * 0.85))
        dedo([p(0.028, 0.006, -0.030), p(0.050, 0.022, -0.054), p(0.064, 0.050, -0.060)], (0.022, 0.0170, 0.0140))

    verts, faces = esculpir(parte, 0.0042, 2, 0.45)

    def material(c):
        rel = c - pulso
        ao_longo, adiante = rel.dot(desce), rel.dot(frente)
        if s > 0:
            return "pele" if ao_longo > 0.082 or adiante > 0.062 or \
                (rel.dot(dentro) > 0.016 and ao_longo > 0.050) else "luva"
        polegar = rel.dot(dentro) < -0.047
        return "pele" if ao_longo > 0.084 or polegar else "luva"

    m.juntar(verts, faces, material, {"hand." + lado: 1})


# ------------------------------------------------------------ bastão e energia

def bastao(m):
    alto, baixo = V(-0.455, 0.175, 1.262), V(0.445, 0.160, 0.520)
    peso = {"chest": 1}
    rumo = (baixo - alto).normalized()
    comprimento = (baixo - alto).length
    cano(m, [alto, baixo], 0.021, "madeira", peso, seg=16)
    for de, ate in ((0.135, 0.205), (comprimento - 0.205, comprimento - 0.135)):
        aneis = []
        for i in range(20):
            d = de + (ate - de) * i / 19
            aneis.append(d)
        cano(m, [alto + rumo * d for d in aneis],
             [0.0245 + 0.0022 * (((d - de) / 0.018) % 1.0) for d in aneis], "pano", peso, seg=16)
    for ponta, r in ((alto, rumo), (baixo, -rumo)):
        cano(m, [ponta + r * d for d in (0.0, 0.006, 0.098, 0.105)], [0.028, 0.034, 0.032, 0.026], "ouro", peso,
             seg=20)
        for d in (0.010, 0.040, 0.094, 0.122):
            argola(m, ponta + r * d, r, 0.031 if d < 0.1 else 0.022, 0.0065, "ouro", peso, seg=24)
        cano(m, [ponta + r * d for d in (0.052, 0.082)], 0.0345, "ouro_escuro", peso, seg=20)
        m.elipsoide(ponta - r * 0.012, (0.022, 0.022, 0.022), "ouro", peso, seg=16, pilhas=10)


def orbe(m):
    centro = V(*CFG["orbe"])
    peso = {"orbe": 1}
    m.elipsoide(centro, (0.052, 0.052, 0.052), "orbe_mao", peso, seg=24, pilhas=18)
    m.elipsoide(centro, (0.086, 0.086, 0.086), "halo_mao", peso, seg=24, pilhas=18)
    sorte = np.random.default_rng(5)
    for k in range(7):
        a = 2 * math.pi * k / 7 + 0.3
        rumo = V(math.cos(a), math.sin(a * 2) * 0.45, math.sin(a)).normalized()
        lado = rumo.orthogonal().normalized()
        trajeto = [centro + rumo * 0.055]
        for i, d in enumerate((0.085, 0.108, 0.140)):
            trajeto.append(centro + rumo * d + lado * (0.026 if i % 2 == 0 else -0.020) * sorte.uniform(0.7, 1.3))
        cano(m, trajeto, [0.0068, 0.0055, 0.0040, 0.0006], "raio_mao", peso, seg=6)


# ------------------------------------------------------------ montagem

def construir(m, pasta):
    antes = len(m.verts)
    arvore, geometria = cabeca(m)
    pintar_rosto(geometria, os.path.join(pasta, "Bonk_rosto.png"))
    orelhas(m)
    cabelo(m, arvore)
    faixa_testa(m, arvore)
    # A cabeça inteira assenta um pouco mais no pescoço.
    for i in range(antes, len(m.verts)):
        m.verts[i] = m.verts[i] - V(0, 0, 0.022)
    pescoco(m)
    camisa(m)
    colete(m)
    saiote(m)
    faixa_cintura(m)
    pernas(m)
    bracos(m)
    bastao(m)
    orbe(m)


# ------------------------------------------------------------ acabamento

def acabar(obj):
    """Suaviza a luz no rosto e grava nos vértices a sombra das dobras (canal vermelho)."""
    malha = obj.data
    nomes = [m.name for m in malha.materials]
    material_do_vertice = [""] * len(malha.vertices)
    solidas = []
    for face in malha.polygons:
        nome = nomes[face.material_index]
        for v in face.vertices:
            material_do_vertice[v] = nome
        if nome not in ("orbe_mao", "halo_mao", "raio_mao"):
            solidas.append(list(face.vertices))

    arvore = BVHTree.FromPolygons([v.co for v in malha.vertices], solidas)
    normais = [v.normal.copy() for v in malha.vertices]
    sorte = np.random.default_rng(9)
    raios = []
    for i in range(36):
        r = math.sqrt((i + 0.5) / 36)
        a = i * 2.39996
        raios.append(V(r * math.cos(a), r * math.sin(a), math.sqrt(1 - r * r)))

    sombra = np.zeros((len(malha.vertices), 4), np.float32)
    sombra[:, 3] = 1
    alcance = 0.075
    for i, v in enumerate(malha.vertices):
        nome = material_do_vertice[i]
        if nome in ("rosto", "orbe_mao", "halo_mao", "raio_mao"):
            continue
        n = normais[i]
        u = n.orthogonal().normalized()
        w = n.cross(u)
        origem = v.co + n * 0.004
        bateu = 0.0
        for d in raios:
            achou = arvore.ray_cast(origem, u * d.x + w * d.y + n * d.z, alcance)
            if achou[0] is not None:
                bateu += 1 - achou[3] / alcance * 0.6
        ocupado = bateu / len(raios)
        forca = 0.45 if nome == "cabelo" else 1.0
        sombra[i, 0] = max(0.0, min(0.85, (ocupado - 0.16) * 1.5)) * forca
    atributo = malha.color_attributes.new("Sombra", "FLOAT_COLOR", "POINT")
    atributo.data.foreach_set("color", sombra.ravel())

    # No rosto a luz segue um ovo liso, para não aparecerem manchas de sombra na pele.
    do_rosto = {v for f in malha.polygons if nomes[f.material_index] == "rosto" for v in f.vertices}
    cantos = [Vector(c.vector) for c in malha.corner_normals]
    for laco in malha.loops:
        i = laco.vertex_index
        if i not in do_rosto:
            continue
        rel = malha.vertices[i].co - (CENTRO + V(0, 0.03, -0.01))
        ovo = V(rel.x / LADO ** 2, rel.y / FRENTE ** 2, rel.z / CIMA ** 2).normalized()
        cantos[laco.index] = cantos[laco.index].lerp(ovo, 0.72).normalized()
    malha.normals_split_custom_set(cantos)
