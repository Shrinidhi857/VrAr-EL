using UnityEngine;

namespace Electrode.Mounting
{
    public enum MountSurfaceType
    {
        WallOnly,
        GroundOnly,
        Free
    }

    /// <summary>
    /// Enforces which surface a circuit device can mount/drag on (WallOnly vs GroundOnly)
    /// and aligns the device using its Mount_Point or Mount_Point_ground child empty so it sits flush.
    /// </summary>
    [DisallowMultipleComponent]
    public class SurfaceMountConstraint : MonoBehaviour
    {
        [SerializeField] private MountSurfaceType mountSurfaceType = MountSurfaceType.WallOnly;
        [SerializeField] private Transform mountPoint;
        [SerializeField] private float surfaceOffset = 0f;

        public MountSurfaceType SurfaceType => mountSurfaceType;
        public Transform MountPoint => mountPoint;
        public float SurfaceOffset => surfaceOffset;

        private void Awake()
        {
            AutoDiscoverMountPoint();
        }

        public void Configure(MountSurfaceType type, Transform customMount = null, float offset = 0f)
        {
            mountSurfaceType = type;
            if (customMount != null) mountPoint = customMount;
            surfaceOffset = offset;
            AutoDiscoverMountPoint();
        }

        public void AutoDiscoverMountPoint()
        {
            if (mountPoint != null) return;

            if (mountSurfaceType == MountSurfaceType.GroundOnly)
            {
                mountPoint = FindDeepChild(transform, "Mount_Point_ground")
                          ?? FindDeepChild(transform, "Mount_Point");
            }
            else if (mountSurfaceType == MountSurfaceType.WallOnly)
            {
                mountPoint = FindDeepChild(transform, "Mount_Point");
            }
        }

        /// <summary>
        /// Moves the device root so that its MountPoint sits flush at targetSurfacePoint (+ normal * surfaceOffset).
        /// </summary>
        public void PlaceMountAt(Vector3 targetSurfacePoint, Vector3 surfaceNormal)
        {
            AutoDiscoverMountPoint();
            Vector3 desiredMountWorld = targetSurfacePoint + surfaceNormal.normalized * surfaceOffset;

            if (mountPoint != null)
            {
                Vector3 rootToMount = mountPoint.position - transform.position;
                transform.position = desiredMountWorld - rootToMount;
            }
            else
            {
                transform.position = desiredMountWorld;
            }
        }

        private static Transform FindDeepChild(Transform parent, string childName)
        {
            if (parent == null || string.IsNullOrEmpty(childName)) return null;
            foreach (Transform child in parent)
            {
                if (child.name.Equals(childName, System.StringComparison.OrdinalIgnoreCase))
                    return child;
                Transform found = FindDeepChild(child, childName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
