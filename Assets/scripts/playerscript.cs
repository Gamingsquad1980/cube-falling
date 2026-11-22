using UnityEngine;
using TMPro;

// The snake head. Moves smoothly on the X/Z plane, turns to face its direction of travel,
// grows a body segment when eating apples, and plays a crunch/bite sound effect.
public class playerscript : MonoBehaviour
{
    private const int StartingLives = 3;

    [Header("Movement")]
    public float speed = 5f;
    [SerializeField] private float turnSpeed = 720f; // degrees per second
    [SerializeField] private Vector2 arenaHalfSize = new Vector2(9f, 4.5f); // matches the 20x10 ground
    [SerializeField] private bool loseSegmentOnHazard = true;

    [Header("Audio")]
    [Tooltip("Optional custom audio clip for eating apples. If left empty, a crisp crunch is synthesized procedurally.")]
    [SerializeField] private AudioClip eatSound;

    private Rigidbody rb;
    private SnakeBody body;
    private Camera mainCamera;
    private TMP_Text hudText;
    private AudioSource audioSource;
    private AudioClip proceduralChompClip;

    private Vector3 moveInput;
    private int applesEaten;
    private int livesRemaining = StartingLives;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            // Kinematic so falling hazard cubes can't physically knock the head around
            rb.isKinematic = true;
            rb.constraints = RigidbodyConstraints.None;
        }

        body = GetComponent<SnakeBody>();
        if (body == null)
        {
            body = gameObject.AddComponent<SnakeBody>();
        }

        mainCamera = Camera.main;
        if (mainCamera != null && mainCamera.GetComponent<CameraFollow>() == null)
        {
            mainCamera.gameObject.AddComponent<CameraFollow>();
        }

        // Audio setup
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f; // 2D clean audio
        }

        if (eatSound == null)
        {
            eatSound = Resources.Load<AudioClip>("sounds/apple_eat") ?? Resources.Load<AudioClip>("apple_eat");
        }

        // HUD setup
        GameObject hudObject = GameObject.Find("coinscore");
        if (hudObject != null)
        {
            hudText = hudObject.GetComponent<TMP_Text>();
        }

        if (hudText == null)
        {
            Debug.LogWarning("TextMeshPro HUD 'coinscore' not found in scene. Score will not be shown on UI.");
        }
        else
        {
            UpdateHud();
        }

        // Automatically ensure the AppleSpawner exists in the scene
        if (FindFirstObjectByType<AppleSpawner>() == null)
        {
            GameObject spawnerObj = new GameObject("AppleSpawner");
            spawnerObj.AddComponent<AppleSpawner>();
        }

        // Automatically ensure the Minimap exists in the scene
        if (FindFirstObjectByType<MinimapUI>() == null)
        {
            GameObject minimapObj = new GameObject("MinimapUI");
            minimapObj.AddComponent<MinimapUI>();
        }
    }

    void Update()
    {
        Vector3 input = new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"));
        input = Vector3.ClampMagnitude(input, 1f);

        // Make "up" on the keyboard mean "away from the camera", whatever way the camera faces.
        if (mainCamera != null)
        {
            Vector3 forward = Vector3.ProjectOnPlane(mainCamera.transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(mainCamera.transform.right, Vector3.up).normalized;
            input = right * input.x + forward * input.z;
        }

        moveInput = input;

        // Move per frame in Update so the snake, camera, and minimap are silky smooth on every render frame
        Vector3 nextPosition = transform.position + moveInput * speed * Time.deltaTime;
        nextPosition.x = Mathf.Clamp(nextPosition.x, -arenaHalfSize.x, arenaHalfSize.x);
        nextPosition.z = Mathf.Clamp(nextPosition.z, -arenaHalfSize.y, arenaHalfSize.y);
        transform.position = nextPosition;

        if (moveInput.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(moveInput);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, turnSpeed * Time.deltaTime);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        Apple apple = other.GetComponent<Apple>();
        if (apple == null)
        {
            apple = other.GetComponentInParent<Apple>();
        }

        if (apple != null)
        {
            EatApple(apple);
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        Apple apple = collision.gameObject.GetComponent<Apple>();
        if (apple == null)
        {
            apple = collision.gameObject.GetComponentInParent<Apple>();
        }

        if (apple != null)
        {
            EatApple(apple);
            return;
        }

        // Falling hazards
        if (collision.gameObject.TryGetComponent(out objectScript fallingObject))
        {
            HandleFallingObject(fallingObject);
        }
    }

    public void EatApple(Apple apple)
    {
        if (apple == null || !apple.TryConsume())
        {
            return;
        }

        // 1. Play eating sound
        PlayEatSound();

        // 2. Make snake body grow
        if (body != null)
        {
            body.AddSegment();
        }

        applesEaten++;

        // 3. Update HUD (apple disappear is handled inside apple.TryConsume)
        UpdateHud();
    }

    public void PlayEatSound()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        AudioClip clipToPlay = eatSound;
        if (clipToPlay == null)
        {
            clipToPlay = Resources.Load<AudioClip>("sounds/apple_eat") ?? Resources.Load<AudioClip>("apple_eat");
            if (clipToPlay != null)
            {
                eatSound = clipToPlay;
            }
        }

        if (clipToPlay == null)
        {
            if (proceduralChompClip == null)
            {
                proceduralChompClip = SoundSynthesizer.CreateChompSound();
            }
            clipToPlay = proceduralChompClip;
        }

        if (clipToPlay != null)
        {
            audioSource.pitch = Random.Range(0.94f, 1.08f);
            audioSource.PlayOneShot(clipToPlay, 0.95f);
        }
    }

    // Called for hits on falling hazard objects from above
    public void HandleFallingObject(objectScript fallingObject)
    {
        if (!fallingObject.TryConsume())
        {
            return;
        }

        if (fallingObject.IsCoin)
        {
            // Legacy coin support if any remain
            PlayEatSound();
            body.AddSegment();
            applesEaten++;
        }
        else
        {
            livesRemaining = Mathf.Max(0, livesRemaining - 1);
            if (loseSegmentOnHazard && body != null)
            {
                body.RemoveSegment();
            }
        }

        UpdateHud();
        Destroy(fallingObject.gameObject);
    }

    private void UpdateHud()
    {
        if (hudText != null)
        {
            int segmentCount = body != null ? body.SegmentCount : 0;
            hudText.text = $"Apples: {applesEaten}\nLives: {livesRemaining}\nLength: {segmentCount + 1}";
        }
    }
}
