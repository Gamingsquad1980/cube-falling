using System.Collections.Generic;
using UnityEngine;

// Spawns apples on the ground around the snake (the world is endless, so apples follow
// the player) and maintains strictly between 1 and 3 apples in the scene at any given time.
// Apples left far behind are removed so new ones appear nearby.
public class AppleSpawner : MonoBehaviour
{
    public static AppleSpawner Instance { get; private set; }

    [Header("Apple Counts (1-3)")]
    [SerializeField, Range(1, 3)] private int minApples = 1;
    [SerializeField, Range(1, 3)] private int maxApples = 3;

    [Header("Spawn Area (around the player)")]
    [SerializeField] private float minSpawnDistance = 4f;
    [SerializeField] private float maxSpawnDistance = 16f;
    [SerializeField] private float despawnDistance = 45f;
    [SerializeField] private float appleHeight = 0.45f; // above the ground

    [Header("Spawn Timing")]
    [SerializeField] private float minSpawnDelay = 1.5f;
    [SerializeField] private float maxSpawnDelay = 3.5f;

    [Header("Optional Custom Prefab / Materials")]
    [SerializeField] private GameObject applePrefab;
    [SerializeField] private Material redMaterial;
    [SerializeField] private Material stemMaterial;

    private readonly List<Apple> activeApples = new List<Apple>();
    private float nextSpawnTime;
    private Transform playerTransform;

    public IReadOnlyList<Apple> ActiveApples => activeApples;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // Load project materials if not assigned
        if (redMaterial == null)
        {
            redMaterial = Resources.Load<Material>("red");
        }
        if (stemMaterial == null)
        {
            stemMaterial = Resources.Load<Material>("green");
        }
    }

    private void Start()
    {
        playerscript player = FindFirstObjectByType<playerscript>();
        if (player != null)
        {
            playerTransform = player.transform;
        }

        // Clean any existing apples in the scene if reloaded
        activeApples.RemoveAll(a => a == null);

        // Initial spawn: start with 2 apples (within 1 to 3 range)
        int initialCount = Mathf.Clamp(2, minApples, maxApples);
        for (int i = 0; i < initialCount; i++)
        {
            SpawnApple();
        }

        ScheduleNextSpawn();
    }

    private void Update()
    {
        // Purge any destroyed references
        activeApples.RemoveAll(a => a == null);

        // Remove apples the player has left far behind
        if (playerTransform != null)
        {
            for (int i = activeApples.Count - 1; i >= 0; i--)
            {
                Vector3 offset = activeApples[i].transform.position - playerTransform.position;
                offset.y = 0f;
                if (offset.sqrMagnitude > despawnDistance * despawnDistance)
                {
                    Destroy(activeApples[i].gameObject);
                    activeApples.RemoveAt(i);
                }
            }
        }

        // Rule: Only 1-3 apples at any given time.
        // If below minimum (e.g. player ate an apple leaving 0), immediately spawn one!
        if (activeApples.Count < minApples)
        {
            SpawnApple();
            ScheduleNextSpawn();
            return;
        }

        // If below maximum, periodically spawn until we reach up to 3
        if (activeApples.Count < maxApples && Time.time >= nextSpawnTime)
        {
            SpawnApple();
            ScheduleNextSpawn();
        }
    }

    private void ScheduleNextSpawn()
    {
        nextSpawnTime = Time.time + Random.Range(minSpawnDelay, maxSpawnDelay);
    }

    public Apple SpawnApple()
    {
        if (activeApples.Count >= maxApples)
        {
            return null;
        }

        Vector3 spawnPos = FindValidSpawnPosition();
        GameObject appleObj;

        // Auto-check for custom model if applePrefab was not manually dragged in
        if (applePrefab == null)
        {
            applePrefab = Resources.Load<GameObject>("apple") ?? Resources.Load<GameObject>("models/apple");
        }

        if (applePrefab != null)
        {
            appleObj = Instantiate(applePrefab, spawnPos, Quaternion.identity);

            // Raw .obj model imports in Unity do not have colliders by default; ensure a trigger collider exists
            Collider existingCollider = appleObj.GetComponentInChildren<Collider>();
            if (existingCollider == null)
            {
                SphereCollider sc = appleObj.AddComponent<SphereCollider>();
                sc.isTrigger = true;
                sc.radius = 0.55f;
            }
            else
            {
                existingCollider.isTrigger = true;
            }
        }
        else
        {
            appleObj = CreateProceduralAppleObject(spawnPos);
        }

        Apple apple = appleObj.GetComponent<Apple>();
        if (apple == null)
        {
            apple = appleObj.AddComponent<Apple>();
        }

        apple.Init(this);
        activeApples.Add(apple);
        return apple;
    }

    public void OnAppleConsumed(Apple apple)
    {
        activeApples.Remove(apple);

        // If no apples remain, spawn a replacement almost immediately
        if (activeApples.Count < minApples)
        {
            nextSpawnTime = Time.time + 0.3f;
        }
    }

    private Vector3 FindValidSpawnPosition()
    {
        Vector3 center = playerTransform != null ? playerTransform.position : Vector3.zero;
        Vector3 pos = center;
        int maxAttempts = 20;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            // Random point in a ring around the player, so it never pops in right on the head
            Vector2 dir = Random.insideUnitCircle.normalized;
            if (dir == Vector2.zero) dir = Vector2.up;
            float distance = Random.Range(minSpawnDistance, maxSpawnDistance);
            pos = new Vector3(center.x + dir.x * distance, 0f, center.z + dir.y * distance);
            pos.y = InfiniteWorld.SurfaceAt(pos) + appleHeight; // floats on swamp water

            // Keep distance between multiple apples
            bool tooClose = false;
            foreach (Apple existing in activeApples)
            {
                if (existing != null && Vector3.Distance(pos, existing.transform.position) < 2.0f)
                {
                    tooClose = true;
                    break;
                }
            }

            if (!tooClose)
            {
                return pos;
            }
        }

        return pos;
    }

    private GameObject CreateProceduralAppleObject(Vector3 position)
    {
        GameObject root = new GameObject("Apple");
        root.transform.position = position;

        // Apple body (Red Sphere)
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        body.name = "AppleBody";
        body.transform.SetParent(root.transform, false);
        body.transform.localScale = new Vector3(0.7f, 0.65f, 0.7f);
        Destroy(body.GetComponent<Collider>());

        Renderer bodyRenderer = body.GetComponent<Renderer>();
        if (redMaterial != null)
        {
            bodyRenderer.sharedMaterial = redMaterial;
        }
        else
        {
            bodyRenderer.material.color = new Color(0.92f, 0.12f, 0.14f);
        }

        // Apple stem (Green cylinder on top)
        GameObject stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stem.name = "Stem";
        stem.transform.SetParent(root.transform, false);
        stem.transform.localPosition = new Vector3(0f, 0.36f, 0f);
        stem.transform.localRotation = Quaternion.Euler(12f, 0f, 10f);
        stem.transform.localScale = new Vector3(0.06f, 0.12f, 0.06f);
        Destroy(stem.GetComponent<Collider>());

        Renderer stemRenderer = stem.GetComponent<Renderer>();
        if (stemMaterial != null)
        {
            stemRenderer.sharedMaterial = stemMaterial;
        }
        else
        {
            stemRenderer.material.color = new Color(0.2f, 0.65f, 0.18f);
        }

        // Trigger collider on root
        SphereCollider col = root.AddComponent<SphereCollider>();
        col.isTrigger = true;
        col.radius = 0.55f;

        return root;
    }
}
