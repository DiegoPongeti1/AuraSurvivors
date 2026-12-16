"""Prévias dos personagens com o mesmo desenho do jogo (ver Assets/Shaders/Toon.shader).

Serve para julgar o modelo sem precisar abrir a Unity: duas faixas de luz, luz de borda,
brilho, sombra dos vértices, textura e contorno preto.
"""
import math
import os

import bpy
from mathutils import Vector

from malha import V, hex_rgba

LUZ = Vector((0.449, -0.719, 0.530)).normalized()  # a mesma direção da luz da tela de personagens


def material(dados, pasta, borda, com_sombra):
    mat = bpy.data.materials.new("previa_" + dados["name"])
    mat.use_nodes = True
    nos, ligar = mat.node_tree.nodes, mat.node_tree.links.new
    nos.clear()

    def no(tipo, **props):
        n = nos.new(tipo)
        for chave, valor in props.items():
            setattr(n, chave, valor)
        return n

    def conta(op, a, b=None):
        n = no("ShaderNodeMath", operation=op)
        for i, v in enumerate((a, b)):
            if v is None:
                continue
            if isinstance(v, (int, float)):
                n.inputs[i].default_value = v
            else:
                ligar(v, n.inputs[i])
        return n.outputs[0]

    def vetor(op, a, b):
        n = no("ShaderNodeVectorMath", operation=op)
        for i, v in enumerate((a, b)):
            if isinstance(v, (tuple, list, Vector)):
                n.inputs[i].default_value = tuple(v)[:3]
            else:
                ligar(v, n.inputs[i])
        return n.outputs["Value"] if op == "DOT_PRODUCT" else n.outputs["Vector"]

    def degrau(valor, de, ate):
        n = no("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
        ligar(valor, n.inputs["Value"])
        n.inputs["From Min"].default_value = de
        n.inputs["From Max"].default_value = ate
        return n.outputs["Result"]

    def misturar(fator, a, b):
        return vetor("ADD", a, vetor("MULTIPLY", vetor("SUBTRACT", b, a), tres(fator)))

    def tres(valor):
        n = no("ShaderNodeCombineXYZ")
        for i in range(3):
            ligar(valor, n.inputs[i])
        return n.outputs[0]

    def cor(h):
        n = no("ShaderNodeCombineXYZ")
        for i, v in enumerate(hex_rgba(h)[:3]):
            n.inputs[i].default_value = v
        return n.outputs[0]

    geo = no("ShaderNodeNewGeometry")
    normal, olho = geo.outputs["Normal"], geo.outputs["Incoming"]
    base = cor(dados["color"])
    if dados.get("texture"):
        tex = no("ShaderNodeTexImage", extension="EXTEND")
        tex.image = bpy.data.images.load(os.path.join(pasta, dados["texture"]), check_existing=False)
        base = vetor("MULTIPLY", base, tex.outputs["Color"])
    sombra = cor(dados["shade"])
    escura = vetor("MULTIPLY", base, sombra)

    frente = vetor("DOT_PRODUCT", normal, LUZ)
    aceso = degrau(frente, -0.02, 0.06)
    saida = misturar(aceso, escura, base)
    saida = vetor("ADD", saida, vetor("MULTIPLY", base, tres(conta("MULTIPLY", degrau(frente, 0.78, 0.86), 0.18))))
    if com_sombra:
        atributo = no("ShaderNodeAttribute", attribute_name="Sombra")
        separar = no("ShaderNodeSeparateXYZ")
        ligar(atributo.outputs["Color"], separar.inputs[0])
        saida = misturar(separar.outputs["X"], saida, vetor("MULTIPLY", escura, (0.85, 0.85, 0.85)))
    contorno_luz = degrau(conta("SUBTRACT", 1.0, vetor("DOT_PRODUCT", normal, olho)), 0.58, 0.72)
    saida = vetor("ADD", saida, vetor("MULTIPLY", cor(borda), tres(contorno_luz)))
    brilho = dados.get("gloss", "#000000")
    if brilho != "#000000":
        meio = vetor("NORMALIZE", vetor("ADD", olho, LUZ), olho)
        ponto = conta("MULTIPLY", degrau(vetor("DOT_PRODUCT", normal, meio), 0.93, 0.97), aceso)
        saida = vetor("ADD", saida, vetor("MULTIPLY", cor(brilho), tres(ponto)))
    saida = vetor("ADD", saida, cor(dados["emission"]))

    emissao = no("ShaderNodeEmission")
    ligar(saida, emissao.inputs["Color"])
    fim = no("ShaderNodeOutputMaterial")
    ligar(emissao.outputs[0], fim.inputs["Surface"])
    mat.use_backface_culling = True

    if dados["name"] == "halo_mao":
        # Halo aditivo: some nas bordas e não esconde o que está atrás.
        vidro = no("ShaderNodeBsdfTransparent")
        soma = no("ShaderNodeAddShader")
        forca = conta("MULTIPLY", conta("POWER", vetor("DOT_PRODUCT", normal, olho), 2.6), 0.6)
        ligar(forca, emissao.inputs["Strength"])
        ligar(vidro.outputs[0], soma.inputs[0])
        ligar(emissao.outputs[0], soma.inputs[1])
        ligar(soma.outputs[0], fim.inputs["Surface"])
        mat.surface_render_method = "BLENDED"
    return mat


def renderizar(nome, esqueleto, obj, materiais, pasta, destino, enquadrar, escala):
    cena = bpy.context.scene
    cena.render.engine = "BLENDER_EEVEE"
    cena.view_settings.view_transform = "Standard"
    cena.render.resolution_x, cena.render.resolution_y = 720, 960
    mundo = bpy.data.worlds.new("fundo")
    cena.world = mundo
    mundo.use_nodes = True
    fundo = mundo.node_tree.nodes["Background"]
    fundo.inputs["Color"].default_value = hex_rgba("#3f5f74")
    fundo.inputs["Strength"].default_value = 1.0

    com_sombra = "Sombra" in obj.data.color_attributes
    for i, dados in enumerate(materiais):
        obj.data.materials[i] = material(dados, pasta, dados.get("rim", "#203040"), com_sombra)

    # Contorno: casca invertida preta, como o segundo passe do shader.
    preto = bpy.data.materials.new("contorno")
    preto.use_nodes = True
    nos = preto.node_tree.nodes
    nos.clear()
    emissao = nos.new("ShaderNodeEmission")
    emissao.inputs["Color"].default_value = hex_rgba("#08050d")
    fim = nos.new("ShaderNodeOutputMaterial")
    preto.node_tree.links.new(emissao.outputs[0], fim.inputs["Surface"])
    preto.use_backface_culling = True

    sem = [i for i, d in enumerate(materiais) if d.get("outline", 0) < 0]
    casca = obj.copy()
    casca.data = obj.data.copy()
    casca.name = "casca"
    cena.collection.objects.link(casca)
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(casca.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index in sem], context="FACES")
    bm.normal_update()
    normais = [v.normal.copy() for v in bm.verts]
    for v, n in zip(bm.verts, normais):
        v.co += n * 0.0055
    bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bm.to_mesh(casca.data)
    bm.free()
    casca.data.materials.clear()
    casca.data.materials.append(preto)
    for face in casca.data.polygons:
        face.material_index = 0

    camera = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    camera.data.lens = 70
    cena.collection.objects.link(camera)
    cena.camera = camera
    distancia, foco = enquadrar
    vistas = [("frente", 0, 1, "Idle", distancia, foco), ("lado", 38, 1, "Idle", distancia, foco),
              ("golpe", 55, 11, "Attack", distancia, foco), ("costas", 180, 1, "Idle", distancia, foco),
              ("rosto", 8, 1, "Idle", distancia * 0.42, foco + 0.45)]
    # PREVIA_POSES="Run:1,Special:29" acrescenta quadros de outras animações para conferir a malha.
    for pose in filter(None, os.environ.get("PREVIA_POSES", "").split(",")):
        acao, quadro = pose.split(":")
        vistas.append((f"pose_{acao}{quadro}", 42, int(quadro), acao, distancia, foco))
    for rotulo, graus, quadro, acao, dist, alvo in vistas:
        esqueleto.animation_data.action = bpy.data.actions[acao]
        cena.frame_set(quadro)
        a = math.radians(graus)
        camera.location = V(math.sin(a) * dist, -math.cos(a) * dist, alvo + 0.12)
        camera.rotation_euler = (V(0, 0, alvo) - camera.location).to_track_quat("-Z", "Y").to_euler()
        cena.render.filepath = os.path.join(destino, f"{nome}_{rotulo}.png")
        bpy.ops.render.render(write_still=True)
    esqueleto.animation_data.action = None
