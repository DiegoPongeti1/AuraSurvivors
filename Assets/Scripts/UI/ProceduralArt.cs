using System;
using UnityEngine;

namespace AuraSurvivors.UI
{
    /// <summary>Arte 2D original gerada por código (gradientes, brilhos, anéis, montanhas).</summary>
    public static class ProceduralArt
    {
        /// <summary>Cria um sprite a partir de uma função de cor em coordenadas 0..1.</summary>
        public static Sprite Make(int width, int height, Func<float, float, Color> shade)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = shade((x + 0.5f) / width, (y + 0.5f) / height);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite VerticalGradient(params (float at, Color color)[] stops) =>
            Make(4, 256, (x, y) =>
            {
                for (int i = 1; i < stops.Length; i++)
                {
                    if (y > stops[i].at) continue;
                    float t = Mathf.InverseLerp(stops[i - 1].at, stops[i].at, y);
                    return Color.Lerp(stops[i - 1].color, stops[i].color, t);
                }
                return stops[stops.Length - 1].color;
            });

        /// <summary>Disco branco com borda suave. Quanto maior a potência, mais concentrado.</summary>
        public static Sprite Glow(int size, float power) =>
            Make(size, size, (x, y) =>
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) * 2f;
                return new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - d), power));
            });

        /// <summary>Anel fino; o brilho varia ao longo do círculo para que o giro apareça.</summary>
        public static Sprite Ring(int size, float radius, float thickness, int arcs) =>
            Make(size, size, (x, y) =>
            {
                float dx = x - 0.5f, dy = y - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                float edge = Mathf.Clamp01(1f - Mathf.Abs(d - radius) / thickness);
                float angle = Mathf.Atan2(dy, dx);
                float arc = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(angle * arcs), 2f);
                return new Color(1f, 1f, 1f, edge * Mathf.Lerp(0.08f, 1f, arc));
            });

        /// <summary>Silhueta de montanhas (máscara branca para ser tingida pelo Image).</summary>
        public static Sprite Mountains(int width, int height, int seed, float baseLine, float amplitude)
        {
            var heights = new float[width];
            float offset = seed * 13.37f;
            for (int x = 0; x < width; x++)
            {
                float u = (float)x / width;
                float n = Mathf.PerlinNoise(offset + u * 4f, offset) * 0.65f
                        + Mathf.PerlinNoise(offset + u * 13f, offset + 7f) * 0.27f
                        + Mathf.PerlinNoise(offset + u * 41f, offset + 3f) * 0.08f;
                heights[x] = baseLine + (n - 0.45f) * amplitude;
            }
            return Make(width, height, (x, y) =>
            {
                float h = heights[Mathf.Min(width - 1, (int)(x * width))];
                return new Color(1f, 1f, 1f, Mathf.Clamp01((h - y) * height));
            });
        }

        /// <summary>Faixa inclinada usada como fundo dos botões.</summary>
        public static Sprite Slanted(int width, int height, int slant) =>
            Make(width, height, (x, y) =>
            {
                float px = x * width;
                float left = slant * (1f - y);
                float right = width - slant * y;
                float alpha = Mathf.Clamp01(px - left + 0.5f) * Mathf.Clamp01(right - px + 0.5f);
                return new Color(1f, 1f, 1f, alpha);
            });
    }
}
