using UnityEngine;

// Keeps a population of enemy snakes roaming around the player. The game gets harder over
// time: more snakes appear the more apples you eat and the longer you survive.
// Snakes left far behind are removed, and new ones slither in from outside your view.
public class EnemySnakeSpawner : MonoBehaviour
{
    [Header("Population")]
    [SerializeField] private int startingSnakes = 2;
    [SerializeField] private int maxSnakes = 8;
    [Tooltip("One extra snake for every this many apples eaten.")]
    [SerializeField] private int applesPerExtraSnake = 4;
    [Tooltip("One extra snake for every this many seconds survived.")]
    [SerializeField] private float secondsPerExtraSnake = 45f;

    [Header("Spawning")]
    [SerializeField] private float firstSpawnDelay = 3f;
    [SerializeField] private float spawnInterval = 5f;
    [SerializeField] private float minSpawnDistance = 26f;
    [SerializeField] private float maxSpawnDistance = 38f;
    [SerializeField] private float despawnDistance = 80f;
    [SerializeField] private Vector2Int startingSegments = new Vector2Int(3, 7);

    // Main colour + stripe colour for each kind of snake
    private static readonly Color[,] ColorSchemes =
    {
        { new Color(0.55f, 0.15f, 0.75f), new Color(0.22f, 0.05f, 0.32f) }, // purple
        { new Color(0.85f, 0.15f, 0.12f), new Color(0.98f, 0.80f, 0.20f) }, // red and yellow
        { new Color(0.95f, 0.50f, 0.10f), new Color(0.15f, 0.10f, 0.08f) }, // orange and black
        { new Color(0.20f, 0.35f, 0.85f), new Color(0.90f, 0.90f, 0.95f) }, // blue and white
    };

    private playerscript player;
    private float startTime;
    private float nextSpawnTime;

    private void Start()
    {
        player = FindFirstObjectByType<playerscript>();
        startTime = Time.time;
        nextSpawnTime = Time.time + firstSpawnDelay;
    }

    private void Update()
    {
        if (player == null)
        {
            player = FindFirstObjectByType<playerscript>();
            if (player == null) return;
        }
        if (player.IsDead) return;

        Vector3 center = player.transform.position;

        // Remove snakes that are far behind
        for (int i = EnemySnake.All.Count - 1; i >= 0; i--)
        {
            EnemySnake snake = EnemySnake.All[i];
            if (snake == null) continue;
            Vector3 offset = snake.WorldPosition - center;
            offset.y = 0f;
            if (offset.sqrMagnitude > despawnDistance * despawnDistance)
            {
                Destroy(snake.gameObject);
            }
        }

        int target = startingSnakes
            + player.ApplesEaten / Mathf.Max(1, applesPerExtraSnake)
            + Mathf.FloorToInt((Time.time - startTime) / Mathf.Max(1f, secondsPerExtraSnake));
        target = Mathf.Min(target, maxSnakes);

        if (EnemySnake.All.Count < target && Time.time >= nextSpawnTime)
        {
            SpawnSnake(center);
            nextSpawnTime = Time.time + spawnInterval;
        }
    }

    private void SpawnSnake(Vector3 center)
    {
        Vector3 position = center;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float distance = Random.Range(minSpawnDistance, maxSpawnDistance);
            position = new Vector3(center.x + Mathf.Cos(angle) * distance, 0f, center.z + Mathf.Sin(angle) * distance);
            // Prefer dry land
            if (InfiniteWorld.HeightAt(position) >= InfiniteWorld.WaterLevel) break;
        }
        position.y = InfiniteWorld.SurfaceAt(position) + 0.45f;

        int scheme = Random.Range(0, ColorSchemes.GetLength(0));
        int segments = Random.Range(startingSegments.x, startingSegments.y + 1);
        EnemySnake.Create(position, segments, ColorSchemes[scheme, 0], ColorSchemes[scheme, 1]);
    }
}
