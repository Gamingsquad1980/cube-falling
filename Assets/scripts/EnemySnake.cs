using System.Collections.Generic;
using UnityEngine;

// A hostile snake that roams the block world.
//  - Wandering: slithers around, and heads for any nearby apple to steal and eat it (growing longer).
//  - Hunting: when the player comes close it hisses, chases them, and lunges when near.
//    Its head biting the player's head or body costs the player health. After a bite it backs off briefly.
//  - Fighting back: ram the enemy's BODY with your head to hurt it. Each hit knocks off a segment.
//    After enough hits it bursts apart, and the player gets health and length as a reward.
public class EnemySnake : MonoBehaviour
{
    public static readonly List<EnemySnake> All = new List<EnemySnake>();

    [Header("Movement")]
    [SerializeField] private float wanderSpeed = 3.0f;
    [SerializeField] private float chaseSpeed = 4.2f;
    [SerializeField] private float lungeSpeed = 5.6f;
    [SerializeField] private float lungeRange = 4.5f;
    [SerializeField] private float turnSpeed = 210f; // degrees per second
    [SerializeField] private float maxStepUp = 2.05f;

    [Header("Senses")]
    [SerializeField] private float aggroRange = 16f;
    [SerializeField] private float loseInterestRange = 28f;
    [SerializeField] private float foodRange = 22f;

    [Header("Combat")]
    [SerializeField] private int biteDamage = 3;
    [SerializeField] private float biteCooldown = 1.3f;
    [SerializeField] private int maxHealth = 3;
    [SerializeField] private int maxSegments = 14;

    private SnakeBody body;
    private playerscript player;
    private AudioSource audioSource;
    private Renderer[] renderers;
    private Color mainColor, stripeColor;

    private Vector3 heading = Vector3.forward;
    private Vector3 wanderHeading = Vector3.forward;
    private Vector3 detourHeading;
    private Vector3 knockback;
    private int health;
    private bool chasing;
    private float wigglePhase;
    private float nextWanderTurn, retreatUntil, detourUntil, nextBiteTime, invulnerableUntil, flashUntil;

    public Vector3 WorldPosition => transform.position;
    public bool IsChasing => chasing;

    // ---------------------------------------------------------------- Creation

    public static EnemySnake Create(Vector3 position, int segments, Color main, Color stripe)
    {
        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
        head.name = "EnemySnake";
        Object.Destroy(head.GetComponent<Collider>()); // combat uses distance checks, not physics
        head.transform.position = position;
        head.transform.localScale = Vector3.one * 0.9f;
        head.GetComponent<Renderer>().sharedMaterial = MakeMaterial(main * 0.85f, Color.black);

        AddFacePart(head.transform, "EyeL", new Vector3(-0.26f, 0.2f, 0.5f), new Vector3(0.24f, 0.22f, 0.06f), Color.white, Color.black);
        AddFacePart(head.transform, "EyeR", new Vector3(0.26f, 0.2f, 0.5f), new Vector3(0.24f, 0.22f, 0.06f), Color.white, Color.black);
        // Glowing red pupils make them look angry
        AddFacePart(head.transform, "PupilL", new Vector3(-0.22f, 0.17f, 0.53f), new Vector3(0.1f, 0.14f, 0.04f), Color.red, new Color(2.5f, 0.1f, 0.1f));
        AddFacePart(head.transform, "PupilR", new Vector3(0.22f, 0.17f, 0.53f), new Vector3(0.1f, 0.14f, 0.04f), Color.red, new Color(2.5f, 0.1f, 0.1f));
        AddFacePart(head.transform, "FangL", new Vector3(-0.16f, -0.38f, 0.5f), new Vector3(0.08f, 0.2f, 0.06f), Color.white, Color.black);
        AddFacePart(head.transform, "FangR", new Vector3(0.16f, -0.38f, 0.5f), new Vector3(0.08f, 0.2f, 0.06f), Color.white, Color.black);

        // The body must be added after the head is positioned (it records the head's path from here)
        SnakeBody body = head.AddComponent<SnakeBody>();
        body.SetSegmentMaterials(MakeMaterial(main, Color.black), MakeMaterial(stripe, Color.black));

        EnemySnake snake = head.AddComponent<EnemySnake>();
        snake.body = body;
        snake.mainColor = main;
        snake.stripeColor = stripe;
        for (int i = 0; i < segments; i++)
        {
            body.AddSegment();
        }
        return snake;
    }

    private static void AddFacePart(Transform head, string name, Vector3 localPosition, Vector3 localScale, Color color, Color emission)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        Object.Destroy(part.GetComponent<Collider>());
        part.transform.SetParent(head, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = localScale;
        part.GetComponent<Renderer>().sharedMaterial = MakeMaterial(color, emission);
    }

    private static Material MakeMaterial(Color color, Color emission)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        Material material = new Material(shader);
        material.SetColor("_BaseColor", color);
        material.SetColor("_Color", color);
        material.SetFloat("_Smoothness", 0.15f);
        material.SetFloat("_Glossiness", 0.15f);
        if (emission.maxColorComponent > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
        }
        return material;
    }

    // ---------------------------------------------------------------- Lifecycle

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    private void Start()
    {
        health = maxHealth;
        wigglePhase = Random.Range(0f, 10f);
        heading = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
        wanderHeading = heading;

        if (body == null) body = GetComponent<SnakeBody>();
        player = FindFirstObjectByType<playerscript>();

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.minDistance = 4f;
        audioSource.maxDistance = 40f;
    }

    private void Update()
    {
        if (player == null) player = FindFirstObjectByType<playerscript>();
        float now = Time.time;
        float dt = Time.deltaTime;

        Vector3 position = transform.position;
        bool playerAlive = player != null && !player.IsDead;
        Vector3 toPlayer = playerAlive ? Flat(player.transform.position - position) : Vector3.zero;
        float playerDistance = toPlayer.magnitude;

        Vector3 desired = heading;
        float moveSpeed = wanderSpeed;

        if (now < detourUntil)
        {
            // Walking around an obstacle
            desired = detourHeading;
            moveSpeed = chasing ? chaseSpeed : wanderSpeed;
        }
        else if (playerAlive && now < retreatUntil)
        {
            // Back off after a bite, or after being hit
            desired = playerDistance > 0.01f ? -toPlayer / playerDistance : -heading;
            moveSpeed = chaseSpeed;
        }
        else if (playerAlive && (playerDistance < aggroRange || (chasing && playerDistance < loseInterestRange)))
        {
            if (!chasing)
            {
                chasing = true;
                PlaySound(GameSounds.Hiss, 0.8f, Random.Range(0.85f, 1.15f));
            }
            // Aim a little ahead of where the player is going
            Vector3 predicted = player.transform.position + player.transform.forward * Mathf.Min(playerDistance * 0.3f, 3f);
            desired = Flat(predicted - position).normalized;
            moveSpeed = playerDistance < lungeRange ? lungeSpeed : chaseSpeed;
        }
        else
        {
            chasing = false;
            Apple food = FindNearestApple(position);
            if (food != null)
            {
                Vector3 toFood = Flat(food.WorldPosition - position);
                desired = toFood.normalized;
                moveSpeed = wanderSpeed * 1.15f;
                if (toFood.magnitude < 0.9f)
                {
                    EatApple(food);
                }
            }
            else
            {
                if (now >= nextWanderTurn)
                {
                    nextWanderTurn = now + Random.Range(2f, 4.5f);
                    wanderHeading = Quaternion.Euler(0f, Random.Range(-100f, 100f), 0f) * heading;
                    // Don't drift too far away from the action
                    if (playerAlive && playerDistance > 40f)
                    {
                        wanderHeading = Vector3.Slerp(wanderHeading, toPlayer.normalized, 0.6f).normalized;
                    }
                }
                desired = wanderHeading;
            }
        }

        // Steer smoothly, with a side-to-side slither
        if (desired.sqrMagnitude > 0.0001f)
        {
            heading = Vector3.RotateTowards(heading, desired.normalized, turnSpeed * Mathf.Deg2Rad * dt, 0f);
            heading.y = 0f;
            heading.Normalize();
        }
        float wiggle = Mathf.Sin(now * 5f + wigglePhase) * 22f;
        Vector3 moveDirection = Quaternion.Euler(0f, wiggle, 0f) * heading;

        if (InfiniteWorld.HeightAt(position) < InfiniteWorld.WaterLevel)
        {
            moveSpeed *= 0.6f;
        }

        Vector3 step = moveDirection * moveSpeed * dt + knockback * dt;
        knockback = Vector3.Lerp(knockback, Vector3.zero, 1f - Mathf.Exp(-8f * dt));
        Vector3 next = InfiniteWorld.SlideMove(position, step, maxStepUp, out bool blocked);
        if (blocked && now >= detourUntil)
        {
            // A wall is in the way: pick a new direction for a moment
            float turn = Random.Range(70f, 150f) * (Random.value < 0.5f ? -1f : 1f);
            detourHeading = Quaternion.Euler(0f, turn, 0f) * heading;
            detourUntil = now + Random.Range(0.6f, 1.2f);
            wanderHeading = detourHeading;
        }

        float targetY = GroundY(next);
        float rate = targetY > position.y ? 18f : 10f;
        next.y = Mathf.Lerp(position.y, targetY, 1f - Mathf.Exp(-rate * dt));
        transform.position = next;
        if (moveDirection.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(moveDirection);
        }

        if (playerAlive)
        {
            CheckCombat(now);
        }

        // Flash after being hit
        if (renderers == null || renderers.Length == 0) renderers = GetComponentsInChildren<Renderer>();
        bool visible = now >= flashUntil || Mathf.Repeat(now * 14f, 1f) > 0.45f;
        foreach (Renderer r in renderers)
        {
            if (r != null) r.enabled = visible;
        }
        if (body != null)
        {
            foreach (Transform segment in body.Segments)
            {
                if (segment != null && segment.TryGetComponent(out Renderer r)) r.enabled = visible;
            }
        }
    }

    private float GroundY(Vector3 position)
    {
        float ground = InfiniteWorld.HeightAt(position) + transform.localScale.y * 0.5f;
        float swimming = InfiniteWorld.WaterLevel + transform.localScale.y * 0.15f;
        return Mathf.Max(ground, swimming);
    }

    // ---------------------------------------------------------------- Combat

    private void CheckCombat(float now)
    {
        Vector3 head = transform.position;
        Transform playerHead = player.transform;

        // Our head bites the player's head or body
        if (now >= nextBiteTime)
        {
            bool bite = Touching(head, playerHead.position, 0.95f);
            if (!bite && player.Body != null)
            {
                foreach (Transform segment in player.Body.Segments)
                {
                    if (segment != null && Touching(head, segment.position, 0.85f))
                    {
                        bite = true;
                        break;
                    }
                }
            }

            if (bite)
            {
                nextBiteTime = now + biteCooldown;
                if (player.TakeDamage(biteDamage, head))
                {
                    retreatUntil = now + 1f;
                }
                return; // a bite this frame doesn't also count as the player ramming us
            }
        }

        // The player's head rams our body
        if (now >= invulnerableUntil && body != null)
        {
            foreach (Transform segment in body.Segments)
            {
                if (segment != null && Touching(playerHead.position, segment.position, 0.85f))
                {
                    TakeHit(playerHead.position);
                    break;
                }
            }
        }
    }

    private static bool Touching(Vector3 a, Vector3 b, float radius)
    {
        return Mathf.Abs(a.y - b.y) < 1.5f && Flat(a - b).sqrMagnitude < radius * radius;
    }

    private void TakeHit(Vector3 from)
    {
        health--;
        invulnerableUntil = Time.time + 0.6f;
        flashUntil = Time.time + 0.45f;
        retreatUntil = Time.time + 1.4f;
        nextBiteTime = Mathf.Max(nextBiteTime, Time.time + 0.8f);

        Vector3 away = Flat(transform.position - from);
        knockback = (away.sqrMagnitude > 0.0001f ? away.normalized : -heading) * 6f;

        if (body != null) body.RemoveSegment();
        PlaySound(GameSounds.Hit, 1f, Random.Range(0.9f, 1.1f));

        if (health <= 0)
        {
            Die();
        }
    }

    private void Die()
    {
        // Burst into little blocks
        SpawnPoof(transform.position, mainColor, stripeColor, 10);
        if (body != null)
        {
            foreach (Transform segment in body.Segments)
            {
                if (segment != null) SpawnPoof(segment.position, mainColor, stripeColor, 3);
            }
        }

        if (player != null) player.OnEnemyDefeated();
        Destroy(gameObject); // SnakeBody cleans up its segments
    }

    private static void SpawnPoof(Vector3 position, Color a, Color b, int count)
    {
        Material ma = MakeMaterial(a, Color.black);
        Material mb = MakeMaterial(b, Color.black);
        for (int i = 0; i < count; i++)
        {
            GameObject bit = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bit.name = "SnakeBit";
            bit.transform.position = position + Random.insideUnitSphere * 0.3f;
            bit.transform.rotation = Random.rotation;
            bit.transform.localScale = Vector3.one * Random.Range(0.15f, 0.3f);
            bit.GetComponent<Renderer>().sharedMaterial = i % 2 == 0 ? ma : mb;
            Rigidbody rb = bit.AddComponent<Rigidbody>();
            rb.linearVelocity = new Vector3(Random.Range(-3f, 3f), Random.Range(3f, 6f), Random.Range(-3f, 3f));
            rb.angularVelocity = Random.insideUnitSphere * 10f;
            Destroy(bit, Random.Range(1.2f, 1.8f));
        }
    }

    // ---------------------------------------------------------------- Food

    private Apple FindNearestApple(Vector3 position)
    {
        AppleSpawner spawner = AppleSpawner.Instance;
        if (spawner == null) return null;

        Apple best = null;
        float bestDistance = foodRange * foodRange;
        foreach (Apple apple in spawner.ActiveApples)
        {
            if (apple == null) continue;
            float d = Flat(apple.WorldPosition - position).sqrMagnitude;
            if (d < bestDistance)
            {
                bestDistance = d;
                best = apple;
            }
        }
        return best;
    }

    private void EatApple(Apple apple)
    {
        if (!apple.TryConsume()) return;
        PlaySound(SoundSynthesizer.CreateChompSound(), 0.8f, Random.Range(0.7f, 0.85f));
        if (body != null && body.SegmentCount < maxSegments)
        {
            body.AddSegment();
        }
    }

    // ---------------------------------------------------------------- Helpers

    private void PlaySound(AudioClip clip, float volume, float pitch)
    {
        if (audioSource == null || clip == null) return;
        audioSource.pitch = pitch;
        audioSource.PlayOneShot(clip, volume);
    }

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }
}
