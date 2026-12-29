using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// The camera behind her (as the browser's CampusStage.placeCamera): looking at her head from FOLLOW's distance and
    /// pitch, turned by a drag with the left or right mouse button, zoomed by the wheel, and pulled in where something
    /// stands between it and her (a sphere cast against the place's colliders: `castMask`, a room's camera collider). A drag or the wheel that starts over the
    /// HUD is the HUD's.
    ///
    /// Its near plane is Near, except where the depth buffer isn't reversed (the web player): there Near couldn't tell apart
    /// surfaces 0.4 mm apart past about 19 m, and the gate's shed (stage 38's seimon/koya.001) showed its wall through its
    /// shutter, a quad 0.42 mm in front of it. So there it's FarNear, four times the precision, while nothing is within
    /// Clearance of the lens (so neither a wall nor the talk window's canvas, just past the near plane, is cut), and Near
    /// again once the camera is handed to a show (disabled).
    /// </summary>
    public class FollowCamera : MonoBehaviour
    {
        public const float Near = 0.05f;
        const float FarNear = 0.2f, Clearance = 0.3f;
        public Transform target;
        /// <summary>A seated speaker's head when looking across the table at her.</summary>
        public Transform speaker;
        public float yaw, pitch = 10f, distance = 3.4f;
        /// <summary>Whether the pointer is over the HUD.</summary>
        public System.Func<bool> pointerOnUi;
        public int castMask = ~(1 << CampusColliders.CameraLayer);
        const float MinPitch = -20f, MaxPitch = 63f, MinDistance = 0.8f, MaxDistance = 6.8f;
        bool dragging;

        void LateUpdate()
        {
            if (target == null) return;
            bool onUi = pointerOnUi != null && pointerOnUi();
            if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)) dragging = !onUi;
            if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1)) dragging = false;
            if (dragging)
            {
                yaw += Input.GetAxis("Mouse X") * 4f;
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 3f, MinPitch, MaxPitch);
            }
            if (!onUi) distance = Mathf.Clamp(distance * Mathf.Exp(-Input.mouseScrollDelta.y * 0.1f), MinDistance, MaxDistance);
            var head = speaker ? speaker.position : target.position + Vector3.up * 1.35f;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            var back = rot * Vector3.back;
            float d = distance;
            if (Physics.SphereCast(head, 0.15f, back, out var hit, distance, castMask, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<CharacterController>() == null)
                d = Mathf.Max(MinDistance * 0.5f, hit.distance - 0.1f);
            transform.SetPositionAndRotation(head + back * d, rot);
            if (!SystemInfo.usesReversedZBuffer && TryGetComponent<Camera>(out var cam))
                cam.nearClipPlane = Physics.CheckSphere(transform.position, Clearance, castMask, QueryTriggerInteraction.Ignore) ? Near : FarNear;
        }

        void OnDisable()
        {
            if (TryGetComponent<Camera>(out var cam)) cam.nearClipPlane = Near;
        }
    }
}
