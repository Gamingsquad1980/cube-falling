using UnityEngine;

// Drops hazard objects somewhere over the arena every few seconds.
// Coins no longer fall from the sky; apples are spawned directly onto the arena floor by AppleSpawner.
public class spawner : MonoBehaviour
{
    [SerializeField]
    private GameObject damage;

    [Tooltip("Legacy reference. Coins no longer drop from above.")]
    [SerializeField]
    private GameObject coin;

    [SerializeField] private Vector2 areaHalfSize = new Vector2(9f, 4.5f); // keep in sync with the player's arena
    [SerializeField] private float minWait = 1.5f;
    [SerializeField] private float maxWait = 3f;

    private float timeUntilNextSpawn;

    void Start()
    {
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
            Vector3 position = new Vector3(
                Random.Range(-areaHalfSize.x, areaHalfSize.x),
                transform.position.y,
                Random.Range(-areaHalfSize.y, areaHalfSize.y));

            Instantiate(damage, position, Quaternion.identity);
        }

        timeUntilNextSpawn = Random.Range(minWait, maxWait);
    }
}
