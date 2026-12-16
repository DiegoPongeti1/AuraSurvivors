"""Monta, rigga, anima e exporta a Iris (guerreira das neves) para a Unity.

Uso: blender --background --factory-startup --python criar_iris.py -- <pasta_do_projeto> [pasta_previas]

A geometria fica em iris_modelo.py e as texturas em iris_texturas.py. O esqueleto e as animações seguem
os dos outros personagens (mesmos nomes de ossos e de clipes), para a Unity tratá-la igual.
"""
import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Euler, Quaternion, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from malha import Malha, V  # noqa: E402
import iris_modelo  # noqa: E402
import iris_texturas  # noqa: E402
import previa_toon  # noqa: E402

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PROJETO = ARGS[0] if ARGS else ""
PREVIAS = ARGS[1] if len(ARGS) > 1 else None
SAIDA = os.path.join(PROJETO, "Assets", "Models", "Characters")


def mat(nome, cor, sombra="#8a7ba8", emissao="#000000", brilho="#000000", contorno=0.0, textura="",
        borda="#4c4030"):
    """contorno: 0 usa o padrão, negativo tira o contorno. borda: cor da luz de contorno."""
    return {"name": nome, "color": cor, "shade": sombra, "emission": emissao, "gloss": brilho,
            "outline": contorno, "texture": textura, "rim": borda}


MATERIAIS = [
    mat("rosto", "#ffffff", "#e7a2a6", contorno=0.005, textura="Iris_rosto.png"),
    mat("pele", iris_modelo.PELE, "#e7a2a6", contorno=0.005),
    mat("unha", "#ffd9d0", "#e0a8b0", contorno=-1),
    mat("linha", "#5a2a2a", "#7a5060", contorno=-1),
    mat("cabelo", "#ffffff", "#c47ab0", brilho="#40202c", contorno=0.0055, textura="Iris_cabelo.png",
        borda="#5a3048"),
    mat("gorro", "#ffffff", "#9a4a74", contorno=0.005, textura="Iris_gorro.png"),
    mat("pano", "#ffffff", "#9a4a74", contorno=0.0045, textura="Iris_pano.png"),
    mat("pano_escuro", "#ffffff", "#8a4a70", contorno=-1, textura="Iris_pano_escuro.png"),
    mat("pelo", "#ffffff", "#aeb0d6", contorno=0.0035, textura="Iris_pelo.png", borda="#3a3a50"),
    mat("branco", "#fbf7ef", "#b8b4d0", contorno=-1),
    mat("couro", "#ffffff", "#9a7088", contorno=0.004, textura="Iris_couro.png"),
    mat("couro_fino", "#6a3e22", "#8a6478", contorno=-1),
    mat("metal", "#c9ccd4", "#7c7c9c", brilho="#5a5a60", contorno=0.003),
    mat("metal_escuro", "#3a3640", "#6a6080", contorno=-1),
    mat("ouro", "#f2c04a", "#c0806a", "#1c1000", brilho="#7a6020", contorno=0.003),
    mat("fruta", "#d8202c", "#9a3a60", "#2a0004", brilho="#6a2020", contorno=0.003),
    mat("folha", "#21823e", "#3e6a70", brilho="#1a3a20", contorno=0.003),
    mat("folha_veio", "#5aa860", "#5a8070", contorno=-1),
    mat("osso", "#f1e8d2", "#b8a8b0", contorno=0.004),
    mat("dente", "#f6f1e4", "#bcb0b8", contorno=0.003),
    mat("madeira", "#ffffff", "#a07a88", contorno=0.0045, textura="Iris_madeira.png"),
    mat("pedra", "#ffffff", "#7a7898", contorno=0.005, textura="Iris_pedra.png"),
    mat("corda_vermelha", "#d22430", "#9a3a60", contorno=-1),
    mat("corda_branca", "#f6f2ea", "#bab4cc", contorno=-1),
    mat("estopa", "#ffffff", "#a48098", contorno=0.004, textura="Iris_estopa.png"),
    mat("estopa_escura", "#b08868", "#8a6a80", contorno=-1, textura="Iris_estopa.png"),
]

CFG = {
    "ombro": 0.130, "escala": 1.10, "alcance": 0.78, "previa": (3.6, 0.78),
    "medidas": {
        "quadril": 0.600, "coluna": 0.700, "peito": 0.800, "pescoco": 0.995, "cabeca": 1.062, "topo": 1.420,
        "ombro_z": 0.925, "cotovelo_z": 0.725, "pulso_z": 0.555, "mao_z": 0.470,
        "cotovelo_x": 0.050, "pulso_x": 0.078, "mao_x": 0.085,
        "quadril_x": 0.068, "joelho_x": 0.078, "joelho_z": 0.275, "tornozelo_x": 0.084, "tornozelo_z": 0.075,
        "pe_y": -0.115, "pe_z": 0.020,
        "cabelo_de": (0, 0.140, 1.200), "cabelo_ate": (0, 0.170, 0.880),
    },
    # Parada como na arte: braços soltos, o tacape apontado para o chão.
    "parado": {"spine": (2, 0, 0), "chest": (1, 0, 0), "head": (-3, 0, 0),
               "upperarm.L": (2, -4, 0), "forearm.L": (-12, 0, 0),
               "upperarm.R": (-4, 5, 0), "forearm.R": (-10, 0, 0),
               "thigh.L": (-2, -3, 0), "shin.L": (3, 0, 0), "foot.L": (-1, 0, 0),
               "thigh.R": (1, 4, 0), "shin.R": (2, 0, 0), "foot.R": (-2, 0, 0)},
}


# ---------------------------------------------------------------- esqueleto

def ossos(cfg):
    lx = cfg["ombro"]
    d = cfg["medidas"]
    lista = [
        ("root", None, V(0, 0, 0), V(0, 0, 0.12)),
        ("hips", "root", V(0, 0, d["quadril"]), V(0, 0, d["coluna"])),
        ("spine", "hips", V(0, 0, d["coluna"]), V(0, 0, d["peito"])),
        ("chest", "spine", V(0, 0, d["peito"]), V(0, 0, d["pescoco"])),
        ("neck", "chest", V(0, 0, d["pescoco"]), V(0, 0, d["cabeca"])),
        ("head", "neck", V(0, 0, d["cabeca"]), V(0, 0, d["topo"])),
        ("hair", "head", V(*d["cabelo_de"]), V(*d["cabelo_ate"])),
    ]
    for lado, s in (("L", 1), ("R", -1)):
        ombro = V(s * lx, 0, d["ombro_z"])
        cotovelo = V(s * (lx + d["cotovelo_x"]), 0.004, d["cotovelo_z"])
        pulso = V(s * (lx + d["pulso_x"]), -0.004, d["pulso_z"])
        quadril = V(s * d["quadril_x"], 0, d["quadril"])
        joelho = V(s * d["joelho_x"], -0.004, d["joelho_z"])
        tornozelo = V(s * d["tornozelo_x"], 0.006, d["tornozelo_z"])
        lista += [
            ("upperarm." + lado, "chest", ombro, cotovelo),
            ("forearm." + lado, "upperarm." + lado, cotovelo, pulso),
            ("hand." + lado, "forearm." + lado, pulso, V(s * (lx + d["mao_x"]), -0.006, d["mao_z"])),
            ("thigh." + lado, "hips", quadril, joelho),
            ("shin." + lado, "thigh." + lado, joelho, tornozelo),
            ("foot." + lado, "shin." + lado, tornozelo, V(s * d["tornozelo_x"], d["pe_y"], d["pe_z"])),
        ]
    return lista


def criar_esqueleto(nome, cfg):
    dados = bpy.data.armatures.new(nome)
    obj = bpy.data.objects.new(nome, dados)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    for osso, pai, cabeca, cauda in ossos(cfg):
        b = dados.edit_bones.new(osso)
        b.head, b.tail = cabeca, cauda
        if pai:
            b.parent = dados.edit_bones[pai]
    bpy.ops.object.mode_set(mode="OBJECT")
    return obj


# ---------------------------------------------------------------- animação

def pose(base, extra=None, subir=0.0, frente=0.0):
    """Ângulos em graus nos eixos do personagem. X negativo leva o membro para a frente."""
    p = {k: list(v) for k, v in base.items()}
    for k, v in (extra or {}).items():
        p[k] = list(v)
    p["_desloc"] = [0.0, -frente, subir]
    return p


GUARDA = {
    "spine": (4, 0, 0), "chest": (3, 0, 0), "head": (-5, 0, 0),
    "upperarm.L": (-18, -10, 0), "forearm.L": (-80, 0, 0),
    "upperarm.R": (-8, 14, 0), "forearm.R": (-92, 0, 0),
    "thigh.L": (-20, -6, 0), "shin.L": (26, 0, 0), "foot.L": (-6, 0, 0),
    "thigh.R": (6, 8, 0), "shin.R": (18, 0, 0), "foot.R": (-24, 0, 0),
}


def animacoes(cfg):
    g = GUARDA
    anim = {}

    parado = pose(g, cfg.get("parado"))
    respiro = {"chest": (-4, 0, 0), "upperarm.L": (2, -3, 0), "upperarm.R": (2, 3, 0),
               "hair": (5, 0, 0), "head": (2, 0, 0)}
    cheio = {osso: [a + b for a, b in zip(parado.get(osso, (0, 0, 0)), delta)] for osso, delta in respiro.items()}
    anim["Idle"] = [
        (1, pose(parado, subir=-0.035)),
        (30, pose(parado, cheio, subir=-0.020)),
        (60, pose(parado, subir=-0.035)),
    ]

    def passada(amp, joelho, braco, inclinar, subir, quadros):
        def lado(fase):
            a, b = ("L", "R") if fase > 0 else ("R", "L")
            sa, sb = (-1, 1) if a == "L" else (1, -1)
            return {
                "spine": (inclinar, 0, fase * 4), "chest": (inclinar * 0.4, 0, fase * 6),
                "head": (-inclinar * 0.9, 0, -fase * 6), "hair": (inclinar * 1.6, 0, fase * 8),
                "thigh." + a: (-amp, 0, 0), "shin." + a: (8, 0, 0), "foot." + a: (-8, 0, 0),
                "thigh." + b: (amp * 0.8, 0, 0), "shin." + b: (joelho * 0.45, 0, 0), "foot." + b: (10, 0, 0),
                "upperarm." + a: (braco * 0.8, sa * 9, 0), "forearm." + a: (-braco, 0, 0),
                "upperarm." + b: (-braco, sb * 9, 0), "forearm." + b: (-braco * 1.4, 0, 0),
            }

        def passagem(fase):
            a, b = ("L", "R") if fase > 0 else ("R", "L")
            return {
                "spine": (inclinar, 0, 0), "head": (-inclinar * 0.9, 0, 0), "hair": (inclinar * 2.0, 0, 0),
                "thigh." + a: (0, 0, 0), "shin." + a: (6, 0, 0),
                "thigh." + b: (-amp * 0.4, 0, 0), "shin." + b: (joelho, 0, 0),
                "upperarm.L": (0, -9, 0), "upperarm.R": (0, 9, 0),
                "forearm.L": (-braco, 0, 0), "forearm.R": (-braco, 0, 0),
            }

        q = quadros // 4
        return [
            (1, pose({}, lado(1), subir=-subir)),
            (1 + q, pose({}, passagem(1), subir=subir * 0.6)),
            (1 + 2 * q, pose({}, lado(-1), subir=-subir)),
            (1 + 3 * q, pose({}, passagem(-1), subir=subir * 0.6)),
            (1 + 4 * q, pose({}, lado(1), subir=-subir)),
        ]

    anim["Walk"] = passada(amp=26, joelho=42, braco=22, inclinar=4, subir=0.025, quadros=32)
    anim["Run"] = passada(amp=48, joelho=95, braco=55, inclinar=16, subir=0.050, quadros=20)

    anim["Attack"] = [
        (1, pose(g, subir=-0.035)),
        (7, pose(g, {"spine": (0, 0, -18), "chest": (0, 0, -20), "head": (-4, 0, 30),
                     "upperarm.R": (28, 26, 0), "forearm.R": (-112, 0, 0)}, subir=-0.06)),
        (11, pose(g, {"spine": (12, 0, 20), "chest": (6, 0, 24), "head": (-10, 0, -34),
                      "upperarm.R": (-98, 4, 0), "forearm.R": (-4, 0, 0),
                      "upperarm.L": (24, -22, 0), "forearm.L": (-100, 0, 0),
                      "thigh.L": (-42, -6, 0), "shin.L": (48, 0, 0), "thigh.R": (24, 8, 0)}, subir=-0.09, frente=0.16)),
        (16, pose(g, {"spine": (10, 0, 16), "chest": (5, 0, 20), "head": (-8, 0, -28),
                      "upperarm.R": (-90, 4, 0), "forearm.R": (-12, 0, 0),
                      "thigh.L": (-38, -6, 0), "shin.L": (42, 0, 0)}, subir=-0.08, frente=0.14)),
        (26, pose(g, subir=-0.035)),
    ]

    carga = {"spine": (8, 0, -26), "chest": (6, 0, -22), "head": (-10, 0, 42),
             "upperarm.L": (-42, 30, 0), "forearm.L": (-78, 0, 0),
             "upperarm.R": (24, 20, 0), "forearm.R": (-95, 0, 0),
             "thigh.L": (-30, -20, 0), "shin.L": (48, 0, 0), "thigh.R": (-6, 22, 0), "shin.R": (44, 0, 0)}
    disparo = {"spine": (10, 0, 0), "chest": (6, 0, 0), "head": (-14, 0, 0), "hair": (22, 0, 0),
               "upperarm.L": (-86, 14, 0), "forearm.L": (-8, 0, 0),
               "upperarm.R": (-86, -14, 0), "forearm.R": (-8, 0, 0),
               "thigh.L": (-44, -10, 0), "shin.L": (46, 0, 0), "thigh.R": (30, 14, 0), "shin.R": (22, 0, 0)}
    anim["Special"] = [
        (1, pose(g, subir=-0.035)),
        (10, pose(g, carga, subir=-0.13)),
        (24, pose(g, dict(carga, chest=(9, 0, -25)), subir=-0.15)),
        (29, pose(g, disparo, subir=-0.12, frente=0.10)),
        (42, pose(g, disparo, subir=-0.13, frente=0.05)),
        (52, pose(g, subir=-0.035)),
    ]

    anim["Hurt"] = [
        (1, pose(g, subir=-0.035)),
        (5, pose(g, {"spine": (-22, 0, 8), "chest": (-18, 0, 10), "head": (-26, 0, 14), "hair": (-20, 0, 0),
                     "upperarm.L": (20, -48, 0), "forearm.L": (-40, 0, 0),
                     "upperarm.R": (26, 52, 0), "forearm.R": (-35, 0, 0),
                     "thigh.L": (-34, -8, 0), "thigh.R": (20, 10, 0), "shin.R": (38, 0, 0)}, subir=-0.08, frente=-0.14)),
        (20, pose(g, subir=-0.035)),
    ]

    agachado = {"spine": (24, 0, 0), "chest": (16, 0, 0), "head": (6, 0, 0),
                "upperarm.L": (6, -24, 0), "forearm.L": (-108, 0, 0),
                "upperarm.R": (6, 24, 0), "forearm.R": (-108, 0, 0),
                "thigh.L": (-52, -18, 0), "shin.L": (82, 0, 0), "foot.L": (-28, 0, 0),
                "thigh.R": (-52, 18, 0), "shin.R": (82, 0, 0), "foot.R": (-28, 0, 0)}
    explosao = {"spine": (-7, 0, 0), "chest": (-9, 0, 0), "head": (-7, 0, 0), "hair": (24, 0, 0),
                "upperarm.L": (8, -58, 0), "forearm.L": (-62, 0, 0),
                "upperarm.R": (8, 58, 0), "forearm.R": (-62, 0, 0),
                "thigh.L": (-10, -20, 0), "shin.L": (20, 0, 0), "foot.L": (-10, 0, 0),
                "thigh.R": (-10, 20, 0), "shin.R": (20, 0, 0), "foot.R": (-10, 0, 0)}
    tremor = dict(explosao, chest=(-12, 0, 3), head=(-10, 0, -3), hair=(32, 0, 6))
    anim["Transform"] = [(1, pose(g, subir=-0.035)), (16, pose(g, agachado, subir=-0.24)),
                         (30, pose(g, dict(agachado, spine=(28, 0, 0)), subir=-0.27)),
                         (36, pose(g, explosao, subir=-0.03))]
    anim["Transform"] += [(36 + 4 * i, pose(g, tremor if i % 2 else explosao, subir=-0.03)) for i in range(1, 8)]
    anim["Transform"] += [(78, pose(g, subir=-0.035))]
    return anim


def animar(esqueleto, cfg):
    esqueleto.animation_data_create()
    bases = {b.name: b.bone.matrix_local.to_quaternion() for b in esqueleto.pose.bones}
    alcance = cfg.get("alcance", 1.0)
    for nome, quadros in animacoes(cfg).items():
        acao = bpy.data.actions.new(nome)
        acao.use_fake_user = True
        esqueleto.animation_data.action = acao
        anteriores = {}
        for quadro, p in quadros:
            for osso in esqueleto.pose.bones:
                base = bases[osso.name]
                ang = p.get(osso.name, (0, 0, 0))
                mundo = Euler([math.radians(a) for a in ang], "XYZ").to_quaternion()
                local = base.inverted() @ mundo @ base
                if osso.name in anteriores:
                    local.make_compatible(anteriores[osso.name])
                anteriores[osso.name] = local
                osso.rotation_mode = "QUATERNION"
                osso.rotation_quaternion = local
                osso.keyframe_insert("rotation_quaternion", frame=quadro)
                if osso.name == "hips":
                    osso.location = base.inverted() @ (Vector(p["_desloc"]) * alcance)
                    osso.keyframe_insert("location", frame=quadro)
    for osso in esqueleto.pose.bones:
        osso.rotation_quaternion = Quaternion()
        osso.location = (0, 0, 0)
        osso.scale = (1, 1, 1)


# ---------------------------------------------------------------- acabamento

def acabar(obj):
    """Grava nos vértices a sombra das dobras (canal vermelho) e alisa a luz do rosto."""
    malha = obj.data
    nomes = [m.name for m in malha.materials]
    material_do_vertice = [""] * len(malha.vertices)
    for face in malha.polygons:
        for v in face.vertices:
            material_do_vertice[v] = nomes[face.material_index]
    arvore = BVHTree.FromPolygons([v.co for v in malha.vertices], [list(f.vertices) for f in malha.polygons])
    raios = []
    for i in range(24):
        r = math.sqrt((i + 0.5) / 24)
        a = i * 2.39996
        raios.append(V(r * math.cos(a), r * math.sin(a), math.sqrt(1 - r * r)))
    sombra = np.zeros((len(malha.vertices), 4), np.float32)
    sombra[:, 3] = 1
    alcance = 0.06
    for i, v in enumerate(malha.vertices):
        nome = material_do_vertice[i]
        if nome in ("rosto", "linha", "unha"):
            continue
        n = v.normal
        u = n.orthogonal().normalized()
        w = n.cross(u)
        origem = v.co + n * 0.003
        bateu = 0.0
        for d in raios:
            achou = arvore.ray_cast(origem, u * d.x + w * d.y + n * d.z, alcance)
            if achou[0] is not None:
                bateu += 1 - achou[3] / alcance * 0.6
        ocupado = bateu / len(raios)
        forca = 0.5 if nome in ("cabelo", "pelo") else 1.0
        sombra[i, 0] = max(0.0, min(0.8, (ocupado - 0.18) * 1.5)) * forca
    atributo = malha.color_attributes.new("Sombra", "FLOAT_COLOR", "POINT")
    atributo.data.foreach_set("color", sombra.ravel())

    c = iris_modelo.CENTRO - V(0, 0, iris_modelo.DESCIDA)
    do_rosto = {v for f in malha.polygons if nomes[f.material_index] == "rosto" for v in f.vertices}
    cantos = [Vector(cn.vector) for cn in malha.corner_normals]
    for laco in malha.loops:
        i = laco.vertex_index
        if i not in do_rosto:
            continue
        rel = malha.vertices[i].co - (c + V(0, 0.03, -0.01))
        ovo = V(rel.x / iris_modelo.LADO ** 2, rel.y / iris_modelo.FRENTE ** 2, rel.z / iris_modelo.CIMA ** 2).normalized()
        cantos[laco.index] = cantos[laco.index].lerp(ovo, 0.72).normalized()
    malha.normals_split_custom_set(cantos)


def previa(esqueleto, obj, destino):
    original = previa_toon.material

    def repetindo(dados, pasta, borda, com_sombra):
        material = original(dados, pasta, borda, com_sombra)
        if dados["name"] != "rosto":
            for no in material.node_tree.nodes:
                if no.type == "TEX_IMAGE":
                    no.extension = "REPEAT"
        return material

    previa_toon.material = repetindo
    previa_toon.renderizar("Iris", esqueleto, obj, MATERIAIS, SAIDA, destino, CFG["previa"], CFG["escala"])


def construir():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 30
    os.makedirs(SAIDA, exist_ok=True)
    texturas = iris_texturas.gerar_todas(SAIDA, "Iris")
    malha = Malha(MATERIAIS)
    iris_modelo.construir(malha, SAIDA)

    esqueleto = criar_esqueleto("IrisRig", CFG)
    obj = malha.criar_objeto("IrisMesh")
    acabar(obj)
    obj.parent = esqueleto
    obj.modifiers.new("Esqueleto", "ARMATURE").object = esqueleto
    animar(esqueleto, CFG)

    esqueleto.animation_data.action = None
    for osso in esqueleto.pose.bones:
        osso.rotation_quaternion = Quaternion()
        osso.location = (0, 0, 0)
    esqueleto.scale = (CFG["escala"],) * 3

    bpy.ops.export_scene.fbx(
        filepath=os.path.join(SAIDA, "Iris.fbx"),
        object_types={"ARMATURE", "MESH"},
        apply_scale_options="FBX_SCALE_ALL",
        add_leaf_bones=False,
        mesh_smooth_type="FACE",
        colors_type="LINEAR",
        bake_anim=True,
        bake_anim_use_all_actions=True,
        bake_anim_use_nla_strips=False,
        bake_anim_simplify_factor=0.0,
    )
    with open(os.path.join(SAIDA, "Iris.materiais.json"), "w", encoding="utf-8") as arquivo:
        json.dump({"materials": MATERIAIS}, arquivo, indent=2)
    print(f"PERSONAGEM Iris: {len(malha.verts)} vertices, {len(malha.faces)} faces")

    if PREVIAS:
        # As texturas repetem: na prévia também.
        previa(esqueleto, obj, PREVIAS)


if __name__ == "__main__":
    construir()
