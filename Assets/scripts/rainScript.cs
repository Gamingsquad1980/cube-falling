using UnityEngine;

public class rainScript : MonoBehaviour
{
    [SerializeField] private bool isCoin;

    private RainSpawner spawner;
    private bool destroyScheduled;

    public bool IsCoin => isCoin;

    public void SetSpawner(RainSpawner owner)
    {
        spawner = owner;
    }

    public void PrepareForSpawn()
    {
        destroyScheduled = false;

        if (TryGetComponent<Rigidbody>(out Rigidbody body))
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("ground") && !destroyScheduled)
        {
            destroyScheduled = true;
            if (spawner != null)
            {
                spawner.ReturnRaindrop(this);
            }
            else
            {
                Destroy(gameObject);
            }
        }
    }
}
