using UnityEngine;

// Drops hazard objects from the sky around the snake every few seconds.
// The spawner's own Y position is used as the drop height above the ground.
// Coins no longer fall from the sky; apples are spawned directly onto the arena floor by AppleSpawner.
public class spawner : MonoBehaviour
{
    [SerializeField]
    private GameObject damage;

    [Tooltip("Legacy reference. Coins no longer drop from above.")]
    [SerializeField]
    private GameObject coin;

    [SerializeField] private Vector2 areaHalfSize = new Vector2(9f, 4.5f); // drop area around the player
    [SerializeField] private float minWait = 1.5f;
    [SerializeField] private float maxWait = 3f;

    private float timeUntilNextSpawn;
    private Transform player;

    void Start()
    {
        playerscript p = FindFirstObjectByType<playerscript>();
        if (p != null) player = p.transform;

        timeUntilNextSpawn = Random.Range(minWait, maxWait);
    }

    void Update()
    {
        timeUntilNextSpawn -= Time.deltaTime;
        if (timeUntilNextSpawn > 0f)
        {
            return;
        }

        // Only spawn hazard cubes from the sky; treats (apples) now spawn on the arena floor
        if (damage != null)
        {
            Vector3 center = player != null ? player.position : Vector3.zero;
            Vector3 position = new Vector3(
                center.x + Random.Range(-areaHalfSize.x, areaHalfSize.x),
                0f,
                center.z + Random.Range(-areaHalfSize.y, areaHalfSize.y));
            position.y = InfiniteWorld.HeightAt(position) + transform.position.y;

            Instantiate(damage, position, Quaternion.identity);
        }

        timeUntilNextSpawn = Random.Range(minWait, maxWait);
    }
}
