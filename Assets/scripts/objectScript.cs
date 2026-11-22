using System.Collections;
using UnityEngine;

public class objectScript : MonoBehaviour
{
    [SerializeField] private bool isCoin;

    private bool destroyScheduled;

    private bool consumed;

    public bool IsCoin => isCoin;

    // Returns true only the first time, so one object can't be counted by two snake parts.
    public bool TryConsume()
    {
        if (consumed)
        {
            return false;
        }

        consumed = true;
        return true;
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("ground") && !destroyScheduled)
        {
            destroyScheduled = true;
            StartCoroutine(DestroyAfterDelay());
        }
    }

    private IEnumerator DestroyAfterDelay()
    {
        yield return new WaitForSeconds(3f);
        Destroy(gameObject);
    }
}
