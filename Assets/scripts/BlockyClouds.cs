using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// A layer of flat, blocky clouds high in the sky that slowly drifts across the world.
// The cloud pattern comes from noise on a grid, so it never ends and never repeats.
// Drawn with GPU instancing, so it costs almost nothing.
public class BlockyClouds : MonoBehaviour
{
    [SerializeField] private float cloudHeight = 55f;
    [SerializeField] private float cellSize = 8f;
    [SerializeField] private float thickness = 3f;
    [SerializeField] private float radius = 170f;
    [SerializeField] private float driftSpeed = 1.6f;
    [SerializeField, Range(0f, 1f)] private float coverage = 0.42f;
    [SerializeField] private Color cloudColor = new Color(1f, 1f, 1f, 0.88f);

    private const int BatchSize = 511;
    private Mesh cube;
    private Material material;
    private readonly List<Matrix4x4> matrices = new List<Matrix4x4>(2048);
    private readonly Matrix4x4[] batch = new Matrix4x4[BatchSize];
    private Vector2 noiseOffset;

    private void Start()
    {
        GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube = temp.GetComponent<MeshFilter>().sharedMesh;
        Destroy(temp);

        noiseOffset = new Vector2(Random.Range(0f, 500f), Random.Range(0f, 500f));

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        material = new Material(shader) { name = "Clouds", enableInstancing = true };
        material.SetColor("_BaseColor", cloudColor);
        material.SetColor("_Color", cloudColor);
        material.SetFloat("_Smoothness", 0f);
        // Soft glow so the undersides stay bright white instead of grey
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", new Color(0.55f, 0.58f, 0.62f));
        // Slightly see-through
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    private void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null || material == null) return;

        Vector3 center = cam.transform.position;
        float drift = Time.time * driftSpeed;
        int cells = Mathf.CeilToInt(radius / cellSize);
        int cx = Mathf.FloorToInt((center.x - drift) / cellSize);
        int cz = Mathf.FloorToInt(center.z / cellSize);
        float threshold = 1f - coverage;

        matrices.Clear();
        Vector3 scale = new Vector3(cellSize, thickness, cellSize);
        for (int dz = -cells; dz <= cells; dz++)
        {
            for (int dx = -cells; dx <= cells; dx++)
            {
                if (dx * dx + dz * dz > cells * cells) continue;
                int gx = cx + dx, gz = cz + dz;
                float n = Mathf.PerlinNoise(gx * 0.13f + noiseOffset.x, gz * 0.13f + noiseOffset.y);
                if (n < threshold) continue;

                Vector3 position = new Vector3(gx * cellSize + drift + cellSize * 0.5f, cloudHeight, gz * cellSize + cellSize * 0.5f);
                matrices.Add(Matrix4x4.TRS(position, Quaternion.identity, scale));
            }
        }

        RenderParams rp = new RenderParams(material)
        {
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            worldBounds = new Bounds(center, Vector3.one * (radius * 2f + 200f))
        };
        for (int start = 0; start < matrices.Count; start += BatchSize)
        {
            int count = Mathf.Min(BatchSize, matrices.Count - start);
            matrices.CopyTo(start, batch, 0, count);
            Graphics.RenderMeshInstanced(rp, cube, 0, batch, count);
        }
    }
}
