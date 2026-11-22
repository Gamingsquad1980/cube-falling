using UnityEngine;
using UnityEngine.Pool;

public class RainSpawner : MonoBehaviour
{
    [SerializeField] private GameObject raindropPrefab;
    [SerializeField, Range(0f, 100f)] private float dropsPerSecond = 10f;
    [SerializeField] private float spawnHeight = 12f;
    [SerializeField] private Vector2 spawnAreaSize = new Vector2(18f, 0f);
    [SerializeField, Min(1)] private int maxActiveRaindrops = 500;
    [SerializeField, Min(0)] private int prewarmCount = 100;

    private float spawnTimer;
    private int activeRaindrops;
    private ObjectPool<rainScript> raindropPool;

    private void Awake()
    {
        if (raindropPrefab == null)
        {
            Debug.LogError("Assign a raindrop prefab before enabling the rain spawner.", this);
            enabled = false;
            return;
        }

        if (!raindropPrefab.TryGetComponent<rainScript>(out _))
        {
            Debug.LogError("The raindrop prefab must have a rainScript component.", this);
            enabled = false;
            return;
        }

        maxActiveRaindrops = Mathf.Max(1, maxActiveRaindrops);
        raindropPool = new ObjectPool<rainScript>(
            CreateRaindrop,
            actionOnRelease: drop => drop.gameObject.SetActive(false),
            actionOnDestroy: drop => Destroy(drop.gameObject),
            defaultCapacity: Mathf.Min(prewarmCount, maxActiveRaindrops),
            maxSize: maxActiveRaindrops);

        int warmCount = Mathf.Min(prewarmCount, maxActiveRaindrops);
        for (int i = 0; i < warmCount; i++)
        {
            raindropPool.Release(raindropPool.Get());
        }
    }

    private void OnDestroy()
    {
        raindropPool?.Clear();
    }

    private void Update()
    {
        if (dropsPerSecond <= 0f || activeRaindrops >= maxActiveRaindrops)
        {
            spawnTimer = 0f;
            return;
        }

        float spawnInterval = 1f / dropsPerSecond;
        spawnTimer += Time.deltaTime;

        while (spawnTimer >= spawnInterval)
        {
            spawnTimer -= spawnInterval;
            SpawnRaindrop();
        }
    }

    private void SpawnRaindrop()
    {
        if (activeRaindrops >= maxActiveRaindrops)
        {
            return;
        }

        Vector3 offset = new Vector3(
            Random.Range(-spawnAreaSize.x * 0.5f, spawnAreaSize.x * 0.5f),
            spawnHeight,
            Random.Range(-spawnAreaSize.y * 0.5f, spawnAreaSize.y * 0.5f));

        rainScript raindrop = raindropPool.Get();
        raindrop.transform.SetPositionAndRotation(transform.position + offset, Quaternion.identity);
        raindrop.PrepareForSpawn();
        raindrop.gameObject.SetActive(true);
        activeRaindrops++;
    }

    private rainScript CreateRaindrop()
    {
        GameObject instance = Instantiate(
            raindropPrefab,
            transform.position + Vector3.up * spawnHeight,
            Quaternion.identity,
            transform);
        rainScript raindrop = instance.GetComponent<rainScript>();
        raindrop.SetSpawner(this);
        instance.SetActive(false);
        return raindrop;
    }

    public void ReturnRaindrop(rainScript raindrop)
    {
        if (raindrop == null || raindropPool == null)
        {
            return;
        }

        activeRaindrops--;
        raindropPool.Release(raindrop);
    }
}
