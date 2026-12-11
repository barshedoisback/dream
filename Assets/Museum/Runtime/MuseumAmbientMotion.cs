using UnityEngine;

/// <summary>Slow orrery rotation and floating-book drift. Anomaly logic can replace this later.</summary>
public class MuseumAmbientMotion : MonoBehaviour
{
    [SerializeField] Transform orrery;
    [SerializeField] Transform[] orreryRings = new Transform[0];
    [SerializeField] Transform[] floatingBooks = new Transform[0];

    public float OrrerySpeed { get; set; } = 1f;

    Vector3[] bookPositions;
    Quaternion[] bookRotations;

    public void Configure(Transform orreryRoot, Transform[] rings, Transform[] books)
    {
        orrery = orreryRoot;
        orreryRings = rings;
        floatingBooks = books;
    }

    void Start()
    {
        bookPositions = new Vector3[floatingBooks.Length];
        bookRotations = new Quaternion[floatingBooks.Length];
        for (int i = 0; i < floatingBooks.Length; i++)
        {
            bookPositions[i] = floatingBooks[i].localPosition;
            bookRotations[i] = floatingBooks[i].localRotation;
        }
    }

    void Update()
    {
        if (orrery != null) orrery.Rotate(Vector3.up, 2.5f * OrrerySpeed * Time.deltaTime, Space.World);
        for (int i = 0; i < orreryRings.Length; i++)
        {
            if (orreryRings[i] != null) orreryRings[i].Rotate(Vector3.up, (i % 2 == 0 ? 5f : -4f) * OrrerySpeed * Time.deltaTime, Space.Self);
        }
        for (int i = 0; i < floatingBooks.Length; i++)
        {
            if (floatingBooks[i] == null) continue;
            float t = Time.time * 0.65f + i * 0.73f;
            floatingBooks[i].localPosition = bookPositions[i] + new Vector3(0f, Mathf.Sin(t) * 0.12f, 0f);
            floatingBooks[i].localRotation = bookRotations[i] * Quaternion.Euler(Mathf.Sin(t * 0.8f) * 4f, Mathf.Cos(t * 0.6f) * 5f, 0f);
        }
    }
}
