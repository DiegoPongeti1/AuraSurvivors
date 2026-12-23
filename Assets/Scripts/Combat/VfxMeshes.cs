using UnityEngine;
using UnityEngine.Rendering;

namespace AuraSurvivors.Combat
{
    /// <summary>Malhas simples que os efeitos dividem, criadas uma vez.</summary>
    public static class VfxMeshes
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static Mesh _sphere, _cube, _crystal;

        public static Mesh Sphere => _sphere != null ? _sphere : _sphere = Primitive(PrimitiveType.Sphere);
        public static Mesh Cube => _cube != null ? _cube : _cube = Primitive(PrimitiveType.Cube);
        /// <summary>Cristal de seis lados em pé, com 2,4 de altura e 1 de raio, facetado.</summary>
        public static Mesh Crystal => _crystal != null ? _crystal : _crystal = BuildCrystal();

        private static Mesh Primitive(PrimitiveType type)
        {
            GameObject temporary = GameObject.CreatePrimitive(type);
            Mesh mesh = temporary.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(temporary);
            return mesh;
        }

        private static Mesh BuildCrystal()
        {
            const int sides = 6;
            var points = new Vector3[2 + sides * 2];
            points[0] = new Vector3(0f, 1.4f, 0f);
            points[1] = new Vector3(0f, -1f, 0f);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, b = a + Mathf.PI / sides;
                points[2 + i] = new Vector3(Mathf.Cos(a), 0.28f, Mathf.Sin(a));
                points[2 + sides + i] = new Vector3(Mathf.Cos(b) * 0.82f, -0.25f, Mathf.Sin(b) * 0.82f);
            }
            var faces = new System.Collections.Generic.List<int>();
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                int up = 2 + i, upNext = 2 + j, down = 2 + sides + i, downNext = 2 + sides + j;
                faces.AddRange(new[] { 0, upNext, up, up, upNext, down, upNext, downNext, down, 1, down, downNext });
            }
            var vertices = new Vector3[faces.Count];
            var triangles = new int[faces.Count];
            for (int i = 0; i < faces.Count; i++)
            {
                vertices[i] = points[faces[i]];
                triangles[i] = i;
            }
            var mesh = new Mesh { name = "Cristal", vertices = vertices, triangles = triangles, uv = new Vector2[vertices.Length] };
            mesh.RecalculateNormals();
            mesh.hideFlags = HideFlags.DontSave;
            return mesh;
        }

        public static Transform Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        public static Transform Tint(Transform part, Color color)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, color);
            part.GetComponent<Renderer>().SetPropertyBlock(block);
            return part;
        }
    }
}
