using UnityEngine;

/// <summary>
/// Greybox news-presenter placeholder: spins on all axes so the TV RT shows motion.
/// </summary>
[DisallowMultipleComponent]
public class NewsAnchorSpinner : MonoBehaviour
{
    [SerializeField] private Vector3 degreesPerSecond = new Vector3(35f, 55f, 25f);

    private void Update()
    {
        transform.Rotate(degreesPerSecond * Time.deltaTime, Space.Self);
    }
}
