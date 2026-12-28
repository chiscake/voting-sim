using UnityEngine;

namespace VotingSim.Street
{
    /// <summary>
    /// Lightweight scene marker placed on every fence post so StreetBarrierLine can snap
    /// new fence runs to existing posts without creating duplicates (even after Bake/Detach).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FencePostAnchor : MonoBehaviour
    {
        public Vector3 AnchorPosition => transform.position;

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.9f, 0.85f, 0.85f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.05f, 0.14f);
        }
#endif
    }
}
