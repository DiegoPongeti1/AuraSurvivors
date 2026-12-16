"""Acumulador de geometria dos personagens: vértices, faces, materiais, pesos, UVs e quinas."""
import math

import bmesh
import bpy
from mathutils import Euler, Vector


def V(x, y, z):
    return Vector((x, y, z))


def hex_rgba(h):
    def linear(c):
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return tuple(linear(int(h[i:i + 2], 16) / 255) for i in (1, 3, 5)) + (1.0,)


def mistura(a, b, t):
    return {a: 1 - t, b: t}


class Malha:
    """Acumula geometria, materiais e pesos; vira um único objeto no final."""

    def __init__(self, materiais):
        self.verts, self.faces, self.face_mat, self.pesos = [], [], [], []
        self.uvs = {}          # face -> um (u, v) por canto
        self.quinas = set()    # arestas com sombreamento vivo
        self.materiais = materiais
        self.indice = {m["name"]: i for i, m in enumerate(materiais)}

    def _vert(self, pos, peso):
        self.verts.append(pos)
        self.pesos.append(peso)
        return len(self.verts) - 1

    def _face(self, ids, mat, uv=None):
        self.faces.append(ids)
        self.face_mat.append(self.indice[mat] if self.materiais else 0)
        if uv:
            self.uvs[len(self.faces) - 1] = uv

    def tubo(self, aneis, mat, seg=20):
        """aneis: lista de (centro, raio_x, raio_y, pesos). Fecha as duas pontas."""
        ids = []
        for i, (c, rx, ry, peso) in enumerate(aneis):
            d = (aneis[min(i + 1, len(aneis) - 1)][0] - aneis[max(i - 1, 0)][0]).normalized()
            ref = V(1, 0, 0) if abs(d.x) < 0.9 else V(0, 0, 1)
            u = (ref - d * ref.dot(d)).normalized()
            v = d.cross(u).normalized()
            anel = []
            for s in range(seg):
                a = 2 * math.pi * s / seg
                anel.append(self._vert(c + u * math.cos(a) * rx + v * math.sin(a) * ry, peso))
            ids.append(anel)
        for a, b in zip(ids, ids[1:]):
            for s in range(seg):
                self._face([a[s], a[(s + 1) % seg], b[(s + 1) % seg], b[s]], mat)
        for anel, ponta in ((ids[0], aneis[0]), (ids[-1], aneis[-1])):
            centro = self._vert(ponta[0], ponta[3])
            for s in range(seg):
                self._face([anel[s], anel[(s + 1) % seg], centro], mat)

    def elipsoide(self, centro, raios, mat, peso, rot=(0, 0, 0), expoente=1.0, seg=20, pilhas=14, molde=None):
        """Superelipsoide: expoente < 1 deixa o volume mais quadrado (luvas, botas)."""
        giro = Euler([math.radians(a) for a in rot]).to_quaternion()

        def p(valor):
            return math.copysign(abs(valor) ** expoente, valor)

        grade = []
        for i in range(1, pilhas):
            lat = -math.pi / 2 + math.pi * i / pilhas
            anel = []
            for s in range(seg):
                lon = 2 * math.pi * s / seg
                local = V(p(math.cos(lat)) * p(math.cos(lon)) * raios[0],
                          p(math.cos(lat)) * p(math.sin(lon)) * raios[1],
                          p(math.sin(lat)) * raios[2])
                if molde:
                    local = molde(local)
                anel.append(self._vert(centro + giro @ local, peso))
            grade.append(anel)
        for a, b in zip(grade, grade[1:]):
            for s in range(seg):
                self._face([a[s], a[(s + 1) % seg], b[(s + 1) % seg], b[s]], mat)
        for anel, sinal in ((grade[0], -1), (grade[-1], 1)):
            local = V(0, 0, sinal * raios[2])
            if molde:
                local = molde(local)
            polo = self._vert(centro + giro @ local, peso)
            for s in range(seg):
                self._face([anel[s], anel[(s + 1) % seg], polo], mat)

    def mecha(self, base, meio, ponta, raio, mat, peso, achatar=0.6, seg=10):
        """Mecha de cabelo/barba: curva de Bézier que afina até a ponta."""
        aneis = []
        for i in range(7):
            t = i / 6
            c = base * (1 - t) ** 2 + meio * 2 * t * (1 - t) + ponta * t ** 2
            r = max(raio * (1 - t ** 1.7), 0.004)
            aneis.append((c, r, r * achatar, peso))
        self.tubo(aneis, mat, seg)

    def juntar(self, verts, faces, mat, peso):
        """Anexa um pedaço já pronto. mat e peso podem ser funções da posição."""
        base = len(self.verts)
        for co in verts:
            self._vert(co, peso(co) if callable(peso) else peso)
        for face in faces:
            nome = mat
            if callable(mat):
                nome = mat(sum((verts[i] for i in face), Vector()) / len(face))
            self._face([base + i for i in face], nome)

    def criar_objeto(self, nome):
        malha = bpy.data.meshes.new(nome)
        malha.from_pydata(self.verts, [], self.faces)
        for m in self.materiais:
            mat = bpy.data.materials.new(m["name"])
            mat.diffuse_color = hex_rgba(m["color"])
            malha.materials.append(mat)
        malha.polygons.foreach_set("material_index", self.face_mat)

        bm = bmesh.new()
        bm.from_mesh(malha)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(malha)
        bm.free()
        malha.polygons.foreach_set("use_smooth", [True] * len(malha.polygons))

        if self.uvs:
            camada = malha.uv_layers.new(name="UVMap")
            for i, poligono in enumerate(malha.polygons):
                uv = self.uvs.get(i)
                # A recalculagem das normais pode ter invertido a ordem dos cantos.
                por_vertice = dict(zip(self.faces[i], uv)) if uv else {}
                for laco in poligono.loop_indices:
                    camada.data[laco].uv = por_vertice.get(malha.loops[laco].vertex_index, (0.02, 0.98))
        if self.quinas:
            marcas = [tuple(sorted(e.vertices)) in self.quinas for e in malha.edges]
            atributo = malha.attributes.get("sharp_edge") or malha.attributes.new("sharp_edge", "BOOLEAN", "EDGE")
            atributo.data.foreach_set("value", marcas)
        malha.update()

        obj = bpy.data.objects.new(nome, malha)
        bpy.context.collection.objects.link(obj)
        grupos = {}
        for i, peso in enumerate(self.pesos):
            for osso, w in peso.items():
                if osso not in grupos:
                    grupos[osso] = obj.vertex_groups.new(name=osso)
                grupos[osso].add([i], w, "REPLACE")
        return obj


def processar(parte, modificadores):
    """Passa um pedaço por modificadores (remalha, suavização...) e devolve vértices e faces."""
    malha = bpy.data.meshes.new("pedaco")
    malha.from_pydata(parte.verts, [], parte.faces)
    bm = bmesh.new()
    bm.from_mesh(malha)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(malha)
    bm.free()
    obj = bpy.data.objects.new("pedaco", malha)
    bpy.context.collection.objects.link(obj)
    for tipo, propriedades in modificadores:
        mod = obj.modifiers.new(tipo, tipo)
        for chave, valor in propriedades.items():
            setattr(mod, chave, valor)

    avaliado = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    pronta = avaliado.to_mesh()
    verts = [v.co.copy() for v in pronta.vertices]
    faces = [list(p.vertices) for p in pronta.polygons]
    avaliado.to_mesh_clear()
    bpy.data.objects.remove(obj)
    bpy.data.meshes.remove(malha)
    return verts, faces


def esculpir(parte, voxel, suavizar=3, reduzir=0.5):
    """Funde os volumes de um pedaço numa peça só, lisa."""
    modificadores = [("REMESH", {"mode": "VOXEL", "voxel_size": voxel}),
                     ("SMOOTH", {"factor": 0.6, "iterations": suavizar})]
    if reduzir < 1:
        modificadores.append(("DECIMATE", {"ratio": reduzir}))
    return processar(parte, modificadores)
