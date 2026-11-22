using UnityEngine;

// Added automatically to each body segment. Forwards hits from falling objects to the
// head, so treats and hazards count when they land on any part of the snake.
public class SnakeSegment : MonoBehaviour
{
    private playerscript head;

    public void Init(SnakeBody owner)
    {
        head = owner.GetComponent<playerscript>();
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (head != null && collision.gameObject.TryGetComponent(out objectScript fallingObject))
        {
            head.HandleFallingObject(fallingObject);
        }
    }
}
