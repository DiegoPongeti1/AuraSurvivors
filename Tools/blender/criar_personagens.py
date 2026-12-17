"""Modela, rigga e anima os personagens originais e exporta FBX para a Unity.

Uso: blender --background --factory-startup --python criar_personagens.py -- <pasta_do_projeto> [pasta_previas [nomes]]

O personagem olha para -Y, Z é para cima e o lado esquerdo dele é +X.
"""
import json
import math
import os
import sys

import bpy
from mathutils import Euler, Quaternion, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bonk
import previa_toon
from malha import Malha, V, mistura

ARGS = sys.argv[sys.argv.index("--") + 1:]
PROJETO = ARGS[0]
PREVIAS = ARGS[1] if len(ARGS) > 1 else None
SAIDA = os.path.join(PROJETO, "Assets", "Models", "Characters")


# ---------------------------------------------------------------- esqueleto

# Alturas e afastamentos das juntas do corpo adulto; um personagem pode trocar o que quiser.
MEDIDAS = {
    "quadril": 0.98, "coluna": 1.09, "peito": 1.27, "pescoco": 1.52, "cabeca": 1.62, "topo": 1.88,
    "ombro_z": 1.45, "cotovelo_z": 1.18, "pulso_z": 0.92, "mao_z": 0.80,
    "cotovelo_x": 0.11, "pulso_x": 0.19, "mao_x": 0.22,
    "quadril_x": 0.12, "joelho_x": 0.14, "joelho_z": 0.54, "tornozelo_x": 0.16, "tornozelo_z": 0.11,
    "pe_y": -0.17, "pe_z": 0.04,
    "cabelo_de": (0, 0.10, 1.80), "cabelo_ate": (0, 0.24, 1.50),
}


def ossos(cfg):
    lx = cfg["ombro"]
    d = dict(MEDIDAS, **cfg.get("medidas", {}))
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
        cotovelo = V(s * (lx + d["cotovelo_x"]), 0, d["cotovelo_z"])
        pulso = V(s * (lx + d["pulso_x"]), 0, d["pulso_z"])
        quadril = V(s * d["quadril_x"], 0, d["quadril"])
        joelho = V(s * d["joelho_x"], 0, d["joelho_z"])
        tornozelo = V(s * d["tornozelo_x"], 0, d["tornozelo_z"])
        lista += [
            ("upperarm." + lado, "chest", ombro, cotovelo),
            ("forearm." + lado, "upperarm." + lado, cotovelo, pulso),
            ("hand." + lado, "forearm." + lado, pulso, V(s * (lx + d["mao_x"]), 0, d["mao_z"])),
            ("thigh." + lado, "hips", quadril, joelho),
            ("shin." + lado, "thigh." + lado, joelho, tornozelo),
            ("foot." + lado, "shin." + lado, tornozelo, V(s * d["tornozelo_x"], d["pe_y"], d["pe_z"])),
        ]
    if "orbe" in cfg:
        lista.append(("orbe", "hand.R", V(*cfg["orbe"]), V(*cfg["orbe"]) + V(0, 0, 0.06)))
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


# ---------------------------------------------------------------- corpo

def corpo(m, cfg):
    g = cfg["grossura"]
    lx = cfg["ombro"]
    tl = cfg["tronco"]
    mat_tronco = cfg["mat_tronco"]

    # Tronco em formato de V.
    m.tubo([
        (V(0, 0, 0.93), 0.155 * g, 0.110 * g, {"hips": 1}),
        (V(0, 0, 1.02), 0.162 * g, 0.115 * g, {"hips": 1}),
        (V(0, 0, 1.10), 0.142 * g, 0.100 * g, mistura("hips", "spine", 0.7)),
        (V(0, 0, 1.20), 0.160 * tl, 0.112 * g, {"spine": 1}),
        (V(0, -0.005, 1.30), 0.205 * tl, 0.140 * g, mistura("spine", "chest", 0.6)),
        (V(0, -0.012, 1.40), 0.250 * tl, 0.158 * g, {"chest": 1}),
        (V(0, -0.006, 1.47), 0.245 * tl, 0.140 * g, {"chest": 1}),
        (V(0, 0.004, 1.52), 0.170 * tl, 0.105 * g, {"chest": 1}),
        (V(0, 0.006, 1.56), 0.080 * g, 0.075 * g, mistura("chest", "neck", 0.5)),
    ], mat_tronco, 24)

    # Peitorais e abdômen dão volume ao tronco.
    for s in (1, -1):
        m.elipsoide(V(s * 0.095 * tl, -0.105 * g, 1.395), (0.105 * tl, 0.060, 0.070), mat_tronco, {"chest": 1})
        for k, z in enumerate((1.27, 1.20, 1.13)):
            m.elipsoide(V(s * 0.038, -0.098 * g - 0.012 * (2 - k), z), (0.040, 0.030, 0.033), mat_tronco, {"spine": 1})

    # Pescoço e cabeça.
    m.tubo([
        (V(0, 0.008, 1.50), 0.078 * g, 0.072 * g, {"chest": 1}),
        (V(0, 0.005, 1.58), 0.066 * g, 0.064 * g, {"neck": 1}),
        (V(0, 0.000, 1.66), 0.064 * g, 0.062 * g, {"head": 1}),
    ], "pele")

    def queixo(p):
        # Afina a metade de baixo do rosto e puxa o queixo para a frente.
        if p.z < 0:
            t = min(-p.z / 0.14, 1.0)
            p.x *= 1 - 0.42 * t * t
            p.y = p.y * (1 - 0.25 * t) - 0.018 * t
        return p

    cabeca = {"head": 1}
    m.elipsoide(V(0, -0.005, 1.735), (0.108, 0.118, 0.140), "pele", cabeca, seg=28, pilhas=20, molde=queixo)
    for s in (1, -1):
        m.elipsoide(V(s * 0.108, 0.005, 1.725), (0.018, 0.028, 0.040), "pele", cabeca)
        # Olhos semicerrados, íris e sobrancelha inclinada (expressão de luta).
        m.elipsoide(V(s * 0.043, -0.112, 1.745), (0.026, 0.008, 0.013), "olho", cabeca, rot=(0, -s * 10, s * 14))
        m.elipsoide(V(s * 0.040, -0.120, 1.744), (0.010, 0.004, 0.012), "iris", cabeca)
        m.elipsoide(V(s * 0.046, -0.116, 1.772), (0.040, 0.012, 0.010), "sobrancelha", cabeca,
                    rot=(0, -s * 22, s * 14), expoente=0.6)
    m.elipsoide(V(0, -0.121, 1.708), (0.014, 0.020, 0.028), "pele", cabeca)
    m.elipsoide(V(0, -0.106, 1.662), (0.030, 0.008, 0.005), "boca", cabeca)

    for lado, s in (("L", 1), ("R", -1)):
        ombro, cotovelo, pulso = V(s * lx, 0, 1.45), V(s * (lx + 0.11), 0, 1.18), V(s * (lx + 0.19), 0, 0.92)
        sup, ant, mao = "upperarm." + lado, "forearm." + lado, "hand." + lado
        m.elipsoide(ombro + V(s * 0.012, 0, -0.005), (0.098 * g, 0.092 * g, 0.092 * g), "pele", mistura("chest", sup, 0.75))
        m.tubo([
            (ombro, 0.072 * g, 0.072 * g, mistura("chest", sup, 0.8)),
            (ombro.lerp(cotovelo, 0.25), 0.076 * g, 0.076 * g, {sup: 1}),
            (ombro.lerp(cotovelo, 0.55), 0.084 * g, 0.088 * g, {sup: 1}),
            (ombro.lerp(cotovelo, 0.82), 0.062 * g, 0.064 * g, {sup: 1}),
            (cotovelo, 0.056 * g, 0.058 * g, mistura(sup, ant, 0.5)),
            (cotovelo.lerp(pulso, 0.22), 0.073 * g, 0.070 * g, {ant: 1}),
            (cotovelo.lerp(pulso, 0.55), 0.062 * g, 0.058 * g, {ant: 1}),
            (pulso, 0.042 * g, 0.038 * g, mistura(ant, mao, 0.5)),
        ], "pele", 18)
        m.elipsoide(pulso + V(s * 0.02, -0.005, -0.065), (0.050 * g, 0.058 * g, 0.066 * g), "pele", {mao: 1}, expoente=0.62)
        m.elipsoide(pulso + V(-s * 0.022, -0.040, -0.055), (0.020, 0.025, 0.035), "pele", {mao: 1})

        quadril, joelho, tornozelo = V(s * 0.12, 0, 0.98), V(s * 0.14, 0, 0.54), V(s * 0.16, 0, 0.11)
        coxa, canela, pe = "thigh." + lado, "shin." + lado, "foot." + lado
        c = cfg["calca"]
        m.tubo([
            (quadril + V(0, 0, 0.03), 0.105 * c, 0.108 * c, mistura("hips", coxa, 0.4)),
            (quadril.lerp(joelho, 0.2), 0.110 * c, 0.115 * c, {coxa: 1}),
            (quadril.lerp(joelho, 0.55), 0.100 * c, 0.104 * c, {coxa: 1}),
            (quadril.lerp(joelho, 0.88), 0.077 * c, 0.080 * c, {coxa: 1}),
            (joelho, 0.074 * c, 0.078 * c, mistura(coxa, canela, 0.5)),
            (joelho.lerp(tornozelo, 0.2), 0.086 * c, 0.092 * c, {canela: 1}),
            (joelho.lerp(tornozelo, 0.55), 0.080 * c, 0.084 * c, {canela: 1}),
            (joelho.lerp(tornozelo, 0.82), 0.052 * c, 0.055 * c, {canela: 1}),
        ], "calca", 18)
        m.tubo([
            (joelho.lerp(tornozelo, 0.62), 0.082 * g, 0.086 * g, {canela: 1}),
            (joelho.lerp(tornozelo, 0.68), 0.070 * g, 0.074 * g, {canela: 1}),
            (tornozelo, 0.060 * g, 0.064 * g, mistura(canela, pe, 0.5)),
            (tornozelo + V(0, 0, -0.06), 0.062 * g, 0.066 * g, {pe: 1}),
        ], "bota", 18)
        m.elipsoide(V(s * 0.16, -0.060, 0.052), (0.072 * g, 0.140 * g, 0.052), "bota", {pe: 1}, expoente=0.7)
        m.elipsoide(V(s * 0.16, -0.055, 0.012), (0.078 * g, 0.148 * g, 0.014), "detalhe", {pe: 1}, expoente=0.5)

    # Cintura.
    m.tubo([
        (V(0, 0, 0.965), 0.172 * g, 0.125 * g, {"hips": 1}),
        (V(0, 0, 1.000), 0.180 * g, 0.132 * g, {"hips": 1}),
        (V(0, 0, 1.065), 0.165 * g, 0.119 * g, {"hips": 1}),
    ], "faixa", 24)


def traje_kael(m, cfg):
    cabeca = {"head": 1}
    # Colete cruzado: duas abas diagonais sobre o peito.
    for s in (1, -1):
        m.tubo([
            (V(s * 0.230, -0.090, 1.500), 0.052, 0.022, {"chest": 1}),
            (V(s * 0.130, -0.168, 1.420), 0.070, 0.020, {"chest": 1}),
            (V(s * 0.040, -0.165, 1.290), 0.060, 0.018, mistura("chest", "spine", 0.5)),
            (V(-s * 0.075, -0.128, 1.100), 0.040, 0.016, mistura("hips", "spine", 0.6)),
        ], "roupa", 14)
    m.tubo([
        (V(0, 0.010, 1.06), 0.150, 0.110, {"spine": 1}),
        (V(0, 0.022, 1.28), 0.205, 0.135, mistura("spine", "chest", 0.6)),
        (V(0, 0.026, 1.45), 0.245, 0.135, {"chest": 1}),
        (V(0, 0.020, 1.52), 0.165, 0.100, {"chest": 1}),
    ], "roupa", 24)
    # Pontas da faixa e braçadeiras.
    for s, fim in ((1, 0.58), (-1, 0.66)):
        m.tubo([
            (V(0.10 + s * 0.02, -0.125, 0.99), 0.035, 0.012, {"hips": 1}),
            (V(0.12 + s * 0.05, -0.155, 0.80), 0.042, 0.010, {"hips": 1}),
            (V(0.13 + s * 0.09, -0.150, fim), 0.030, 0.008, {"hips": 1}),
        ], "faixa", 10)
    lx = cfg["ombro"]
    for lado, s in (("L", 1), ("R", -1)):
        cotovelo, pulso = V(s * (lx + 0.11), 0, 1.18), V(s * (lx + 0.19), 0, 0.92)
        ant = {"forearm." + lado: 1}
        m.tubo([
            (cotovelo.lerp(pulso, 0.45), 0.074, 0.071, ant),
            (cotovelo.lerp(pulso, 0.75), 0.060, 0.056, ant),
            (cotovelo.lerp(pulso, 1.00), 0.052, 0.048, ant),
        ], "faixa", 18)

    # Cabelo branco: calota, franja e rabo de cavalo longo.
    m.elipsoide(V(0, 0.018, 1.790), (0.122, 0.128, 0.108), "cabelo", cabeca, rot=(-14, 0, 0), seg=28)
    for x, z, comprimento in ((-0.085, 1.835, 0.13), (-0.035, 1.865, 0.17), (0.030, 1.868, 0.15), (0.082, 1.832, 0.12)):
        base = V(x * 0.8, -0.070, z)
        m.mecha(base, V(x * 1.5, -0.165, z + 0.010), V(x * 1.9, -0.145, z - comprimento), 0.040, "cabelo", cabeca)
    for s in (1, -1):
        m.mecha(V(s * 0.100, -0.040, 1.800), V(s * 0.155, -0.070, 1.700), V(s * 0.125, -0.085, 1.560), 0.032, "cabelo", cabeca)
    m.elipsoide(V(0, 0.125, 1.820), (0.050, 0.045, 0.050), "faixa", cabeca)
    rabo = {"head": 0.35, "hair": 0.65}
    for x, fim_z, fim_x in ((0.00, 1.14, 0.02), (0.03, 1.28, 0.11), (-0.03, 1.24, -0.10)):
        m.mecha(V(x, 0.135, 1.825), V(x * 3, 0.400, 1.760), V(fim_x, 0.230, fim_z), 0.075, "cabelo", rabo, 0.55)


def traje_vargo(m, cfg):
    cabeca = {"head": 1}
    lx = cfg["ombro"]
    # Correia diagonal com medalhão de magma.
    m.tubo([
        (V(0.245, -0.095, 1.510), 0.045, 0.022, {"chest": 1}),
        (V(0.110, -0.205, 1.405), 0.048, 0.022, {"chest": 1}),
        (V(-0.020, -0.182, 1.280), 0.048, 0.022, mistura("chest", "spine", 0.5)),
        (V(-0.165, -0.118, 1.075), 0.044, 0.020, mistura("hips", "spine", 0.5)),
    ], "couro", 12)
    m.tubo([
        (V(0.250, -0.040, 1.545), 0.045, 0.022, {"chest": 1}),
        (V(0.180, 0.205, 1.440), 0.048, 0.022, {"chest": 1}),
        (V(-0.165, 0.160, 1.070), 0.044, 0.020, mistura("hips", "spine", 0.5)),
    ], "couro", 12)
    m.elipsoide(V(0.085, -0.222, 1.385), (0.046, 0.018, 0.046), "detalhe", {"chest": 1})
    m.elipsoide(V(0.085, -0.236, 1.385), (0.024, 0.012, 0.024), "magma", {"chest": 1})

    # Saiote longo na frente e atrás.
    for y, fim in ((-1, 0.50), (1, 0.58)):
        m.tubo([
            (V(0, y * 0.145, 1.000), 0.105, 0.022, {"hips": 1}),
            (V(0, y * 0.185, 0.780), 0.112, 0.018, {"hips": 1}),
            (V(0, y * 0.180, fim), 0.092, 0.012, {"hips": 1}),
        ], "roupa", 12)
    m.elipsoide(V(0, -0.175, 1.015), (0.062, 0.022, 0.055), "detalhe", {"hips": 1}, expoente=0.7)

    # Manoplas enormes de pedra com veios de magma.
    for lado, s in (("L", 1), ("R", -1)):
        cotovelo, pulso = V(s * (lx + 0.11), 0, 1.18), V(s * (lx + 0.19), 0, 0.92)
        ant, mao = {"forearm." + lado: 1}, {"hand." + lado: 1}
        m.tubo([
            (cotovelo.lerp(pulso, 0.28), 0.092, 0.090, ant),
            (cotovelo.lerp(pulso, 0.42), 0.112, 0.108, ant),
            (cotovelo.lerp(pulso, 0.98), 0.092, 0.088, ant),
        ], "pedra", 10)
        for t in (0.50, 0.86):
            m.tubo([
                (cotovelo.lerp(pulso, t - 0.025), 0.116, 0.112, ant),
                (cotovelo.lerp(pulso, t + 0.025), 0.116, 0.112, ant),
            ], "magma", 10)
        punho = pulso + V(s * 0.03, -0.01, -0.085)
        m.elipsoide(punho, (0.092, 0.100, 0.096), "pedra", mao, expoente=0.45, seg=16, pilhas=10)
        for k in (-1, 0, 1):
            m.elipsoide(punho + V(k * 0.045, -0.095, -0.025), (0.018, 0.018, 0.035), "magma", mao, expoente=0.6)
        m.elipsoide(V(s * (lx + 0.03), 0, 1.525), (0.105, 0.110, 0.052), "pedra",
                    mistura("chest", "upperarm." + lado, 0.6), rot=(0, s * 28, 0), expoente=0.6)

    # Cabeça raspada, crista e barba ruivas.
    for i in range(7):
        t = i / 6
        ang = math.radians(-50 + 150 * t)
        base = V(0, math.sin(ang) * 0.105, 1.735 + math.cos(ang) * 0.128)
        fora = V(0, math.sin(ang), math.cos(ang))
        altura = 0.085 + 0.055 * math.sin(math.pi * t)
        m.mecha(base, base + fora * altura * 0.7 + V(0, 0.02, 0.01), base + fora * altura + V(0, 0.07, 0.01),
                0.042, "cabelo", cabeca, 0.55)
    m.elipsoide(V(0, -0.075, 1.635), (0.082, 0.060, 0.060), "cabelo", cabeca)
    for x, z in ((-0.070, 1.500), (-0.035, 1.455), (0.0, 1.430), (0.035, 1.455), (0.070, 1.500)):
        m.mecha(V(x, -0.090, 1.640), V(x * 1.4, -0.165, 1.570), V(x * 0.9, -0.150, z), 0.036, "cabelo", cabeca)
    for s in (1, -1):
        m.mecha(V(0, -0.120, 1.685), V(s * 0.065, -0.135, 1.690), V(s * 0.105, -0.105, 1.625), 0.020, "cabelo", cabeca)
        m.mecha(V(s * 0.095, -0.040, 1.720), V(s * 0.115, -0.070, 1.660), V(s * 0.060, -0.100, 1.610), 0.030, "cabelo", cabeca)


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

    # Parado: a guarda (ou a pose própria do personagem) respirando.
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
    # Animações próprias do personagem (ex.: a onda de energia do Bonk).
    for nome, criar in cfg.get("extras", {}).items():
        anim[nome] = criar(pose, g)
    return anim


def animar(esqueleto, cfg):
    esqueleto.animation_data_create()
    bases = {b.name: b.bone.matrix_local.to_quaternion() for b in esqueleto.pose.bones}
    # Quem tem perna curta agacha e avança menos.
    alcance = cfg.get("alcance", 1.0)
    for nome, quadros in animacoes(cfg).items():
        acao = bpy.data.actions.new(nome)
        acao.use_fake_user = True
        esqueleto.animation_data.action = acao
        anteriores = {}
        correcao = cfg.get("correcoes", {}).get(nome, {})
        for quadro, p in quadros:
            # O primeiro e o último quadro ficam iguais à guarda, para emendar com as outras animações.
            meio_da_acao = quadros[0][0] < quadro < quadros[-1][0]
            for osso in esqueleto.pose.bones:
                base = bases[osso.name]
                ang = p.get(osso.name, (0, 0, 0))
                if meio_da_acao and osso.name in correcao:
                    ang = [a + c for a, c in zip(ang, correcao[osso.name])]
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
                if osso.name == "orbe":
                    osso.scale = (1.0 if nome == "Idle" else 0.001,) * 3
                    osso.keyframe_insert("scale", frame=quadro)
    for osso in esqueleto.pose.bones:
        osso.rotation_quaternion = Quaternion()
        osso.location = (0, 0, 0)
        osso.scale = (1, 1, 1)


# ---------------------------------------------------------------- personagens

def mat(nome, cor, sombra="#8a7ba8", emissao="#000000"):
    return {"name": nome, "color": cor, "shade": sombra, "emission": emissao}


PERSONAGENS = {
    "Kael": {
        "cfg": {"ombro": 0.265, "grossura": 1.0, "tronco": 1.0, "calca": 1.12, "escala": 1.0, "mat_tronco": "pele"},
        "traje": traje_kael,
        "materiais": [
            mat("pele", "#c98d63", "#b07a86"), mat("olho", "#f4f6ff"), mat("iris", "#19c7b5", emissao="#0a4f48"),
            mat("sobrancelha", "#d9dde8"), mat("boca", "#6e3530"), mat("cabelo", "#eef1fa", "#8f9ac8"),
            mat("roupa", "#12807a", "#56669a"), mat("calca", "#232742", "#6a6490"), mat("faixa", "#e8b84a", "#b07a70"),
            mat("bota", "#3a2a3c", "#6a6490"), mat("detalhe", "#e8b84a", "#b07a70"),
        ],
    },
    "Vargo": {
        "cfg": {"ombro": 0.335, "grossura": 1.22, "tronco": 1.28, "calca": 1.20, "escala": 1.07, "mat_tronco": "pele"},
        "traje": traje_vargo,
        "materiais": [
            mat("pele", "#a8664a", "#a06c80"), mat("olho", "#f7efe4"), mat("iris", "#ff8a1f", emissao="#8a3200"),
            mat("sobrancelha", "#8f2413"), mat("boca", "#4a201c"), mat("cabelo", "#c23a18", "#8c4a70"),
            mat("roupa", "#6b1526", "#70527e"), mat("calca", "#1d1a22", "#6a6080"), mat("faixa", "#8a5a22", "#8a6478"),
            mat("bota", "#2a2228", "#6a6080"), mat("detalhe", "#c9962f", "#a06c70"), mat("couro", "#4a2c1e", "#806078"),
            mat("pedra", "#4b4754", "#5e567c"), mat("magma", "#ff7a18", "#ffffff", "#e0480a"),
        ],
    },
    "Bonk": {"cfg": bonk.CFG, "construir": bonk.construir, "materiais": bonk.MATERIAIS},
}

def construir(nome, dados):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 30
    cfg = dados["cfg"]
    os.makedirs(SAIDA, exist_ok=True)
    malha = Malha(dados["materiais"])
    if "construir" in dados:
        dados["construir"](malha, SAIDA)
    else:
        corpo(malha, cfg)
        dados["traje"](malha, cfg)

    esqueleto = criar_esqueleto(nome + "Rig", cfg)
    obj = malha.criar_objeto(nome + "Mesh")
    if "construir" in dados:
        bonk.acabar(obj)
    obj.parent = esqueleto
    obj.modifiers.new("Esqueleto", "ARMATURE").object = esqueleto
    animar(esqueleto, cfg)

    esqueleto.animation_data.action = None
    for osso in esqueleto.pose.bones:
        osso.rotation_quaternion = Quaternion()
        osso.location = (0, 0, 0)
    esqueleto.scale = (cfg["escala"],) * 3

    bpy.ops.export_scene.fbx(
        filepath=os.path.join(SAIDA, nome + ".fbx"),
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
    with open(os.path.join(SAIDA, nome + ".materiais.json"), "w", encoding="utf-8") as arquivo:
        json.dump({"materials": dados["materiais"]}, arquivo, indent=2)
    print(f"PERSONAGEM {nome}: {len(malha.verts)} vertices, {len(malha.faces)} faces")

    # As prévias vêm depois da exportação porque trocam os materiais do objeto.
    if PREVIAS:
        previa_toon.renderizar(nome, esqueleto, obj, dados["materiais"], SAIDA, PREVIAS,
                               cfg.get("previa", (4.6, 1.02)), cfg["escala"])


# Um terceiro argumento ("Bonk" ou "Kael,Vargo") refaz só esses personagens.
APENAS = ARGS[2].split(",") if len(ARGS) > 2 else list(PERSONAGENS)
for nome_personagem in APENAS:
    construir(nome_personagem, PERSONAGENS[nome_personagem])
