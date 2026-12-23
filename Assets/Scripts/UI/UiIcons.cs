using System;
using System.Collections.Generic;
using UnityEngine;

namespace AuraSurvivors.UI
{
    /// <summary>
    /// Ícones brancos dos golpes, atributos e placares, desenhados por código com formas simples
    /// (círculos, traços e polígonos); a cor vem do Image. Cada um é criado no primeiro uso.
    /// </summary>
    public static class UiIcons
    {
        private const int Size = 128;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        public static Sprite Get(string name)
        {
            if (name == null || !Shapes.TryGetValue(name, out Func<Vector2, float> shape)) shape = Shapes["estrela"];
            string key = name ?? "";
            if (Cache.TryGetValue(key, out Sprite made) && made != null) return made;
            return Cache[key] = ProceduralArt.Make(Size, Size, (x, y) =>
            {
                float distance = shape(new Vector2(x * 2f - 1f, y * 2f - 1f) * 1.08f);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - distance * Size * 0.5f / 1.08f));
            });
        }

        // ------------------------------------------------------------ formas: negativo é dentro

        private static float Circle(Vector2 p, float x, float y, float radius) =>
            Mathf.Sqrt((p.x - x) * (p.x - x) + (p.y - y) * (p.y - y)) - radius;

        private static float Ring(Vector2 p, float x, float y, float radius, float half) =>
            Mathf.Abs(Circle(p, x, y, radius)) - half;

        private static float Line(Vector2 p, float ax, float ay, float bx, float by, float half)
        {
            var a = new Vector2(ax, ay);
            Vector2 along = new Vector2(bx, by) - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, along) / along.sqrMagnitude);
            return (p - a - along * t).magnitude - half;
        }

        private static float Poly(Vector2 p, params float[] xy)
        {
            int count = xy.Length / 2;
            float nearest = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                var a = new Vector2(xy[i * 2], xy[i * 2 + 1]);
                var b = new Vector2(xy[j * 2], xy[j * 2 + 1]);
                Vector2 edge = b - a;
                nearest = Mathf.Min(nearest, (p - a - edge * Mathf.Clamp01(Vector2.Dot(p - a, edge) / edge.sqrMagnitude)).magnitude);
                if (a.y > p.y != b.y > p.y && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside ? -nearest : nearest;
        }

        private static float Join(params float[] parts) => Mathf.Min(parts);

        private static float Cut(float from, float with) => Mathf.Max(from, -with);

        private static Vector2 Turn(Vector2 p, float degrees)
        {
            float a = degrees * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(p.x * c + p.y * s, p.y * c - p.x * s);
        }

        /// <summary>Só a parte do anel entre dois ângulos.</summary>
        private static float Arc(Vector2 p, float radius, float half, float from, float to)
        {
            float angle = Mathf.Repeat(Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg - from, 360f), length = to - from;
            if (angle <= length) return Ring(p, 0f, 0f, radius, half);
            float a = from * Mathf.Deg2Rad, b = to * Mathf.Deg2Rad;
            return Mathf.Min(Circle(p, Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, half),
                Circle(p, Mathf.Cos(b) * radius, Mathf.Sin(b) * radius, half));
        }

        private static float BoltShape(Vector2 p) =>
            Poly(p, 0.18f, 0.95f, -0.42f, -0.08f, -0.04f, -0.08f, -0.2f, -0.95f, 0.46f, 0.18f, 0.06f, 0.18f, 0.46f, 0.95f);

        private static float FlameShape(Vector2 p)
        {
            // Gota com a ponta para cima e uma labareda menor ao lado.
            float body = Join(Circle(p, 0f, -0.32f, 0.54f), Poly(p, -0.50f, -0.14f, -0.22f, 0.42f, 0.10f, 0.96f, 0.22f, 0.40f, 0.51f, -0.14f));
            float side = Join(Circle(p, -0.38f, -0.20f, 0.26f), Poly(p, -0.64f, -0.18f, -0.52f, 0.44f, -0.16f, -0.02f));
            return Join(body, side);
        }

        private static float HeartShape(Vector2 p) =>
            Join(Circle(p, -0.38f, 0.28f, 0.42f), Circle(p, 0.38f, 0.28f, 0.42f),
                Poly(p, -0.755f, 0.10f, 0f, -0.86f, 0.755f, 0.10f, 0.3f, 0.5f, 0f, 0.28f, -0.3f, 0.5f));

        private static float ShieldShape(Vector2 p) =>
            Poly(p, 0f, 0.92f, 0.36f, 0.74f, 0.74f, 0.66f, 0.72f, 0.02f, 0.52f, -0.44f, 0f, -0.92f,
                -0.52f, -0.44f, -0.72f, 0.02f, -0.74f, 0.66f, -0.36f, 0.74f);

        private static float CrystalShape(Vector2 p, float x, float y, float width, float height, float tilt)
        {
            Vector2 q = Turn(p - new Vector2(x, y), tilt);
            return Poly(q, 0f, height, width, height * 0.45f, width * 0.7f, -height, -width * 0.7f, -height, -width, height * 0.45f);
        }

        private static float SnowShape(Vector2 p, float reach, float half)
        {
            float best = float.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                Vector2 q = Turn(p, i * 60f);
                q.x = Mathf.Abs(q.x);
                best = Mathf.Min(best, Line(q, 0f, 0f, reach, 0f, half));
                q.y = Mathf.Abs(q.y);
                best = Mathf.Min(best, Line(q, reach * 0.56f, 0f, reach * 0.84f, reach * 0.27f, half * 0.85f));
            }
            return best;
        }

        private static float SkullShape(Vector2 p)
        {
            float head = Join(Circle(p, 0f, 0.16f, 0.66f), Poly(p, -0.38f, -0.30f, -0.38f, -0.78f, 0.38f, -0.78f, 0.38f, -0.30f));
            head = Cut(head, Circle(p, -0.28f, 0.10f, 0.19f));
            head = Cut(head, Circle(p, 0.28f, 0.10f, 0.19f));
            head = Cut(head, Poly(p, 0f, -0.10f, 0.11f, -0.32f, -0.11f, -0.32f));
            head = Cut(head, Line(p, -0.14f, -0.60f, -0.14f, -0.9f, 0.035f));
            return Cut(head, Line(p, 0.14f, -0.60f, 0.14f, -0.9f, 0.035f));
        }

        private static readonly Dictionary<string, Func<Vector2, float>> Shapes = new Dictionary<string, Func<Vector2, float>>
        {
            // ---------------------------------------------------- golpes
            // Esfera com o raio vazado e dois arcos girando.
            { "Kael_0", p => Join(Cut(Circle(p, 0f, 0f, 0.56f), BoltShape(p * 2f) / 2f), Arc(p, 0.84f, 0.06f, 20f, 130f), Arc(p, 0.84f, 0.06f, 200f, 310f)) },
            // Raio em disparada, com o rastro atrás.
            { "Kael_1", p => Join(BoltShape(Turn((p - new Vector2(0.3f, 0f)) * 1.12f, -14f)) / 1.12f,
                Line(p, -0.92f, 0.44f, -0.34f, 0.44f, 0.07f), Line(p, -0.80f, 0.02f, -0.40f, 0.02f, 0.07f), Line(p, -0.95f, -0.42f, -0.46f, -0.42f, 0.07f)) },
            // Nuvem com raios.
            { "Kael_2", p => Join(Circle(p, -0.42f, 0.36f, 0.32f), Circle(p, 0.02f, 0.52f, 0.40f), Circle(p, 0.48f, 0.34f, 0.30f),
                Poly(p, -0.42f, 0.04f, 0.48f, 0.04f, 0.48f, 0.4f, -0.42f, 0.4f),
                BoltShape((p - new Vector2(-0.02f, -0.50f)) * 2.1f) / 2.1f,
                Line(p, -0.50f, -0.16f, -0.62f, -0.56f, 0.06f), Line(p, 0.54f, -0.16f, 0.42f, -0.56f, 0.06f)) },
            // Rocha derretida rachada, com labaredas em cima.
            { "Vargo_0", p => Join(Cut(Cut(Cut(Circle(p, 0f, -0.22f, 0.64f), Line(p, -0.1f, 0.3f, 0.08f, -0.1f, 0.05f)), Line(p, 0.08f, -0.1f, -0.2f, -0.6f, 0.05f)),
                    Line(p, 0.08f, -0.1f, 0.48f, -0.3f, 0.05f)),
                Poly(p, -0.46f, 0.36f, -0.36f, 0.92f, -0.14f, 0.50f), Poly(p, -0.10f, 0.50f, 0.10f, 0.98f, 0.24f, 0.46f), Poly(p, 0.28f, 0.42f, 0.52f, 0.80f, 0.52f, 0.26f)) },
            // Jorro em cone.
            { "Vargo_1", p => Join(Circle(p, -0.72f, -0.52f, 0.22f), Poly(p, -0.58f, -0.36f, -0.20f, 0.94f, 0.06f, 0.44f),
                Poly(p, -0.48f, -0.44f, 0.80f, 0.80f, 0.62f, 0.14f), Poly(p, -0.48f, -0.60f, 0.96f, -0.24f, 0.52f, -0.72f)) },
            // Escudo em chamas.
            { "Vargo_2", p => Join(Cut(ShieldShape(p), ShieldShape(p * 1.32f) / 1.32f), FlameShape((p - new Vector2(0.02f, 0.02f)) * 2.2f) / 2.2f) },
            // Bola que quica: a trajetória em saltos.
            { "Bonk_0", p => Join(Circle(p, 0.46f, 0.36f, 0.42f), Circle(p, -0.02f, -0.30f, 0.11f), Circle(p, -0.22f, -0.68f, 0.10f), Circle(p, -0.44f, -0.22f, 0.09f),
                Circle(p, -0.70f, -0.14f, 0.08f), Circle(p, -0.90f, -0.50f, 0.07f), Line(p, -0.6f, -0.88f, 0.4f, -0.88f, 0.04f)) },
            // Bastão girando.
            { "Bonk_1", p => Join(Line(p, -0.62f, -0.62f, 0.62f, 0.62f, 0.10f), Circle(p, -0.62f, -0.62f, 0.17f), Circle(p, 0.62f, 0.62f, 0.17f),
                Arc(p, 0.84f, 0.06f, 72f, 168f), Arc(p, 0.84f, 0.06f, 252f, 348f),
                Poly(p, 0.42f, 0.90f, 0.10f, 1.0f, 0.16f, 0.66f), Poly(p, -0.42f, -0.90f, -0.10f, -1.0f, -0.16f, -0.66f)) },
            // Esfera soltando o feixe.
            { "Bonk_2", p => Join(Circle(p, -0.52f, 0f, 0.42f), Poly(p, -0.5f, 0.24f, 0.98f, 0.40f, 0.98f, -0.40f, -0.5f, -0.24f),
                Line(p, -0.36f, 0.62f, 0.10f, 0.78f, 0.05f), Line(p, -0.36f, -0.62f, 0.10f, -0.78f, 0.05f), Line(p, 0.32f, 0.66f, 0.74f, 0.74f, 0.05f), Line(p, 0.32f, -0.66f, 0.74f, -0.74f, 0.05f)) },
            { "Iris_0", p => Join(Ring(p, 0f, 0f, 0.86f, 0.06f), SnowShape(p, 0.66f, 0.065f)) },
            // Tacape batendo e o gelo rompendo o chão.
            { "Iris_1", p => Join(Line(p, 0.86f, 0.90f, 0.34f, 0.36f, 0.09f), Line(p, 0.34f, 0.36f, 0.0f, 0.02f, 0.22f),
                CrystalShape(p, -0.62f, -0.48f, 0.15f, 0.40f, 28f), CrystalShape(p, -0.20f, -0.54f, 0.15f, 0.34f, 8f), CrystalShape(p, 0.24f, -0.56f, 0.14f, 0.30f, -12f), CrystalShape(p, 0.64f, -0.62f, 0.13f, 0.26f, -30f)) },
            // Redemoinho com flocos.
            { "Iris_2", p => Join(Arc(p, 0.86f, 0.07f, -30f, 130f), Arc(p, 0.56f, 0.07f, 150f, 330f), Arc(p, 0.28f, 0.07f, -40f, 160f),
                Arc(p, 0.86f, 0.05f, 190f, 250f), Circle(p, -0.66f, 0.62f, 0.09f), Circle(p, 0.62f, -0.62f, 0.09f), Circle(p, 0f, 0f, 0.08f)) },

            // ---------------------------------------------------- atributos
            // Espada.
            { "forca", p => { Vector2 q = Turn(p, -45f); return Join(Poly(q, 0f, 1.02f, 0.17f, 0.74f, 0.15f, -0.28f, -0.15f, -0.28f, -0.17f, 0.74f),
                Line(q, -0.40f, -0.36f, 0.40f, -0.36f, 0.09f), Line(q, 0f, -0.4f, 0f, -0.82f, 0.09f), Circle(q, 0f, -0.90f, 0.14f)); } },
            // Relógio com seta.
            { "folego", p => Join(Arc(p, 0.76f, 0.09f, 80f, 370f), Poly(p, 0.52f, 0.24f, 1.02f, 0.24f, 0.78f, 0.62f), Line(p, 0f, 0f, 0f, 0.42f, 0.08f), Line(p, 0f, 0f, 0.28f, -0.16f, 0.08f)) },
            // Setas para fora.
            { "alcance", p => { Vector2 q = Turn(p, 45f); q = new Vector2(Mathf.Abs(q.x), Mathf.Abs(q.y)); if (q.y > q.x) q = new Vector2(q.y, q.x);
                return Join(Circle(p, 0f, 0f, 0.2f), Line(q, 0.40f, 0f, 0.70f, 0f, 0.09f), Poly(q, 0.62f, 0.27f, 1.0f, 0f, 0.62f, -0.27f)); } },
            // Mira.
            { "precisao", p => { Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)); if (q.y > q.x) q = new Vector2(q.y, q.x);
                return Join(Ring(p, 0f, 0f, 0.62f, 0.07f), Line(q, 0.40f, 0f, 0.96f, 0f, 0.06f), Circle(p, 0f, 0f, 0.13f)); } },
            // Setas duplas.
            { "pes", p => Join(Poly(p, -0.86f, 0.72f, -0.42f, 0.72f, 0.12f, 0f, -0.42f, -0.72f, -0.86f, -0.72f, -0.34f, 0f),
                Poly(p, 0f, 0.72f, 0.44f, 0.72f, 0.98f, 0f, 0.44f, -0.72f, 0f, -0.72f, 0.52f, 0f)) },
            { "vigor", HeartShape },
            { "casca", p => Cut(ShieldShape(p), Join(Cut(ShieldShape(p * 1.25f) / 1.25f, ShieldShape(p * 1.55f) / 1.55f))) },
            // Coração com uma cruz.
            { "recuperacao", p => Cut(Cut(HeartShape(p), Line(p, 0f, 0.30f, 0f, -0.30f, 0.09f)), Line(p, -0.30f, 0f, 0.30f, 0f, 0.09f)) },
            // Ímã.
            { "magnetismo", p => { Vector2 q = Turn(p, 35f); float body = Join(Arc(q - new Vector2(0f, -0.16f), 0.52f, 0.2f, 180f, 360f),
                    Poly(q, -0.72f, -0.18f, -0.72f, 0.66f, -0.32f, 0.66f, -0.32f, -0.18f), Poly(q, 0.72f, -0.18f, 0.72f, 0.66f, 0.32f, 0.66f, 0.32f, -0.18f));
                body = Cut(body, Line(q, -0.9f, 0.30f, -0.2f, 0.30f, 0.05f)); return Cut(body, Line(q, 0.9f, 0.30f, 0.2f, 0.30f, 0.05f)); } },
            { "aura", p => Cut(FlameShape(p), FlameShape((p - new Vector2(0.04f, -0.34f)) * 2.3f) / 2.3f) },

            // ---------------------------------------------------- placares
            { "caveira", SkullShape },
            { "chefe", p => Join(SkullShape((p - new Vector2(0f, -0.14f)) * 1.22f) / 1.22f, Poly(p, -0.50f, 0.36f, -0.94f, 0.94f, -0.94f, 0.36f, -0.60f, 0.02f),
                Poly(p, 0.50f, 0.36f, 0.94f, 0.94f, 0.94f, 0.36f, 0.60f, 0.02f)) },
            { "relogio", p => Join(Ring(p, 0f, 0f, 0.78f, 0.09f), Line(p, 0f, 0f, 0f, 0.46f, 0.08f), Line(p, 0f, 0f, 0.30f, -0.18f, 0.08f)) },
            { "estrela", p => { float best = float.MaxValue; for (int i = 0; i < 5; i++) best = Mathf.Min(best, Poly(Turn(p, i * 72f), 0f, 0.95f, 0.24f, 0.28f, 0f, -0.02f, -0.24f, 0.28f));
                return best; } }
        };
    }
}
