using UnityEngine;

/// <summary>Slides a door panel aside when the player comes near. Moves the rendered mesh only; the doorway stays walkable.</summary>
public class SlidingDoor : MonoBehaviour
{
    public Vector3 openOffset = new Vector3(1f, 0f, 0f);
    public Vector3 sensorPoint;
    public float triggerDistance = 3f;
    public float speed = 1.6f;

    Vector3 closed;
    float amount;
    Transform player;

    void Start()
    {
        closed = transform.position;
        var walker = FindAnyObjectByType<FirstPersonWalker>();
        if (walker != null) player = walker.transform;
    }

    void Update()
    {
        if (player == null) return;
        var flat = player.position - sensorPoint;
        flat.y = 0f;
        float target = flat.magnitude < triggerDistance ? 1f : 0f;
        amount = Mathf.MoveTowards(amount, target, speed * Time.deltaTime);
        transform.position = closed + openOffset * Mathf.SmoothStep(0f, 1f, amount);
    }
}
