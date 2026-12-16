"""Iris, a guerreira das neves: geometria, pesos e UVs, feita a partir da arte enviada pelo dono do projeto.

Ela olha para -Y, Z é para cima e o lado esquerdo dela é +X (à direita de quem a vê de frente).
O rosto é uma textura pintada (iris_texturas); cabelo, panos, pelo, couro, madeira e pedra usam
texturas repetidas em escala de mundo, por isso quase toda peça aqui grava UV.
"""
import math

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

from malha import Malha, V, esculpir, mistura
from bonk import catmull, curva, cano as _cano, suave, raio_da_cabeca, na_cabeca
from iris_texturas import cor, salvar

sorte = np.random.default_rng(17)

PELE = "#f9d5bd"
CABECA = {"head": 1}

# Juntas (as mesmas que o esqueleto usa).
OMBRO, COTOVELO, PULSO = V(0.130, 0.000, 0.925), V(0.180, 0.004, 0.725), V(0.208, -0.004, 0.555)
QUADRIL, JOELHO, TORNOZELO = V(0.068, 0.000, 0.600), V(0.078, -0.004, 0.275), V(0.084, 0.006, 0.075)


def cano(m, pontos, raios, mat, peso, seg=10, achatar=1.0):
    """O tubo do Bonk, aceitando uma lista de raios de qualquer tamanho (é interpolada no caminho)."""
    if isinstance(raios, (list, tuple, np.ndarray)) and len(raios) != len(pontos):
        raios = list(np.interp(np.linspace(0, 1, len(pontos)), np.linspace(0, 1, len(raios)), raios))
    _cano(m, pontos, raios, mat, peso, seg, achatar)


def espelho(p, s):
    return V(p.x * s, p.y, p.z)


# ============================================================ utilidades com UV

def tubo(m, pontos, raios, mat, peso, seg=12, achatar=1.0, escala=0.25, voltas_uv=1.0, tampas=True, lado=None,
         ruga=None):
    """Tubo por um caminho sem torcer. UV: u em volta (0..voltas_uv), v pelo comprimento / escala.
    peso pode ser função (ponto, t) -> pesos. ruga(t, angulo) devolve um fator extra no raio."""
    n = len(pontos)
    if not isinstance(raios, (list, tuple, np.ndarray)):
        raios = [raios] * n
    elif len(raios) != n:
        raios = list(np.interp(np.linspace(0, 1, n), np.linspace(0, 1, len(raios)), raios))
    if callable(peso) and peso.__code__.co_argcount - len(peso.__defaults__ or ()) < 2:
        um = peso
        peso = lambda c, t: um(c)  # noqa: E731
    comprimento = [0.0]
    for a, b in zip(pontos, pontos[1:]):
        comprimento.append(comprimento[-1] + (b - a).length)
    total = max(comprimento[-1], 1e-6)
    aneis = []
    ref = None
    for i, c in enumerate(pontos):
        d = (pontos[min(i + 1, n - 1)] - pontos[max(i - 1, 0)]).normalized()
        if ref is None:
            ref = (Vector(lado) if lado is not None else d.orthogonal()).normalized()
        ref = (ref - d * ref.dot(d)).normalized()
        outro = d.cross(ref)
        t = comprimento[i] / total
        w = peso(c, t) if callable(peso) else peso
        anel = []
        for s in range(seg):
            a = 2 * math.pi * s / seg
            r = raios[i] * (1 + (ruga(t, a) if ruga else 0.0))
            anel.append(m._vert(c + ref * math.cos(a) * r + outro * math.sin(a) * r * achatar, w))
        aneis.append(anel)
    for i in range(n - 1):
        v0, v1 = comprimento[i] / escala, comprimento[i + 1] / escala
        for s in range(seg):
            u0, u1 = voltas_uv * s / seg, voltas_uv * (s + 1) / seg
            m._face([aneis[i][s], aneis[i][(s + 1) % seg], aneis[i + 1][(s + 1) % seg], aneis[i + 1][s]], mat,
                    [(u0, v0), (u1, v0), (u1, v1), (u0, v1)])
    if tampas:
        for anel, c, t, vv in ((aneis[0], pontos[0], 0.0, 0.0), (aneis[-1], pontos[-1], 1.0, total / escala)):
            centro = m._vert(c, peso(c, t) if callable(peso) else peso)
            for s in range(seg):
                m._face([anel[s], anel[(s + 1) % seg], centro], mat,
                        [(voltas_uv * s / seg, vv), (voltas_uv * (s + 1) / seg, vv), (voltas_uv * (s + 0.5) / seg, vv)])


def uv_projetado(m, inicio, centro, eixo_u, eixo_v, escala):
    """UV por projeção plana para as faces criadas a partir de `inicio` (peças sem costura importante)."""
    for f in range(inicio, len(m.faces)):
        m.uvs[f] = [((m.verts[i] - centro).dot(eixo_u) / escala + 0.5 * (m.verts[i] - centro).dot(eixo_v.cross(eixo_u)) / escala,
                     (m.verts[i] - centro).dot(eixo_v) / escala) for i in m.faces[f]]


def grade_uv(m, fora, dentro, mat, peso, mat_dentro=None, fechada=False, escala=0.25):
    """Peça de pano com espessura a partir de duas grades (linhas x colunas). UV pelas distâncias reais."""
    w = peso if callable(peso) else (lambda _: peso)
    linhas, colunas = len(fora), len(fora[0])
    meio_i, meio_j = linhas // 2, colunas // 2
    us = [0.0]
    for j in range(1, colunas + (1 if fechada else 0)):
        us.append(us[-1] + (fora[meio_i][j % colunas] - fora[meio_i][j - 1]).length / escala)
    vs = [0.0]
    for i in range(1, linhas):
        vs.append(vs[-1] + (fora[i][meio_j] - fora[i - 1][meio_j]).length / escala)
    ve = [[m._vert(p, w(p)) for p in linha] for linha in fora]
    vi = [[m._vert(p, w(p)) for p in linha] for linha in dentro]
    ultima = colunas if fechada else colunas - 1
    for i in range(linhas - 1):
        for j in range(ultima):
            k = (j + 1) % colunas
            uv = [(us[j], vs[i]), (us[j + 1], vs[i]), (us[j + 1], vs[i + 1]), (us[j], vs[i + 1])]
            m._face([ve[i][j], ve[i][k], ve[i + 1][k], ve[i + 1][j]], mat, uv)
            m._face([vi[i][j], vi[i + 1][j], vi[i + 1][k], vi[i][k]], mat_dentro or mat,
                    [uv[0], uv[3], uv[2], uv[1]])
    for i in (0, linhas - 1):
        for j in range(ultima):
            k = (j + 1) % colunas
            m._face([ve[i][j], vi[i][j], vi[i][k], ve[i][k]], mat,
                    [(us[j], vs[i]), (us[j], vs[i] + 0.02), (us[j + 1], vs[i] + 0.02), (us[j + 1], vs[i])])
    if not fechada:
        for j in (0, colunas - 1):
            for i in range(linhas - 1):
                m._face([ve[i][j], ve[i + 1][j], vi[i + 1][j], vi[i][j]], mat,
                        [(us[j], vs[i]), (us[j], vs[i + 1]), (us[j] + 0.02, vs[i + 1]), (us[j] + 0.02, vs[i])])
    return ve


def dente(m, base, rumo, lado, comprimento, largura, espessura, peso, mat="pelo", u0=0.0, u1=0.2, dobra=None):
    """Uma ponta de pelo: lâmina grossa que afina até um bico. v vai da raiz (0) à ponta (1)."""
    rumo = rumo.normalized()
    n = rumo.cross(lado).normalized()
    lado = n.cross(rumo).normalized()
    meio = base + rumo * comprimento * 0.5 + (dobra * 0.4 if dobra is not None else Vector())
    ponta = base + rumo * comprimento + (dobra if dobra is not None else Vector())
    um = (u0 + u1) / 2
    r0 = [base - lado * largura, base + n * espessura, base + lado * largura, base - n * espessura]
    r1 = [meio - lado * largura * 0.62, meio + n * espessura * 0.7, meio + lado * largura * 0.62,
          meio - n * espessura * 0.7]
    a = [m._vert(p, peso) for p in r0]
    b = [m._vert(p, peso) for p in r1]
    c = m._vert(ponta, peso)
    us = [u0, um, u1, um]
    for k in range(4):
        k2 = (k + 1) % 4
        m._face([a[k], a[k2], b[k2], b[k]], mat, [(us[k], 0.0), (us[k2], 0.0), (us[k2], 0.5), (us[k], 0.5)])
        m._face([b[k], b[k2], c], mat, [(us[k], 0.5), (us[k2], 0.5), (um, 1.0)])
    m._face([a[3], a[2], a[1], a[0]], mat, [(u0, 0), (u1, 0), (u1, 0.02), (u0, 0.02)])


def pelo_ao_longo(m, pontos, normal_fn, rumo_fn, comprimento, largura, espessura, peso_fn, semente=0,
                  passo=None, rolo=0.0, contrario=0.35):
    """Borda de pelo espetado seguindo um caminho: uma fileira de pontas de tamanhos variados, algumas
    voltadas para o outro lado, sobre um rolo felpudo opcional."""
    rng = np.random.default_rng(semente)
    passo = passo or largura * 1.05
    comp = [0.0]
    for a, b in zip(pontos, pontos[1:]):
        comp.append(comp[-1] + (b - a).length)
    total = comp[-1]
    if rolo > 0:
        tubo(m, pontos, [rolo * (1 + 0.18 * math.sin(i * 1.7) * rng.uniform(0.5, 1)) for i in range(len(pontos))],
             "pelo", lambda p, t: peso_fn(p), seg=8, escala=0.06, tampas=True)
    s = rng.uniform(0, passo)
    u = 0.0
    while s < total:
        i = max(0, min(len(pontos) - 2, int(np.searchsorted(comp, s)) - 1))
        f = (s - comp[i]) / max(comp[i + 1] - comp[i], 1e-9)
        p = pontos[i].lerp(pontos[i + 1], f)
        tangente = (pontos[i + 1] - pontos[i]).normalized()
        normal = normal_fn(p)
        rumo = rumo_fn(p, tangente, normal)
        volta = rng.random() < contrario
        if volta:
            rumo = (-rumo + normal * 1.2).normalized()
        jitter = tangente * rng.uniform(-0.45, 0.45) + normal * rng.uniform(-0.15, 0.25)
        rumo = (rumo + jitter).normalized()
        tam = comprimento * rng.uniform(0.55, 1.25) * (0.6 if volta else 1.0)
        larg = largura * rng.uniform(0.75, 1.2)
        dobra = normal * tam * rng.uniform(0.0, 0.25)
        dente(m, p - rumo * tam * 0.12, rumo, tangente, tam, larg, espessura, peso_fn(p), "pelo", u, u + 0.18, dobra)
        u = (u + 0.23) % 1.0
        s += passo * rng.uniform(0.55, 1.0)


def corda(m, caminho, raio, peso, cores=("corda_vermelha", "corda_branca"), torcao=0.012, seg=6):
    """Corda de dois fios torcidos (bengala de Natal)."""
    n = len(caminho)
    comp = [0.0]
    for a, b in zip(caminho, caminho[1:]):
        comp.append(comp[-1] + (b - a).length)
    ref = None
    lados = []
    for i, c in enumerate(caminho):
        d = (caminho[min(i + 1, n - 1)] - caminho[max(i - 1, 0)]).normalized()
        ref = d.orthogonal().normalized() if ref is None else (ref - d * ref.dot(d)).normalized()
        lados.append((ref.copy(), d.cross(ref)))
    for k, material in enumerate(cores):
        fio = []
        for i, c in enumerate(caminho):
            a = comp[i] / torcao * 2 * math.pi + k * math.pi
            e1, e2 = lados[i]
            fio.append(c + (e1 * math.cos(a) + e2 * math.sin(a)) * raio * 0.55)
        fino = [Vector(p) for p in catmull(fio, 3)]
        tubo(m, fino, raio * 0.62, material, peso, seg=seg, escala=0.05)


# ============================================================ cabeça

CENTRO = V(0, 0.004, 1.230)
LADO, FRENTE, ATRAS, CIMA, BAIXO = 0.154, 0.142, 0.160, 0.172, 0.150
DESCIDA = 0.028  # quanto a cabeça pronta desce depois de modelada
VAO_UV = math.radians(220)
UV_BASE, UV_ALTURA = 1.04, 0.36


def ponto_cabeca(direcao):
    """Esfera deformada: bochechas macias, maxilar estreito e queixo pequeno e fino."""
    dx, dy, dz = direcao

    def p(v, e):
        return math.copysign(abs(v) ** e, v)

    x = LADO * p(dx, 0.92)
    y = (FRENTE if dy < 0 else ATRAS) * p(dy, 0.92)
    z = (CIMA if dz > 0 else BAIXO) * dz
    if dz < 0:
        t = -dz
        x *= 1 - 0.34 * t ** 2.2
        if dy < 0:
            y *= 1 - 0.12 * t * t
            y -= 0.010 * suave((t - 0.55) / 0.35) * -dy
        else:
            y *= 1 - 0.42 * t * t
            z *= 1 - 0.36 * t * dy
    d = Vector((dx, dy, dz))

    def bossa(alvo, largura):
        return math.exp(-((d - Vector(alvo).normalized()).length / largura) ** 2)

    extra = 0.0
    for s in (1, -1):
        extra += 0.006 * bossa((s * 0.60, -0.72, -0.30), 0.28)   # bochechas
        extra -= 0.004 * bossa((s * 0.36, -0.92, 0.0), 0.20)     # órbitas
    extra += 0.008 * bossa((0, -0.93, -0.22), 0.065)             # nariz
    extra += 0.002 * bossa((0, -0.86, -0.50), 0.10)              # lábios
    pos = V(x, y, z)
    return CENTRO + pos + pos.normalized() * extra


def cabeca(m):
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
        if max(validos) - min(validos) > math.pi:
            angulos = [a + 2 * math.pi if a is not None and a < 0 else a for a in angulos]
            validos = [a for a in angulos if a is not None]
        media = sum(validos) / len(validos)
        uv = [(0.5 + (media if a is None else a) / VAO_UV, (pontos[v].z - UV_BASE) / UV_ALTURA)
              for v, a in zip(face, angulos)]
        m._face([base + v for v in face], "rosto", uv)
    return BVHTree.FromPolygons(pontos, faces), (pontos, faces)


def pintar_rosto(geometria, destino):
    """Olhos grandes e bravos, sobrancelhas franzidas, boca emburrada e rubor, como na arte."""
    pontos, faces = geometria
    lado_px = 1024
    px = np.full((lado_px, lado_px), np.nan, np.float32)
    pz = np.full((lado_px, lado_px), np.nan, np.float32)
    co = np.array([tuple(p) for p in pontos], np.float64)
    angulo = np.arctan2(co[:, 0], -co[:, 1])
    uv = np.stack([0.5 + angulo / VAO_UV, (co[:, 2] - UV_BASE) / UV_ALTURA], axis=1) * lado_px
    for face in faces:
        for k in range(1, len(face) - 1):
            tri = [face[0], face[k], face[k + 1]]
            if co[tri, 1].mean() > 0.03:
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
    AA = 0.0008

    def pintar(sdf, tinta, alfa=1.0, borda=AA):
        a = np.clip(0.5 - sdf / borda, 0, 1) * alfa
        tela[:] = tela * (1 - a[:, None]) + tinta * a[:, None]

    def poligono(x, z, pts):
        d2 = np.full(x.shape, 1e9, np.float32)
        dentro = np.zeros(x.shape, bool)
        for (ax, az), (bx, bz) in zip(pts, pts[1:] + pts[:1]):
            ex, ez = bx - ax, bz - az
            t = np.clip(((x - ax) * ex + (z - az) * ez) / max(ex * ex + ez * ez, 1e-12), 0, 1)
            d2 = np.minimum(d2, (x - ax - ex * t) ** 2 + (z - az - ez * t) ** 2)
            if abs(ez) > 1e-12:
                dentro ^= ((az > z) != (bz > z)) & (x < ax + ex * (z - az) / ez)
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

    def elipse(x, z, cx, cz, rx, rz):
        return (np.hypot((x - cx) / rx, (z - cz) / rz) - 1) * min(rx, rz)

    def liso(pts, fechado=False, n=8):
        return [(float(p[0]), float(p[1])) for p in catmull(pts, n, fechado)]

    sombra_pele = cor("#e8a690")
    # Rubor com riscos, como na arte.
    for s in (1, -1):
        d = np.hypot((X - s * 0.088) / 0.030, (Z - 1.142) / 0.016)
        tela[:] += (cor("#f39a98") - tela) * (np.exp(-d * d) * 0.55)[:, None]
        for k in range(3):
            x0 = s * (0.074 + k * 0.011)
            pintar(traco(X, Z, [(x0, 1.134), (x0 + s * 0.006, 1.150)], [0.0012, 0.0012]), cor("#e9777a"), 0.55)
    # Sombra da franja na testa.
    tela[:] += (sombra_pele - tela) * (np.clip((Z - 1.232) / 0.020, 0, 1) * 0.55)[:, None]

    olho_x, olho_z = 0.061, 1.180
    for s in (1, -1):
        x, z = s * (X - s * olho_x), Z - olho_z       # x local cresce para fora do rosto
        contorno = liso([(-0.031, -0.002), (-0.020, 0.013), (0.002, 0.021), (0.024, 0.022), (0.036, 0.010),
                         (0.031, -0.012), (0.006, -0.024), (-0.020, -0.018)], True)
        dentro = poligono(x, z, contorno)
        pintar(dentro, cor("#fffdfa"))
        pintar(np.maximum(dentro, 0.006 - z), cor("#d4d0e6"), 0.9, 0.008)
        iris_ = np.maximum(elipse(x, z, 0.001, -0.002, 0.0185, 0.0235), dentro)
        pintar(iris_, cor("#3b2a26"))
        miolo = np.maximum(elipse(x, z, 0.001, -0.004, 0.0155, 0.0195), dentro)
        grau = np.clip((0.010 - z) / 0.030, 0, 1)[:, None]
        pintar(miolo, cor("#5e4740") * (1 - grau) + cor("#a68a7c") * grau)
        pintar(np.maximum(elipse(x, z, 0.001, -0.001, 0.0085, 0.0110), dentro), cor("#1c1210"))
        pintar(np.maximum(traco(x, z, liso([(-0.012, -0.014), (0.002, -0.021), (0.014, -0.014)]),
                                [0.001, 0.003, 0.001]), dentro), cor("#c9b4a8"), 0.8)
        pintar(elipse(x, z, -0.008, 0.007, 0.0062, 0.0070), cor("#ffffff"))
        pintar(elipse(x, z, 0.008, -0.012, 0.0030, 0.0030), cor("#fffaf0"), 0.95)
        # Pálpebra de cima grossa com o risco para fora; a de baixo fina.
        cima = liso([(-0.033, -0.003), (-0.021, 0.014), (0.002, 0.022), (0.025, 0.023), (0.037, 0.012),
                     (0.046, 0.018)])
        pintar(traco(x, z, cima, [0.0030, 0.0062, 0.0072, 0.0068, 0.0052, 0.0016]), cor("#2a1a1e"))
        pintar(traco(x, z, liso([(0.034, -0.008), (0.022, -0.020), (0.000, -0.025), (-0.016, -0.020)]),
                     [0.0024, 0.0016, 0.0012, 0.0006]), cor("#6a4038"), 0.9)
        pintar(traco(x, z, liso([(-0.016, 0.026), (0.006, 0.031), (0.024, 0.029)]), [0.0006, 0.0016, 0.0006]),
               cor("#c98d82"), 0.6)  # dobra da pálpebra
        # Sobrancelha brava: grossa perto do nariz, descendo para o meio.
        sobr = liso([(-0.034, 0.029), (-0.030, 0.042), (-0.006, 0.051), (0.022, 0.058), (0.045, 0.053),
                     (0.024, 0.046), (-0.004, 0.039), (-0.024, 0.030)], True, 6)
        pintar(poligono(x, z, sobr), cor("#8a3a4e"))
        pintar(traco(x, z, liso([(-0.034, 0.038), (-0.004, 0.047), (0.030, 0.053)]), [0.0012, 0.0016, 0.0008]),
               cor("#6e2c40"), 0.7)
    # Rugas da testa franzida.
    for s in (1, -1):
        pintar(traco(X, Z, [(s * 0.010, 1.214), (s * 0.016, 1.230)], [0.0022, 0.0006]), cor("#c98472"), 0.8)
    # Nariz pequeno: um traço de sombra e um brilho.
    pintar(traco(X, Z, liso([(0.003, 1.152), (0.009, 1.140), (0.000, 1.136)]), [0.0006, 0.0028, 0.0006]),
           cor("#c9806e"))
    pintar(elipse(X, Z, -0.004, 1.147, 0.0030, 0.0050), cor("#ffe4d2"), 0.7, 0.003)
    # Boca emburrada: arco pequeno com os cantos para baixo e o lábio de baixo marcado.
    boca = liso([(-0.017, 1.103), (-0.008, 1.108), (0.002, 1.1095), (0.011, 1.107), (0.018, 1.101)])
    pintar(traco(X, Z, boca, [0.0012, 0.0030, 0.0034, 0.0030, 0.0012]), cor("#7a3436"))
    pintar(traco(X, Z, liso([(-0.006, 1.096), (0.002, 1.094), (0.009, 1.096)]), [0.0006, 0.0020, 0.0006]),
           cor("#e59a8c"), 0.8)
    pintar(traco(X, Z, liso([(-0.010, 1.084), (0.0, 1.082), (0.010, 1.084)]), [0.0005, 0.0018, 0.0005]),
           sombra_pele, 0.6)

    imagem = np.zeros((lado_px, lado_px, 3), np.float32)
    imagem[...] = cor(PELE)
    imagem[valido] = np.clip(tela, 0, 1)
    salvar(destino, imagem)


def orelhas(m):
    for s in (1, -1):
        parte = Malha([])
        c = V(s * 0.141, 0.018, 1.180)
        parte.elipsoide(c, (0.010, 0.018, 0.026), None, {}, seg=16, pilhas=12)
        aro = curva([(c.x + s * 0.008, c.y + dy, c.z + dz) for dy, dz in
                     ((-0.006, 0.026), (0.010, 0.032), (0.022, 0.014), (0.018, -0.010), (0.006, -0.028))], 4)
        cano(parte, aro, 0.008, None, {}, seg=8)
        verts, faces = esculpir(parte, 0.003, 2, 0.4)
        m.juntar(verts, faces, "pele", CABECA)


# ============================================================ cabelo

def linha_do_cabelo(angulo):
    graus = abs(math.degrees(math.atan2(math.sin(angulo), math.cos(angulo))))
    return float(np.interp(graus, [0, 40, 62, 80, 100, 125, 150, 180],
                           [1.330, 1.320, 1.250, 1.215, 1.200, 1.130, 1.100, 1.090]))


def peso_cabelo(p, t):
    if p.z > 1.10:
        return CABECA
    f = suave((1.10 - p.z) / 0.26)
    return {"head": 1 - f, "hair": 0.55 * f, "chest": 0.45 * f}


def mecha(m, inicio, meio, fim, largura, achatar=0.45, passos=14, afinar=2.2, peso=peso_cabelo, torcer=0.0):
    """Mecha de anime com quinas: perfil de seis lados, afinando para a ponta. UV: u em volta, v da raiz à ponta."""
    inicio, meio, fim = Vector(inicio), Vector(meio), Vector(fim)
    aneis = []
    for i in range(passos):
        t = i / passos
        c = inicio * (1 - t) ** 2 + meio * 2 * t * (1 - t) + fim * t * t
        d = ((meio - inicio) * (1 - t) + (fim - meio) * t).normalized()
        eixo = V(0, 0.02, min(max(c.z, 1.10), 1.27))
        fora = c - eixo
        fora = (fora - d * fora.dot(d))
        fora = fora.normalized() if fora.length > 1e-6 else V(0, 1, 0)
        lado = d.cross(fora).normalized()
        if torcer:
            q = Matrix.Rotation(torcer * t, 3, d)
            lado, fora = q @ lado, q @ fora
        w = largura * 0.5 * max(1 - t ** afinar, 0.04) * (0.92 + 0.25 * math.sin(math.pi * min(t * 1.3, 1)))
        h = w * achatar
        perfil = (lado * -w, lado * (-0.50 * w) + fora * (0.75 * h), fora * h,
                  lado * (0.50 * w) + fora * (0.75 * h), lado * w, fora * (-0.45 * h))
        pesos = peso(c, t)
        aneis.append(([m._vert(c + p, pesos) for p in perfil], t))
    ponta = m._vert(fim, peso(fim, 1.0))
    n = 6
    for (a, ta), (b, tb) in zip(aneis, aneis[1:]):
        for k in range(n):
            m._face([a[k], a[(k + 1) % n], b[(k + 1) % n], b[k]], "cabelo",
                    [(k / n, ta), ((k + 1) / n, ta), ((k + 1) / n, tb), (k / n, tb)])
        for k in (0, 2, 4):
            m.quinas.add(tuple(sorted((a[k], b[k]))))
    ultimo, tu = aneis[-1]
    for k in range(n):
        m._face([ultimo[k], ultimo[(k + 1) % n], ponta], "cabelo", [(k / n, tu), ((k + 1) / n, tu), ((k + .5) / n, 1)])
    for k in (0, 2, 4):
        m.quinas.add(tuple(sorted((ultimo[k], ponta))))
    primeiro, _ = aneis[0]
    base = m._vert(inicio, peso(inicio, 0.0))
    for k in range(n):
        m._face([primeiro[(k + 1) % n], primeiro[k], base], "cabelo", [((k + 1) / n, 0), (k / n, 0), ((k + .5) / n, 0)])


def cabelo(m, arvore):
    # Calota por baixo de tudo.
    voltas, faixas = 72, 24
    grade = []
    for i in range(faixas + 1):
        linha = []
        for j in range(voltas):
            ang = 2 * math.pi * j / voltas - math.pi
            base = linha_do_cabelo(ang)
            alto = CENTRO.z + CIMA - 0.004
            z = base + (alto - base) * math.sin(math.pi / 2 * i / faixas)
            linha.append(na_cabeca(arvore, ang, min(z, alto), 0.010))
        grade.append(linha)
    ids = [[m._vert(p, CABECA) for p in linha] for linha in grade]
    for i, (a, b) in enumerate(zip(ids, ids[1:])):
        for j in range(voltas):
            m._face([a[j], a[(j + 1) % voltas], b[(j + 1) % voltas], b[j]], "cabelo",
                    [(j / 8, 0.5), ((j + 1) / 8, 0.5), ((j + 1) / 8, 0.5), (j / 8, 0.5)])
    topo = m._vert(CENTRO + V(0, 0.01, CIMA + 0.012), CABECA)
    for j in range(voltas):
        m._face([ids[-1][j], ids[-1][(j + 1) % voltas], topo], "cabelo", [(0.5, 0.5)] * 3)

    rng = np.random.default_rng(3)

    # Franja reta e cheia, cortada logo acima das sobrancelhas, com pontas irregulares.
    franja = np.linspace(-62, 62, 21)
    cortes = rng.uniform(-0.006, 0.005, len(franja))
    for k, graus in enumerate(franja):
        a = math.radians(graus)
        extra = 0.0 if abs(graus) < 44 else (abs(graus) - 44) / 18 * 0.07
        z_ponta = 1.236 + cortes[k] - extra
        inicio = na_cabeca(arvore, a * 0.55, 1.385, 0.006)
        meio = na_cabeca(arvore, a, 1.315, 0.028 + 0.004 * (k % 2))
        fim = na_cabeca(arvore, a * 1.02, z_ponta, 0.014 + 0.004 * (k % 2))
        mecha(m, inicio, meio, fim, 0.040, achatar=0.30, afinar=9.0, passos=16)

    # Mechas da frente que caem sobre o peito.
    for s in (1, -1):
        for graus, z_fim, x_fim, y_fim, larg in ((64, 0.90, 0.118, -0.108, 0.050), (76, 0.86, 0.140, -0.094, 0.052),
                                                (88, 0.92, 0.160, -0.070, 0.046)):
            a = math.radians(graus) * s
            inicio = na_cabeca(arvore, a, 1.330, 0.008)
            meio = na_cabeca(arvore, a * 1.02, 1.120, 0.036) + V(0, -0.012, 0)
            fim = V(s * x_fim, y_fim, z_fim)
            mecha(m, inicio, meio, fim, larg, achatar=0.34, afinar=2.6)

    # Cortina de trás, em duas camadas, até o meio das costas.
    for camada, (n, z0, folga, encolhe) in enumerate(((17, 0.79, 0.034, 0.0), (15, 0.86, 0.020, 0.014))):
        for k in range(n):
            graus = 98 + (262 - 98) * (k + (0.5 if camada else 0.0)) / (n - (0 if camada else 1))
            a = math.radians(graus)
            inicio = na_cabeca(arvore, a, 1.355, 0.006)
            meio_raio = raio_da_cabeca(arvore, a, 1.12) + folga
            meio = V(math.sin(a) * meio_raio, -math.cos(a) * meio_raio * 0.95 + 0.010, 1.08)
            rx, ry, cy = 0.172 - encolhe, 0.092 - encolhe * 0.6, 0.092
            z_fim = z0 + rng.uniform(-0.025, 0.025) + 0.035 * abs(math.cos(a)) ** 4 * (camada == 0)
            fim = V(math.sin(a) * rx, cy - math.cos(a) * ry, z_fim)
            larg = 0.074 if camada == 0 else 0.066
            mecha(m, inicio, meio, fim, larg, achatar=0.30, afinar=2.4, passos=16,
                  torcer=rng.uniform(-0.25, 0.25))


# ============================================================ gorro

def borda_do_gorro(arvore, angulo, folga):
    """A aba fica mais baixa na frente e sobe atrás e no lado em que o gorro tomba."""
    graus = math.degrees(angulo)
    z = 1.322 + 0.038 * (1 - math.cos(angulo)) / 2 + 0.008 * math.sin(angulo)
    return na_cabeca(arvore, angulo, z, folga), z


def gorro(m, arvore):
    voltas = 96
    anel_aba = []
    for j in range(voltas + 1):
        a = 2 * math.pi * j / voltas - math.pi
        p, _ = borda_do_gorro(arvore, a, 0.040)
        anel_aba.append(p)
    centro_aba = sum(anel_aba[:-1], Vector()) / voltas

    # Cone: sai da aba, sobe, tomba para trás e para o lado esquerdo dela.
    p0 = centro_aba + V(0, 0.0, 0.03)
    p1 = p0 + V(0.010, 0.020, 0.200)
    p2 = p0 + V(0.150, 0.130, 0.180)
    p3 = p0 + V(0.215, 0.185, -0.010)

    def caminho(t):
        return p0 * (1 - t) ** 3 + p1 * 3 * t * (1 - t) ** 2 + p2 * 3 * t * t * (1 - t) + p3 * t ** 3

    passos = 40
    aneis = []
    ref = V(1, 0, 0)
    for i in range(passos + 1):
        t = i / passos
        c = caminho(t)
        d = (caminho(min(t + 0.01, 1)) - caminho(max(t - 0.01, 0))).normalized()
        ref = (ref - d * ref.dot(d)).normalized()
        outro = d.cross(ref)
        raio = 0.175 * (1 - t) ** 1.15 + 0.016
        mistura_base = 1 - suave(t / 0.22)
        anel = []
        for j in range(voltas):
            a = 2 * math.pi * j / voltas - math.pi
            circulo = c + (ref * math.sin(a) + outro * -math.cos(a)) * raio
            base, _ = borda_do_gorro(arvore, a, 0.026)
            base = base + V(0, 0, 0.012 + 0.10 * t)
            p = base.lerp(circulo, 1 - mistura_base)
            # Dobras do pano onde ele tomba.
            dobra = 0.010 * math.sin(3 * a + t * 9) * math.exp(-((t - 0.55) / 0.18) ** 2)
            p += (p - c).normalized() * dobra
            anel.append(p)
        aneis.append(anel)
    linhas = aneis
    dentro = [[c + (p - c) * 0.94 for p in anel] for anel, c in zip(aneis, (caminho(i / passos) for i in range(passos + 1)))]
    grade_uv(m, linhas, dentro, "gorro", CABECA, "pano_escuro", fechada=True, escala=0.30)

    # Aba de pelo: rolo grosso com pontas para todos os lados.
    tubo(m, anel_aba, [0.030 * (1 + 0.10 * math.sin(j * 0.9)) for j in range(voltas + 1)], "pelo", CABECA,
         seg=14, escala=0.05, tampas=False)
    for camada, (desloc, comp) in enumerate(((0.000, 0.040), (0.016, 0.032), (-0.016, 0.034))):
        pontos = [p + V(0, 0, desloc) for p in anel_aba]

        def normal(p):
            n = p - V(0, 0.01, p.z)
            return n.normalized()

        def rumo(p, tangente, n, desloc=desloc):
            return (n * 0.9 + V(0, 0, 0.6 if desloc > 0 else -0.6 if desloc < 0 else 0)).normalized()

        pelo_ao_longo(m, pontos, normal, rumo, comp, 0.016, 0.006, lambda p: CABECA, semente=40 + camada,
                      passo=0.013, contrario=0.15)

    # Pompom felpudo na ponta.
    ponta = caminho(1.0) + V(0.008, 0.010, -0.030)
    m.elipsoide(ponta, (0.040, 0.040, 0.040), "pelo", CABECA, seg=20, pilhas=14)
    rng = np.random.default_rng(5)
    for k in range(150):
        z = rng.uniform(-1, 1)
        a = rng.uniform(0, 2 * math.pi)
        d = V(math.sqrt(1 - z * z) * math.cos(a), math.sqrt(1 - z * z) * math.sin(a), z)
        lado = d.orthogonal().normalized()
        u0 = rng.uniform(0, 0.8)
        dente(m, ponta + d * 0.026, d, lado, rng.uniform(0.026, 0.040), 0.012, 0.005, CABECA, "pelo",
              u0, u0 + 0.18, None)

    # Enfeite: azevinho, frutinhas e um osso, na frente do lado esquerdo dela.
    a = math.radians(38)
    p, _ = borda_do_gorro(arvore, a, 0.070)
    fora = (p - V(0, 0.01, p.z)).normalized()
    cima = V(0, 0, 1)
    lado = cima.cross(fora).normalized()
    for giro, comp in ((-35, 0.062), (25, 0.058), (150, 0.046)):
        r = math.radians(giro)
        dir_ = (lado * math.cos(r) + cima * math.sin(r)).normalized()
        folha(m, p + fora * 0.004, dir_, fora, comp, CABECA)
    for dx, dz in ((0.0, 0.0), (0.014, 0.008), (-0.010, 0.012)):
        m.elipsoide(p + fora * 0.014 + lado * dx + cima * dz, (0.0105,) * 3, "fruta", CABECA, seg=14, pilhas=10)
    osso(m, p + fora * 0.008 - lado * 0.048 - cima * 0.010, p + fora * 0.010 + lado * 0.040 - cima * 0.022, 0.0075,
         CABECA)


def folha(m, base, rumo, normal, comprimento, peso):
    """Folha de azevinho: lâmina dobrada no meio, com espinhos nas bordas."""
    rumo = rumo.normalized()
    normal = (normal - rumo * normal.dot(rumo)).normalized()
    lado = rumo.cross(normal).normalized()
    pontos = []
    n = 9
    for i in range(n + 1):
        t = i / n
        larg = comprimento * 0.30 * math.sin(math.pi * t) ** 0.8
        espinho = 1.25 if i % 2 == 1 else 0.80
        pontos.append((t, larg * espinho))
    meio = [base + rumo * comprimento * t + normal * (0.004 * math.sin(math.pi * t)) for t, _ in pontos]
    for s in (1, -1):
        borda = [base + rumo * comprimento * t + lado * (w * s) - normal * (0.004 * (w / (comprimento * 0.3 + 1e-9)))
                 for t, w in pontos]
        for camada, off in (("cima", 0.0012), ("baixo", -0.0012)):
            a = [m._vert(p + normal * off, peso) for p in meio]
            b = [m._vert(p + normal * off, peso) for p in borda]
            for i in range(n):
                quad = [a[i], b[i], b[i + 1], a[i + 1]]
                if (s > 0) == (camada == "baixo"):
                    quad = quad[::-1]
                m._face(quad, "folha")
    cano(m, [base - rumo * 0.006, base + rumo * comprimento * 0.85], 0.0016, "folha_veio", peso, seg=5)


def osso(m, a, b, raio, peso):
    eixo = (b - a).normalized()
    lado = eixo.orthogonal().normalized()
    cano(m, [a, a.lerp(b, 0.5), b], [raio, raio * 0.85, raio], "osso", peso, seg=12)
    for ponta in (a, b):
        for s in (1, -1):
            m.elipsoide(ponta + lado * raio * 0.85 * s - (eixo if ponta is a else -eixo) * raio * 0.3,
                        (raio * 1.15,) * 3, "osso", peso, seg=12, pilhas=8)


# ============================================================ tronco

# Altura, centro em y, meia largura, frente e costas.
TRONCO = ((0.555, 0.000, 0.104, 0.070, 0.080), (0.610, 0.002, 0.120, 0.074, 0.092),
          (0.660, 0.000, 0.112, 0.070, 0.082), (0.715, 0.000, 0.093, 0.063, 0.066),
          (0.760, 0.000, 0.095, 0.065, 0.062), (0.810, -0.002, 0.108, 0.071, 0.064),
          (0.860, -0.002, 0.118, 0.073, 0.068), (0.905, 0.000, 0.120, 0.067, 0.068),
          (0.945, 0.004, 0.108, 0.058, 0.062), (0.975, 0.006, 0.076, 0.050, 0.054),
          (1.000, 0.008, 0.050, 0.044, 0.046), (1.030, 0.010, 0.042, 0.040, 0.041))


def perfil(z):
    zs = [a[0] for a in TRONCO]
    z = max(zs[0], min(zs[-1], z))
    i = max(0, min(len(zs) - 2, int(np.searchsorted(zs, z, "right")) - 1))
    p = [np.array(TRONCO[max(0, min(len(zs) - 1, i + k))][1:]) for k in (-1, 0, 1, 2)]
    t = (z - zs[i]) / (zs[i + 1] - zs[i])
    return 0.5 * (2 * p[1] + (p[2] - p[0]) * t + (2 * p[0] - 5 * p[1] + 4 * p[2] - p[3]) * t * t +
                  (3 * p[1] - p[0] - 3 * p[2] + p[3]) * t ** 3)


def torso(ang, z, folga=0.0):
    """Ponto na superfície do tronco (ang 0 = frente, positivo para o lado esquerdo dela)."""
    cy, rx, frente, costas = perfil(z)
    s, c = math.sin(ang), math.cos(ang)
    e = 2 / 2.4
    ry = (frente if c > 0 else costas) + folga
    return V((rx + folga) * math.copysign(abs(s) ** e, s), cy - ry * math.copysign(abs(c) ** e, c), z)


def normal_tronco(p):
    cy = perfil(p.z)[0]
    return V(p.x, p.y - cy, 0).normalized()


def peso_tronco(p):
    z = p.z
    if z < 0.68:
        return {"hips": 1}
    if z < 0.76:
        return mistura("hips", "spine", suave((z - 0.68) / 0.08))
    if z < 0.87:
        return mistura("spine", "chest", suave((z - 0.77) / 0.09))
    if z < 1.03:
        return {"chest": 1}
    return mistura("neck", "head", suave((z - 1.05) / 0.06))


def corpo(m):
    zs = list(np.linspace(0.555, 1.030, 34))
    aneis = [[torso(2 * math.pi * j / 56 - math.pi, z) for j in range(56)] for z in zs]
    ids = [[m._vert(p, peso_tronco(p)) for p in anel] for anel in aneis]
    for a, b in zip(ids, ids[1:]):
        for j in range(56):
            m._face([a[j], a[(j + 1) % 56], b[(j + 1) % 56], b[j]], "pele")
    fundo = m._vert(V(0, 0, 0.55), {"hips": 1})
    for j in range(56):
        m._face([ids[0][(j + 1) % 56], ids[0][j], fundo], "pele")
    # Pescoço até dentro da cabeça.
    tubo(m, [V(0, 0.010, 0.990), V(0, 0.010, 1.060), V(0, 0.016, 1.150)], [0.043, 0.039, 0.040], "pele",
         lambda p, t: peso_tronco(p), seg=20, tampas=False)
    # Umbigo.
    m.elipsoide(torso(0, 0.722, -0.0025), (0.0045, 0.002, 0.007), "linha", {"hips": 0.5, "spine": 0.5}, seg=10,
                pilhas=6)


# ============================================================ braços e mãos

def braco_em(s, t):
    ombro, cotovelo, pulso = espelho(OMBRO, s), espelho(COTOVELO, s), espelho(PULSO, s)
    lado = "L" if s > 0 else "R"
    sup, ant, mao = "upperarm." + lado, "forearm." + lado, "hand." + lado
    if t <= 1:
        p = ombro.lerp(cotovelo, t)
        r = float(np.interp(t, [0, 0.2, 0.5, 0.8, 1.0], [0.041, 0.040, 0.036, 0.031, 0.029]))
    else:
        p = cotovelo.lerp(pulso, t - 1)
        r = float(np.interp(t, [1.0, 1.2, 1.5, 1.8, 2.0], [0.029, 0.032, 0.030, 0.025, 0.022]))
    if t < 0.3:
        w = mistura("chest", sup, 0.6 + 0.4 * suave(t / 0.3))
    elif t < 1.78:
        w = mistura(sup, ant, suave((t - 0.84) / 0.32))
    else:
        w = mistura(ant, mao, suave((t - 1.86) / 0.22))
    return p, r, w


def bracos(m):
    for s in (1, -1):
        ts = list(np.linspace(0.02, 2.04, 40))
        pontos, raios = [], []
        for t in ts:
            p, r, _ = braco_em(s, t)
            pontos.append(p)
            raios.append(r)
        mapa = dict(zip([tuple(p) for p in pontos], ts))

        def peso(p, t, s=s):
            return braco_em(s, 0.02 + 2.02 * t)[2]

        tubo(m, pontos, raios, "pele", peso, seg=22)
        punho(m, s)
        if s > 0:
            mao_fechada(m, s)
        else:
            mao_no_tacape(m)


def punho(m, s):
    """Munhequeira vermelha com plaquinhas brancas e pelo espetado nas duas bordas."""
    lado = "L" if s > 0 else "R"
    cotovelo, pulso = espelho(COTOVELO, s), espelho(PULSO, s)
    eixo = (pulso - cotovelo).normalized()
    peso = mistura("forearm." + lado, "hand." + lado, 0.15)
    pontos, raios = [], []
    for k in range(10):
        t = 1.66 + 0.24 * k / 9
        p, r, _ = braco_em(s, t)
        pontos.append(p)
        raios.append(r + 0.010)
    tubo(m, pontos, raios, "pano", peso, seg=24, escala=0.12)
    meio = pontos[5]
    ref = eixo.orthogonal().normalized()
    outro = eixo.cross(ref)
    for k in range(9):
        a = 2 * math.pi * k / 9
        radial = ref * math.cos(a) + outro * math.sin(a)
        c = meio + radial * (raios[5] + 0.002)
        m.elipsoide(c, (0.0055, 0.0030, 0.0115), "branco", peso, rot=(0, 0, 0), seg=10, pilhas=8,
                    molde=lambda v, radial=radial: _alinhar(v, radial, eixo), expoente=0.45)
    for t_borda, sentido in ((1.64, -1), (1.92, 1)):
        p, r, _ = braco_em(s, t_borda)
        anel = [p + (ref * math.cos(2 * math.pi * k / 40) + outro * math.sin(2 * math.pi * k / 40)) * (r + 0.010)
                for k in range(41)]

        def normal(q, p=p):
            n = q - p
            return (n - eixo * n.dot(eixo)).normalized()

        def rumo(q, tangente, n, sentido=sentido):
            return (eixo * sentido * 0.9 + n * 0.55).normalized()

        pelo_ao_longo(m, anel, normal, rumo, 0.026, 0.011, 0.004, lambda q: peso, semente=int(60 + t_borda * 10 + s),
                      passo=0.010, rolo=0.0075, contrario=0.2)


def _alinhar(v, radial, eixo):
    """Leva uma peça feita em volta da origem (z ao longo do braço, y para fora) para a orientação dada."""
    tang = eixo.cross(radial).normalized()
    return tang * v.x + radial * v.y + eixo * -v.z


def quadro_mao(s):
    cotovelo, pulso = espelho(COTOVELO, s), espelho(PULSO, s)
    desce = (pulso - cotovelo).normalized()
    frente = V(0, -1, 0)
    frente = (frente - desce * frente.dot(desce)).normalized()
    dentro = V(-s, 0, 0)
    dentro = (dentro - desce * dentro.dot(desce) - frente * dentro.dot(frente)).normalized()
    return pulso, desce, frente, dentro


def mao_fechada(m, s):
    """Punho fechado ao lado do corpo, nós dos dedos para fora."""
    pulso, desce, frente, dentro = quadro_mao(s)

    def p(d, f, i):
        return pulso + desce * d + frente * f + dentro * i

    parte = Malha([])
    parte.elipsoide(p(0.040, 0.000, 0.002), (0.034, 0.024, 0.036), None, {}, expoente=0.72, seg=18, pilhas=12,
                    molde=lambda v: frente * v.x + dentro * v.y + desce * v.z)
    for k, f in enumerate((0.022, 0.0075, -0.0075, -0.021)):
        r = (0.0102, 0.0108, 0.0104, 0.0094)[k]
        caminho = curva([p(0.064, f, -0.010), p(0.083, f, 0.002), p(0.080, f, 0.022), p(0.062, f, 0.026)], 5)
        cano(parte, caminho, r, None, {}, seg=10)
        parte.elipsoide(caminho[-1], (r * 0.95,) * 3, None, {}, seg=10, pilhas=8)
    polegar = curva([p(0.022, 0.026, 0.016), p(0.046, 0.034, 0.026), p(0.066, 0.016, 0.030)], 5)
    cano(parte, polegar, list(np.linspace(0.0145, 0.0105, len(polegar))), None, {}, seg=10)
    parte.elipsoide(polegar[-1], (0.0105,) * 3, None, {}, seg=10, pilhas=8)
    verts, faces = esculpir(parte, 0.0026, 2, 0.45)
    m.juntar(verts, faces, "pele", {"hand." + ("L" if s > 0 else "R"): 1})


# ============================================================ tacape

def eixo_tacape():
    pulso, desce, frente, dentro = quadro_mao(-1)
    centro = pulso + desce * 0.046 + dentro * 0.006
    d = V(-0.17, -0.42, -0.89).normalized()
    return centro, d


def mao_no_tacape(m):
    """Mão direita fechada em volta do cabo."""
    centro, d = eixo_tacape()
    pulso = espelho(PULSO, -1)
    fora = (V(-1, 0.15, 0.25) - d * V(-1, 0.15, 0.25).dot(d)).normalized()   # costas da mão
    lado2 = d.cross(fora).normalized()
    parte = Malha([])
    costas = centro + fora * 0.030
    parte.elipsoide(costas + (pulso - centro) * 0.25, (0.030, 0.034, 0.018), None, {}, expoente=0.75, seg=18,
                    pilhas=12, molde=lambda v: d * v.x + lado2 * v.y + fora * v.z)
    for k, f in enumerate((0.021, 0.007, -0.007, -0.020)):
        r = (0.0100, 0.0106, 0.0102, 0.0092)[k]
        arco = []
        for g in np.linspace(-40, 230, 9):
            a = math.radians(g)
            arco.append(centro + d * f + (fora * math.cos(a) + lado2 * math.sin(a)) * (0.0215 + r))
        cano(parte, arco, r, None, {}, seg=10)
        parte.elipsoide(arco[-1], (r,) * 3, None, {}, seg=10, pilhas=8)
    polegar = [centro - d * 0.030 + (fora * math.cos(math.radians(g)) - lado2 * math.sin(math.radians(g))) * 0.034
               for g in np.linspace(10, 170, 7)]
    cano(parte, polegar, [0.014, 0.013, 0.012, 0.011, 0.0105, 0.010, 0.0098], None, {}, seg=10)
    parte.elipsoide(polegar[-1], (0.010,) * 3, None, {}, seg=10, pilhas=8)
    verts, faces = esculpir(parte, 0.0026, 2, 0.45)
    m.juntar(verts, faces, "pele", {"hand.R": 1})


def tacape(m):
    centro, d = eixo_tacape()
    peso = {"hand.R": 1}
    topo, fim = centro - d * 0.075, centro + d * 0.545
    pontos = [topo.lerp(fim, k / 30) for k in range(31)]
    raios = [0.0195 + 0.0045 * (k / 30) for k in range(31)]
    tubo(m, pontos, raios, "madeira", peso, seg=16, escala=0.20)
    # Ponta de cima enrolada em pano vermelho com bolinhas brancas.
    tubo(m, [centro - d * 0.075, centro - d * 0.030], 0.0225, "pano", peso, seg=16, escala=0.10)
    ref = d.orthogonal().normalized()
    outro = d.cross(ref)

    def em_volta(p0, raio, voltas, de, ate, n=60):
        return [p0 + d * (de + (ate - de) * k / n) +
                (ref * math.cos(2 * math.pi * voltas * k / n) + outro * math.sin(2 * math.pi * voltas * k / n)) * raio
                for k in range(n + 1)]

    # Faixa listrada de bengala logo abaixo da mão.
    corda(m, em_volta(centro, 0.0235, 4.5, 0.045, 0.115), 0.0055, peso)
    # Azevinho e laço.
    p_enfeite = centro + d * 0.135
    for giro, comp in ((40, 0.055), (160, 0.050), (280, 0.046)):
        r = math.radians(giro)
        rumo = (ref * math.cos(r) + outro * math.sin(r)) * 0.8 - d * 0.6
        folha(m, p_enfeite + (ref * math.cos(r) + outro * math.sin(r)) * 0.020, rumo, d * -1 + ref * 0.1, comp, peso)
    for k, a in enumerate((0.0, 2.1, 4.2)):
        m.elipsoide(p_enfeite + (ref * math.cos(a) + outro * math.sin(a)) * 0.027 - d * 0.004, (0.0085,) * 3,
                    "fruta", peso, seg=12, pilhas=8)
    corda(m, em_volta(centro, 0.024, 2.0, 0.150, 0.170, 30), 0.0050, peso, ("corda_vermelha", "corda_vermelha"))
    # Osso amarrado atravessado.
    p_osso = centro + d * 0.225
    atravessa = (ref * 0.9 + d * 0.35).normalized()
    osso(m, p_osso - atravessa * 0.055 + outro * 0.024, p_osso + atravessa * 0.050 + outro * 0.024, 0.0085, peso)
    corda(m, em_volta(centro, 0.0245, 2.5, 0.205, 0.245, 40), 0.0045, peso)

    # Cabeça de pedra facetada.
    c_pedra = centro + d * 0.430
    rng = np.random.default_rng(23)
    lado3 = outro
    pts = []
    for _ in range(17):
        v = Vector(rng.standard_normal(3)).normalized()
        r = rng.uniform(0.85, 1.05)
        local = V(v.x * 0.100, v.y * 0.088, v.z * 0.108) * r
        pts.append(c_pedra + ref * local.x + lado3 * local.y + d * local.z)
    bm = bmesh.new()
    for p in pts:
        bm.verts.new(p)
    bmesh.ops.convex_hull(bm, input=bm.verts)
    bm.verts.ensure_lookup_table()
    bm.verts.index_update()
    hull_v = [v.co.copy() for v in bm.verts]
    hull_f = [[v.index for v in f.verts] for f in bm.faces]
    bm.free()
    base = len(m.verts)
    for p in hull_v:
        m._vert(p, peso)
    for f in hull_f:
        uv = [((hull_v[i] - c_pedra).dot(ref) / 0.15, (hull_v[i] - c_pedra).dot(d) / 0.15 + (hull_v[i] - c_pedra).dot(lado3) / 0.3)
              for i in f]
        m._face([base + i for i in f], "pedra", uv)
        for i in range(len(f)):
            m.quinas.add(tuple(sorted((base + f[i], base + f[(i + 1) % len(f)]))))
    arvore_pedra = BVHTree.FromPolygons(hull_v, hull_f)

    def laco(normal_plano, n=48):
        normal_plano = normal_plano.normalized()
        u = normal_plano.orthogonal().normalized()
        w = normal_plano.cross(u)
        pts_l = []
        for k in range(n + 1):
            a = 2 * math.pi * k / n
            rumo = u * math.cos(a) + w * math.sin(a)
            achou = arvore_pedra.ray_cast(c_pedra + rumo * 0.3, -rumo, 0.3)[0]
            pts_l.append((achou if achou else c_pedra + rumo * 0.08) + rumo * 0.004)
        return pts_l

    corda(m, laco(d * 0.5 + ref), 0.0055, peso)
    corda(m, laco(d * 0.5 - ref), 0.0055, peso)
    # Ponta do cabo saindo por baixo da pedra.
    tubo(m, [centro + d * 0.515, centro + d * 0.560], [0.026, 0.021], "madeira", peso, seg=16, escala=0.2)


# ============================================================ roupa de cima

def borda_de_cima(a):
    a = abs(a)
    return float(np.interp(a, [0, 0.40, 0.58, 0.90, 1.10, 1.28, 1.92, 2.10, 2.30, 2.62, math.pi],
                           [0.874, 0.950, 0.992, 0.992, 0.935, 0.872, 0.872, 0.935, 0.990, 0.972, 0.958]))


def top(m):
    rng = np.random.default_rng(31)
    colunas, linhas = 112, 20
    dentes = rng.uniform(0.006, 0.022, 40)

    def barra(a):
        f = (a + math.pi) / (2 * math.pi) * 40
        i = int(f) % 40
        tri = 1 - abs((f % 1.0) * 2 - 1)
        return 0.754 - dentes[i] * tri

    def folga(a, z):
        busto = 0.022 * math.exp(-((abs(a) - 0.44) / 0.30) ** 2) * math.exp(-((z - 0.838) / 0.040) ** 2)
        return 0.0065 + busto + 0.0025 * math.sin(a * 7 + z * 40)

    fora, dentro = [], []
    for i in range(linhas):
        k = i / (linhas - 1)
        lf, ld = [], []
        for j in range(colunas):
            a = 2 * math.pi * j / colunas - math.pi
            z = barra(a) + (borda_de_cima(a) - barra(a)) * k
            lf.append(torso(a, z, folga(a, z)))
            ld.append(torso(a, z, folga(a, z) - 0.005))
        fora.append(lf)
        dentro.append(ld)
    grade_uv(m, fora, dentro, "pano", peso_tronco, "pano_escuro", fechada=True, escala=0.22)

    # Pelo na gola em V, nas alças e nas cavas.
    gola = fora[-1] + [fora[-1][0]]

    def rumo(p, tangente, n):
        return (n * 0.85 + V(0, 0, -0.55)).normalized()

    pelo_ao_longo(m, gola, normal_tronco, rumo, 0.030, 0.012, 0.0045, peso_tronco, semente=33, passo=0.0105,
                  rolo=0.009, contrario=0.30)
    # Pontinhos de costura cruzada no peito, onde o pano foi remendado.
    for a0, z0 in ((-0.30, 0.800), (-0.26, 0.782)):
        c = torso(a0, z0, folga(a0, z0) + 0.002)
        for dx, dz in ((0.007, 0.007), (0.007, -0.007)):
            cano(m, [c + V(-dx, -0.001, -dz), c + V(dx, -0.003, dz)], 0.0014, "linha", peso_tronco, seg=5)
    # Colar de presas com uma pedrinha.
    colar = []
    for k in range(65):
        a = 2 * math.pi * k / 64 - math.pi
        z = 0.988 - 0.058 * max(0.0, math.cos(a)) ** 2.5
        colar.append(torso(a, z, 0.017 + 0.010 * max(0.0, math.cos(a))))
    tubo(m, colar, 0.0028, "couro_fino", peso_tronco, seg=6, escala=0.1)
    frente = torso(0, 0.930, 0.028)
    inicio = len(m.faces)
    m.elipsoide(frente + V(0, -0.006, -0.016), (0.011, 0.006, 0.016), "pedra", {"chest": 1}, seg=12, pilhas=8)
    uv_projetado(m, inicio, frente, V(1, 0, 0), V(0, 0, 1), 0.06)
    for a in (-0.28, 0.28):
        p = torso(a, 0.940, 0.026)
        presa = curva([p, p + V(0.003 * math.copysign(1, a), -0.008, -0.012), p + V(0.006 * math.copysign(1, a), -0.006, -0.026)], 4)
        tubo(m, presa, [0.0042, 0.0034, 0.0005], "dente", {"chest": 1}, seg=8)


# ============================================================ cintura: saia, cinto, sininhos e sacola

def folga_saia(z):
    return 0.012 + 0.085 * max(0.0, (0.672 - z) / 0.25) ** 1.1


def ponto_saia(a, z, extra=0.0):
    zc = max(z, 0.556)
    return torso(a, zc, folga_saia(z) + extra) + V(0, 0, z - zc)


def peso_saia(p):
    t = suave((0.660 - p.z) / 0.20)
    wl = suave((p.x + 0.035) / 0.07)
    return {"hips": 1 - 0.55 * t, "thigh.L": 0.55 * t * wl, "thigh.R": 0.55 * t * (1 - wl)}


def saia(m):
    for camada, (fase, extra, base, mat) in enumerate(((0.0, 0.0, 0.468, "pano"), (0.5, -0.007, 0.446, "pano_escuro"))):
        rng = np.random.default_rng(81 + camada)
        paineis = 11
        profundidade = rng.uniform(0.050, 0.080, paineis)

        def barra(a):
            f = ((a + math.pi) / (2 * math.pi) * paineis + fase) % paineis
            i = int(f)
            tri = 1 - abs((f % 1.0) * 2 - 1)
            frente = 0.030 * max(0.0, math.cos(a)) ** 6 * (camada == 0)
            lado = 0.020 * abs(math.sin(a)) ** 3
            return base + lado - frente - profundidade[i] * tri ** 1.4 + 0.004 * math.sin(a * 23)

        colunas, linhas = 132, 16
        fora, dentro = [], []
        for i in range(linhas):
            k = i / (linhas - 1)
            lf, ld = [], []
            for j in range(colunas):
                a = 2 * math.pi * j / colunas - math.pi
                z = barra(a) + (0.676 - barra(a)) * k
                ondula = 0.004 * math.sin(a * 11 + camada) * (1 - k)
                lf.append(ponto_saia(a, z, extra + ondula))
                ld.append(ponto_saia(a, z, extra + ondula - 0.005))
            fora.append(lf)
            dentro.append(ld)
        grade_uv(m, fora, dentro, mat, peso_saia, "pano_escuro", fechada=True, escala=0.22)

        bainha = fora[0] + [fora[0][0]]

        def normal(p):
            return normal_tronco(V(p.x, p.y, max(p.z, 0.556)))

        def rumo(p, tangente, n):
            return (V(0, 0, -1) * 0.85 + n * 0.45).normalized()

        pelo_ao_longo(m, bainha, normal, rumo, 0.034 if camada == 0 else 0.026, 0.013, 0.0045, peso_saia,
                      semente=90 + camada, passo=0.0115, rolo=0.0085, contrario=0.30)


def cinto(m):
    z0, z1 = 0.626, 0.672
    colunas = 120
    fora, dentro = [], []
    for i in range(6):
        z = z0 + (z1 - z0) * i / 5
        lf, ld = [], []
        for j in range(colunas):
            a = 2 * math.pi * j / colunas - math.pi
            lf.append(ponto_saia(a, z, 0.013))
            ld.append(ponto_saia(a, z, 0.004))
        fora.append(lf)
        dentro.append(ld)
    ve = grade_uv(m, fora, dentro, "couro", {"hips": 1}, fechada=True, escala=0.046)
    # O couro usa v atravessando a tira: refaz o UV para (comprimento, altura).
    quadril = {"hips": 1}
    # Fivela retangular de metal.
    a = -0.22
    c = ponto_saia(a, 0.649, 0.020)
    n = normal_tronco(V(c.x, c.y, 0.65))
    lado = V(0, 0, 1).cross(n).normalized()
    cima = V(0, 0, 1)
    cantos = [c + lado * 0.030 + cima * 0.026, c - lado * 0.030 + cima * 0.026, c - lado * 0.030 - cima * 0.026,
              c + lado * 0.030 - cima * 0.026]
    tubo(m, cantos + [cantos[0]], 0.0050, "metal", quadril, seg=8, escala=0.1)
    cano(m, [c - lado * 0.030, c + lado * 0.012 + n * 0.004], 0.0032, "metal", quadril, seg=6)
    # Rebites vermelhos.
    for a in (0.10, 0.18, 0.62, 0.70, -0.62, -0.70, 2.4, 2.6, -2.4, -2.6):
        for z in (0.638, 0.660):
            m.elipsoide(ponto_saia(a, z, 0.0155), (0.0048, 0.0048, 0.0048), "fruta", quadril, seg=10, pilhas=6)
    # Dois sininhos dourados com laço.
    for k, (a, z) in enumerate(((0.30, 0.600), (0.42, 0.596))):
        sino(m, ponto_saia(a, z, 0.030), quadril)
    p_laco = ponto_saia(0.36, 0.626, 0.028)
    for s in (1, -1):
        m.elipsoide(p_laco + V(0.014 * s, -0.004, 0.004), (0.013, 0.006, 0.008), "fruta", quadril,
                    rot=(0, s * 25, 0), seg=12, pilhas=8)
        cano(m, curva([p_laco, p_laco + V(0.006 * s, -0.006, -0.016), p_laco + V(0.012 * s, -0.004, -0.032)], 4),
             [0.004, 0.0035, 0.002], "fruta", quadril, seg=6)
    m.elipsoide(p_laco + V(0, -0.006, 0), (0.006, 0.005, 0.006), "fruta", quadril, seg=10, pilhas=6)
    sacola(m)


def sino(m, topo, peso):
    perfil_ = [(0.000, 0.000), (0.007, -0.002), (0.012, -0.008), (0.014, -0.016), (0.016, -0.024),
               (0.020, -0.029), (0.019, -0.031), (0.000, -0.030)]
    voltas = 20
    aneis = []
    for r, dz in perfil_:
        aneis.append([m._vert(topo + V(r * math.cos(2 * math.pi * j / voltas), r * math.sin(2 * math.pi * j / voltas), dz),
                              peso) for j in range(voltas)])
    for a, b in zip(aneis, aneis[1:]):
        for j in range(voltas):
            m._face([a[j], a[(j + 1) % voltas], b[(j + 1) % voltas], b[j]], "ouro")
    m.elipsoide(topo + V(0, -0.016, -0.026), (0.006, 0.006, 0.006), "metal_escuro", peso, seg=10, pilhas=6)
    tubo(m, [topo + V(0, 0, 0.000), topo + V(0, 0, 0.012)], 0.0025, "ouro", peso, seg=6)


def sacola(m):
    a = 1.18
    c = ponto_saia(a, 0.585, 0.045)
    n = normal_tronco(V(c.x, c.y, 0.60))
    peso = {"hips": 0.7, "thigh.L": 0.3}

    def molde(v):
        # Fundo cheio e boca estreita, levemente amassado.
        aperto = 1 - 0.55 * suave((v.z - 0.010) / 0.035)
        return V(v.x * aperto, v.y * aperto * 0.85, v.z + 0.004 * math.sin(v.x * 120))

    inicio = len(m.faces)
    m.elipsoide(c, (0.044, 0.040, 0.048), "estopa", peso, seg=24, pilhas=16, molde=molde)
    uv_projetado(m, inicio, c, V(1, 0, 0), V(0, 0, 1), 0.08)
    boca = c + V(0, 0, 0.040)
    tubo(m, [c + V(0, 0, 0.030), boca + V(0, 0, 0.010)], [0.020, 0.017], "estopa", peso, seg=14, escala=0.08)
    tubo(m, [boca + V(0, 0, 0.008), boca + V(0, 0, 0.026)], [0.017, 0.026], "estopa", peso, seg=14, escala=0.08)
    tubo(m, [boca + V(0, 0, -0.003 + 0.004 * math.sin(k)) + V(0.0215 * math.cos(2 * math.pi * k / 24),
                                                                 0.0215 * math.sin(2 * math.pi * k / 24), 0)
             for k in range(25)], 0.0035, "couro_fino", peso, seg=6, escala=0.1)
    # Remendo costurado na frente.
    p = c + n * 0.043 + V(0, 0, -0.004)
    m.elipsoide(p, (0.015, 0.003, 0.013), "estopa_escura", peso, seg=12, pilhas=6,
                molde=lambda v: _encostar(v, n))
    # Cordão até o cinto.
    tubo(m, curva([boca + V(0, 0, 0.008), ponto_saia(a - 0.05, 0.640, 0.022)], 4), 0.0030, "couro_fino", peso,
         seg=6, escala=0.1)


def _encostar(v, n):
    lado = V(0, 0, 1).cross(n).normalized()
    return lado * v.x + n * v.y + V(0, 0, 1) * v.z


# ============================================================ pernas e pés

def peso_perna(p):
    if p.z > 0.62:
        return {"hips": 1}
    lado = "L" if p.x > 0 else "R"
    if p.z > 0.50:
        t = suave((0.62 - p.z) / 0.12)
        meio = suave(abs(p.x) / 0.05)
        return {"hips": 1 - t * meio, "thigh." + lado: t * meio}
    if p.z > 0.11:
        t = suave((0.315 - p.z) / 0.08)
        return {"thigh." + lado: 1 - t, "shin." + lado: t}
    t = suave((0.095 - p.z) / 0.035)
    return {"shin." + lado: 1 - t, "foot." + lado: t}


def pernas(m):
    parte = Malha([])
    parte.elipsoide(V(0, 0.006, 0.606), (0.108, 0.082, 0.066), None, {}, seg=32, pilhas=20)
    for s in (1, -1):
        caminho = curva([(s * 0.066, 0.004, 0.640), (s * 0.072, 0.000, 0.460), (s * 0.078, -0.004, 0.275),
                         (s * 0.082, 0.002, 0.150), (s * 0.084, 0.006, 0.055)], 12)
        aneis = []
        for c in caminho:
            r = float(np.interp(c.z, [0.055, 0.090, 0.140, 0.200, 0.250, 0.290, 0.340, 0.430, 0.530, 0.640],
                                [0.030, 0.031, 0.036, 0.046, 0.043, 0.042, 0.048, 0.058, 0.066, 0.070]))
            anel = []
            for j in range(40):
                a = 2 * math.pi * j / 40
                x, y = math.cos(a) * r, math.sin(a) * r
                # Panturrilha atrás e o joelho marcado na frente.
                y += 0.010 * max(0.0, math.sin(a)) * math.exp(-((c.z - 0.190) / 0.050) ** 2)
                y -= 0.006 * max(0.0, -math.sin(a)) ** 3 * math.exp(-((c.z - 0.282) / 0.022) ** 2)
                x *= 0.96
                anel.append(c + V(x, y, 0))
            aneis.append(anel)
        from bonk import loft
        loft(parte, aneis, None, {})
    verts, faces = esculpir(parte, 0.0042, 3, 0.45)
    m.juntar(verts, faces, "pele", peso_perna)
    for s in (1, -1):
        pe(m, s)
        amarras(m, s)


def pe(m, s):
    """Pé descalço com cinco dedos, um pouco virado para fora."""
    lado = "L" if s > 0 else "R"
    x0 = s * 0.086
    abre = math.radians(8 * s)

    def girar(p):
        x, y = p.x - x0, p.y
        return V(x0 + x * math.cos(abre) - y * math.sin(abre), x * math.sin(abre) + y * math.cos(abre), p.z)

    parte = Malha([])
    cano(parte, [V(x0, 0.006, 0.110), V(x0, 0.010, 0.040)], [0.031, 0.030], None, {}, seg=16)
    for c, r in (((x0, 0.022, 0.030), (0.027, 0.034, 0.030)), ((x0 + s * 0.002, -0.030, 0.026), (0.034, 0.050, 0.025)),
                 ((x0 + s * 0.003, -0.072, 0.018), (0.039, 0.026, 0.018))):
        parte.elipsoide(girar(V(*c)), r, None, {}, seg=20, pilhas=14)
    # Do dedão (lado de dentro) ao mindinho.
    for k, (off, comp, r) in enumerate(((-0.023, 0.028, 0.0118), (-0.006, 0.024, 0.0088), (0.0065, 0.021, 0.0082),
                                        (0.018, 0.018, 0.0076), (0.028, 0.014, 0.0070))):
        x = x0 + s * off
        y0 = -0.086 + 0.006 * k
        caminho = [girar(V(x, y0, 0.016 + 0.002 * (k == 0))), girar(V(x + s * 0.001 * k, y0 - comp, 0.010 + r * 0.4))]
        cano(parte, caminho, [r, r * 0.95], None, {}, seg=12)
        parte.elipsoide(caminho[-1], (r * 0.98, r * 1.05, r * 0.92), None, {}, seg=12, pilhas=8)
    verts, faces = esculpir(parte, 0.0024, 2, 0.4)
    m.juntar(verts, faces, "pele", lambda p: {"foot." + lado: 1} if p.z < 0.075 else
             mistura("foot." + lado, "shin." + lado, suave((p.z - 0.075) / 0.04)))
    # Unhas.
    for k, (off, comp, r) in enumerate(((-0.023, 0.028, 0.0118), (-0.006, 0.024, 0.0088), (0.0065, 0.021, 0.0082),
                                        (0.018, 0.018, 0.0076), (0.028, 0.014, 0.0070))):
        x = x0 + s * off
        y = -0.086 + 0.006 * k - comp
        m.elipsoide(girar(V(x + s * 0.001 * k, y - r * 0.45, 0.010 + r * 1.15)), (r * 0.62, r * 0.55, r * 0.22),
                    "unha", {"foot." + lado: 1}, seg=10, pilhas=6)


def amarras(m, s):
    """Tiras de couro cruzadas na canela, com pelo espetado em cima e no tornozelo."""
    lado = "L" if s > 0 else "R"
    canela = {"shin." + lado: 1}
    centro_x = s * 0.0835

    def raio(z):
        return float(np.interp(z, [0.070, 0.100, 0.150, 0.200, 0.230], [0.031, 0.032, 0.037, 0.046, 0.046])) + 0.006

    for sentido, fase in ((1, 0.0), (-1, 1.3)):
        pontos = []
        n = 90
        for k in range(n + 1):
            t = k / n
            z = 0.098 + 0.105 * t
            a = sentido * s * 2 * math.pi * 2.6 * t + fase
            r = raio(z) + 0.002 * (sentido > 0)
            pontos.append(V(centro_x + math.cos(a) * r, 0.004 + math.sin(a) * r, z))
        fita(m, pontos, 0.017, 0.0035, "couro", canela)
    for z, sentido, comp in ((0.218, -1, 0.034), (0.226, 1, 0.022), (0.090, -1, 0.032)):
        r = raio(z) + 0.004
        anel = [V(centro_x + math.cos(2 * math.pi * k / 48) * r, 0.004 + math.sin(2 * math.pi * k / 48) * r, z)
                for k in range(49)]

        def normal(p):
            return V(p.x - centro_x, p.y - 0.004, 0).normalized()

        def rumo(p, tangente, n, sentido=sentido):
            return (V(0, 0, sentido) * 0.85 + n * 0.5).normalized()

        pelo_ao_longo(m, anel, normal, rumo, comp, 0.012, 0.0045,
                      lambda p: canela if p.z > 0.10 else mistura("shin." + lado, "foot." + lado, 0.3),
                      semente=int(100 + z * 1000 + s), passo=0.0105, rolo=0.009 if sentido < 0 else 0.0,
                      contrario=0.25)


def fita(m, pontos, largura, espessura, mat, peso):
    """Tira chata que acompanha a perna (o lado largo fica de pé, ao longo da canela). UV: u ao longo, v atravessando."""
    n = len(pontos)
    comp = [0.0]
    for a, b in zip(pontos, pontos[1:]):
        comp.append(comp[-1] + (b - a).length)
    aneis = []
    for i, c in enumerate(pontos):
        d = (pontos[min(i + 1, n - 1)] - pontos[max(i - 1, 0)]).normalized()
        fora = V(c.x - math.copysign(0.0835, c.x), c.y - 0.004, 0).normalized()
        cima = d.cross(fora).normalized()
        if cima.z < 0:
            cima = -cima
        perfil_ = [-cima * largura / 2, -cima * largura / 2 + fora * espessura, cima * largura / 2 + fora * espessura,
                   cima * largura / 2]
        aneis.append([m._vert(c + p, peso) for p in perfil_])
    vs = (0.0, 0.1, 0.9, 1.0)
    for i in range(n - 1):
        u0, u1 = comp[i] / 0.08, comp[i + 1] / 0.08
        a, b = aneis[i], aneis[i + 1]
        for k in range(3):
            m._face([a[k], b[k], b[k + 1], a[k + 1]], mat, [(u0, vs[k]), (u1, vs[k]), (u1, vs[k + 1]), (u0, vs[k + 1])])


# ============================================================ montagem

def construir(m, pasta, prefixo="Iris"):
    import os
    antes = len(m.verts)
    arvore, geometria = cabeca(m)
    pintar_rosto(geometria, os.path.join(pasta, f"{prefixo}_rosto.png"))
    orelhas(m)
    cabelo(m, arvore)
    gorro(m, arvore)
    # A cabeça inteira (com cabelo e gorro) assenta mais no pescoço: na arte quase não se vê pescoço.
    for i in range(antes, len(m.verts)):
        m.verts[i] = m.verts[i] - V(0, 0, DESCIDA)
    corpo(m)
    bracos(m)
    tacape(m)
    top(m)
    saia(m)
    cinto(m)
    pernas(m)
