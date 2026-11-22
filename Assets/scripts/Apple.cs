using UnityEngine;

// Placed on every apple. Handles idle bobbing and rotation animation,
// collision/trigger detection with the snake, and consumption lifecycle.
public class Apple : MonoBehaviour
{
    private AppleSpawner spawner;
    private bool consumed;
    private Vector3 basePosition;
    private float bobOffset;

    public Vector3 WorldPosition => transform.position;

    private void Start()
    {
        basePosition = transform.position;
        bobOffset = Random.Range(0f, Mathf.PI * 2f);
    }

    private void Update()
    {
        if (consumed) return;

        // Gentle hover and spin so the apple looks attractive and alive
        float bob = Mathf.Sin(Time.time * 3f + bobOffset) * 0.06f;
        transform.position = new Vector3(basePosition.x, basePosition.y + bob, basePosition.z);
        transform.Rotate(Vector3.up, 50f * Time.deltaTime, Space.World);
    }

    public void Init(AppleSpawner owner)
    {
        spawner = owner;
        basePosition = transform.position;
    }

    // Returns true on first consumption call, ensuring an apple is only eaten once
    public bool TryConsume()
    {
        if (consumed) return false;
        consumed = true;

        if (spawner != null)
        {
            spawner.OnAppleConsumed(this);
        }

        Destroy(gameObject);
        return true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (consumed) return;

        playerscript player = other.GetComponent<playerscript>();
        if (player == null)
        {
            player = other.GetComponentInParent<playerscript>();
        }

        if (player != null)
        {
            player.EatApple(this);
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (consumed) return;

        playerscript player = collision.gameObject.GetComponent<playerscript>();
        if (player == null)
        {
            player = collision.gameObject.GetComponentInParent<playerscript>();
        }

        if (player != null)
        {
            player.EatApple(this);
        }
    }
}
