using UnityEngine;
using TMPro;
using UnityEngine.UI;

// The snake head. Moves over the block world like a Minecraft mob (it can hop up small
// ledges but tall cliffs block it), turns to face its direction of travel, grows a body
// segment when eating apples, and has health (hearts) that enemy snakes and falling
// hazards take away. Eating apples and staying out of trouble heal you.
public class playerscript : MonoBehaviour
{
    public const int MaxHealth = 20; // 10 hearts, 2 health per heart

    [Header("Movement")]
    public float speed = 5f;
    [SerializeField] private float turnSpeed = 720f; // degrees per second
    [Tooltip("Highest ledge (in blocks) the snake can hop up onto. Taller walls block it.")]
    [SerializeField] private float maxStepUp = 2.05f;
    [Tooltip("Speed multiplier while swimming through water.")]
    [SerializeField, Range(0.1f, 1f)] private float swampWaterSpeed = 0.6f;
    [SerializeField] private bool loseSegmentOnHazard = true;

    [Header("Health")]
    [SerializeField] private int hazardDamage = 4;
    [SerializeField] private int appleHeal = 2;
    [Tooltip("Seconds after being hurt before health starts coming back by itself.")]
    [SerializeField] private float regenDelay = 6f;
    [SerializeField] private float regenInterval = 2.5f;
    [Tooltip("Seconds of invulnerability after taking a hit.")]
    [SerializeField] private float hurtCooldown = 0.8f;

    [Header("Audio")]
    [Tooltip("Optional custom audio clip for eating apples. If left empty, a crisp crunch is synthesized procedurally.")]
    [SerializeField] private AudioClip eatSound;

    private Rigidbody rb;
    private SnakeBody body;
    private Camera mainCamera;
    private TMP_Text hudText;
    private AudioSource audioSource;
    private AudioClip proceduralChompClip;
    private Renderer headRenderer;

    private Vector3 moveInput;
    private Vector3 knockback;
    private int applesEaten;
    private int snakesDefeated;
    private float lastHurtTime = -100f;
    private float nextRegenTime;

    public int Health { get; private set; } = MaxHealth;
    public bool IsDead { get; private set; }
    public int ApplesEaten => applesEaten;
    public SnakeBody Body => body;

    void Awake()
    {
        // The endless landscape must exist before anything is placed on it
        if (FindFirstObjectByType<InfiniteWorld>() == null)
        {
            new GameObject("InfiniteWorld").AddComponent<InfiniteWorld>();
        }
    }

    void Start()
    {
        Time.timeScale = 1f;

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
        headRenderer = GetComponent<Renderer>();

        // Start standing on top of the blocks
        Vector3 start = transform.position;
        start.y = GroundY(start);
        transform.position = start;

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
            StyleHud();
            UpdateHud();
        }

        // Automatically ensure the other game systems exist in the scene
        if (FindFirstObjectByType<AppleSpawner>() == null)
        {
            new GameObject("AppleSpawner").AddComponent<AppleSpawner>();
        }
        if (FindFirstObjectByType<EnemySnakeSpawner>() == null)
        {
            new GameObject("EnemySnakeSpawner").AddComponent<EnemySnakeSpawner>();
        }
        if (FindFirstObjectByType<HealthHUD>() == null)
        {
            new GameObject("HealthHUD").AddComponent<HealthHUD>();
        }
        if (FindFirstObjectByType<MinimapUI>() == null)
        {
            new GameObject("MinimapUI").AddComponent<MinimapUI>();
        }
    }

    void Update()
    {
        if (IsDead) return;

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

        float factor = 1f;
        // Swimming through water is slow going
        if (InfiniteWorld.HeightAt(transform.position) < InfiniteWorld.WaterLevel)
        {
            factor *= swampWaterSpeed;
        }

        Vector3 step = moveInput * speed * factor * Time.deltaTime + knockback * Time.deltaTime;
        knockback = Vector3.Lerp(knockback, Vector3.zero, 1f - Mathf.Exp(-8f * Time.deltaTime));

        // Move over the blocks: small ledges are hopped up, tall walls block the way
        Vector3 nextPosition = InfiniteWorld.SlideMove(transform.position, step, maxStepUp, out _);

        // Glide up/down block steps instead of teleporting
        float targetY = GroundY(nextPosition);
        float rate = targetY > transform.position.y ? 18f : 10f;
        nextPosition.y = Mathf.Lerp(transform.position.y, targetY, 1f - Mathf.Exp(-rate * Time.deltaTime));
        if (Mathf.Abs(nextPosition.y - targetY) < 0.002f) nextPosition.y = targetY;
        transform.position = nextPosition;

        if (moveInput.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(moveInput);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, turnSpeed * Time.deltaTime);
        }

        // Natural regeneration when you haven't been hurt for a while
        if (Health < MaxHealth && Time.time - lastHurtTime > regenDelay && Time.time >= nextRegenTime)
        {
            nextRegenTime = Time.time + regenInterval;
            Heal(1);
        }

        // Blink while invulnerable after a hit
        if (headRenderer != null)
        {
            bool blinking = Time.time - lastHurtTime < hurtCooldown;
            headRenderer.enabled = !blinking || Mathf.Repeat(Time.time * 12f, 1f) > 0.4f;
        }
    }

    // Ride on top of the blocks, or swim half-submerged at the water surface
    private float GroundY(Vector3 position)
    {
        float ground = InfiniteWorld.HeightAt(position) + transform.localScale.y * 0.5f;
        float swimming = InfiniteWorld.WaterLevel + transform.localScale.y * 0.15f;
        return Mathf.Max(ground, swimming);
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
        if (IsDead || apple == null || !apple.TryConsume())
        {
            return;
        }

        PlayEatSound();

        if (body != null)
        {
            body.AddSegment();
        }

        applesEaten++;
        Heal(appleHeal);
        UpdateHud();
    }

    // ---------------------------------------------------------------- Health

    // Returns true if the hit landed (false while invulnerable or already dead)
    public bool TakeDamage(int amount, Vector3 source, float knockbackForce = 7f)
    {
        if (IsDead || amount <= 0 || Time.time - lastHurtTime < hurtCooldown)
        {
            return false;
        }

        lastHurtTime = Time.time;
        nextRegenTime = Time.time + regenDelay;
        Health = Mathf.Max(0, Health - amount);

        Vector3 away = transform.position - source;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f) away = -transform.forward;
        knockback = away.normalized * knockbackForce;

        PlaySound(GameSounds.Hurt, 0.8f, Random.Range(0.9f, 1.1f));
        if (HealthHUD.Instance != null) HealthHUD.Instance.OnDamaged();

        if (Health <= 0)
        {
            Die();
        }
        return true;
    }

    public void Heal(int amount)
    {
        if (IsDead || amount <= 0) return;
        Health = Mathf.Min(MaxHealth, Health + amount);
    }

    // Called by an enemy snake when the player defeats it
    public void OnEnemyDefeated()
    {
        if (IsDead) return;
        snakesDefeated++;
        Heal(4);
        if (body != null)
        {
            body.AddSegment();
            body.AddSegment();
        }
        PlaySound(GameSounds.Victory, 0.7f, 1f);
        UpdateHud();
    }

    private void Die()
    {
        IsDead = true;
        if (headRenderer != null) headRenderer.enabled = true;
        PlaySound(GameSounds.Death, 0.9f, 1f);
        if (HealthHUD.Instance != null)
        {
            HealthHUD.Instance.ShowGameOver(applesEaten, snakesDefeated, body != null ? body.SegmentCount + 1 : 1);
        }
    }

    // ---------------------------------------------------------------- Audio

    public void PlayEatSound()
    {
        EnsureAudioSource();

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

    private void PlaySound(AudioClip clip, float volume, float pitch)
    {
        if (clip == null) return;
        EnsureAudioSource();
        audioSource.pitch = pitch;
        audioSource.PlayOneShot(clip, volume);
    }

    private void EnsureAudioSource()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }
    }

    // Called for hits on falling hazard objects from above
    public void HandleFallingObject(objectScript fallingObject)
    {
        if (IsDead || !fallingObject.TryConsume())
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
            if (TakeDamage(hazardDamage, fallingObject.transform.position, 3f) && loseSegmentOnHazard && body != null)
            {
                body.RemoveSegment();
            }
        }

        UpdateHud();
        Destroy(fallingObject.gameObject);
    }

    // ---------------------------------------------------------------- Score HUD

    // Big, outlined score text pinned to the top-right corner, scaling with screen size
    private void StyleHud()
    {
        CanvasScaler scaler = hudText.canvas != null ? hudText.canvas.GetComponent<CanvasScaler>() : null;
        if (scaler != null)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        RectTransform rect = hudText.rectTransform;
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-40f, -32f);
        rect.sizeDelta = new Vector2(560f, 220f);

        hudText.enableAutoSizing = false;
        hudText.fontSize = 46f;
        hudText.alignment = TextAlignmentOptions.TopRight;
        hudText.lineSpacing = 8f;
        hudText.color = Color.white;
        hudText.outlineWidth = 0.22f;
        hudText.outlineColor = new Color32(0, 0, 0, 220);
    }

    private void UpdateHud()
    {
        if (hudText != null)
        {
            int segmentCount = body != null ? body.SegmentCount : 0;
            hudText.text = $"Apples: {applesEaten}\nLength: {segmentCount + 1}\nSnakes Defeated: {snakesDefeated}";
        }
    }
}
