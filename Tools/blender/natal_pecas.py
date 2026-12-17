"""Peças do mapa de Natal "Vale das Neves" (Referencias/mapa.png): vila, castelo de gelo, caverna de cristal,
lago congelado com o navio preso, círculo de runas, pontes, fontes termais e enfeites de Natal.

Z é para cima e a frente de cada peça olha para -Y. Ver natal_base.py.
"""
import math
import random

import bmesh
from mathutils import Matrix, Vector, noise

from natal_base import CIMA, Peca, V, clamp, monte_de_neve, presente, presentes_em_volta


# ============================================================ ferramentas

def transformar(p, desde, matriz):
    """Aplica uma matriz 4x4 a todos os vértices criados a partir de 'desde'."""
    for i in range(desde, len(p.verts)):
        p.verts[i] = matriz @ p.verts[i]


def casco_convexo(pontos):
    """Casco convexo de uma nuvem de pontos: (vértices, faces) com as normais para fora."""
    bm = bmesh.new()
    for q in pontos:
        bm.verts.new(q)
    res = bmesh.ops.convex_hull(bm, input=bm.verts[:])
    sobra = list({g for g in res["geom_interior"] + res["geom_unused"] if isinstance(g, bmesh.types.BMVert)})
    if sobra:
        bmesh.ops.delete(bm, geom=sobra, context="VERTS")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.verts.index_update()
    verts = [v.co.copy() for v in bm.verts]
    faces = [[v.index for v in f.verts] for f in bm.faces]
    bm.free()
    return verts, faces


def normal_da_face(verts, f):
    n = Vector((0, 0, 0))
    for a, b in zip(f, f[1:] + f[:1]):
        va, vb = verts[a], verts[b]
        n += V((va.y - vb.y) * (va.z + vb.z), (va.z - vb.z) * (va.x + vb.x), (va.x - vb.x) * (va.y + vb.y))
    return n.normalized() if n.length > 1e-9 else V(0, 0, 1)


def neve_sobre(p, verts, faces, espessura, limite=0.55, semente=0.0, mat="neve", saia=0.035):
    """Capa de neve sobre as faces viradas para cima: as faces sobem um pouco (calombentas) e uma saia
    desce até a superfície. Devolve os pontos da borda (onde penduram pingentes)."""
    sel = [f for f in faces if normal_da_face(verts, f).z > limite]
    if not sel:
        return []
    usados = sorted({i for f in sel for i in f})
    idx, vs = {}, []
    for i in usados:
        v = verts[i]
        e = espessura * (0.6 + 0.8 * abs(noise.noise(v * 2.3 + V(semente, 0, 0))))
        idx[i] = len(vs)
        vs.append(v + V(0, 0, e))
    fs = [[idx[i] for i in f] for f in sel]
    arestas = {}
    for f in sel:
        for a, b in zip(f, f[1:] + f[:1]):
            arestas[(a, b)] = True
    borda = [(a, b) for (a, b) in arestas if (b, a) not in arestas]
    centro = sum((verts[i] for i in usados), Vector()) / len(usados)
    pontos = []
    for a, b in borda:
        va, vb = verts[a], verts[b]
        meio = (va + vb) / 2
        fora = V(meio.x - centro.x, meio.y - centro.y, 0)
        fora = fora.normalized() if fora.length > 1e-4 else V(1, 0, 0)
        ia, ib = len(vs), len(vs) + 1
        vs += [va + fora * saia - V(0, 0, 0.03), vb + fora * saia - V(0, 0, 0.03)]
        fs.append([idx[a], ia, ib, idx[b]])
        pontos.append(va + fora * saia - V(0, 0, 0.03))
    p.add(vs, fs, mat, lambda v: 0.9 + 0.1 * clamp(noise.noise(v * 3.0) + 0.5), 0.0, True)
    return pontos


def bloco(p, centro, raios, mat, semente, pontos=30, chao=0.35, cor=None, neve=0.0, limite=0.55, achatar_topo=1.0):
    """Pedra ou bloco de gelo facetado (casco convexo de pontos sorteados num elipsoide).
    Devolve os pontos da borda da neve."""
    rng = random.Random(semente)
    nuvem = []
    for _ in range(pontos):
        d = V(rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))
        if d.length < 1e-6:
            continue
        d.normalize()
        r = rng.uniform(0.72, 1.0)
        q = V(d.x * raios[0] * r, d.y * raios[1] * r, d.z * raios[2] * r)
        q.z = max(q.z, -raios[2] * chao)
        if q.z > 0:
            q.z *= achatar_topo
        nuvem.append(q)
    verts, faces = casco_convexo(nuvem)
    verts = [centro + v for v in verts]
    alto = max(v.z for v in verts)
    baixo = min(v.z for v in verts)
    cor = cor or (lambda v: 0.72 + 0.28 * clamp((v.z - baixo) / max(0.1, alto - baixo)))
    p.add(verts, faces, mat, cor, 0.0, False)
    if neve > 0:
        return neve_sobre(p, verts, faces, neve, limite, semente)
    return []


def pingente(p, topo, comprimento, raio, mat="gelo"):
    p.tubo([topo, topo - V(0, 0, comprimento * 0.45), topo - V(0, 0, comprimento)], [raio, raio * 0.55, 0.0015], mat, 6,
           lambda v: 0.78 + 0.22 * clamp((v.z - topo.z + comprimento) / comprimento))


def pingentes(p, pontos, rng, chance=0.45, comp=(0.10, 0.35), raio=(0.02, 0.045)):
    for q in pontos:
        if rng.random() < chance:
            pingente(p, q, rng.uniform(*comp), rng.uniform(*raio))


def tora(p, a, b, raio, mat="tora", corte="corte_tora", lados=9, semente=0):
    """Tronco cortado: casca em volta e as pontas mais claras com anéis."""
    d = (b - a).normalized()
    ref = d.orthogonal().normalized()
    outro = d.cross(ref)
    aneis = []
    for k in range(4):
        t = k / 3
        c = a.lerp(b, t)
        anel = []
        for s in range(lados):
            ang = 2 * math.pi * s / lados
            r = raio * (1 + 0.06 * noise.noise(c * 3 + V(s, semente, 0)))
            anel.append(c + ref * math.cos(ang) * r + outro * math.sin(ang) * r)
        aneis.append(anel)
    verts = [v for anel in aneis for v in anel]
    faces = []
    for k in range(3):
        for s in range(lados):
            i0, i1 = k * lados + s, k * lados + (s + 1) % lados
            faces.append([i0, i1, i1 + lados, i0 + lados])
    p.add(verts, faces, mat, lambda v: 0.75 + 0.25 * abs(noise.noise(v * 6.0)), 0.0, True)
    for anel, sinal in ((aneis[0], -1), (aneis[-1], 1)):
        c = sum(anel, Vector()) / lados + d * sinal * 0.004
        vs = [v + d * sinal * 0.004 for v in anel] + [c]
        fs = [[s, (s + 1) % lados, lados] if sinal > 0 else [(s + 1) % lados, s, lados] for s in range(lados)]
        p.add(vs, fs, corte, lambda v, c=c: 0.75 + 0.25 * (0.5 + 0.5 * math.cos((v - c).length / raio * 14)), 0.0, False)


def caixa_lisa(p, c, tam, mat, giro=0.0, cor=1.0, inclina=None):
    return p.caixa(c, tam, mat, giro, cor, inclina)


def torno(p, perfil, mat, lados=16, centro=V(0, 0, 0), cor=1.0, suave=True, fechar=True):
    """Sólido de revolução: perfil = [(raio, z), ...] de baixo para cima."""
    verts = []
    for r, z in perfil:
        for s in range(lados):
            a = 2 * math.pi * s / lados
            verts.append(centro + V(math.cos(a) * r, math.sin(a) * r, z))
    faces = []
    for k in range(len(perfil) - 1):
        for s in range(lados):
            i0, i1 = k * lados + s, k * lados + (s + 1) % lados
            faces.append([i0, i1, i1 + lados, i0 + lados])
    if fechar:
        faces.append(list(range(lados))[::-1])
        faces.append([(len(perfil) - 1) * lados + s for s in range(lados)])
    return p.add(verts, faces, mat, cor, 0.0, suave)


def corda_caida(a, b, caimento, n=12):
    return [a.lerp(b, k / n) - V(0, 0, caimento * math.sin(math.pi * k / n)) for k in range(n + 1)]


def lampadas(p, caminho, rng, passo=0.32, raio=0.035, cores=("luz_vermelha", "luz_verde", "luz_amarela", "luz_azul")):
    """Fio de pisca-pisca colorido ao longo de um caminho."""
    p.tubo(caminho, 0.008, "fio", 4, 0.8, tampas=False)
    total, k = 0.0, 0
    for a, b in zip(caminho, caminho[1:]):
        seg = (b - a).length
        while total <= seg:
            q = a.lerp(b, total / max(seg, 1e-6)) - V(0, 0, raio * 0.9)
            p.esfera(q, (raio * 0.8, raio * 0.8, raio * 1.15), cores[k % len(cores)], 6, 4, 1.0, True, rng.random())
            k += 1
            total += passo
        total -= seg


def guirlanda(p, centro, raio, frente, rng):
    """Coroa de folhas com bolinhas vermelhas e laço."""
    lado = frente.cross(CIMA).normalized()
    cima = lado.cross(frente).normalized()
    for k in range(22):
        a = 2 * math.pi * k / 22
        q = centro + (lado * math.cos(a) + cima * math.sin(a)) * raio
        d = (lado * -math.sin(a) + cima * math.cos(a))
        p.esfera(q, (raio * 0.32, raio * 0.32, raio * 0.32), "folha_azevinho", 6, 4,
                 lambda v: 0.65 + 0.35 * abs(noise.noise(v * 20)), True, 0.0,
                 Matrix.Rotation(rng.uniform(0, 3), 3, d))
    for k in range(7):
        a = rng.uniform(0, 2 * math.pi)
        q = centro + (lado * math.cos(a) + cima * math.sin(a)) * raio * rng.uniform(0.8, 1.2) - frente * raio * 0.25
        p.esfera(q, raio * 0.11, "fruta_vermelha", 6, 4)
    laco = centro - cima * raio * 0.95 - frente * raio * 0.3
    for s in (-1, 1):
        p.esfera(laco + lado * s * raio * 0.28, (raio * 0.28, raio * 0.12, raio * 0.18), "fita_vermelha", 8, 6)
        p.tubo([laco, laco + lado * s * raio * 0.2 - cima * raio * 0.5], [raio * 0.08, raio * 0.06], "fita_vermelha", 5, 0.9,
               achatar=0.3)
    p.esfera(laco, raio * 0.1, "fita_vermelha", 6, 4)


# ============================================================ pinheiros nevados (floresta)

def pinheiro_nevado(semente, altura, andares, largura=0.42):
    """Pinheiro estilizado carregado de neve: andares de saias serrilhadas, verde por baixo e neve por cima."""
    rng = random.Random(semente)
    p = Peca(vento=lambda v: clamp((v.z - 1.0) / altura) * 0.25)
    p.tubo([V(0, 0, -0.2), V(0, 0, altura * 0.35)], [altura * 0.045, altura * 0.035], "casca_fria", 7)
    topo = altura
    for i in range(andares):
        t = i / max(1, andares - 1)
        z0 = altura * (0.16 + 0.66 * t)
        h = altura * (0.30 - 0.10 * t)
        r = altura * largura * (1 - 0.82 * t) + 0.12
        pontas = 13 + int(r * 4)
        giro = rng.uniform(0, 1)
        borda, neve = [], []
        for k in range(pontas * 2):
            a = 2 * math.pi * (k + giro) / (pontas * 2)
            ponta = k % 2 == 0
            rr = r * (1.0 if ponta else 0.78) * rng.uniform(0.94, 1.06)
            z = z0 - (0.16 * h if ponta else 0.0)
            borda.append(V(math.cos(a) * rr, math.sin(a) * rr, z))
            rn = rr * (0.97 if ponta else 0.90)
            neve.append(V(math.cos(a) * rn, math.sin(a) * rn, z + 0.07 * h + (0.05 if not ponta else 0.0)))
        n = len(borda)
        cume = V(0, 0, z0 + h)
        dentro = V(0, 0, z0 + 0.08 * h)
        verts = borda + [cume, dentro]
        faces = [[k, (k + 1) % n, n] for k in range(n)] + [[(k + 1) % n, k, n + 1] for k in range(n)]
        p.add(verts, faces, "agulha_nevada", lambda v, z0=z0, h=h: 0.55 + 0.45 * clamp((v.z - z0 + 0.2 * h) / h * 1.2),
              0.0, False)
        # Neve: um cone um pouco acima, que cobre o meio e deixa as pontas verdes de fora.
        meio = V(0, 0, z0 + h * 1.02)
        anel = [q.lerp(meio, 0.45) + V(0, 0, 0.05 * h + 0.03 * abs(noise.noise(q * 2.0))) for q in neve]
        verts = neve + anel + [meio]
        faces = []
        for k in range(n):
            faces.append([k, (k + 1) % n, n + (k + 1) % n, n + k])
            faces.append([n + k, n + (k + 1) % n, 2 * n])
        p.add(verts, faces, "neve", lambda v: 0.86 + 0.14 * abs(noise.noise(v * 4)), 0.0, True)
        topo = z0 + h
    p.tubo([V(0, 0, topo - 0.1), V(0, 0, topo + altura * 0.06)], [0.05, 0.005], "agulha_nevada", 5, 0.8)
    return p


# ============================================================ vila

def cabana():
    """Cabana de toras com telhado nevado, chaminé de pedra, janelas acesas, guirlanda e pisca-pisca."""
    rng = random.Random(41)
    p = Peca()
    L, P, H = 5.2, 4.2, 2.45  # largura (x), profundidade (y), altura das paredes
    r = 0.14
    # Alicerce de pedras.
    for x in [-L / 2 + 0.3 + 0.62 * k for k in range(int(L / 0.62) + 1)]:
        for y in (-P / 2, P / 2):
            bloco(p, V(x, y, 0.05), (0.34, 0.22, 0.16), "pedra", rng.randrange(999), 14, 0.9)
    # Toras em camadas alternadas: frente/fundo em uma altura, lados na seguinte (encaixe nos cantos).
    camadas = int(H / (r * 1.85))
    for k in range(camadas):
        z = 0.22 + k * r * 1.85
        if k % 2 == 0:
            for y in (-P / 2, P / 2):
                tora(p, V(-L / 2 - 0.30, y, z), V(L / 2 + 0.30, y, z), r * rng.uniform(0.94, 1.06), semente=k)
        else:
            for x in (-L / 2, L / 2):
                tora(p, V(x, -P / 2 - 0.30, z), V(x, P / 2 + 0.30, z), r * rng.uniform(0.94, 1.06), semente=k + 50)
    topo_parede = 0.22 + (camadas - 1) * r * 1.85 + r
    cume = topo_parede + 1.55
    beiral = 0.55
    # Empenas de tábuas verticais.
    for x in (-L / 2 + 0.02, L / 2 - 0.02):
        n = 13
        for k in range(n):
            y0 = -P / 2 + P * k / n
            y1 = y0 + P / n
            ym = (y0 + y1) / 2
            alto = (cume - topo_parede) * (1 - abs(ym) / (P / 2)) - 0.04
            if alto <= 0.05:
                continue
            p.caixa(V(x, ym, topo_parede + alto / 2), (0.06, P / n - 0.02, alto), "madeira_clara", 0.0,
                    lambda v: 0.75 + 0.25 * abs(noise.noise(v * 5.0)))
    # Telhado: duas águas de tábuas grossas, com a neve por cima e pingentes no beiral.
    queda = (cume - topo_parede) / (P / 2)
    for lado in (-1, 1):
        ang = -math.atan(queda) * lado
        largura = math.hypot(P / 2 + beiral, (P / 2 + beiral) * queda)
        meio = V(0, lado * (P / 2 + beiral) / 2, cume - (P / 2 + beiral) * queda / 2 + 0.08)
        giro = Matrix.Rotation(ang, 3, "X")
        p.caixa(meio, (L + 1.1, largura, 0.16), "telhado", 0.0, lambda v: 0.8 + 0.2 * abs(noise.noise(v * 2.0)),
                inclina=giro)
        # Neve: grade sobre a água do telhado, calombenta, debruçando no beiral.
        nx, ny = 16, 7
        vs, fs = [], []
        for j in range(ny + 1):
            for i in range(nx + 1):
                u = -0.5 + i / nx
                w = j / ny
                x = u * (L + 1.15)
                yy = lado * w * (P / 2 + beiral + 0.10)
                z = cume + 0.17 - w * (P / 2 + beiral + 0.10) * queda
                fofo = 0.10 + 0.07 * abs(noise.noise(V(x * 0.8, yy * 0.8, 3)))
                if j == ny:
                    z -= 0.10  # a neve debruça na beirada
                if i in (0, nx):
                    fofo *= 0.4
                vs.append(V(x, yy, z + fofo))
        for j in range(ny):
            for i in range(nx):
                a = j * (nx + 1) + i
                f = [a, a + 1, a + nx + 2, a + nx + 1]
                fs.append(f if lado > 0 else f[::-1])
        p.add(vs, fs, "neve", lambda v: 0.9 + 0.1 * abs(noise.noise(v * 3)), 0.0, True)
        for i in range(1, nx):
            if rng.random() < 0.6:
                x = (-0.5 + i / nx) * (L + 1.15)
                yb = lado * (P / 2 + beiral + 0.08)
                zb = cume + 0.05 - (P / 2 + beiral + 0.10) * queda
                pingente(p, V(x, yb, zb), rng.uniform(0.12, 0.38), rng.uniform(0.02, 0.04))
        # Pisca-pisca colorido sob o beiral.
        fio = []
        for k in range(15):
            x = -L / 2 - 0.4 + (L + 0.8) * k / 14
            fio.append(V(x, lado * (P / 2 + beiral - 0.05), topo_parede + 0.05 - (P / 2 + beiral - P / 2) * queda
                         - 0.10 * math.sin(math.pi * ((k * 3) % 14) / 14) ** 2))
        lampadas(p, fio, rng)
    # Cumeeira.
    tora(p, V(-L / 2 - 0.55, 0, cume + 0.12), V(L / 2 + 0.55, 0, cume + 0.12), 0.12, "telhado", "corte_tora")
    # Chaminé de pedras.
    cx, cy = L / 2 - 0.95, 0.75
    for k in range(int((cume + 0.9) / 0.32)):
        for dx, dy in ((-0.22, -0.22), (0.22, -0.22), (-0.22, 0.22), (0.22, 0.22)):
            bloco(p, V(cx + dx * (1 if k % 2 else 0.9), cy + dy, 0.15 + k * 0.32), (0.25, 0.25, 0.18), "pedra",
                  rng.randrange(999), 12, 0.9)
    bloco(p, V(cx, cy, cume + 0.95), (0.42, 0.42, 0.12), "neve", 7, 18, 0.5)
    # Porta de tábuas com dobradiças, maçaneta e guirlanda.
    frente = -P / 2 - r - 0.02
    for k in range(5):
        p.caixa(V(-0.42 + k * 0.21, frente, 1.05), (0.2, 0.06, 2.0), "madeira_escura", 0.0,
                lambda v: 0.75 + 0.25 * abs(noise.noise(v * 4.0)))
    for z in (0.45, 1.65):
        p.caixa(V(0, frente - 0.04, z), (0.95, 0.03, 0.12), "madeira", 0.0, 0.9)
        p.caixa(V(-0.38, frente - 0.06, z), (0.22, 0.02, 0.07), "metal_escuro", 0.0, 1.0)
    p.esfera(V(0.33, frente - 0.07, 1.0), 0.035, "ouro", 6, 4)
    for x, alto in ((-0.56, 2.12), (0.56, 2.12)):
        p.caixa(V(x, frente - 0.01, alto / 2), (0.12, 0.1, alto), "madeira", 0.0, 0.85)
    p.caixa(V(0, frente - 0.01, 2.12), (1.24, 0.1, 0.14), "madeira", 0.0, 0.85)
    guirlanda(p, V(0, frente - 0.12, 1.62), 0.24, V(0, -1, 0), rng)
    p.caixa(V(0, frente - 0.35, 0.08), (1.5, 0.6, 0.16), "madeira", 0.0, 0.8)  # degrau
    # Janelas acesas com moldura, cruz e peitoril com neve.
    for x in (-1.55, 1.55):
        p.caixa(V(x, frente + 0.03, 1.35), (0.9, 0.04, 0.8), "janela_luz", 0.0,
                lambda v: 0.8 + 0.2 * clamp((v.z - 0.95) / 0.8))
        for dx, dz, sx, sz in ((0, 0.43, 1.06, 0.1), (0, -0.43, 1.06, 0.1), (0.5, 0, 0.1, 0.96), (-0.5, 0, 0.1, 0.96),
                               (0, 0, 0.05, 0.8), (0, 0, 0.9, 0.05)):
            p.caixa(V(x + dx, frente - 0.02, 1.35 + dz), (sx, 0.08, sz), "madeira_escura", 0.0, 0.9)
        p.caixa(V(x, frente - 0.10, 0.9), (1.2, 0.22, 0.07), "madeira", 0.0, 0.85)
        p.caixa(V(x, frente - 0.10, 0.96), (1.1, 0.18, 0.06), "neve", 0.0, 1.0)
        for s in (-1, 1):  # venezianas abertas
            p.caixa(V(x + s * 0.72, frente - 0.04, 1.35), (0.4, 0.05, 0.9), "madeira_vermelha", 0.0,
                    lambda v: 0.8 + 0.2 * abs(noise.noise(v * 6)))
    # Janela do lado.
    p.caixa(V(L / 2 + r + 0.02, -0.6, 1.35), (0.04, 0.8, 0.7), "janela_luz", 0.0, 0.9)
    for dy, dz, sy, sz in ((0, 0.38, 0.96, 0.1), (0, -0.38, 0.96, 0.1), (0.44, 0, 0.1, 0.86), (-0.44, 0, 0.1, 0.86)):
        p.caixa(V(L / 2 + r + 0.04, -0.6 + dy, 1.35 + dz), (0.08, sy, sz), "madeira_escura", 0.0, 0.9)
    # Lenha empilhada encostada na parede do lado.
    for k in range(3):
        for j in range(4 - k):
            y = 0.2 + j * 0.24 + k * 0.12
            tora(p, V(-L / 2 - 0.25, y, 0.12 + k * 0.21), V(-L / 2 - 0.95, y, 0.12 + k * 0.21), 0.11, semente=k * 7 + j)
    return p


def torre_de_vigia():
    rng = random.Random(77)
    p = Peca()
    meia, alto_piso = 1.0, 3.3
    cantos = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for sx, sy in cantos:
        tora(p, V(sx * meia, sy * meia, -0.2), V(sx * 0.85, sy * 0.85, 5.4), 0.11, semente=sx * 3 + sy)
    for k in range(4):
        (ax, ay), (bx, by) = cantos[k], cantos[(k + 1) % 4]
        for z0, z1 in ((0.5, 2.9), (2.9, 0.5)):
            a = V(ax * 0.97, ay * 0.97, z0)
            b = V(bx * 0.93, by * 0.93, z1)
            p.tubo([a, b], 0.06, "madeira", 6, 0.85)
    # Piso de tábuas.
    for k in range(11):
        x = -1.25 + k * 0.25
        p.caixa(V(x, 0, alto_piso), (0.23, 2.6, 0.1), "madeira_clara", 0.0, lambda v: 0.75 + 0.25 * abs(noise.noise(v * 4)))
    p.caixa(V(0, 0, alto_piso - 0.1), (2.7, 2.7, 0.12), "madeira_escura", 0.0, 0.8)
    neve_piso = [V(x, y, alto_piso + 0.06 + 0.04 * abs(noise.noise(V(x, y, 1)))) for y in (-1.25, 1.25) for x in (-1.25, 1.25)]
    # Parapeito.
    for t in range(-2, 3):
        for s in (-1, 1):
            p.tubo([V(t * 0.6, s * 1.25, alto_piso), V(t * 0.6, s * 1.25, alto_piso + 1.0)], 0.05, "madeira", 6)
            p.tubo([V(s * 1.25, t * 0.6, alto_piso), V(s * 1.25, t * 0.6, alto_piso + 1.0)], 0.05, "madeira", 6)
    for z in (alto_piso + 0.5, alto_piso + 1.0):
        for k in range(4):
            (ax, ay), (bx, by) = cantos[k], cantos[(k + 1) % 4]
            p.tubo([V(ax * 1.25, ay * 1.25, z), V(bx * 1.25, by * 1.25, z)], 0.055, "madeira", 6, 0.9)
    for k in range(4):
        (ax, ay), (bx, by) = cantos[k], cantos[(k + 1) % 4]
        a, b = V(ax * 1.25, ay * 1.25, alto_piso + 1.08), V(bx * 1.25, by * 1.25, alto_piso + 1.08)
        p.tubo([a, b], 0.05, "neve", 6, 1.0, achatar=0.6)
    # Telhado em pirâmide com neve e pingentes.
    base_t, apice = 5.35, 6.55
    aba = 1.55
    vs = [V(-aba, -aba, base_t), V(aba, -aba, base_t), V(aba, aba, base_t), V(-aba, aba, base_t), V(0, 0, apice)]
    p.add(vs, [[0, 1, 4], [1, 2, 4], [2, 3, 4], [3, 0, 4], [3, 2, 1, 0]], "telhado", 0.85, 0.0, False)
    vs = [V(-aba - 0.06, -aba - 0.06, base_t + 0.06), V(aba + 0.06, -aba - 0.06, base_t + 0.06),
          V(aba + 0.06, aba + 0.06, base_t + 0.06), V(-aba - 0.06, aba + 0.06, base_t + 0.06), V(0, 0, apice + 0.14)]
    meios = []
    for k in range(4):
        a, b = vs[k], vs[(k + 1) % 4]
        meios.append((a + b) / 2 + V(0, 0, 0.08))
    verts = vs + meios
    faces = []
    for k in range(4):
        faces += [[k, 5 + k, 4], [5 + k, (k + 1) % 4, 4]]
    p.add(verts, faces, "neve", 1.0, 0.0, True)
    for k in range(4):
        (ax, ay), (bx, by) = cantos[k], cantos[(k + 1) % 4]
        for t in (0.15, 0.35, 0.5, 0.7, 0.85):
            if rng.random() < 0.7:
                q = V(ax * aba, ay * aba, base_t).lerp(V(bx * aba, by * aba, base_t), t)
                pingente(p, q, rng.uniform(0.12, 0.32), 0.03)
    # Escada na frente.
    for s in (-1, 1):
        p.tubo([V(s * 0.3, -1.9, -0.1), V(s * 0.3, -1.3, alto_piso + 0.6)], 0.05, "madeira", 6)
    for k in range(11):
        t = (k + 0.5) / 11
        a = V(-0.3, -1.9, -0.1).lerp(V(-0.3, -1.3, alto_piso + 0.6), t)
        p.tubo([a, a + V(0.6, 0, 0)], 0.035, "madeira_clara", 5)
    # Lampião pendurado.
    luz = V(0, -1.3, base_t - 0.55)
    p.tubo([luz + V(0, 0, 0.55), luz + V(0, 0, 0.2)], 0.01, "metal_escuro", 4)
    p.caixa(luz, (0.2, 0.2, 0.28), "janela_luz", 0.0, 1.0)
    p.caixa(luz + V(0, 0, 0.17), (0.26, 0.26, 0.06), "metal_escuro", 0.0, 1.0)
    p.caixa(luz - V(0, 0, 0.16), (0.24, 0.24, 0.04), "metal_escuro", 0.0, 1.0)
    # Bandeirinha vermelha no topo.
    p.tubo([V(0, 0, apice), V(0, 0, apice + 0.9)], 0.025, "madeira_escura", 5)
    p.add([V(0, 0, apice + 0.88), V(0.55, 0.05, apice + 0.75), V(0, 0, apice + 0.6)], [[0, 1, 2]], "tecido_vermelho", 0.9,
          0.0, False)
    return p


def palicada():
    """Trecho de paliçada (4 m): toras pontudas lado a lado, com duas travessas atrás e neve nas pontas."""
    rng = random.Random(9)
    p = Peca()
    n = 12
    for k in range(n):
        x = -2.0 + 4.0 * (k + 0.5) / n
        alto = rng.uniform(2.0, 2.5)
        r = rng.uniform(0.14, 0.17)
        inclina = rng.uniform(-0.04, 0.04)
        base = V(x, 0, -0.2)
        topo = V(x + inclina, rng.uniform(-0.03, 0.03), alto)
        p.tubo([base, topo, topo + V(0, 0, 0.32)], [r, r * 0.92, 0.01], "tora", 8,
               lambda v: 0.75 + 0.25 * abs(noise.noise(v * 5)))
        p.esfera(topo + V(0, 0, 0.12), (r * 0.75, r * 0.75, 0.07), "neve", 7, 5)
    for z in (0.7, 1.7):
        tora(p, V(-2.1, 0.2, z), V(2.1, 0.2, z), 0.08, semente=int(z * 10))
    return p


def cerca_rustica():
    rng = random.Random(15)
    p = Peca()
    for x in (-2.0, 0.0, 2.0):
        p.tubo([V(x, 0, -0.2), V(x, 0, 1.15)], [0.09, 0.08], "tora", 7)
        p.esfera(V(x, 0, 1.17), (0.08, 0.08, 0.05), "neve", 6, 4)
    for z in (0.5, 0.95):
        a, b = V(-2.15, 0, z + rng.uniform(-0.04, 0.04)), V(2.15, 0, z + rng.uniform(-0.04, 0.04))
        tora(p, a, b, 0.06, semente=int(z * 100))
        p.tubo([a + V(0.05, 0, 0.06), (a + b) / 2 + V(0, 0, 0.075), b + V(-0.05, 0, 0.06)], [0.03, 0.05, 0.03], "neve", 6,
               achatar=0.6, lado=V(0, 0, 1))
    return p


def fogueira():
    rng = random.Random(3)
    p = Peca()
    for k in range(10):
        a = 2 * math.pi * k / 10
        bloco(p, V(math.cos(a) * 0.72, math.sin(a) * 0.72, 0.05), (0.2, 0.17, 0.14), "pedra", k * 13, 14, 0.8)
    p.cilindro(V(0, 0, -0.02), 0.6, 0.55, 0.05, "carvao", 14)
    for k in range(5):
        a = 2 * math.pi * k / 5 + 0.3
        tora(p, V(math.cos(a) * 0.62, math.sin(a) * 0.62, 0.06), V(math.cos(a) * 0.08, math.sin(a) * 0.08, 0.62), 0.07,
             semente=k)
    for k in range(7):
        a = 2 * math.pi * k / 7
        r = 0.12 + 0.1 * (k % 2)
        base = V(math.cos(a) * r, math.sin(a) * r, 0.05)
        alto = rng.uniform(0.55, 0.95)
        torto = V(rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1), 0)
        p.tubo([base, base + torto * 0.5 + V(0, 0, alto * 0.45), base + torto + V(0, 0, alto)], [0.12, 0.08, 0.0],
               "fogo", 7, 1.0, True, True, rng.random())
    for k in range(10):
        a = rng.uniform(0, 6.28)
        p.esfera(V(math.cos(a) * 0.3, math.sin(a) * 0.3, 0.06), 0.05, "brasa", 5, 3, 1.0, False, rng.random())
    # Tronco de sentar.
    tora(p, V(-0.8, 1.55, 0.18), V(0.8, 1.75, 0.18), 0.2, semente=4)
    return p


def caixotes():
    rng = random.Random(21)
    p = Peca()

    def caixote(c, s, giro):
        p.caixa(c + V(0, 0, s / 2), (s * 0.94, s * 0.94, s * 0.94), "madeira", giro, lambda v: 0.75 + 0.25 * abs(noise.noise(v * 4)))
        m = Matrix.Rotation(giro, 3, "Z")
        for dx in (-1, 1):
            for dy in (-1, 1):
                p.caixa(c + m @ V(dx * s * 0.47, dy * s * 0.47, s / 2), (0.08, 0.08, s), "madeira_escura", giro, 0.9)
            for dz in (0.04, s - 0.04):
                p.caixa(c + m @ V(dx * s * 0.47, 0, dz), (0.08, s, 0.08), "madeira_escura", giro, 0.9)
                p.caixa(c + m @ V(0, dx * s * 0.47, dz), (s, 0.08, 0.08), "madeira_escura", giro, 0.9)
        p.caixa(c + V(0, 0, s + 0.03), (s * 0.85, s * 0.85, 0.07), "neve", giro, 1.0)

    caixote(V(0, 0, 0), 0.85, 0.1)
    caixote(V(0.95, 0.1, 0), 0.75, -0.25)
    caixote(V(0.35, 0.05, 0.85), 0.62, 0.5)
    # Barril com aros.
    perfil = [(0.30, 0.0), (0.36, 0.25), (0.38, 0.45), (0.36, 0.65), (0.30, 0.9)]
    torno(p, perfil, "madeira", 14, V(-0.85, 0.2, 0), lambda v: 0.75 + 0.25 * (0.5 + 0.5 * math.cos(math.atan2(v.y - 0.2, v.x + 0.85) * 14)))
    for z in (0.12, 0.78):
        torno(p, [(0.345, z - 0.03), (0.355, z), (0.345, z + 0.03)], "metal_escuro", 14, V(-0.85, 0.2, 0))
    p.cilindro(V(-0.85, 0.2, 0.9), 0.29, 0.25, 0.07, "neve", 14)
    return p


# ============================================================ lago congelado

def navio_congelado():
    """Barco preso no gelo, adernado, com o mastro quebrado e a vela rasgada."""
    rng = random.Random(61)
    p = Peca()
    desde = len(p.verts)
    comp, boca = 9.5, 3.0
    secoes, pontos = 22, 12

    def meia_boca(x):
        t = x / (comp / 2)
        if t > 0:
            return boca / 2 * max(0.0, 1 - t ** 2.2) ** 0.75
        return boca / 2 * max(0.0, 1 - (-t) ** 4) ** 0.5

    def convés(x):
        return 2.0 + 0.45 * (x / (comp / 2)) ** 2

    casco = []
    for i in range(secoes + 1):
        x = -comp / 2 + comp * i / secoes
        b = max(meia_boca(x), 0.02)
        zd = convés(x)
        anel = []
        for k in range(pontos + 1):
            s = -1 + 2 * k / pontos
            y = b * s
            z = 0.1 + (zd - 0.1) * abs(s) ** 1.7
            anel.append(V(x, y, z))
        casco.append(anel)
    verts = [v for anel in casco for v in anel]
    faces = []
    m = pontos + 1
    for i in range(secoes):
        for k in range(pontos):
            a = i * m + k
            faces.append([a, a + 1, a + m + 1, a + m])
    p.add(verts, faces, "madeira_escura", lambda v: (0.7 + 0.3 * (0.5 + 0.5 * math.cos(v.z * 26))) * (0.85 + 0.15 * abs(noise.noise(v))),
          0.0, False)
    # Convés.
    for i in range(secoes):
        x0, x1 = -comp / 2 + comp * i / secoes, -comp / 2 + comp * (i + 1) / secoes
        b0, b1 = meia_boca(x0) * 0.97, meia_boca(x1) * 0.97
        z0, z1 = convés(x0) - 0.05, convés(x1) - 0.05
        p.add([V(x0, -b0, z0), V(x1, -b1, z1), V(x1, b1, z1), V(x0, b0, z0)], [[0, 1, 2, 3]], "madeira_clara",
              lambda v: 0.7 + 0.3 * (0.5 + 0.5 * math.cos(v.y * 22)), 0.0, False)
    # Amurada: balaústres e corrimão.
    for lado in (-1, 1):
        topo = []
        for i in range(2, secoes - 1):
            x = -comp / 2 + comp * i / secoes
            b = meia_boca(x)
            base = V(x, lado * b, convés(x))
            p.tubo([base, base + V(0, 0, 0.55)], 0.04, "madeira", 5, 0.85)
            topo.append(base + V(0, 0, 0.58))
        p.tubo(topo, 0.06, "madeira", 6, 0.9)
        p.tubo([q + V(0, 0, 0.06) for q in topo], 0.045, "neve", 6, 1.0, achatar=0.6)
    # Mastro principal quebrado, verga e vela rasgada.
    base_m = V(0.4, 0, convés(0.4))
    p.tubo([base_m - V(0, 0, 0.3), base_m + V(0, 0, 3.6)], [0.17, 0.14], "madeira", 9)
    lascas = []
    for k in range(7):
        a = 2 * math.pi * k / 7
        lascas.append(base_m + V(math.cos(a) * 0.13, math.sin(a) * 0.13, 3.6 + rng.uniform(0.0, 0.45)))
    p.add(lascas + [base_m + V(0, 0, 3.58)], [[k, (k + 1) % 7, 7] for k in range(7)], "corte_tora", 0.9, 0.0, False)
    verga = base_m + V(0, 0, 3.0)
    p.tubo([verga + V(0, -1.6, 0.25), verga + V(0, 1.6, -0.1)], 0.07, "madeira", 6)
    p.tubo([verga + V(0.08, -1.55, 0.36), verga + V(0.08, 1.55, 0.0)], 0.05, "neve", 6, 1.0, achatar=0.6)
    vs, fs = [], []
    nx, nz = 10, 8
    for j in range(nz + 1):
        for i in range(nx + 1):
            u, w = i / nx, j / nz
            y = -1.5 + 3.0 * u
            z = verga.z + 0.18 - 0.35 * u - w * 2.1
            rasgo = 0.35 * abs(noise.noise(V(u * 4, 0, 7))) if j == nz else 0.0
            vs.append(V(verga.x + 0.12 + 0.25 * math.sin(w * 2.6) * (0.6 + 0.4 * u), y, z + rasgo))
    for j in range(nz):
        for i in range(nx):
            if j > 3 and rng.random() < 0.13:
                continue  # buracos na vela
            a = j * (nx + 1) + i
            fs.append([a, a + 1, a + nx + 2, a + nx + 1])
    p.add(vs, fs, "vela", lambda v: 0.75 + 0.25 * abs(noise.noise(v * 2.5)), 0.0, True)
    # Mastro da proa (só o toco) e gurupés.
    base_f = V(2.9, 0, convés(2.9))
    p.tubo([base_f - V(0, 0, 0.2), base_f + V(0.1, 0, 1.4)], [0.13, 0.11], "madeira", 8)
    proa = V(comp / 2 - 0.2, 0, convés(comp / 2) - 0.1)
    p.tubo([proa, proa + V(2.0, 0, 0.9)], [0.1, 0.05], "madeira", 7)
    # Cordas do mastro à amurada.
    for lado in (-1, 1):
        for dx in (-1.0, 1.2):
            q = V(base_m.x + dx, lado * meia_boca(base_m.x + dx), convés(base_m.x + dx) + 0.55)
            p.tubo(corda_caida(base_m + V(0, 0, 3.4), q, 0.15, 8), 0.018, "corda", 4, 0.9, tampas=False)
    # Neve acumulada no convés.
    for k in range(6):
        x = rng.uniform(-comp / 2 + 1.5, comp / 2 - 1.5)
        b = meia_boca(x) * 0.7
        bloco(p, V(x, rng.uniform(-b, b), convés(x) - 0.04), (rng.uniform(0.5, 0.9), rng.uniform(0.35, 0.6), 0.16), "neve",
              k + 100, 18, 0.2, lambda v: 0.95)
    # Barril e caixote soltos no convés.
    torno(p, [(0.25, 0), (0.29, 0.3), (0.25, 0.6)], "madeira", 12, V(-2.4, 0.4, convés(-2.4)))
    p.caixa(V(-1.4, -0.6, convés(-1.4) + 0.27), (0.55, 0.55, 0.55), "madeira", 0.3, 0.85)
    # Adernado e afundado no gelo.
    giro = Matrix.Translation(V(0, 0, -0.85)) @ Matrix.Rotation(math.radians(-14), 4, "X") @ Matrix.Rotation(
        math.radians(5), 4, "Y")
    transformar(p, desde, giro)
    # Gelo quebrado em volta do casco.
    for k in range(16):
        a = 2 * math.pi * k / 16
        x, y = math.cos(a) * (comp / 2 + 0.4), math.sin(a) * (boca / 2 + 0.9)
        bloco(p, V(x, y, 0.0), (rng.uniform(0.6, 1.1), rng.uniform(0.4, 0.8), rng.uniform(0.15, 0.4)), "gelo_bloco",
              200 + k, 16, 0.3, None, 0.06)
    return p


def bloco_de_gelo(semente):
    """Placa de gelo solta no lago."""
    rng = random.Random(semente)
    p = Peca()
    n = rng.randint(7, 10)
    raio = rng.uniform(1.0, 1.6)
    contorno = [V(math.cos(2 * math.pi * k / n) * raio * rng.uniform(0.7, 1.0),
                  math.sin(2 * math.pi * k / n) * raio * rng.uniform(0.7, 1.0), 0) for k in range(n)]
    alto = rng.uniform(0.14, 0.24)
    topo = [q + V(0, 0, alto + rng.uniform(-0.02, 0.02)) for q in contorno]
    base = [q * 1.04 - V(0, 0, 0.05) for q in contorno]
    verts = base + topo + [V(0, 0, alto + 0.01)]
    faces = [[k, (k + 1) % n, n + (k + 1) % n, n + k] for k in range(n)]
    faces += [[n + k, n + (k + 1) % n, 2 * n] for k in range(n)]
    p.add(verts, faces, "gelo_bloco", lambda v: 0.75 + 0.25 * clamp(v.z / alto), 0.0, False)
    # Poeira de neve por cima.
    for k in range(3):
        q = V(rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), alto) * raio
        q.z = alto
        bloco(p, q, (rng.uniform(0.3, 0.55), rng.uniform(0.25, 0.45), 0.05), "neve", semente * 10 + k, 14, 0.2,
              lambda v: 1.0)
    return p


def pedra_de_travessia():
    p = Peca()
    bloco(p, V(0, 0, 0.0), (0.62, 0.55, 0.22), "pedra", 5, 22, 0.4, None, 0.04, 0.85, 0.6)
    return p


# ============================================================ círculo das runas

def pedra_runa(semente):
    """Pedra alta, talhada, com runas acesas na frente e atrás e neve no topo."""
    rng = random.Random(semente)
    p = Peca()
    larg, esp, alto = 0.95, 0.5, 2.75
    contorno = []
    n = 18
    for k in range(n + 1):
        t = k / n
        if t < 0.5:
            x = -larg / 2 * (1 - 0.06 * t)
            z = alto * 0.78 * (t / 0.5)
        else:
            a = math.pi * (t - 0.5) / 0.5
            x = -larg / 2 * math.cos(a) * 0.95
            z = alto * 0.78 + (alto * 0.22) * math.sin(a) ** 0.7
        x += 0.03 * noise.noise(V(t * 9, semente, 0))
        contorno.append(V(x, 0, z))
    # Espelha para a direita e fecha embaixo.
    direita = [V(-q.x, 0, q.z) for q in reversed(contorno[:-1])]
    contorno = contorno + direita
    verts, faces = [], []
    m = len(contorno)
    for lado, y in ((0, -esp / 2), (1, esp / 2)):
        for q in contorno:
            fundo = 0.05 * abs(noise.noise(q * 3 + V(0, lado, semente)))
            verts.append(V(q.x * (0.92 if lado else 1.0), y + (fundo if lado == 0 else -fundo), q.z))
    for k in range(m - 1):
        faces.append([k, k + 1, m + k + 1, m + k])
    faces.append(list(range(m))[::-1])
    faces.append(list(range(m, 2 * m)))
    faces.append([m - 1, 0, m, 2 * m - 1])
    p.add(verts, faces, "pedra_runa", lambda v: 0.7 + 0.3 * clamp(v.z / alto) * (0.8 + 0.2 * abs(noise.noise(v * 4))),
          0.0, False)
    # Runas: três símbolos de traços e um círculo no alto, nas duas faces.
    simbolos = [
        [((-0.15, 0), (0.15, 0)), ((0, -0.18), (0, 0.18)), ((-0.12, 0.12), (0.12, -0.12))],
        [((-0.14, -0.18), (-0.14, 0.18)), ((-0.14, 0.18), (0.14, 0.0)), ((-0.14, 0.0), (0.14, -0.18))],
        [((0, -0.2), (0, 0.2)), ((0, 0.05), (0.15, 0.2)), ((0, 0.05), (-0.15, 0.2)), ((0, -0.08), (0.15, -0.2))],
        [((-0.16, -0.16), (0.16, 0.16)), ((-0.16, 0.16), (0.16, -0.16)), ((0, -0.2), (0, 0.2))],
    ]
    for lado in (-1, 1):
        y = lado * (esp / 2 + 0.012)
        escolha = rng.sample(range(len(simbolos)), 3)
        for k, z in enumerate((0.75, 1.25, 1.75)):
            for (x0, z0), (x1, z1) in simbolos[escolha[k]]:
                a, b = V(x0, y, z + z0), V(x1, y, z + z1)
                d = (b - a)
                meio = (a + b) / 2
                giro = Matrix.Rotation(math.atan2(d.z, d.x), 3, "Y").inverted()
                p.caixa(meio, (d.length + 0.05, 0.025, 0.05), "runa", 0.0, 1.0, giro)
        anel = [V(math.cos(2 * math.pi * k / 16) * 0.16, y, 2.25 + math.sin(2 * math.pi * k / 16) * 0.16) for k in range(17)]
        p.tubo(anel, 0.022, "runa", 5, 1.0, tampas=False)
    # Neve no topo e pedras no pé.
    cap = [V(q.x * 0.9, -esp / 2 - 0.03, q.z + 0.06) for q in contorno if q.z > alto * 0.82]
    cap2 = [V(q.x, esp / 2 + 0.03, q.z) for q in cap]
    if len(cap) > 2:
        vs = cap + cap2
        n2 = len(cap)
        fs = [[k, k + 1, n2 + k + 1, n2 + k] for k in range(n2 - 1)]
        p.add(vs, fs, "neve", 1.0, 0.0, True)
    for k in range(5):
        a = rng.uniform(0, 6.28)
        bloco(p, V(math.cos(a) * 0.6, math.sin(a) * 0.45, 0.0), (0.22, 0.18, 0.14), "pedra", semente * 7 + k, 12, 0.6,
              None, 0.05)
    return p


def piso_das_runas():
    """Plataforma redonda de lajes com o círculo de runas aceso no meio."""
    rng = random.Random(5)
    p = Peca()
    alto = 0.07
    # Anel externo de lajes separadas.
    for anel, (r0, r1, n) in enumerate(((5.2, 7.0, 22), (3.0, 5.0, 14))):
        for k in range(n):
            a0 = 2 * math.pi * k / n + 0.012
            a1 = 2 * math.pi * (k + 1) / n - 0.012
            pts = []
            for t in range(4):
                a = a0 + (a1 - a0) * t / 3
                pts.append(V(math.cos(a) * (r0 + 0.03), math.sin(a) * (r0 + 0.03), 0))
            for t in range(3, -1, -1):
                a = a0 + (a1 - a0) * t / 3
                pts.append(V(math.cos(a) * (r1 - 0.03), math.sin(a) * (r1 - 0.03), 0))
            dz = rng.uniform(-0.015, 0.02)
            topo = [q + V(0, 0, alto + dz) for q in pts]
            base = [q - V(0, 0, 0.15) for q in pts]
            n2 = len(pts)
            verts = base + topo
            faces = [[n2 + i for i in range(n2)]]
            faces += [[i, (i + 1) % n2, n2 + (i + 1) % n2, n2 + i] for i in range(n2)]
            tom = rng.uniform(0.82, 1.0)
            p.add(verts, faces, "pedra_piso", lambda v, t=tom: t * (0.85 + 0.15 * abs(noise.noise(v * 1.5))), 0.0, False)
    # Miolo: disco de pedra polida.
    p.cilindro(V(0, 0, -0.1), 2.95, 2.95, alto + 0.11, "pedra_runa", 40, 0.95, True)
    # Círculos acesos e traços das runas.
    for raio in (1.15, 2.6, 6.98):
        anel = [V(math.cos(2 * math.pi * k / 72) * raio, math.sin(2 * math.pi * k / 72) * raio, alto + 0.03)
                for k in range(73)]
        p.tubo(anel, 0.035 if raio < 6 else 0.05, "runa", 5, 1.0, tampas=False, lado=V(0, 0, 1), achatar=0.4)
    for k in range(12):
        a = 2 * math.pi * k / 12
        d = V(math.cos(a), math.sin(a), 0)
        lado = V(-d.y, d.x, 0)
        c = d * 1.9 + V(0, 0, alto + 0.03)
        p.caixa(c, (0.05, 0.05, 0.02), "runa", 0.0, 1.0)
        for (u0, w0), (u1, w1) in [((-0.3, 0), (0.3, 0)), ((0, -0.18), (0.25, 0.15)), ((-0.2, 0.15), (0.05, -0.18))]:
            a1, b1 = c + d * u0 + lado * w0, c + d * u1 + lado * w1
            p.tubo([a1, b1], 0.025, "runa", 4, 1.0, lado=V(0, 0, 1), achatar=0.4)
    # Montinhos de neve entre as lajes de fora.
    for k in range(10):
        a = rng.uniform(0, 6.28)
        r = rng.uniform(5.6, 7.0)
        bloco(p, V(math.cos(a) * r, math.sin(a) * r, alto), (rng.uniform(0.4, 0.8), rng.uniform(0.3, 0.6), 0.08), "neve",
              300 + k, 14, 0.2, lambda v: 1.0)
    return p


# ============================================================ castelo de gelo

def muro_do_castelo():
    """Trecho de muralha (6 m): blocos salientes, ameias, neve em cima e pingentes."""
    rng = random.Random(31)
    p = Peca()
    comp, esp, alto = 6.0, 1.1, 3.4
    p.caixa(V(0, 0, alto / 2 - 0.1), (comp, esp, alto + 0.2), "pedra_castelo", 0.0, lambda v: 0.65 + 0.35 * clamp(v.z / alto))
    linhas = int(alto / 0.42)
    for lado in (-1, 1):
        for j in range(linhas):
            z = 0.21 + j * 0.42
            x = -comp / 2 + (0.35 if j % 2 else 0.0)
            while x < comp / 2 - 0.1:
                w = min(rng.uniform(0.6, 1.05), comp / 2 - x)
                tom = rng.uniform(0.8, 1.0)
                p.caixa(V(x + w / 2, lado * (esp / 2 + 0.02), z), (w - 0.05, 0.06, 0.37), "pedra_castelo", 0.0,
                        lambda v, t=tom, z=z: t * (0.62 + 0.38 * clamp(v.z / alto)))
                x += w
    # Ameias.
    k = 0
    x = -comp / 2 + 0.35
    while x < comp / 2 - 0.3:
        if rng.random() > 0.15:  # algumas caíram
            h = 0.75 * (rng.uniform(0.6, 1.0) if rng.random() < 0.3 else 1.0)
            p.caixa(V(x, 0, alto + h / 2), (0.62, esp, h), "pedra_castelo", 0.0, 0.95)
            p.caixa(V(x, 0, alto + h + 0.06), (0.66, esp + 0.04, 0.12), "neve", 0.0, 1.0)
            for lado in (-1, 1):
                if rng.random() < 0.5:
                    pingente(p, V(x + rng.uniform(-0.2, 0.2), lado * (esp / 2 + 0.03), alto + h - 0.02),
                             rng.uniform(0.15, 0.4), 0.03)
        x += 1.0
        k += 1
    p.caixa(V(0, 0, alto + 0.05), (comp, esp - 0.2, 0.1), "neve", 0.0, 1.0)
    # Pingentes sob a cornija.
    p.caixa(V(0, -esp / 2 - 0.05, alto - 0.05), (comp, 0.12, 0.14), "pedra_castelo", 0.0, 0.9)
    for k in range(18):
        x = -comp / 2 + comp * (k + 0.5) / 18
        if rng.random() < 0.7:
            pingente(p, V(x, -esp / 2 - 0.1, alto - 0.12), rng.uniform(0.15, 0.55), rng.uniform(0.025, 0.05))
    # Neve amontoada no pé.
    for lado in (-1, 1):
        vs, fs = [], []
        n = 16
        for i in range(n + 1):
            x = -comp / 2 + comp * i / n
            h = 0.35 + 0.25 * abs(noise.noise(V(x * 0.7, lado, 2)))
            vs += [V(x, lado * (esp / 2 + 0.75), -0.05), V(x, lado * (esp / 2 + 0.25), h * 0.65), V(x, lado * (esp / 2), h)]
        for i in range(n):
            a = i * 3
            for j in range(2):
                f = [a + j, a + 3 + j, a + 4 + j, a + j + 1]
                fs.append(f if lado < 0 else f[::-1])
        p.add(vs, fs, "neve", 0.95, 0.0, True)
    return p


def torre_do_castelo():
    rng = random.Random(33)
    p = Peca()
    raio, n, fileiras = 2.2, 22, 17
    p.cilindro(V(0, 0, -0.2), raio - 0.1, raio - 0.1, fileiras * 0.42 - 0.6, "pedra_castelo", 22, 0.7, False)
    topo = []
    for j in range(fileiras):
        z = 0.21 + j * 0.42
        falta = j > fileiras - 4
        for k in range(n):
            a = 2 * math.pi * (k + 0.5 * (j % 2)) / n
            if falta and noise.noise(V(math.cos(a) * 2, math.sin(a) * 2, j * 0.7)) > -0.05 * (fileiras - j):
                continue
            c = V(math.cos(a) * raio, math.sin(a) * raio, z)
            tom = rng.uniform(0.8, 1.0)
            p.caixa(c, (0.2, 2 * math.pi * raio / n - 0.05, 0.37), "pedra_castelo", 0.0,
                    lambda v, t=tom: t * (0.62 + 0.38 * clamp(v.z / 7.0)), Matrix.Rotation(a, 3, "Z"))
            topo.append((c, a))
    # Neve por cima das pedras mais altas de cada coluna.
    mais_alto = {}
    for c, a in topo:
        chave = round(a, 2)
        if chave not in mais_alto or c.z > mais_alto[chave][0].z:
            mais_alto[chave] = (c, a)
    for c, a in mais_alto.values():
        p.caixa(c + V(0, 0, 0.23), (0.26, 2 * math.pi * raio / n, 0.1), "neve", 0.0, 1.0, Matrix.Rotation(a, 3, "Z"))
        if rng.random() < 0.4:
            d = V(math.cos(a), math.sin(a), 0)
            pingente(p, c + d * 0.12 - V(0, 0, 0.18), rng.uniform(0.15, 0.4), 0.03)
    # Janelas em arco (escuras, uma com luz azul).
    for k, (a, z, luz) in enumerate(((-math.pi / 2, 3.6, True), (-math.pi / 2 + 1.3, 2.2, False),
                                     (-math.pi / 2 - 1.4, 5.0, False))):
        d = V(math.cos(a), math.sin(a), 0)
        lado = V(-d.y, d.x, 0)
        c = d * (raio + 0.1) + V(0, 0, z)
        mat = "cristal_gelo" if luz else "janela_escura"
        vs = []
        for t in range(9):
            ang = math.pi * t / 8
            vs.append(c + lado * math.cos(ang) * 0.32 + V(0, 0, 0.45 + math.sin(ang) * 0.32))
        vs += [c - lado * 0.32 - V(0, 0, 0.45), c + lado * 0.32 - V(0, 0, 0.45)]
        p.add(vs, [list(range(9)) + [9, 10][::-1][::-1]], mat, 1.0, 0.0, False)
        p.caixa(c - V(0, 0, 0.5) + d * 0.08, (0.2, 0.9, 0.1), "neve", 0.0, 1.0, Matrix.Rotation(a, 3, "Z"))
    # Neve amontoada no pé.
    perfil = [(raio + 0.9, -0.05), (raio + 0.35, 0.3), (raio + 0.05, 0.5), (raio - 0.1, 0.45)]
    torno(p, perfil, "neve", 28, V(0, 0, 0), lambda v: 0.92 + 0.08 * abs(noise.noise(v * 2)), True, False)
    return p


def portao_do_castelo():
    rng = random.Random(35)
    p = Peca()
    vao, alto = 3.6, 3.2
    for s in (-1, 1):
        x = s * (vao / 2 + 0.75)
        for j in range(13):
            z = 0.2 + j * 0.42
            tom = rng.uniform(0.8, 1.0)
            p.caixa(V(x, 0, z), (1.5 - 0.04 * (j % 2), 1.5, 0.38), "pedra_castelo", 0.0,
                    lambda v, t=tom: t * (0.62 + 0.38 * clamp(v.z / 6.0)))
        p.caixa(V(x, 0, 5.62), (1.75, 1.75, 0.3), "pedra_castelo", 0.0, 0.95)
        p.caixa(V(x, 0, 5.83), (1.7, 1.7, 0.14), "neve", 0.0, 1.0)
        bloco(p, V(x, 0, 5.9), (0.6, 0.6, 0.25), "neve", 9 + s, 14, 0.2, lambda v: 1.0)
    # Arco de aduelas.
    n = 13
    for k in range(n):
        a0 = math.pi * k / n
        a1 = math.pi * (k + 1) / n
        am = (a0 + a1) / 2
        r0, r1 = vao / 2, vao / 2 + 0.6
        c = V(math.cos(am) * (r0 + r1) / 2, 0, alto + math.sin(am) * (r0 + r1) / 2)
        giro = Matrix.Rotation(-(am - math.pi / 2), 3, "Y")
        p.caixa(c, ((r0 + r1) / 2 * (a1 - a0) - 0.04, 1.3, 0.6), "pedra_castelo", 0.0, 0.9, giro)
    # Parede acima do arco até as torres.
    p.caixa(V(0, 0.1, alto + 1.75), (vao + 1.2, 1.1, 1.3), "pedra_castelo", 0.0, 0.8)
    p.caixa(V(0, 0.1, alto + 2.45), (vao + 1.3, 1.2, 0.14), "neve", 0.0, 1.0)
    for k in range(9):
        if rng.random() < 0.75:
            pingente(p, V(-vao / 2 + vao * (k + 0.5) / 9, -0.6, alto + 1.05), rng.uniform(0.2, 0.6), 0.04)
    # Grade de ferro no vão (meio levantada) e escuro atrás.
    for k in range(9):
        x = -vao / 2 + 0.2 + (vao - 0.4) * k / 8
        p.tubo([V(x, 0.15, 1.4), V(x, 0.15, alto + 0.2)], 0.035, "metal_escuro", 5)
    for z in (1.6, 2.4, 3.2):
        p.tubo([V(-vao / 2, 0.15, z), V(vao / 2, 0.15, z)], 0.03, "metal_escuro", 5)
    p.caixa(V(0, 0.5, alto / 2 + 0.6), (vao, 0.05, alto + 1.2), "janela_escura", 0.0, 1.0)
    # Brasão de cristal no alto.
    p.bipiramide(V(0, -0.62, alto + 1.8), 0.25, 0.4, 0.4, "cristal_gelo", 4, 1.0, 0.3, math.pi / 4)
    return p


def escada_de_pedra():
    p = Peca()
    for k in range(6):
        p.caixa(V(0, k * 0.45, 0.1 + k * 0.2), (3.0, 0.5, 0.2 + 0.4), "pedra_castelo", 0.0, 0.85 + 0.03 * k)
        p.caixa(V(0, k * 0.45 - 0.08, 0.42 + k * 0.2), (2.6, 0.3, 0.05), "neve", 0.0, 1.0)
    for s in (-1, 1):
        p.caixa(V(s * 1.65, 1.1, 0.75), (0.35, 2.9, 1.5), "pedra_castelo", 0.0, 0.8)
        p.caixa(V(s * 1.65, 1.1, 1.55), (0.4, 2.9, 0.1), "neve", 0.0, 1.0)
    return p


def braseiro():
    rng = random.Random(4)
    p = Peca()
    torno(p, [(0.35, 0), (0.3, 0.15), (0.16, 0.25), (0.14, 0.85), (0.2, 0.95), (0.5, 1.15), (0.55, 1.3), (0.45, 1.3)],
          "pedra_castelo", 14, V(0, 0, 0), lambda v: 0.7 + 0.3 * clamp(v.z / 1.3))
    for k in range(6):
        a = 2 * math.pi * k / 6
        base = V(math.cos(a) * 0.15, math.sin(a) * 0.15, 1.2)
        alto = rng.uniform(0.5, 0.85)
        torto = V(rng.uniform(-0.08, 0.08), rng.uniform(-0.08, 0.08), 0)
        p.tubo([base, base + torto * 0.5 + V(0, 0, alto * 0.45), base + torto + V(0, 0, alto)], [0.13, 0.08, 0.0],
               "fogo_azul", 7, 1.0, True, True, rng.random())
    return p


# ============================================================ caverna de cristal e penhascos

def cristais_de_gelo(semente, escala):
    rng = random.Random(semente)
    p = Peca()
    for k in range(rng.randint(7, 11)):
        inc = rng.uniform(0, 0.55) if k else 0.0
        az = rng.uniform(0, 2 * math.pi)
        d = V(math.sin(inc) * math.cos(az), math.sin(inc) * math.sin(az), math.cos(inc))
        alto = escala * rng.uniform(0.6, 1.3) * (1.4 if k == 0 else 1.0)
        r = escala * rng.uniform(0.11, 0.18) * (1.3 if k == 0 else 1.0)
        base = V(math.cos(az), math.sin(az), 0) * escala * rng.uniform(0.0, 0.35)
        ref = d.orthogonal().normalized()
        outro = d.cross(ref)
        anel_b = [base + (ref * math.cos(2 * math.pi * s / 6) + outro * math.sin(2 * math.pi * s / 6)) * r - V(0, 0, 0.15)
                  for s in range(6)]
        anel_t = [q + d * alto for q in anel_b]
        ponta = base + d * (alto + r * 1.8)
        verts = anel_b + anel_t + [ponta]
        faces = [[s, (s + 1) % 6, 6 + (s + 1) % 6, 6 + s] for s in range(6)] + [[6 + s, 6 + (s + 1) % 6, 12] for s in range(6)]
        mat = "cristal_gelo" if k % 3 else "cristal_gelo_claro"
        p.add(verts, faces, mat, lambda v, b=base, a=alto: 0.55 + 0.45 * clamp((v - b).length / (a + 0.01)), rng.random(),
              False)
    bloco(p, V(0, 0, 0), (escala * 0.55, escala * 0.5, escala * 0.18), "neve", semente, 16, 0.2, lambda v: 0.95)
    return p


def penhasco(semente, raios, mat="gelo_penhasco", neve=0.22):
    rng = random.Random(semente)
    p = Peca()
    cor_fn = lambda v: (0.62 + 0.38 * clamp(v.z / (raios[2] * 1.6))) * (0.85 + 0.15 * (0.5 + 0.5 * math.sin(v.x * 3.1 + v.y * 2.3)))
    borda = bloco(p, V(0, 0, raios[2] * 0.62), raios, mat, semente, 34, 0.62, cor_fn, neve, 0.68, 0.75)
    pingentes(p, [q for q in borda if q.z > raios[2] * 0.6], rng, 0.4, (0.25, 0.8), (0.04, 0.08))
    # Lascas soltas no pé.
    for k in range(3):
        a = rng.uniform(0, 6.28)
        bloco(p, V(math.cos(a) * raios[0] * 0.9, math.sin(a) * raios[1] * 0.9, 0.1),
              (rng.uniform(0.3, 0.6), rng.uniform(0.3, 0.5), rng.uniform(0.25, 0.5)), mat, semente * 3 + k, 14, 0.5, cor_fn,
              0.06)
    return p


def boca_da_caverna():
    """Entrada em arco (10 m de largura) de rocha e gelo, com o fundo escuro e pingentes na borda."""
    rng = random.Random(51)
    p = Peca()
    nu, nv = 18, 7
    fundo = 7.0
    dentro, fora = [], []
    for j in range(nv + 1):
        y = fundo * j / nv
        for i in range(nu + 1):
            a = math.pi * i / nu
            ri = 4.4 * (1 - 0.18 * j / nv) * (1 + 0.07 * noise.noise(V(a * 3, y * 0.6, 1)))
            ro = ri + 1.6 + 0.7 * abs(noise.noise(V(a * 2, y * 0.5, 5)))
            dentro.append(V(math.cos(a) * ri * 1.15, y, math.sin(a) * ri - 0.3))
            fora.append(V(math.cos(a) * ro * 1.15, y, math.sin(a) * ro - 0.3))
    m = nu + 1
    fs_d, fs_f = [], []
    for j in range(nv):
        for i in range(nu):
            a = j * m + i
            fs_d.append([a, a + m, a + m + 1, a + 1])
            fs_f.append([a, a + 1, a + m + 1, a + m])
    p.add(dentro, fs_d, "pedra_caverna", lambda v: 0.45 + 0.55 * clamp(1 - v.y / fundo) * (0.8 + 0.2 * abs(noise.noise(v))),
          0.0, False)
    cor_fora = lambda v: (0.65 + 0.35 * clamp(v.z / 6)) * (0.85 + 0.15 * (0.5 + 0.5 * math.sin(v.x * 2.1)))
    p.add(fora, fs_f, "gelo_penhasco", cor_fora, 0.0, False)
    # Borda da frente (entre dentro e fora) e fundo.
    vs = dentro[:m] + fora[:m]
    p.add(vs, [[i, i + 1, m + i + 1, m + i] for i in range(nu)], "gelo_penhasco", cor_fora, 0.0, False)
    ultimo = nv * m
    vs = dentro[ultimo:ultimo + m] + [V(0, fundo, -0.3)]
    p.add(vs, [[i + 1, i, m] for i in range(nu)], "pedra_caverna", 0.35, 0.0, False)
    vs = fora[ultimo:ultimo + m] + dentro[ultimo:ultimo + m]
    p.add(vs, [[i + 1, i, m + i, m + i + 1] for i in range(nu)], "gelo_penhasco", cor_fora, 0.0, False)
    # Neve no alto do arco.
    topo = [i for i in range(len(fora)) if fora[i].z > 3.0]
    faces = [f for f in fs_f if all(i in set(topo) for i in f)]
    borda = neve_sobre(p, fora, faces, 0.3, 0.35, 5)
    # Pingentes pendurados na boca.
    for i in range(1, nu):
        if rng.random() < 0.75:
            q = dentro[i]
            pingente(p, q + V(0, 0.1, -0.05), rng.uniform(0.3, 1.0), rng.uniform(0.05, 0.1))
    pingentes(p, borda, rng, 0.25, (0.3, 0.9), (0.05, 0.09))
    # Cristais brotando das paredes de dentro.
    for k in range(9):
        i = rng.randrange(2, nu - 1)
        j = rng.randrange(2, nv)
        q = dentro[j * m + i]
        d = (V(0, q.y, -0.3) - q)
        d.y = 0
        d = (d.normalized() + V(0, 0, 0.4)).normalized()
        alto = rng.uniform(0.6, 1.4)
        ref = d.orthogonal().normalized()
        outro = d.cross(ref)
        r = alto * 0.16
        anel = [q + (ref * math.cos(2 * math.pi * s / 6) + outro * math.sin(2 * math.pi * s / 6)) * r for s in range(6)]
        verts = anel + [q + d * alto]
        p.add(verts, [[s, (s + 1) % 6, 6] for s in range(6)] + [list(range(6))[::-1]], "cristal_gelo", 0.9, rng.random(), False)
    return p


def cascata_congelada():
    """Cachoeira congelada: colunas de gelo grudadas, com bolhas, sobre um monte de gelo."""
    rng = random.Random(71)
    p = Peca()
    largura, alto = 4.6, 5.6
    for k in range(13):
        x = -largura / 2 + largura * (k + 0.5) / 13 + rng.uniform(-0.1, 0.1)
        r = rng.uniform(0.25, 0.42)
        pts, raios = [], []
        for j in range(9):
            t = j / 8
            z = alto * (1 - t)
            y = -0.35 * math.sin(t * math.pi) * 0.8 - 0.25 * t
            pts.append(V(x + 0.1 * noise.noise(V(x, t * 4, 0)), y, z))
            raios.append(r * (0.8 + 0.4 * abs(noise.noise(V(x * 3, t * 6, 1)))))
        p.tubo(pts, raios, "gelo_cascata", 8, lambda v: 0.7 + 0.3 * abs(noise.noise(V(v.x * 2, 0, v.z * 0.7))), True, True,
               rng.random())
    bloco(p, V(0, -0.6, 0.0), (largura * 0.65, 1.3, 0.7), "gelo_penhasco", 3, 26, 0.3, None, 0.12)
    bloco(p, V(0, 0.4, alto + 0.05), (largura * 0.6, 0.9, 0.35), "neve", 4, 20, 0.4, lambda v: 1.0)
    for k in range(12):
        x = -largura / 2 + largura * rng.random()
        pingente(p, V(x, -0.15, alto - 0.05), rng.uniform(0.3, 1.0), rng.uniform(0.04, 0.08), "gelo_cascata")
    return p


# ============================================================ fontes termais

def fonte_termal():
    rng = random.Random(81)
    p = Peca()
    raio = 2.5
    p.cilindro(V(0, 0, -0.3), raio * 0.98, raio * 0.98, 0.42, "agua_termal", 40, lambda v: 1.0, True)
    p.cilindro(V(0, 0, -0.2), raio * 1.02, raio * 1.02, 0.25, "crosta", 40, 0.9, True)
    for k in range(15):
        a = 2 * math.pi * k / 15 + rng.uniform(-0.08, 0.08)
        q = V(math.cos(a) * (raio + 0.25), math.sin(a) * (raio + 0.25), 0.05)
        bloco(p, q, (rng.uniform(0.45, 0.7), rng.uniform(0.35, 0.5), rng.uniform(0.28, 0.45)), "pedra", 400 + k, 16, 0.5,
              None, 0.09 if rng.random() < 0.6 else 0.0)
    return p


def geiser():
    p = Peca()
    perfil = [(2.2, -0.1), (2.0, 0.2), (1.6, 0.45), (1.2, 0.7), (0.8, 0.95), (0.55, 1.05), (0.45, 1.0), (0.4, 0.85)]
    torno(p, perfil, "crosta", 24, V(0, 0, 0),
          lambda v: (0.8 + 0.2 * (0.5 + 0.5 * math.sin(v.z * 22))) * (0.85 + 0.15 * abs(noise.noise(v * 2))), True, False)
    p.cilindro(V(0, 0, 0.78), 0.42, 0.42, 0.08, "agua_termal", 16, 1.0)
    return p


# ============================================================ caminhos e enfeites

def tocha():
    rng = random.Random(91)
    p = Peca()
    p.tubo([V(0, 0, -0.2), V(0, 0, 1.75)], [0.06, 0.05], "madeira_escura", 6)
    p.tubo([V(0, 0, 1.5), V(0, 0, 1.72)], 0.075, "corda", 7, 0.9)
    torno(p, [(0.08, 1.72), (0.16, 1.8), (0.19, 1.92), (0.17, 1.95)], "metal_escuro", 8, V(0, 0, 0), 1.0, False, False)
    for k in range(5):
        a = 2 * math.pi * k / 5
        base = V(math.cos(a) * 0.06, math.sin(a) * 0.06, 1.9)
        alto = rng.uniform(0.38, 0.6)
        p.tubo([base, base + V(0, 0, alto * 0.5), base + V(rng.uniform(-0.04, 0.04), rng.uniform(-0.04, 0.04), alto)],
               [0.08, 0.05, 0.0], "fogo", 6, 1.0, True, True, rng.random())
    return p


def boneco_de_neve():
    rng = random.Random(13)
    p = Peca()
    bloco(p, V(0, 0, 0.0), (0.75, 0.7, 0.12), "neve", 2, 18, 0.2, lambda v: 0.95)
    for c, r in ((V(0, 0, 0.42), 0.46), (V(0, 0, 1.05), 0.34), (V(0, 0, 1.54), 0.25)):
        p.esfera(c, (r, r, r * 0.94), "neve", 16, 12, lambda v, c=c, r=r: 0.78 + 0.22 * clamp((v.z - c.z) / r * 0.5 + 0.5))
    rosto = V(0, -0.23, 1.58)
    for s in (-1, 1):
        p.esfera(rosto + V(s * 0.08, 0, 0.05), 0.028, "carvao", 6, 4)
    for k in range(5):
        a = math.pi * (0.25 + 0.5 * k / 4)
        p.esfera(V(math.cos(a) * 0.1, -0.235, 1.5 - math.sin(a) * 0.04 + 0.0), 0.018, "carvao", 5, 3)
    p.tubo([rosto + V(0, 0.02, -0.01), rosto + V(0.02, -0.25, -0.04)], [0.035, 0.002], "cenoura", 7)
    for z in (1.18, 1.0, 0.82):
        p.esfera(V(0, -0.33 + 0.02 * (z - 1.0) * 3, z), 0.032, "carvao", 6, 4)
    # Cachecol vermelho com as pontas soltas.
    anel = [V(math.cos(2 * math.pi * k / 16) * 0.27, math.sin(2 * math.pi * k / 16) * 0.27, 1.31) for k in range(17)]
    p.tubo(anel, 0.06, "tecido_vermelho", 7, 0.9, tampas=False, achatar=0.7)
    for dx in (0.05, 0.16):
        p.tubo([V(dx, -0.25, 1.3), V(dx + 0.05, -0.33, 1.1), V(dx + 0.08, -0.32, 0.88)], [0.05, 0.05, 0.045],
               "tecido_vermelho", 6, 0.85, achatar=0.35)
    # Braços de graveto.
    for s in (-1, 1):
        base = V(s * 0.3, 0, 1.08)
        meio = base + V(s * 0.35, -0.05, 0.22)
        p.tubo([base, meio, meio + V(s * 0.25, 0, 0.18)], [0.025, 0.02, 0.008], "madeira_escura", 5)
        p.tubo([meio, meio + V(s * 0.1, -0.03, 0.2)], [0.015, 0.005], "madeira_escura", 4)
    # Gorro de Papai Noel caído para o lado.
    base = V(0, 0, 1.72)
    caminho = [base, base + V(0.02, 0, 0.18), base + V(0.12, 0, 0.32), base + V(0.3, 0.02, 0.3), base + V(0.38, 0.0, 0.16)]
    p.tubo(caminho, [0.2, 0.15, 0.09, 0.05, 0.02], "tecido_vermelho", 10, 0.9)
    anel = [base + V(math.cos(2 * math.pi * k / 16) * 0.21, math.sin(2 * math.pi * k / 16) * 0.21, 0) for k in range(17)]
    p.tubo(anel, 0.05, "pelo_branco", 7, 1.0, tampas=False)
    p.esfera(caminho[-1] - V(0, 0, 0.03), 0.07, "pelo_branco", 8, 6)
    return p


def bengala_doce():
    """Bengala de doce listrada (listras em diagonal), com laço verde, fincada na neve."""
    p = Peca()
    caminho = [V(0, 0, -0.1), V(0, 0, 1.3)]
    for k in range(1, 13):
        a = math.pi * k / 12
        caminho.append(V(0.22 - 0.22 * math.cos(a), 0, 1.3 + 0.22 * math.sin(a)))
    caminho.append(V(0.44, 0, 1.18))
    # Reamostra para listras finas.
    finos = []
    for a, b in zip(caminho, caminho[1:]):
        n = max(1, int((b - a).length / 0.05))
        for k in range(n):
            finos.append(a.lerp(b, k / n))
    finos.append(caminho[-1])
    seg, raio = 10, 0.065
    verts, faces_v, faces_b = [], [], []
    ref = None
    comprimento = 0.0
    for i, c in enumerate(finos):
        d = (finos[min(i + 1, len(finos) - 1)] - finos[max(i - 1, 0)]).normalized()
        ref = (ref or V(0, 1, 0))
        ref = (ref - d * ref.dot(d)).normalized()
        outro = d.cross(ref)
        if i:
            comprimento += (c - finos[i - 1]).length
        for s in range(seg):
            a = 2 * math.pi * s / seg
            verts.append(c + (ref * math.cos(a) + outro * math.sin(a)) * raio)
        if i:
            for s in range(seg):
                f = [(i - 1) * seg + s, (i - 1) * seg + (s + 1) % seg, i * seg + (s + 1) % seg, i * seg + s]
                listra = int(comprimento / 0.09 + s / seg * 2) % 2
                (faces_v if listra else faces_b).append(f)
    faces_b.append(list(range(seg))[::-1])
    faces_v.append([(len(finos) - 1) * seg + s for s in range(seg)])
    base = len(p.verts)
    p.add(verts, faces_v, "doce_vermelho", 1.0)
    p.mats.append("doce_branco") if "doce_branco" not in p.mats else None
    for f in faces_b:
        p.faces.append([base + i for i in f])
        p.face_mat.append(p.mats.index("doce_branco"))
        p.face_suave.append(True)
    # Laço verde.
    laco = V(0.0, -0.07, 1.12)
    for s in (-1, 1):
        p.esfera(laco + V(s * 0.09, 0, 0.02), (0.09, 0.03, 0.05), "fita_verde", 8, 6)
        p.tubo([laco, laco + V(s * 0.05, -0.01, -0.18)], [0.025, 0.02], "fita_verde", 5, 0.9, achatar=0.3)
    p.esfera(laco, 0.035, "fita_verde", 6, 4)
    bloco(p, V(0, 0, 0), (0.3, 0.28, 0.1), "neve", 8, 12, 0.2, lambda v: 1.0)
    return p


def treno():
    """Trenó vermelho de patins dourados, carregado com um saco de presentes."""
    rng = random.Random(17)
    p = Peca()
    for s in (-1, 1):
        y = s * 0.55
        patim = [V(-1.3, y, 0.06), V(0.6, y, 0.06), V(1.05, y, 0.12), V(1.25, y, 0.35), V(1.2, y, 0.6), V(1.02, y, 0.62),
                 V(0.98, y, 0.48)]
        p.tubo(patim, 0.045, "ouro", 7)
        for x in (-0.9, -0.1, 0.6):
            p.tubo([V(x, y, 0.08), V(x, y * 0.95, 0.42)], 0.035, "ouro", 6)
    # Caixa do trenó: fundo, laterais em curva e encosto alto.
    p.caixa(V(-0.25, 0, 0.47), (1.9, 1.15, 0.1), "madeira_vermelha", 0.0, 0.9)
    for s in (-1, 1):
        vs = []
        perfil = [(-1.2, 0.45), (-1.2, 1.35), (-1.0, 1.42), (-0.6, 1.0), (0.2, 0.95), (0.6, 1.0), (0.75, 0.85), (0.7, 0.45)]
        for x, z in perfil:
            vs.append(V(x, s * 0.58, z))
        for x, z in perfil:
            vs.append(V(x, s * 0.5, z))
        n = len(perfil)
        fs = [list(range(n)) if s > 0 else list(range(n))[::-1], [n + i for i in range(n)][::-1] if s > 0 else [n + i for i in range(n)]]
        fs += [[i, (i + 1) % n, n + (i + 1) % n, n + i] for i in range(n)]
        p.add(vs, fs, "madeira_vermelha", lambda v: 0.75 + 0.25 * clamp((v.z - 0.45) / 1.0), 0.0, False)
        borda = [V(x, s * 0.6, z + 0.02) for x, z in perfil[1:7]]
        p.tubo(borda, 0.03, "ouro", 6)
    p.caixa(V(-1.17, 0, 0.9), (0.08, 1.05, 0.9), "madeira_vermelha", 0.0, 0.85)
    p.caixa(V(0.7, 0, 0.66), (0.08, 1.05, 0.42), "madeira_vermelha", 0.0, 0.85)
    p.caixa(V(-0.55, 0, 0.72), (0.5, 1.0, 0.12), "tecido_verde", 0.0, 0.9)  # assento
    # Saco de presentes.
    saco = V(-0.85, 0, 1.15)
    p.esfera(saco, (0.45, 0.42, 0.55), "saco", 14, 10, lambda v: 0.7 + 0.3 * clamp((v.z - saco.z) / 0.55 * 0.5 + 0.5))
    p.tubo([saco + V(0, 0, 0.5), saco + V(0, 0, 0.62)], [0.12, 0.14], "saco", 8, 0.9)
    presente(p, saco + V(0.05, 0.05, 0.55), (0.26, 0.24, 0.22), 0.4, "papel_verde", "fita_dourada", rng)
    presente(p, saco + V(-0.12, -0.15, 0.5), (0.2, 0.2, 0.25), -0.3, "papel_azul", "fita_vermelha", rng)
    presente(p, V(0.2, 0.15, 0.52), (0.42, 0.36, 0.3), 0.2, "papel_vermelho", "fita_dourada", rng)
    presente(p, V(0.25, -0.3, 0.52), (0.3, 0.28, 0.22), -0.4, "papel_dourado", "fita_vermelha", rng)
    # Neve nos patins e no encosto.
    p.caixa(V(-1.17, 0, 1.37), (0.12, 1.0, 0.06), "neve", 0.0, 1.0)
    return p


def rocha_nevada(semente, raios):
    p = Peca()
    bloco(p, V(0, 0, raios[2] * 0.3), raios, "pedra", semente, 26, 0.5, None, 0.12, 0.72)
    return p


def arbusto_seco(semente):
    """Moita de galhos secos com flocos de neve presos."""
    rng = random.Random(semente)
    p = Peca(vento=lambda v: clamp(v.z / 1.2) * 0.3)

    def ramo(a, d, comp, r, nivel):
        b = a + d * comp
        p.tubo([a, b], [r, r * 0.6], "galho_seco", 4, 0.9, False)
        if nivel < 2:
            for _ in range(2):
                nd = (d + V(rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), rng.uniform(0.1, 0.5))).normalized()
                ramo(b, nd, comp * 0.6, r * 0.6, nivel + 1)
        elif rng.random() < 0.5:
            p.esfera(b, (0.05, 0.05, 0.03), "neve", 5, 3)

    for k in range(7):
        az = 2 * math.pi * k / 7 + rng.uniform(-0.3, 0.3)
        d = V(math.cos(az) * 0.5, math.sin(az) * 0.5, 1.0).normalized()
        ramo(V(0, 0, -0.05), d, rng.uniform(0.4, 0.6), 0.03, 0)
    return p


def ponte_de_madeira():
    """Ponte de tábuas (8 m ao longo de X) com toras por baixo, postes e corrimão de corda."""
    rng = random.Random(23)
    p = Peca()
    comp, larg = 8.4, 2.6
    for s in (-1, 1):
        tora(p, V(-comp / 2 - 0.3, s * 0.95, -0.22), V(comp / 2 + 0.3, s * 0.95, -0.22), 0.16, semente=s + 3)
    x = -comp / 2
    while x < comp / 2:
        w = rng.uniform(0.2, 0.26)
        p.caixa(V(x + w / 2, rng.uniform(-0.04, 0.04), rng.uniform(-0.01, 0.015)), (w - 0.03, larg + rng.uniform(-0.1, 0.1), 0.08),
                "madeira_clara", rng.uniform(-0.03, 0.03), lambda v: 0.7 + 0.3 * abs(noise.noise(v * 3)))
        if rng.random() < 0.45:
            p.caixa(V(x + w / 2, rng.uniform(-0.5, 0.5), 0.05), (w - 0.05, rng.uniform(0.6, 1.6), 0.04), "neve", 0.0, 1.0)
        x += w
    topo = {}
    for s in (-1, 1):
        for k in range(5):
            xp = -comp / 2 + 0.2 + (comp - 0.4) * k / 4
            base = V(xp, s * (larg / 2 + 0.05), -2.6)
            alto = V(xp, s * (larg / 2 + 0.05), 1.05)
            p.tubo([base, alto], 0.08, "tora", 7)
            p.esfera(alto + V(0, 0, 0.02), (0.08, 0.08, 0.05), "neve", 6, 4)
            topo[(s, k)] = alto - V(0, 0, 0.12)
        for k in range(4):
            a, b = topo[(s, k)], topo[(s, k + 1)]
            p.tubo(corda_caida(a, b, 0.18, 10), 0.03, "corda", 5, 0.9, tampas=False)
            p.tubo(corda_caida(a - V(0, 0, 0.5), b - V(0, 0, 0.5), 0.12, 10), 0.025, "corda", 5, 0.9, tampas=False)
    for k in range(4):
        x0 = -comp / 2 + 0.2 + (comp - 0.4) * k / 4
        x1 = -comp / 2 + 0.2 + (comp - 0.4) * (k + 1) / 4
        for s in (-1, 1):
            y = s * (larg / 2 + 0.05)
            p.tubo([V(x0, y, -2.3), V(x1, y, -0.35)], 0.05, "madeira", 5, 0.85)
            p.tubo([V(x1, y, -2.3), V(x0, y, -0.35)], 0.05, "madeira", 5, 0.85)
    return p


def monte_de_neve_solto(semente):
    p = Peca()
    rng = random.Random(semente)
    monte_de_neve(p, rng.uniform(1.0, 1.5), "neve", rng.uniform(0.22, 0.35), semente)
    return p


def pilha_de_presentes(semente):
    rng = random.Random(semente)
    p = Peca()
    monte_de_neve(p, 1.0, "neve", 0.1, semente)
    cores = [("papel_vermelho", "fita_dourada"), ("papel_verde", "fita_vermelha"), ("papel_azul", "fita_prata"),
             ("papel_dourado", "fita_vermelha"), ("papel_branco", "fita_verde")]
    presentes_em_volta(p, rng, cores, 0.0, 0.75, 7, 0.08, 0.0)
    return p


def ponte_de_pedra():
    """Ponte de pedra em arco (10 m ao longo de X), com mureta e neve."""
    p = Peca()
    comp, larg = 10.0, 3.2
    n = 40
    vs, fs = [], []
    for i in range(n + 1):
        x = -comp / 2 + comp * i / n
        z_t = 0.55 * (1 - (x / (comp / 2)) ** 2)
        z_b = -2.6 if abs(x) >= 3.0 else -2.6 + 2.4 * math.sqrt(max(0.0, 1 - (x / 3.0) ** 2))
        for y in (-larg / 2, larg / 2):
            vs += [V(x, y, z_t), V(x, y, z_b)]
    for i in range(n):
        a = i * 4
        b = a + 4
        fs.append([a, b, b + 2, a + 2])          # tabuleiro (topo)
        fs.append([a + 3, b + 3, b + 1, a + 1])  # intradorso
        fs.append([a + 1, b + 1, b, a])          # face da frente
        fs.append([a + 2, b + 2, b + 3, a + 3])  # face de trás
    fs.append([0, 2, 3, 1][::-1])
    fs.append([n * 4, n * 4 + 1, n * 4 + 3, n * 4 + 2][::-1])
    p.add(vs, fs, "pedra_castelo", lambda v: (0.7 + 0.3 * clamp((v.z + 2.6) / 3.2)) * (0.85 + 0.15 * (0.5 + 0.5 * math.cos(v.x * 7.5) * math.cos(v.z * 8.5))),
          0.0, False)
    # Aduelas do arco nas duas faces.
    for s in (-1, 1):
        for k in range(15):
            a0 = math.pi * k / 15
            am = math.pi * (k + 0.5) / 15
            c = V(-math.cos(am) * 3.25, s * (larg / 2 + 0.04), -2.6 + math.sin(am) * 2.4 * 1.08)
            p.caixa(c, (0.55, 0.1, 0.32), "pedra_castelo", 0.0, 0.85, Matrix.Rotation(-(am - math.pi / 2), 3, "Y"))
        # Mureta.
        for i in range(n):
            x0 = -comp / 2 + comp * i / n
            x1 = x0 + comp / n
            z0 = 0.55 * (1 - (x0 / (comp / 2)) ** 2)
            z1 = 0.55 * (1 - (x1 / (comp / 2)) ** 2)
            meio = V((x0 + x1) / 2, s * (larg / 2 - 0.18), (z0 + z1) / 2 + 0.35)
            inc = Matrix.Rotation(-math.atan2(z1 - z0, x1 - x0), 3, "Y")
            p.caixa(meio, (comp / n + 0.01, 0.36, 0.7), "pedra_castelo", 0.0, 0.92, inc)
            p.caixa(meio + V(0, 0, 0.4), (comp / n + 0.01, 0.4, 0.1), "neve", 0.0, 1.0, inc)
    return p


# ============================================================ catálogo

def cor(nome, base, sombra="#5a6a9a", emissao="#000000", brilho=0.0, vento=0.0, dupla=False, pulso=0.0, borda="#000000"):
    return {"name": nome, "color": base, "shade": sombra, "emission": emissao, "gloss": brilho, "wind": vento,
            "twoSided": dupla, "pulse": pulso, "rim": borda}


CORES = [
    cor("agulha_nevada", "#2f6a50", "#3c5a88", dupla=True, vento=0.12),
    cor("tora", "#7a5234", "#5a4a70"), cor("corte_tora", "#d4aa72", "#8a7080"),
    cor("madeira", "#8a5c38", "#5a4a70"), cor("madeira_escura", "#5a3a26", "#4a3a5a"),
    cor("madeira_clara", "#b08050", "#6a5a78"), cor("madeira_vermelha", "#b0222c", "#5a2a4a", brilho=0.3),
    cor("telhado", "#6a4632", "#4a3a5a"),
    cor("pedra", "#8a8e9a", "#4e5578"), cor("pedra_piso", "#9aa0ae", "#5a6288"),
    cor("pedra_runa", "#6f7686", "#3e4668", brilho=0.15), cor("pedra_castelo", "#9ba7ba", "#6c79a4"),
    cor("pedra_caverna", "#3a4a62", "#1c2440", "#061020"),
    cor("gelo_penhasco", "#a6dcf2", "#5a86c0", "#08202e", brilho=0.6, borda="#d8f4ff"),
    cor("gelo_bloco", "#b8e6f8", "#6a98c8", "#06202a", brilho=0.8, borda="#ffffff"),
    cor("gelo_cascata", "#c4eeff", "#6aa4d8", "#103a58", brilho=0.9, borda="#ffffff", pulso=0.1),
    cor("cristal_gelo", "#7fd8ff", "#3a7ac0", "#1a84d0", brilho=1.0, pulso=0.35, borda="#d0f4ff"),
    cor("cristal_gelo_claro", "#c8f2ff", "#6aa8e0", "#3aa8e8", brilho=1.0, pulso=0.35, borda="#ffffff"),
    cor("runa", "#9ae8ff", "#9ae8ff", "#2ab4ff", pulso=0.3),
    cor("janela_luz", "#ffe2a0", "#ffe2a0", "#ff9a30", pulso=0.08),
    cor("janela_escura", "#141a2a", "#0a0e1a", dupla=True),
    cor("fogo", "#ffc040", "#ffc040", "#ff7010", pulso=0.5),
    cor("fogo_azul", "#a8ecff", "#a8ecff", "#2aa8ff", pulso=0.5),
    cor("brasa", "#ff6020", "#ff6020", "#c02800", pulso=0.6),
    cor("carvao", "#2a2428", "#1a1820"),
    cor("metal_escuro", "#3e434e", "#22263a", brilho=0.6),
    cor("corda", "#b89a68", "#6a5a70"), cor("fio", "#1e3a22", "#10201a"),
    cor("vela", "#d8d0bc", "#8a88a0", dupla=True),
    cor("tecido_vermelho", "#c01e2c", "#5a1a3a", dupla=True), cor("tecido_verde", "#2a7a44", "#1a3a4a"),
    cor("pelo_branco", "#f6f6f8", "#a8b0cc"),
    cor("cenoura", "#f08a2a", "#9a4a3a"),
    cor("doce_vermelho", "#d81e2e", "#7a1a3a", brilho=1.0), cor("doce_branco", "#fbfbfb", "#b0b8d0", brilho=1.0),
    cor("fita_verde", "#2a9a4a", "#1a4a3a", brilho=0.6),
    cor("folha_azevinho", "#1f6a34", "#143a3a", brilho=0.5), cor("fruta_vermelha", "#d01826", "#6a1030", brilho=0.8),
    cor("luz_vermelha", "#ffb0b0", "#ffb0b0", "#ff2a2a", pulso=0.7), cor("luz_verde", "#b0ffc0", "#b0ffc0", "#20e050", pulso=0.7),
    cor("luz_amarela", "#fff0a0", "#fff0a0", "#ffc020", pulso=0.7), cor("luz_azul", "#b0d8ff", "#b0d8ff", "#3080ff", pulso=0.7),
    cor("saco", "#8a1a24", "#4a1030", brilho=0.3),
    cor("agua_termal", "#4fd0c8", "#2a7a90", "#0e5a60", brilho=1.0, pulso=0.08),
    cor("crosta", "#e8e2d4", "#9a90a8"),
    cor("galho_seco", "#5a4434", "#3a3048", vento=0.2),
]

PECAS = {
    "PinheiroNevado": lambda: pinheiro_nevado(1, 6.5, 6),
    "PinheiroNevadoAlto": lambda: pinheiro_nevado(2, 9.0, 7, 0.36),
    "PinheiroNevadoBaixo": lambda: pinheiro_nevado(3, 4.0, 5, 0.46),
    "Cabana": cabana, "TorreDeVigia": torre_de_vigia, "Palicada": palicada, "CercaRustica": cerca_rustica,
    "Fogueira": fogueira, "Caixotes": caixotes,
    "NavioCongelado": navio_congelado, "BlocoDeGelo": lambda: bloco_de_gelo(1), "BlocoDeGelo2": lambda: bloco_de_gelo(2),
    "PedraDeTravessia": pedra_de_travessia,
    "PedraRuna": lambda: pedra_runa(1), "PedraRuna2": lambda: pedra_runa(2), "PisoDasRunas": piso_das_runas,
    "MuroDoCastelo": muro_do_castelo, "TorreDoCastelo": torre_do_castelo, "PortaoDoCastelo": portao_do_castelo,
    "EscadaDePedra": escada_de_pedra, "Braseiro": braseiro,
    "CristaisDeGelo": lambda: cristais_de_gelo(1, 1.0), "CristaisDeGeloGrandes": lambda: cristais_de_gelo(2, 2.4),
    "PenhascoDeGelo": lambda: penhasco(1, (3.4, 2.6, 3.6)), "PenhascoDeGeloAlto": lambda: penhasco(2, (2.8, 2.4, 5.5)),
    "PenhascoDeRocha": lambda: penhasco(3, (3.2, 2.6, 3.0), "pedra", 0.25),
    "BocaDaCaverna": boca_da_caverna, "CascataCongelada": cascata_congelada,
    "FonteTermal": fonte_termal, "Geiser": geiser,
    "Tocha": tocha, "BonecoDeNeve": boneco_de_neve, "BengalaDoce": bengala_doce, "Treno": treno,
    "RochaNevada": lambda: rocha_nevada(5, (0.9, 0.75, 0.6)), "RochaNevadaGrande": lambda: rocha_nevada(6, (1.8, 1.4, 1.2)),
    "ArbustoSeco": lambda: arbusto_seco(4),
    "PonteDeMadeira": ponte_de_madeira, "PonteDePedra": ponte_de_pedra,
    "MonteDeNeve": lambda: monte_de_neve_solto(3), "MonteDeNeve2": lambda: monte_de_neve_solto(8),
    "PilhaDePresentes": lambda: pilha_de_presentes(5),
}
