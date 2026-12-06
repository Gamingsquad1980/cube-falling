using System.Collections.Generic;
using UnityEngine;

// Lives on the snake head. Records the path the head travels and places each body
// segment a fixed distance back along that path, so the body bends around turns.
public class SnakeBody : MonoBehaviour
{
    [SerializeField] private float segmentSpacing = 1.1f;
    [SerializeField, Range(0.3f, 1f)] private float segmentScale = 0.85f;
    [SerializeField] private Material segmentMaterial; // optional; falls back to the head's material
    [SerializeField, Min(0)] private int startingSegments = 0;
    [SerializeField] private float pathPointSpacing = 0.05f;

    private readonly List<Transform> segments = new List<Transform>();
    private readonly List<Vector3> path = new List<Vector3>(); // path[0] = most recent head position
    private Collider headCollider;
    private Material stripeMaterial; // optional; every other segment uses it for a striped pattern

    public int SegmentCount => segments.Count;
    public IReadOnlyList<Transform> Segments => segments;

    // Lets enemy snakes use their own colours: a main colour and an optional stripe colour
    public void SetSegmentMaterials(Material main, Material stripe)
    {
        segmentMaterial = main;
        stripeMaterial = stripe;
    }

    private void Awake()
    {
        headCollider = GetComponent<Collider>();
        path.Add(transform.position);
    }

    private void Start()
    {
        for (int i = 0; i < startingSegments; i++)
        {
            AddSegment();
        }
    }

    private void LateUpdate()
    {
        Vector3 head = transform.position;
        if ((head - path[0]).sqrMagnitude >= pathPointSpacing * pathPointSpacing)
        {
            path.Insert(0, head);
        }

        PositionSegments();
        TrimPath();
    }

    public void AddSegment()
    {
        GameObject segment = GameObject.CreatePrimitive(PrimitiveType.Cube);
        segment.name = $"SnakeSegment {segments.Count + 1}";
        segment.transform.localScale = transform.localScale * segmentScale;

        Renderer headRenderer = GetComponent<Renderer>();
        Material material = segmentMaterial != null ? segmentMaterial : headRenderer != null ? headRenderer.sharedMaterial : null;
        if (stripeMaterial != null && segments.Count % 2 == 1)
        {
            material = stripeMaterial;
        }
        if (material != null)
        {
            segment.GetComponent<Renderer>().sharedMaterial = material;
        }

        Collider segmentCollider = segment.GetComponent<Collider>();
        if (headCollider != null)
        {
            Physics.IgnoreCollision(segmentCollider, headCollider);
        }

        segment.AddComponent<SnakeSegment>().Init(this);

        // Extend the recorded path behind the current tail so the new segment has somewhere to sit.
        Vector3 tail = path[path.Count - 1];
        Vector3 backward = path.Count >= 2 ? (tail - path[path.Count - 2]) : -transform.forward;
        backward.y = 0f;
        backward = backward.sqrMagnitude > 0.0001f ? backward.normalized : -transform.forward;
        path.Add(tail + backward * segmentSpacing);

        segments.Add(segment.transform);
        PositionSegments();
    }

    public void RemoveSegment()
    {
        if (segments.Count == 0)
        {
            return;
        }

        Transform last = segments[segments.Count - 1];
        segments.RemoveAt(segments.Count - 1);
        Destroy(last.gameObject);
    }

    private void PositionSegments()
    {
        float heightOffset = transform.localScale.y * (1f - segmentScale) * 0.5f;
        Vector3 previous = transform.position;
        Vector3 ahead = transform.position;
        float travelled = 0f;
        int pointIndex = 0;

        for (int i = 0; i < segments.Count; i++)
        {
            float targetDistance = (i + 1) * segmentSpacing;
            Vector3 position = path[path.Count - 1];

            while (pointIndex < path.Count)
            {
                Vector3 next = path[pointIndex];
                float length = Vector3.Distance(previous, next);
                if (length > 0.0001f && travelled + length >= targetDistance)
                {
                    position = Vector3.Lerp(previous, next, (targetDistance - travelled) / length);
                    break;
                }

                travelled += length;
                previous = next;
                pointIndex++;
            }

            position.y -= heightOffset;
            Vector3 facing = ahead - position;
            facing.y = 0f;
            Quaternion rotation = facing.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(facing) : segments[i].rotation;
            segments[i].SetPositionAndRotation(position, rotation);
            ahead = position;
        }
    }

    private void TrimPath()
    {
        float needed = (segments.Count + 1) * segmentSpacing;
        float total = Vector3.Distance(transform.position, path[0]);

        for (int i = 1; i < path.Count; i++)
        {
            total += Vector3.Distance(path[i - 1], path[i]);
            if (total > needed && i < path.Count - 1)
            {
                path.RemoveRange(i + 1, path.Count - i - 1);
                break;
            }
        }
    }

    private void OnDestroy()
    {
        foreach (Transform segment in segments)
        {
            if (segment != null)
            {
                Destroy(segment.gameObject);
            }
        }
    }
}
