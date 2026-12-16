"""Prepara um modelo gerado por IA (GLB do Tripo) para entrar no jogo como personagem.

Etapa "medir": importa, deita de frente para -Y, ajusta a altura, reduz a malha e renderiza vistas
ortográficas com régua, para marcar onde ficam as juntas.
Etapa "riggar": lê as juntas de <nome>.juntas.json, monta o mesmo esqueleto dos outros personagens,
calcula os pesos, anima (mesmos clipes) e exporta FBX + textura + paleta para a Unity.

Uso:
  blender --background --factory-startup --python modelo_gerado.py -- medir   <projeto> <nome> <glb> <previas>
  blender --background --factory-startup --python modelo_gerado.py -- riggar  <projeto> <nome> <glb> <previas>
"""
import json
import math
import os
import sys

import bpy
import bmesh
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

ARGS = sys.argv[sys.argv.index("--") + 1:]
ETAPA, PROJETO, NOME, GLB, PREVIAS = ARGS[:5]
SAIDA = os.path.join(PROJETO, "Assets", "Models", "Characters")
FONTE = os.path.join(PROJETO, "Referencias", "gerados")
CONFIG = os.path.join(FONTE, NOME + ".juntas.json")


def ler_config():
    if os.path.exists(CONFIG):
        with open(CONFIG, encoding="utf-8") as f:
            return json.load(f)
    return {}


def importar(cfg):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 30
    bpy.ops.import_scene.gltf(filepath=GLB)
    malhas = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    for o in bpy.context.scene.objects:
        o.select_set(o in malhas)
    bpy.context.view_layer.objects.active = malhas[0]
    if len(malhas) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    # Tira o objeto de qualquer pai vazio que o glTF criou, mantendo a posição.
    mundo = obj.matrix_world.copy()
    obj.parent = None
    obj.matrix_world = mundo
    for o in list(bpy.context.scene.objects):
        if o is not obj:
            bpy.data.objects.remove(o)
    # Giro extra (graus em Z) para deixá-la olhando para -Y.
    obj.rotation_euler.z += math.radians(cfg.get("girar", 0.0))
    bpy.context.view_layer.update()
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Pés no chão, centrada em X/Y, com a altura pedida.
    cantos = [v.co for v in obj.data.vertices]
    zmin = min(c.z for c in cantos)
    zmax = max(c.z for c in cantos)
    escala = cfg.get("altura", 1.62) / (zmax - zmin)
    cx = sum(c.x for c in cantos) / len(cantos)
    cy = sum(c.y for c in cantos) / len(cantos)
    obj.data.transform(Matrix.Translation((-cx * escala, -cy * escala, -zmin * escala)) @ Matrix.Scale(escala, 4))
    obj.name = NOME + "Mesh"

    # Junta vértices soltos e reduz a malha para o jogo.
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0004)
    bm.to_mesh(obj.data)
    bm.free()
    faces = len(obj.data.polygons)
    alvo = cfg.get("faces", 30000)
    if faces > alvo:
        dec = obj.modifiers.new("Reduzir", "DECIMATE")
        dec.ratio = alvo / faces
        bpy.ops.object.modifier_apply(modifier=dec.name)
    for p in obj.data.polygons:
        p.use_smooth = True
    print(f"MODELO {NOME}: {faces} faces -> {len(obj.data.polygons)}")
    return obj


def camera_orto(nome, escala_orto):
    cam = bpy.data.objects.new(nome, bpy.data.cameras.new(nome))
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = escala_orto
    bpy.context.scene.collection.objects.link(cam)
    bpy.context.scene.camera = cam
    return cam


def regua():
    """Linhas finas a cada 5 cm e grossas a cada 10 cm, atrás e ao lado do modelo."""
    objs = []
    mat =bpy.data.materials.new("regua")
    mat.diffuse_color = (0.2, 0.6, 1.0, 1)
    for i in range(0, 19):  # horizontais (altura z = i*0.1)
        bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0.6, i * 0.1))
        o = bpy.context.active_object
        o.scale = (2.0, 0.001, 0.002 if i % 5 else 0.004)
        o.data.materials.append(mat)
        objs.append(o)
    for i in range(-8, 9):  # verticais (x = i*0.1)
        bpy.ops.mesh.primitive_cube_add(size=1, location=(i * 0.1, 0.6, 0.9))
        o = bpy.context.active_object
        o.scale = (0.002 if i % 5 else 0.004, 0.001, 1.8)
        o.data.materials.append(mat)
        objs.append(o)
    return objs


def render_vistas(obj, sufixo, esqueleto=None):
    cena = bpy.context.scene
    cena.render.engine = "BLENDER_WORKBENCH"
    cena.display.shading.light = "FLAT"
    cena.display.shading.color_type = "TEXTURE"
    cena.render.resolution_x, cena.render.resolution_y = 900, 1000
    if esqueleto:
        esqueleto.show_in_front = True
        esqueleto.data.display_type = "STICK"
    cam = camera_orto("cam", 1.8)
    for rotulo, pos, rot in (
            ("frente", (0, -5, 0.9), (math.pi / 2, 0, 0)),
            ("lado", (5, 0, 0.9), (math.pi / 2, 0, math.pi / 2)),
            ("costas", (0, 5, 0.9), (math.pi / 2, 0, math.pi))):
        cam.location = pos
        cam.rotation_euler = rot
        cena.render.filepath = os.path.join(PREVIAS, f"{NOME}_{sufixo}_{rotulo}.png")
        bpy.ops.render.render(write_still=True)


# ---------------------------------------------------------------- etapa 1: medir

def medir():
    cfg = ler_config()
    obj = importar(cfg)
    regua()
    render_vistas(obj, "medir")
    cantos = [obj.matrix_world @ v.co for v in obj.data.vertices]
    print("CAIXA", [round(min(c[i] for c in cantos), 3) for i in range(3)],
          [round(max(c[i] for c in cantos), 3) for i in range(3)])


# ---------------------------------------------------------------- etapa 2: riggar

def montar_esqueleto(juntas):
    dados = bpy.data.armatures.new(NOME + "Rig")
    arm = bpy.data.objects.new(NOME + "Rig", dados)
    bpy.context.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    j = {k: Vector(v) for k, v in juntas.items()}
    lista = [
        ("root", None, Vector((0, 0, 0)), Vector((0, 0, 0.12))),
        ("hips", "root", j["quadril"], j["coluna"]),
        ("spine", "hips", j["coluna"], j["peito"]),
        ("chest", "spine", j["peito"], j["pescoco"]),
        ("neck", "chest", j["pescoco"], j["cabeca"]),
        ("head", "neck", j["cabeca"], j["topo"]),
        ("hair", "head", j["cabelo_de"], j["cabelo_ate"]),
    ]
    for lado, s in (("L", 1), ("R", -1)):
        def m(nome):
            p = j[nome].copy()
            p.x *= s
            return p
        lista += [
            ("upperarm." + lado, "chest", m("ombro"), m("cotovelo")),
            ("forearm." + lado, "upperarm." + lado, m("cotovelo"), m("pulso")),
            ("hand." + lado, "forearm." + lado, m("pulso"), m("mao")),
            ("thigh." + lado, "hips", m("perna"), m("joelho")),
            ("shin." + lado, "thigh." + lado, m("joelho"), m("tornozelo")),
            ("foot." + lado, "shin." + lado, m("tornozelo"), m("dedos")),
        ]
    # Juntas que não são simétricas (o lado direito segura o tacape) podem vir com sufixo _R.
    for nome, pai, a, b in lista:
        osso = dados.edit_bones.new(nome)
        osso.head, osso.tail = a, b
        if pai:
            osso.parent = dados.edit_bones[pai]
            osso.use_connect = False
    for lado in ("L", "R"):
        for nome, chave in (("upperarm", "ombro"), ("forearm", "cotovelo"), ("hand", "pulso"),
                            ("thigh", "perna"), ("shin", "joelho"), ("foot", "tornozelo")):
            extra = juntas.get(chave + "_" + lado)
            if extra:
                dados.edit_bones[nome + "." + lado].head = Vector(extra)
                anterior = {"forearm": "upperarm", "hand": "forearm", "shin": "thigh", "foot": "shin"}.get(nome)
                if anterior:
                    dados.edit_bones[anterior + "." + lado].tail = Vector(extra)
        ponta = juntas.get("mao_" + lado)
        if ponta:
            dados.edit_bones["hand." + lado].tail = Vector(ponta)
        dedos = juntas.get("dedos_" + lado)
        if dedos:
            dados.edit_bones["foot." + lado].tail = Vector(dedos)
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


def pesar(obj, arm, cfg):
    """Pesos automáticos numa cópia fechada (remesh) e depois transferidos para a malha real.
    O calor do Blender falha em malhas abertas e cheias de pontas, como as que a IA gera."""
    proxy = obj.copy()
    proxy.data = obj.data.copy()
    proxy.name = "proxy"
    bpy.context.collection.objects.link(proxy)
    rem = proxy.modifiers.new("Fechar", "REMESH")
    rem.mode = "VOXEL"
    rem.voxel_size = cfg.get("voxel", 0.012)
    bpy.context.view_layer.objects.active = proxy
    bpy.ops.object.modifier_apply(modifier=rem.name)
    for o in bpy.context.scene.objects:
        o.select_set(False)
    proxy.select_set(True)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    vazios = sum(1 for v in proxy.data.vertices if not v.groups)
    print(f"PROXY {len(proxy.data.vertices)} vertices, {vazios} sem peso")

    for nome in proxy.vertex_groups.keys():
        obj.vertex_groups.new(name=nome)
    dt = obj.modifiers.new("Pesos", "DATA_TRANSFER")
    dt.object = proxy
    dt.use_vert_data = True
    dt.data_types_verts = {"VGROUP_WEIGHTS"}
    dt.vert_mapping = "POLYINTERP_NEAREST"
    dt.layers_vgroup_select_src = "ALL"
    dt.layers_vgroup_select_dst = "NAME"
    bpy.context.view_layer.objects.active = obj
    for o in bpy.context.scene.objects:
        o.select_set(o is obj)
    bpy.ops.object.modifier_apply(modifier=dt.name)
    bpy.data.objects.remove(proxy)

    # Regiões presas a um osso só (o tacape inteiro na mão, por exemplo): caixas no json.
    for regiao in cfg.get("rigido", []):
        lo, hi, osso = Vector(regiao["de"]), Vector(regiao["ate"]), regiao["osso"]
        grupo = obj.vertex_groups[osso]
        ids = [v.index for v in obj.data.vertices
               if all(lo[i] <= v.co[i] <= hi[i] for i in range(3))]
        for g in obj.vertex_groups:
            if g is not grupo:
                g.remove(ids)
        grupo.add(ids, 1.0, "REPLACE")
        print(f"RIGIDO {osso}: {len(ids)} vertices")

    # No máximo 4 ossos por vértice, somando 1.
    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(lock_active=False)
    obj.parent = arm
    mod = obj.modifiers.new("Esqueleto", "ARMATURE")
    mod.object = arm


def textura(obj):
    """Salva a cor base do glTF como PNG ao lado do FBX e deixa um único material com o nome da paleta."""
    imagem = None
    for m in obj.data.materials:
        if m and m.use_nodes:
            for n in m.node_tree.nodes:
                if n.type == "TEX_IMAGE" and n.image:
                    ligado = any(l.to_socket.name == "Base Color" for s in n.outputs for l in s.links)
                    if ligado or imagem is None:
                        imagem = n.image
    nome_png = NOME + "_textura.png"
    if imagem:
        imagem.filepath_raw = os.path.join(SAIDA, nome_png)
        imagem.file_format = "PNG"
        imagem.save()
    mat = obj.data.materials[0] if obj.data.materials else bpy.data.materials.new("x")
    mat.name = "corpo"
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    for p in obj.data.polygons:
        p.material_index = 0
    # Sem dobra pintada no vértice: a textura já traz as sombras.
    cores = obj.data.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    for c in cores.data:
        c.color = (0, 0, 0, 1)
    return nome_png if imagem else None


def riggar():
    import criar_iris  # mesmas animações dos outros personagens
    cfg = ler_config()
    obj = importar(cfg)
    png = textura(obj)
    arm = montar_esqueleto(cfg["juntas"])
    pesar(obj, arm, cfg)
    anim_cfg = {"alcance": cfg.get("alcance", 0.8), "parado": cfg.get("parado")}
    criar_iris.animar(arm, anim_cfg)

    arm.animation_data.action = bpy.data.actions["Attack"]
    if PREVIAS:
        for acao, quadro in (("Idle", 1), ("Attack", 11), ("Run", 6)):
            arm.animation_data.action = bpy.data.actions[acao]
            bpy.context.scene.frame_set(quadro)
            render_vistas(obj, "rig_" + acao, arm)
    arm.animation_data.action = None
    for p in arm.pose.bones:
        p.rotation_quaternion = (1, 0, 0, 0)
        p.location = (0, 0, 0)

    os.makedirs(SAIDA, exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(SAIDA, NOME + ".fbx"),
        object_types={"ARMATURE", "MESH"},
        apply_scale_options="FBX_SCALE_ALL",
        add_leaf_bones=False,
        mesh_smooth_type="FACE",
        bake_anim=True,
        bake_anim_use_all_actions=True,
        bake_anim_use_nla_strips=False,
        bake_anim_simplify_factor=0.0,
    )
    paleta = [{"name": "corpo", "color": "#ffffff", "shade": cfg.get("sombra", "#b9a6c8"),
               "emission": "#000000", "texture": png or "", "outline": cfg.get("contorno", 0.0)}]
    with open(os.path.join(SAIDA, NOME + ".materiais.json"), "w", encoding="utf-8") as f:
        json.dump({"materials": paleta}, f, indent=2)
    print(f"EXPORTADO {NOME}: {len(obj.data.vertices)} vertices")


if ETAPA == "medir":
    medir()
elif ETAPA == "riggar":
    riggar()
