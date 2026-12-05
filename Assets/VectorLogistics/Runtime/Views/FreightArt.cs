using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VectorLogistics.Runtime
{
    // Original modular freight kit. Dimensions are in metres; material islands
    // share a deterministic atlas and keep one draw per rigid subassembly.
    internal sealed class FreightArt : IDisposable
    {
        public enum Finish { Slate, Enamel, Ivory, Zinc, Concrete, Rubber, Glass, Timber, Safety, Rust, Aggregate, Steel, Lamp, Coal, Ore, Paint }

        private static readonly Color32[] Palette =
        {
            new Color32(48,61,65,255), new Color32(28,111,110,255), new Color32(214,210,183,255),
            new Color32(138,152,155,255), new Color32(130,136,122,255), new Color32(28,33,36,255),
            new Color32(52,89,109,255), new Color32(112,87,61,255), new Color32(231,163,61,255),
            new Color32(130,70,50,255), new Color32(91,91,80,255), new Color32(170,181,179,255),
            new Color32(255,225,144,255), new Color32(48,47,45,255), new Color32(117,83,60,255),
            new Color32(73,97,109,255)
        };

        private readonly List<Mesh> meshes = new List<Mesh>();
        public readonly Material Material;
        private readonly Texture2D atlas;
        private readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();

        public FreightArt(Shader shader)
        {
            const int tile = 64;
            atlas = new Texture2D(tile * 4, tile * 4, TextureFormat.RGBA32, true) { name = "Freight finishes", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            var pixels = new Color32[atlas.width * atlas.height];
            for (int swatch = 0; swatch < Palette.Length; swatch++)
            for (int y = 0; y < tile; y++)
            for (int x = 0; x < tile; x++)
            {
                int grain = (int)(Hash(x, y, swatch) % 15) - 7;
                int coarse = (int)(Hash(x / 5, y / 7, swatch) % 9) - 4;
                int wear = x < 6 || x > 57 || y < 6 || y > 57 ? 6 : 0;
                int pattern = 0;
                switch ((Finish)swatch)
                {
                    case Finish.Zinc: case Finish.Steel: pattern = (y % 3) * 4 - 4; break;
                    case Finish.Timber: pattern = x % 12 < 2 ? -16 : (int)(Hash(x, y / 18, swatch) % 14); break;
                    case Finish.Safety: pattern = ((x + y) / 12) % 2 == 0 ? 2 : -75; break;
                    case Finish.Concrete: case Finish.Aggregate: pattern = grain < -5 ? -16 : coarse * 2; break;
                    case Finish.Glass: pattern = 16 - y / 3 + (Math.Abs(x - y) < 3 ? 17 : 0); break;
                    case Finish.Enamel: case Finish.Paint: pattern = (x % 18 == 0 ? -10 : x % 18 == 1 ? 8 : 0); break;
                }
                var baseColor = Palette[swatch];
                int value = grain + coarse + wear + pattern;
                pixels[(swatch / 4 * tile + y) * atlas.width + swatch % 4 * tile + x] =
                    new Color32(Channel(baseColor.r + value), Channel(baseColor.g + value), Channel(baseColor.b + value), 255);
            }
            atlas.SetPixels32(pixels);
            atlas.Apply(true, true);
            Material = new Material(shader);
            Material.name = "M1 industrial atlas";
            Material.SetTexture("_BaseMap", atlas);
            Material.SetColor("_BaseColor", Color.white);
            Material.SetFloat("_Smoothness", .25f);
            Material.enableInstancing = true;
        }

        private static byte Channel(int x) => (byte)Mathf.Clamp(x, 0, 255);
        private static uint Hash(int x, int y, int swatch)
        {
            unchecked
            {
                uint value = (uint)x * 1597334677u ^ (uint)y * 3812015801u ^ (uint)swatch * 291417u;
                value ^= value >> 16;
                value *= 2246822519u;
                return value ^ (value >> 13);
            }
        }

        public void Dispose()
        {
            foreach (var mesh in meshes) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(Material);
            UnityEngine.Object.Destroy(atlas);
        }

        public sealed class Form
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<int> indices = new List<int>();

            private void Face(Finish finish, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int start = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                int id = (int)finish;
                float x = (id % 4) * .25f + .02f, y = (id / 4) * .25f + .02f;
                uvs.Add(new Vector2(x, y)); uvs.Add(new Vector2(x + .21f, y));
                uvs.Add(new Vector2(x + .21f, y + .21f)); uvs.Add(new Vector2(x, y + .21f));
                indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
                indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
            }

            public void Box(Finish material, float x, float y, float z, float width, float height, float length)
            {
                float l = x - width / 2, r = x + width / 2, f = z + length / 2, b = z - length / 2;
                float t = y + height / 2, h = y - height / 2;
                var lhb = new Vector3(l, h, b); var rhb = new Vector3(r, h, b);
                var lhf = new Vector3(l, h, f); var rhf = new Vector3(r, h, f);
                var ltb = new Vector3(l, t, b); var rtb = new Vector3(r, t, b);
                var ltf = new Vector3(l, t, f); var rtf = new Vector3(r, t, f);
                Face(material, lhb, ltb, rtb, rhb);
                Face(material, rhf, rtf, ltf, lhf);
                Face(material, lhf, ltf, ltb, lhb);
                Face(material, rhb, rtb, rtf, rhf);
                Face(material, ltf, rtf, rtb, ltb);
                Face(material, lhb, rhb, rhf, lhf);
            }

            public void Axle(Finish material, float x, float y, float z, float radius, float width, int sides)
            {
                var center = new Vector3(x, y, z);
                var offset = Vector3.right * (width / 2);
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides, b = (i + 1) * Mathf.PI * 2 / sides;
                    var p = center + new Vector3(0, Mathf.Cos(a) * radius, Mathf.Sin(a) * radius);
                    var q = center + new Vector3(0, Mathf.Cos(b) * radius, Mathf.Sin(b) * radius);
                    Face(material, p - offset, q - offset, q + offset, p + offset);
                    Face(material, center - offset, q - offset, p - offset, p - offset);
                    Face(material, center + offset, p + offset, q + offset, q + offset);
                }
            }

            public void Beam(Finish material,Vector3 a,Vector3 b,float width,float depth)
            {
                var right=Vector3.right*(width/2);
                var up=Vector3.Cross((b-a).normalized,Vector3.right)*(depth/2);
                var p=a-right-up;var q=a+right-up;var r=a+right+up;var s=a-right+up;
                var t=b-right-up;var u=b+right-up;var v=b+right+up;var w=b-right+up;
                Face(material,s,r,q,p);Face(material,v,w,t,u);Face(material,q,u,t,p);
                Face(material,w,v,r,s);Face(material,r,v,u,q);Face(material,w,s,p,t);
            }

            public Mesh Bake(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        public Mesh Mesh(string key, Action<Form> build)
        {
            if (cache.TryGetValue(key, out var result)) return result;
            var form = new Form();
            build(form);
            result = form.Bake(key);
            meshes.Add(result);
            cache.Add(key, result);
            return result;
        }

        public MeshRenderer Attach(Transform parent, string name, Mesh mesh)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Material;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            return renderer;
        }

        public Mesh Link(int meters, bool bridge, bool rail, int stage, bool closing, bool low, bool ultraStructure=false)
        {
            return Mesh($"Link {meters} {bridge} {rail} {stage} {closing} {low} {ultraStructure}", f =>
            {
                float w = rail ? 2.1f : 4.8f;
                if (stage == 0)
                {
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        f.Box(Finish.Concrete, 0, -.07f, sign * (meters / 2f - .3f), w, .28f, .65f);
                        f.Box(Finish.Safety, sign * (w / 2f - .16f), .26f, sign * (meters / 2f - .4f), .15f, .6f, .15f);
                    }
                    return;
                }
                if (bridge)
                {
                    f.Box(Finish.Slate, 0, -.28f, 0, w, .5f, meters);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        if(!ultraStructure)
                            f.Box(Finish.Enamel, s * w * .47f, .36f, 0, .14f, .15f, meters);
                        f.Box(Finish.Zinc, s * w * .47f, -.39f, 0, .18f, .55f, meters);
                        f.Box(Finish.Enamel,s*w*.47f,-1.18f,0,.18f,.2f,meters);
                        for(float z=-meters/2f;z<meters/2f;z+=4)
                        {
                            float end=Mathf.Min(z+4,meters/2f),middle=(z+end)/2;
                            f.Beam(Finish.Zinc,new Vector3(s*w*.47f,-.48f,z),new Vector3(s*w*.47f,-1.18f,middle),.13f,.16f);
                            f.Beam(Finish.Zinc,new Vector3(s*w*.47f,-1.18f,middle),new Vector3(s*w*.47f,-.48f,end),.13f,.16f);
                        }
                        if(!ultraStructure)
                        {
                            for (int i = 0; i <= meters; i += low ? 4 : 2)
                                f.Box(Finish.Zinc, s * w * .47f, .1f, i - meters / 2f, .13f, .73f, .13f);
                            f.Box(Finish.Concrete, 0, -.65f, s * (meters / 2f - .28f), w + .3f, 1.4f, .66f);
                        }
                    }
                }
                else f.Box(Finish.Aggregate, 0, -.06f, 0, 1.85f, .17f, meters);
                if (stage == 1)
                {
                    f.Box(Finish.Safety, 0, .34f, 0, w, .3f, .35f);
                    return;
                }
                if(closing)foreach(int side in new[]{-1,1})foreach(int end in new[]{-1,1})
                    f.Box(Finish.Safety,side*w*.47f,.49f,end*(meters/2f-.2f),.14f,.14f,.15f);
                if (rail)
                {
                    for (float z = .2f - meters / 2f; z < meters / 2f; z += low ? 1.1f : .55f)
                        f.Box(Finish.Timber, 0, .065f, z, 1.65f, .14f, .2f);
                    foreach (float x in new[] { -.59f, .59f })
                    {
                        f.Box(Finish.Rust, x, .15f, 0, .105f, .16f, meters);
                        f.Box(Finish.Steel, x, .24f, 0, .08f, .055f, meters);
                    }
                }
                else
                {
                    f.Box(Finish.Aggregate, 0, .035f, 0, w - .28f, .1f, meters);
                    for (float z = 1 - meters / 2f; z < meters / 2f; z += 2)
                        f.Box(Finish.Ivory, 0, .095f, z, .075f, .017f, .64f);
                }
            });
        }

        public Mesh GatePosts()
        {
            return Mesh("Ultra gate posts", f =>
            {
                foreach(float z in new[]{-2.5f,2.5f})
                {
                    f.Box(Finish.Concrete,0,.14f,z,.28f,.28f,.30f);
                    f.Box(Finish.Slate,0,.9f,z,.24f,1.3f,.25f);
                    f.Box(Finish.Safety,0,1.53f,z,.24f,.14f,.25f);
                }
            });
        }

        public Mesh Station(int stage, bool low, bool mirror, bool apronOnly = false)
        {
            string key=apronOnly?$"Ultra station apron {mirror}":$"Freight station {stage} {low} {mirror}";
            return Mesh(key, f =>
            {
                int side=mirror?-1:1;
                f.Box(Finish.Aggregate,side*10,.015f,6,16,.035f,8);
                for(int bay=0;bay<=5;bay++)
                    f.Box(Finish.Ivory,side*(3.875f+bay*2.25f),.04f,8,.07f,.025f,3.8f);
                f.Box(Finish.Concrete,side*10,.09f,9.8f,16,.18f,.24f);
                f.Box(Finish.Safety,side*17.4f,.13f,8,.2f,.26f,3.6f);
                f.Box(Finish.Concrete, 0, .1f, 0, 3.84f, .2f, 3.8f);
                f.Box(Finish.Safety, 0, .21f, 1.55f, 3.78f, .04f, .25f);
                if (apronOnly) return;
                if (stage == 0)
                {
                    f.Box(Finish.Timber, -.9f, .34f, .5f, 1.35f, .25f, 1);
                    f.Box(Finish.Zinc, .9f, .34f, .4f, 1.15f, .22f, 1.3f);
                    return;
                }
                foreach (float x in new[] { -1.6f, 1.6f })
                foreach (float z in new[] { -1.4f, 1.2f })
                    f.Box(Finish.Slate, x, 1.52f, z, .18f, 2.7f, .18f);
                f.Box(Finish.Enamel, 0, 2.63f, -.17f, 3.85f, .23f, 3.25f);
                if (stage == 1) return;
                f.Box(Finish.Zinc, 0, 2.82f, -.35f, 4.03f, .16f, 3.5f);
                f.Box(Finish.Paint, 0, 1.27f, -1.3f, 3.25f, 2.05f, .17f);
                f.Box(Finish.Ivory, -.85f, .99f, -.2f, 1.25f, 1.58f, 1.8f);
                f.Box(Finish.Glass, -.85f, 1.37f, .72f, 1.08f, .51f, .05f);
                f.Box(Finish.Slate, .76f, .48f, .23f, 1.42f, .55f, 1.46f);
                f.Box(Finish.Rust, .75f, .86f, .18f, 1.31f, .19f, 1.23f);
                if (!low)
                {
                    for (int i = 0; i < 6; i++) f.Box(Finish.Slate, i * .61f - 1.52f, 2.91f, -.35f, .09f, .1f, 3.5f);
                    f.Box(Finish.Lamp, 0, 2.41f, 1.25f, .54f, .09f, .14f);
                    f.Box(Finish.Zinc, -1.56f, 3.1f, -1.3f, .13f, .55f, .13f);
                }
            });
        }

        public Mesh Carrier(bool rail, bool dump, bool low)
        {
            return Mesh($"Freight body {rail} {dump} {low}", f =>
            {
                if (rail)
                {
                    f.Box(Finish.Slate, 0, .54f, 0, 1.47f, .3f, 2.95f);
                    f.Box(Finish.Enamel, 0, .94f, 0, 1.43f, .75f, 2.65f);
                    f.Box(Finish.Ivory, 0, 1.21f, 0, 1.46f, .11f, 2.67f);
                    f.Box(Finish.Enamel, 0, 1.59f, .11f, 1.35f, .75f, 1.06f);
                    f.Box(Finish.Zinc, 0, 2.0f, .11f, 1.5f, .12f, 1.19f);
                    foreach (int sign in new[] { -1, 1 })
                    {
                        f.Box(Finish.Glass, 0, 1.67f, .11f + sign * .544f, 1.09f, .3f, .033f);
                        f.Box(Finish.Safety, 0, .65f, sign * 1.48f, 1.41f, .19f, .06f);
                        f.Box(Finish.Lamp, 0, 1.06f, sign * 1.34f, .24f, .13f, .05f);
                        if (!low) f.Box(Finish.Slate, sign * .733f, .96f, -.78f, .04f, .36f, .56f);
                    }
                }
                else
                {
                    f.Box(Finish.Slate, 0, .46f, 0, 1.6f, .26f, 3.04f);
                    f.Box(dump ? Finish.Ivory : Finish.Enamel, 0, 1.03f, .98f, 1.61f, 1.03f, 1.05f);
                    f.Box(Finish.Glass, 0, 1.29f, 1.51f, 1.34f, .39f, .038f);
                    f.Box(Finish.Zinc, 0, .54f, 1.54f, 1.66f, .15f, .17f);
                    f.Box(Finish.Slate, 0, .84f, 1.52f, .87f, .21f, .057f);
                    foreach (int sign in new[] { -1, 1 })
                    {
                        f.Box(Finish.Lamp, sign * .63f, .77f, 1.54f, .22f, .14f, .055f);
                        f.Box(Finish.Glass, sign * .817f, 1.27f, 1.06f, .034f, .37f, .54f);
                        if (!low) f.Box(Finish.Zinc, sign * .88f, 1.09f, 1.24f, .18f, .12f, .17f);
                    }
                }
            });
        }

        public Mesh Bed(bool rail, bool dump)
        {
            return Mesh($"Freight bed {rail} {dump}", f =>
            {
                float length = rail ? 1.72f : 1.89f;
                Finish color = rail ? Finish.Rust : dump ? Finish.Safety : Finish.Paint;
                f.Box(Finish.Slate, 0, .09f, 0, 1.58f, .19f, length);
                foreach (int s in new[] { -1, 1 })
                {
                    f.Box(color, s * .76f, .38f, 0, .13f, .55f, length);
                    f.Box(color, 0, .38f, s * (length / 2 - .06f), 1.51f, .55f, .12f);
                    for (int i = -1; i <= 1; i++) f.Box(Finish.Slate, s * .845f, .39f, i * .5f, .045f, .44f, .055f);
                }
            });
        }

        public Mesh Wheel(bool rail, bool low)
        {
            return Mesh($"Freight wheel {rail} {low}", f =>
            {
                f.Axle(rail ? Finish.Slate : Finish.Rubber, 0, 0, 0, .29f, .21f, low ? 8 : 12);
                f.Axle(Finish.Zinc, 0, 0, 0, .16f, .23f, low ? 8 : 12);
                f.Box(Finish.Safety, 0, .18f, 0, .24f, .055f, .065f);
            });
        }
    }
}
