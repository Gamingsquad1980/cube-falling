using UnityEngine;

// Put this on the Main Camera. It keeps the camera at a location behind the snake,
// moving in lockstep with the snake head so movement is completely smooth and shake-free.
public class CameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target; // the snake head; found automatically if left empty
    [SerializeField] private Vector3 offset = new Vector3(0f, 6f, -8f); // behind and above the snake
    [SerializeField] private float lookAtHeight = 0.5f;

    [Header("Follow Settings")]
    [Tooltip("If disabled (default), the camera locks directly to the offset with zero lag and zero shake. If enabled, smoothly tracks the target.")]
    [SerializeField] private bool smoothFollow = false;
    [SerializeField] private float smoothSpeed = 15f;

    [Tooltip("If true, the camera rotates to stay behind the direction the snake is facing. If false (default), keeps a steady perspective.")]
    [SerializeField] private bool followSnakeRotation = false;

    [Header("Terrain")]
    [Tooltip("Minimum clearance above hills and mountains so the camera never goes inside them.")]
    [SerializeField] private float groundClearance = 2f;

    private float terrainLift;

    private void Start()
    {
        if (target == null)
        {
            playerscript player = FindFirstObjectByType<playerscript>();
            if (player != null)
            {
                target = player.transform;
            }
        }

        if (target == null)
        {
            Debug.LogError("CameraFollow has no target to follow.", this);
            enabled = false;
            return;
        }

        SnapToTarget();
    }

    private void LateUpdate()
    {
        if (target == null) return;

        Vector3 desiredPosition = CalculateDesiredPosition();
        Quaternion desiredRotation = CalculateDesiredRotation(desiredPosition);

        if (smoothFollow)
        {
            float t = 1f - Mathf.Exp(-smoothSpeed * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desiredPosition, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, desiredRotation, t);
        }
        else
        {
            transform.position = desiredPosition;
            transform.rotation = desiredRotation;
        }
    }

    public void SnapToTarget()
    {
        if (target == null) return;
        Vector3 desiredPosition = CalculateDesiredPosition();
        transform.position = desiredPosition;
        transform.rotation = CalculateDesiredRotation(desiredPosition);
    }

    private Vector3 CalculateDesiredPosition()
    {
        Vector3 position = followSnakeRotation
            ? target.position + target.rotation * offset
            : target.position + offset;

        // Rise over mountains behind the snake (instantly, to avoid clipping) and ease back down
        Vector3 midpoint = Vector3.Lerp(position, target.position, 0.5f);
        float groundY = Mathf.Max(InfiniteWorld.HeightAt(position), InfiniteWorld.HeightAt(midpoint)) + groundClearance;
        float neededLift = Mathf.Max(0f, groundY - position.y);
        terrainLift = neededLift >= terrainLift
            ? neededLift
            : Mathf.Lerp(terrainLift, neededLift, 1f - Mathf.Exp(-3f * Time.deltaTime));
        position.y += terrainLift;
        return position;
    }

    private Quaternion CalculateDesiredRotation(Vector3 currentPosition)
    {
        Vector3 lookTarget = target.position + Vector3.up * lookAtHeight;
        Vector3 direction = lookTarget - currentPosition;
        if (direction.sqrMagnitude > 0.0001f)
        {
            return Quaternion.LookRotation(direction);
        }
        return transform.rotation;
    }
}
