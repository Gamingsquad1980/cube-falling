using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Procedurally models trees, bushes, rocks and swamp plants.
// Trees are grown as branching skeletons (trunk -> limbs -> twigs) and then skinned with
// round bark-textured branches and leaf cards, the technique most games use for foliage.
// Each model is built twice: a detailed version for close up and a lighter one for distance.
public static class NatureModels
{
    public const int PaletteReed = 0, PaletteLily = 1, PaletteCattail = 2, PaletteColumns = 3;

    // ---------------------------------------------------------------- Mesh builder

    public class Builder
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly List<Vector2> uvs = new List<Vector2>();
        public readonly List<int>[] submeshes;

        public Builder(int submeshCount)
        {
            submeshes = new List<int>[submeshCount];
            for (int i = 0; i < submeshCount; i++) submeshes[i] = new List<int>();
        }

        public int Vertex(Vector3 position, Vector3 normal, Vector2 uv)
        {
            vertices.Add(position);
            normals.Add(normal);
            uvs.Add(uv);
            return vertices.Count - 1;
        }

        // Adds a triangle wound so its front side faces 'outward'
        public void Triangle(int submesh, int a, int b, int c, Vector3 outward)
        {
            Vector3 face = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (Vector3.Dot(face, outward) < 0f)
            {
                (b, c) = (c, b);
            }
            submeshes[submesh].Add(a);
            submeshes[submesh].Add(b);
            submeshes[submesh].Add(c);
        }

        public Mesh ToMesh(string name, bool recalculateNormals = false)
        {
            Mesh mesh = new Mesh { name = name };
            if (vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = submeshes.Length;
            for (int i = 0; i < submeshes.Length; i++) mesh.SetTriangles(submeshes[i], i);
            if (recalculateNormals) mesh.RecalculateNormals();
            mesh.RecalculateTangents(); // needed for the bark/rock normal maps
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // ---------------------------------------------------------------- Helpers

    private static float Rand(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    private static Vector3 RandomUnit(System.Random rng)
    {
        float z = Rand(rng, -1f, 1f);
        float a = Rand(rng, 0f, Mathf.PI * 2f);
        float r = Mathf.Sqrt(1f - z * z);
        return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
    }

    private static Vector3 Perpendicular(Vector3 v)
    {
        Vector3 other = Mathf.Abs(v.y) < 0.9f ? Vector3.up : Vector3.right;
        return Vector3.Cross(v, other).normalized;
    }

    // ---------------------------------------------------------------- Tree skeletons

    public class Limb
    {
        public readonly List<Vector3> points = new List<Vector3>();
        public readonly List<float> radii = new List<float>();
        public int level; // 0 = trunk, higher = thinner
    }

    public class Skeleton
    {
        public readonly List<Limb> limbs = new List<Limb>();
        public readonly List<Vector3> leafPoints = new List<Vector3>();
        public readonly List<Vector3> leafDirections = new List<Vector3>();
        public readonly List<float> leafSizes = new List<float>();
        public Vector3 crownCenter;
        public float trunkRadius;
    }

    private static Vector3 Tangent(List<Vector3> points, int i)
    {
        if (i == 0) return (points[1] - points[0]).normalized;
        if (i == points.Count - 1) return (points[i] - points[i - 1]).normalized;
        return (points[i + 1] - points[i - 1]).normalized;
    }

    private static void Sample(Limb limb, float t, out Vector3 position, out Vector3 direction, out float radius)
    {
        float f = Mathf.Clamp01(t) * (limb.points.Count - 1);
        int i = Mathf.Min(Mathf.FloorToInt(f), limb.points.Count - 2);
        float k = f - i;
        position = Vector3.Lerp(limb.points[i], limb.points[i + 1], k);
        direction = (limb.points[i + 1] - limb.points[i]).normalized;
        radius = Mathf.Lerp(limb.radii[i], limb.radii[i + 1], k);
    }

    // Recursively grows a branch and its children
    private static void GrowBranch(Skeleton sk, System.Random rng, Vector3 start, Vector3 dir, float length, float radius,
        int remaining, int level, float spreadDegrees, float bend, float leafSize)
    {
        bool isTrunk = level == 0;
        int segments = isTrunk ? 7 : 4;
        Limb limb = new Limb { level = level };
        float tipRadius = remaining == 0 ? radius * 0.2f : radius * 0.5f;
        Vector3 p = start, d = dir;
        for (int i = 0; i <= segments; i++)
        {
            limb.points.Add(p);
            limb.radii.Add(Mathf.Lerp(radius, tipRadius, i / (float)segments));
            if (i < segments)
            {
                d = (d + RandomUnit(rng) * bend + Vector3.up * (isTrunk ? 0.04f : 0.12f)).normalized;
                p += d * length / segments;
            }
        }
        if (isTrunk) limb.radii[0] *= 1.4f; // root flare
        sk.limbs.Add(limb);

        if (remaining == 0)
        {
            if (leafSize > 0f)
            {
                sk.leafPoints.Add(p);
                sk.leafDirections.Add(d);
                sk.leafSizes.Add(leafSize * Rand(rng, 0.85f, 1.15f));
                Sample(limb, 0.45f, out Vector3 mid, out Vector3 midDir, out _);
                sk.leafPoints.Add(mid);
                sk.leafDirections.Add(midDir);
                sk.leafSizes.Add(leafSize * Rand(rng, 0.7f, 1f));
            }
            return;
        }

        int children = isTrunk ? 4 + rng.Next(2) : 2 + rng.Next(2);
        float azimuth = Rand(rng, 0f, 360f);
        for (int c = 0; c < children; c++)
        {
            float t = isTrunk
                ? Mathf.Lerp(0.4f, 0.92f, (c + Rand(rng, 0f, 0.7f)) / children)
                : Mathf.Lerp(0.3f, 0.95f, (c + Rand(rng, 0f, 0.8f)) / children);
            Sample(limb, t, out Vector3 at, out Vector3 parentDir, out float atRadius);

            azimuth += 137.5f + Rand(rng, -20f, 20f); // golden-angle spiral, like real trees
            Vector3 side = Quaternion.AngleAxis(azimuth, parentDir) * Perpendicular(parentDir);
            float tilt = Rand(rng, spreadDegrees * 0.7f, spreadDegrees * 1.2f);
            Vector3 childDir = Vector3.Slerp(parentDir, side, tilt / 90f);
            childDir = (childDir + Vector3.up * 0.18f).normalized;

            float childLength = length * (isTrunk ? Rand(rng, 0.45f, 0.6f) : Rand(rng, 0.55f, 0.75f)) * Mathf.Lerp(1.1f, 0.75f, t);
            float childRadius = Mathf.Min(atRadius * 0.7f, radius * 0.6f);
            GrowBranch(sk, rng, at, childDir, childLength, childRadius, remaining - 1, level + 1, spreadDegrees, bend, leafSize);
        }

        // Leader continuing out of the top of the trunk
        if (isTrunk)
        {
            GrowBranch(sk, rng, p, d, length * 0.35f, tipRadius, remaining - 1, level + 1, spreadDegrees * 0.6f, bend, leafSize);
        }
    }

    public static Skeleton GrowBroadleaf(System.Random rng, float height, float trunkRadius, int depth, float spreadDegrees, float bend, float leafSize)
    {
        Skeleton sk = new Skeleton { trunkRadius = trunkRadius };
        GrowBranch(sk, rng, Vector3.zero, Vector3.up, height, trunkRadius, depth, 0, spreadDegrees, bend, leafSize);

        Vector3 sum = Vector3.zero;
        foreach (Vector3 p in sk.leafPoints) sum += p;
        sk.crownCenter = sk.leafPoints.Count > 0 ? sum / sk.leafPoints.Count : Vector3.up * height * 0.7f;
        return sk;
    }

    public static Skeleton GrowPine(System.Random rng, float height, float trunkRadius)
    {
        Skeleton sk = new Skeleton { trunkRadius = trunkRadius, crownCenter = Vector3.up * height * 0.5f };

        Limb trunk = new Limb { level = 0 };
        const int segments = 9;
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector3 wobble = new Vector3(Rand(rng, -0.08f, 0.08f), 0f, Rand(rng, -0.08f, 0.08f)) * (i > 0 ? 1f : 0f);
            trunk.points.Add(Vector3.up * height * t + wobble);
            trunk.radii.Add(Mathf.Lerp(trunkRadius, 0.03f, Mathf.Pow(t, 0.8f)) * (i == 0 ? 1.35f : 1f));
        }
        sk.limbs.Add(trunk);

        float azimuthOffset = Rand(rng, 0f, 360f);
        for (float y = 1.7f; y < height - 0.7f; y += Rand(rng, 0.42f, 0.6f))
        {
            float rel = y / height;
            int count = 5 + rng.Next(2);
            float length = Mathf.Lerp(3.6f, 0.5f, Mathf.Pow(rel, 0.85f)) * Rand(rng, 0.85f, 1.1f);
            float droop = Mathf.Lerp(-0.5f, 0.1f, rel);
            azimuthOffset += Rand(rng, 20f, 50f);
            Sample(trunk, rel, out Vector3 trunkPoint, out _, out _);

            for (int k = 0; k < count; k++)
            {
                float az = (azimuthOffset + k * 360f / count + Rand(rng, -15f, 15f)) * Mathf.Deg2Rad;
                Vector3 horizontal = new Vector3(Mathf.Cos(az), 0f, Mathf.Sin(az));
                Limb branch = new Limb { level = 1 };
                Vector3 p0 = trunkPoint;
                Vector3 p1 = p0 + horizontal * length * 0.5f + Vector3.up * droop * length * 0.3f;
                Vector3 p2 = p0 + horizontal * length + Vector3.up * (droop * length * 0.35f + 0.12f * length); // tip curls up
                branch.points.Add(p0); branch.points.Add(p1); branch.points.Add(p2);
                float r0 = 0.025f + 0.035f * length / 3.6f;
                branch.radii.Add(r0); branch.radii.Add(r0 * 0.6f); branch.radii.Add(r0 * 0.2f);
                sk.limbs.Add(branch);

                for (int n = 1; n <= 3; n++)
                {
                    Sample(branch, n / 3f, out Vector3 at, out Vector3 dir, out _);
                    sk.leafPoints.Add(at);
                    sk.leafDirections.Add(dir);
                    sk.leafSizes.Add(Mathf.Clamp(length * 0.42f, 0.45f, 1.3f));
                }
            }
        }

        // Spire at the very top
        sk.leafPoints.Add(Vector3.up * (height - 0.3f));
        sk.leafDirections.Add(Vector3.up);
        sk.leafSizes.Add(1.2f);
        return sk;
    }

    // ---------------------------------------------------------------- Skinning

    private static void AddLimb(Builder b, Limb limb, int sides, float textureWrap)
    {
        List<Vector3> pts = limb.points;
        int ringSize = sides + 1;
        int start = b.vertices.Count;
        Vector3 reference = Perpendicular(Tangent(pts, 0));
        float along = 0f;
        float circumference = 2f * Mathf.PI * Mathf.Max(limb.radii[0], 0.06f);

        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 t = Tangent(pts, i);
            Vector3 n = reference - Vector3.Dot(reference, t) * t; // parallel transport keeps the bark from twisting
            if (n.sqrMagnitude < 1e-6f) n = Perpendicular(t);
            n.Normalize();
            reference = n;
            Vector3 bn = Vector3.Cross(t, n);
            if (i > 0) along += Vector3.Distance(pts[i], pts[i - 1]);

            for (int s = 0; s <= sides; s++)
            {
                float angle = s * Mathf.PI * 2f / sides;
                Vector3 dir = n * Mathf.Cos(angle) + bn * Mathf.Sin(angle);
                b.Vertex(pts[i] + dir * limb.radii[i], dir,
                    new Vector2(s / (float)sides * textureWrap, along * textureWrap / (circumference * 2f)));
            }
        }

        for (int i = 0; i < pts.Count - 1; i++)
        {
            for (int s = 0; s < sides; s++)
            {
                int a = start + i * ringSize + s;
                int c = a + ringSize;
                Vector3 outward = b.normals[a] + b.normals[a + 1];
                b.Triangle(0, a, c, a + 1, outward);
                b.Triangle(0, a + 1, c, c + 1, outward);
            }
        }
    }

    private static void AddCard(Builder b, int submesh, Vector3 center, Vector3 right, Vector3 up, float width, float height,
        Rect uvRect, Vector3 lightCenter, float upBias)
    {
        Vector3 r = right.normalized * width * 0.5f;
        Vector3 u = up.normalized * height * 0.5f;
        Vector3[] corners = { center - r - u, center + r - u, center + r + u, center - r + u };
        Vector2[] uv =
        {
            new Vector2(uvRect.xMin, uvRect.yMin), new Vector2(uvRect.xMax, uvRect.yMin),
            new Vector2(uvRect.xMax, uvRect.yMax), new Vector2(uvRect.xMin, uvRect.yMax)
        };
        int first = b.vertices.Count;
        for (int i = 0; i < 4; i++)
        {
            // Normals point away from the crown centre: soft, volumetric lighting on the foliage
            Vector3 normal = ((corners[i] - lightCenter).normalized + Vector3.up * upBias).normalized;
            b.Vertex(corners[i], normal, uv[i]);
        }
        b.submeshes[submesh].AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
    }

    public static Mesh SkinTree(Skeleton sk, int seed, bool lowDetail, int leafQuadrant, int cardsPerPoint,
        int mossCards, string name)
    {
        System.Random rng = new System.Random(seed);
        Builder b = new Builder(2);

        foreach (Limb limb in sk.limbs)
        {
            if (lowDetail && limb.level >= 3) continue; // finest twigs aren't visible far away
            int sides = limb.level == 0 ? (lowDetail ? 7 : 14) : limb.level == 1 ? (lowDetail ? 5 : 8) : (lowDetail ? 3 : 5);
            AddLimb(b, limb, sides, limb.level == 0 ? 2f : 1f);
        }

        Rect leafRect = NatureTextures.AtlasRect(leafQuadrant);
        bool needles = leafQuadrant == NatureTextures.LeafNeedles;
        int cards = lowDetail ? Mathf.Max(1, cardsPerPoint / 2) : cardsPerPoint;
        float sizeBoost = lowDetail ? 1.3f : 1f;

        for (int i = 0; i < sk.leafPoints.Count; i++)
        {
            Vector3 point = sk.leafPoints[i];
            Vector3 dir = sk.leafDirections[i];
            float size = sk.leafSizes[i] * sizeBoost;

            for (int k = 0; k < cards; k++)
            {
                if (needles)
                {
                    // Needle sprays lie along the branch; crossed pairs give them volume
                    Vector3 right = Quaternion.AngleAxis(k * 90f + Rand(rng, -25f, 25f), dir) * Perpendicular(dir);
                    AddCard(b, 1, point - dir * size * 0.3f, right, dir, size * 0.9f, size * 1.2f, leafRect, sk.crownCenter, 0.45f);
                }
                else
                {
                    Vector3 up = (dir + RandomUnit(rng) * 0.9f + Vector3.up * 0.3f).normalized;
                    Vector3 right = Vector3.Cross(up, RandomUnit(rng)).normalized;
                    Vector3 offset = RandomUnit(rng) * size * 0.3f;
                    AddCard(b, 1, point + offset + up * size * 0.2f, right, up, size, size, leafRect, sk.crownCenter, 0.3f);
                }
            }
        }

        // Spanish moss hanging from the branches (swamp trees)
        if (mossCards > 0)
        {
            Rect mossRect = NatureTextures.AtlasRect(NatureTextures.LeafMoss);
            int count = lowDetail ? mossCards / 2 : mossCards;
            List<Limb> hangers = sk.limbs.FindAll(l => l.level == 1 || l.level == 2);
            for (int i = 0; i < count && hangers.Count > 0; i++)
            {
                Limb limb = hangers[rng.Next(hangers.Count)];
                Sample(limb, Rand(rng, 0.3f, 1f), out Vector3 at, out _, out _);
                float h = Rand(rng, 1.6f, 2.8f);
                float w = Rand(rng, 0.7f, 1.1f);
                float az = Rand(rng, 0f, Mathf.PI);
                Vector3 right = new Vector3(Mathf.Cos(az), 0f, Mathf.Sin(az));
                AddCard(b, 1, at + Vector3.down * h * 0.5f, right, Vector3.up, w, h, mossRect, sk.crownCenter, 0.2f);
            }
        }

        return b.ToMesh(name);
    }

    // Swamp trees: wide buttress roots splaying into the mud
    public static void AddButtressRoots(Skeleton sk, System.Random rng)
    {
        int roots = 5 + rng.Next(2);
        for (int i = 0; i < roots; i++)
        {
            float az = (i * 360f / roots + Rand(rng, -20f, 20f)) * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(az), 0f, Mathf.Sin(az));
            float reach = Rand(rng, 1.2f, 1.9f);
            Limb root = new Limb { level = 1 };
            root.points.Add(dir * 0.1f + Vector3.up * Rand(rng, 1.3f, 1.8f));
            root.points.Add(dir * reach * 0.5f + Vector3.up * 0.45f);
            root.points.Add(dir * reach + Vector3.down * 0.3f);
            root.radii.Add(sk.trunkRadius * 0.55f);
            root.radii.Add(sk.trunkRadius * 0.4f);
            root.radii.Add(sk.trunkRadius * 0.2f);
            sk.limbs.Add(root);
        }
    }

    // ---------------------------------------------------------------- Rocks

    private static readonly int[] IcosahedronFaces =
    {
        0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
        3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
    };

    private static void Icosphere(int subdivisions, List<Vector3> verts, List<int> tris)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        Vector3[] baseVerts =
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
        };
        foreach (Vector3 v in baseVerts) verts.Add(v.normalized);
        tris.AddRange(IcosahedronFaces);

        for (int s = 0; s < subdivisions; s++)
        {
            Dictionary<long, int> midpoints = new Dictionary<long, int>();
            List<int> next = new List<int>(tris.Count * 4);
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (midpoints.TryGetValue(key, out int index)) return index;
                verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
                midpoints[key] = verts.Count - 1;
                return verts.Count - 1;
            }
            for (int i = 0; i < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            tris.Clear();
            tris.AddRange(next);
        }
    }

    // A boulder: a lumpy sphere chiselled by a few random planes, so it has
    // flat fractured faces and sharp edges like real stone
    public static Mesh BuildRock(int seed, int subdivisions, string name)
    {
        System.Random rng = new System.Random(seed);
        int planeCount = 5 + rng.Next(4);
        Vector3[] planeNormals = new Vector3[planeCount];
        float[] planeOffsets = new float[planeCount];
        for (int i = 0; i < planeCount; i++)
        {
            planeNormals[i] = RandomUnit(rng);
            planeOffsets[i] = Rand(rng, 0.6f, 0.85f);
        }
        Vector3 stretch = new Vector3(Rand(rng, 1f, 1.35f), Rand(rng, 0.55f, 0.8f), Rand(rng, 0.8f, 1.1f));
        Vector3 noiseOffset = new Vector3(Rand(rng, 0f, 100f), Rand(rng, 0f, 100f), Rand(rng, 0f, 100f));

        List<Vector3> unit = new List<Vector3>();
        List<int> tris = new List<int>();
        Icosphere(subdivisions, unit, tris);

        Builder b = new Builder(1);
        foreach (Vector3 d in unit)
        {
            float r = 1f + (NatureTextures.Fbm3(d * 1.6f + noiseOffset, 4, seed) - 0.5f) * 0.55f;
            Vector3 p = d * r;
            for (int i = 0; i < planeCount; i++)
            {
                float dist = Vector3.Dot(p, planeNormals[i]);
                if (dist > planeOffsets[i]) p -= planeNormals[i] * (dist - planeOffsets[i]);
            }
            p += d * (NatureTextures.Fbm3(d * 7f + noiseOffset, 3, seed + 3) - 0.5f) * 0.09f;
            p = Vector3.Scale(p, stretch);
            if (p.y < -0.3f) p.y = -0.3f + (p.y + 0.3f) * 0.25f; // flattened base sits on the ground

            // Box-projected texture coordinates
            Vector3 a = new Vector3(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z));
            Vector2 uv = a.y >= a.x && a.y >= a.z ? new Vector2(p.x, p.z) : a.x >= a.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
            b.Vertex(p, d, uv * 0.45f);
        }
        for (int i = 0; i < tris.Count; i += 3)
        {
            Vector3 centroid = (b.vertices[tris[i]] + b.vertices[tris[i + 1]] + b.vertices[tris[i + 2]]) / 3f;
            b.Triangle(0, tris[i], tris[i + 1], tris[i + 2], centroid);
        }
        return b.ToMesh(name, recalculateNormals: true);
    }

    // ---------------------------------------------------------------- Bushes

    public static Skeleton GrowBush(System.Random rng)
    {
        Skeleton sk = new Skeleton { trunkRadius = 0.05f };
        int stems = 5 + rng.Next(3);
        for (int i = 0; i < stems; i++)
        {
            Vector3 start = new Vector3(Rand(rng, -0.15f, 0.15f), 0f, Rand(rng, -0.15f, 0.15f));
            Vector3 dir = (Vector3.up * 1.2f + RandomUnit(rng)).normalized;
            if (dir.y < 0.3f) dir.y = 0.3f;
            GrowBranch(sk, rng, start, dir.normalized, Rand(rng, 0.8f, 1.3f), 0.04f, 1, 2, 45f, 0.3f, 0.75f);
        }
        Vector3 sum = Vector3.zero;
        foreach (Vector3 p in sk.leafPoints) sum += p;
        sk.crownCenter = sk.leafPoints.Count > 0 ? sum / sk.leafPoints.Count : Vector3.up * 0.7f;
        return sk;
    }

    // ---------------------------------------------------------------- Swamp plants

    private static Vector2 PaletteUV(int column, float shade)
    {
        return new Vector2((column + 0.5f) / PaletteColumns, Mathf.Lerp(0.04f, 0.96f, Mathf.Clamp01(shade)));
    }

    private static void AddPaletteTube(Builder b, Vector3 bottom, Vector3 top, float r0, float r1, int sides, int column, float shadeBottom, float shadeTop)
    {
        Limb limb = new Limb();
        limb.points.Add(bottom);
        limb.points.Add(top);
        limb.radii.Add(r0);
        limb.radii.Add(r1);
        int start = b.vertices.Count;
        AddLimb(b, limb, sides, 1f);
        for (int i = start; i < b.vertices.Count; i++)
        {
            bool isTop = i - start > sides;
            b.uvs[i] = PaletteUV(column, isTop ? shadeTop : shadeBottom);
        }
    }

    private static Vector2 RandomDisc(System.Random rng)
    {
        float angle = Rand(rng, 0f, Mathf.PI * 2f);
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Mathf.Sqrt((float)rng.NextDouble());
    }

    public static Mesh BuildReeds(int seed, bool lowDetail)
    {
        System.Random rng = new System.Random(seed);
        Builder b = new Builder(1);
        int blades = lowDetail ? 14 : 30;
        for (int i = 0; i < blades; i++)
        {
            Vector2 offset = RandomDisc(rng) * 0.75f;
            Vector3 bottom = new Vector3(offset.x, 0f, offset.y);
            float height = Rand(rng, 1.1f, 2.2f);
            Vector3 lean = new Vector3(Rand(rng, -0.4f, 0.4f), 0f, Rand(rng, -0.4f, 0.4f));
            Vector3 mid = bottom + Vector3.up * height * 0.55f + lean * 0.3f;
            Vector3 top = bottom + Vector3.up * height + lean;
            AddPaletteTube(b, bottom, mid, 0.03f, 0.022f, 3, PaletteReed, 0.05f, 0.5f);
            AddPaletteTube(b, mid, top, 0.022f, 0.003f, 3, PaletteReed, 0.5f, 0.97f);

            if (i % 4 == 0)
            {
                Vector3 dir = (top - mid).normalized;
                Vector3 headBottom = top - dir * 0.5f;
                AddPaletteTube(b, headBottom, headBottom + dir * 0.34f, 0.065f, 0.06f, lowDetail ? 4 : 7, PaletteCattail, 0.3f, 0.8f);
            }
        }
        return b.ToMesh("Reeds");
    }

    public static Mesh BuildLilyPads(int seed)
    {
        System.Random rng = new System.Random(seed);
        Builder b = new Builder(1);
        int pads = 4 + rng.Next(5);
        for (int p = 0; p < pads; p++)
        {
            Vector2 c2 = RandomDisc(rng) * 1.4f;
            Vector3 center = new Vector3(c2.x, Rand(rng, 0f, 0.015f), c2.y);
            float radius = Rand(rng, 0.25f, 0.55f);
            float notch = Rand(rng, 0f, 360f);
            const int segments = 18;
            const float notchWidth = 35f;

            int centerIndex = b.Vertex(center, Vector3.up, PaletteUV(PaletteLily, 0.8f));
            for (int s = 0; s <= segments; s++)
            {
                float angle = (notch + notchWidth * 0.5f + s * (360f - notchWidth) / segments) * Mathf.Deg2Rad;
                float wobble = 1f + Mathf.Sin(angle * 5f + p) * 0.03f;
                Vector3 edge = center + new Vector3(Mathf.Cos(angle), 0.01f, Mathf.Sin(angle)) * radius * wobble;
                b.Vertex(edge, Vector3.up, PaletteUV(PaletteLily, 0.4f));
            }
            for (int s = 0; s < segments; s++)
            {
                b.Triangle(0, centerIndex, centerIndex + s + 1, centerIndex + s + 2, Vector3.up);
            }
        }
        return b.ToMesh("LilyPads");
    }
}
