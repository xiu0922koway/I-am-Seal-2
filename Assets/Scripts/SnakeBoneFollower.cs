using UnityEngine;

namespace Seal2.Snakes
{
    /// <summary>
    /// Attach this to each bone in the snake model. It will follow the corresponding
    /// point in SealSplineController2 based on the configured index.
    /// </summary>
    public class SnakeBoneFollower : MonoBehaviour
    {
        [Header("Target Configuration")]
        [Tooltip("The SealSplineController2 instance to follow.")]
        [SerializeField] private SealSplineController2 controller;

        [Tooltip("Index of the point in the controller's spline to follow (0 = tail, last = head).")]
        [SerializeField] private int pointIndex = 0;

        [Header("Update Settings")]
        [Tooltip("If true, the bone's rotation will follow the spline tangent direction.")]
        [SerializeField] private bool updateRotation = true;

        [Tooltip("If true, the bone's position will follow the spline point.")]
        [SerializeField] private bool updatePosition = true;

        [Header("Model Axes")]
        [Tooltip("Local forward axis of the bone (default +Z).")]
        [SerializeField] private Vector3 modelForwardAxis = Vector3.forward;
        [Tooltip("Local up axis of the bone (default +Y).")]
        [SerializeField] private Vector3 modelUpAxis = Vector3.up;

        private Quaternion axisCorrection = Quaternion.identity;
        private bool axisCorrectionValid = false;

        private void Awake()
        {
            ComputeAxisCorrection();
        }

        private void OnValidate()
        {
            ComputeAxisCorrection();
        }

        private void LateUpdate()
        {
            if (controller == null) return;

            var points = controller.GetWorldPoints();
            if (points == null || pointIndex < 0 || pointIndex >= points.Count)
            {
                return;
            }

            Vector3 targetPos = points[pointIndex];

            if (updatePosition)
            {
                transform.position = targetPos;
            }

            if (updateRotation)
            {
                Vector3 direction;
                if (pointIndex < points.Count - 1)
                {
                    direction = points[pointIndex + 1] - points[pointIndex];
                }
                else if (pointIndex > 0)
                {
                    direction = points[pointIndex] - points[pointIndex - 1];
                }
                else
                {
                    return;
                }

                if (direction.sqrMagnitude > 0.0001f)
                {
                    direction.Normalize();
                    Vector3 up = Vector3.up;

                    if (pointIndex > 0 && pointIndex < points.Count - 1)
                    {
                        Vector3 prevDir = points[pointIndex] - points[pointIndex - 1];
                        Vector3 nextDir = points[pointIndex + 1] - points[pointIndex];
                        if (prevDir.sqrMagnitude > 0.0001f && nextDir.sqrMagnitude > 0.0001f)
                        {
                            Vector3 avgDir = (prevDir.normalized + nextDir.normalized).normalized;
                            Vector3 right = Vector3.Cross(avgDir, Vector3.up);
                            if (right.sqrMagnitude > 0.0001f)
                            {
                                up = Vector3.Cross(right, direction).normalized;
                            }
                        }
                    }

                    if (up.sqrMagnitude < 0.0001f)
                    {
                        up = Vector3.up;
                    }

                    Quaternion targetRotation = Quaternion.LookRotation(direction, up);
                    transform.rotation = axisCorrectionValid
                        ? targetRotation * Quaternion.Inverse(axisCorrection)
                        : targetRotation;
                }
            }
        }

        /// <summary>
        /// Sets the controller reference. Called by SealSplineController2 during initialization.
        /// </summary>
        public void SetController(SealSplineController2 ctrl)
        {
            controller = ctrl;
        }

        /// <summary>
        /// Sets the point index this bone should follow.
        /// </summary>
        public void SetPointIndex(int index)
        {
            pointIndex = index;
        }

        /// <summary>
        /// Gets the distance from this bone to the next bone in the chain.
        /// Returns 0 if no next bone is found.
        /// </summary>
        public float GetDistanceToNext()
        {
            if (controller == null) return 0f;

            var points = controller.GetWorldPoints();
            if (points == null || pointIndex < 0 || pointIndex >= points.Count - 1)
            {
                return 0f;
            }

            return Vector3.Distance(points[pointIndex], points[pointIndex + 1]);
        }

        /// <summary>
        /// Gets the distance from the previous bone to this bone.
        /// Returns 0 if no previous bone is found.
        /// </summary>
        public float GetDistanceFromPrevious()
        {
            if (controller == null) return 0f;

            var points = controller.GetWorldPoints();
            if (points == null || pointIndex <= 0 || pointIndex >= points.Count)
            {
                return 0f;
            }

            return Vector3.Distance(points[pointIndex - 1], points[pointIndex]);
        }

        private void ComputeAxisCorrection()
        {
            Vector3 forward = modelForwardAxis.sqrMagnitude < 0.0001f ? Vector3.forward : modelForwardAxis.normalized;
            Vector3 up = modelUpAxis.sqrMagnitude < 0.0001f ? Vector3.up : modelUpAxis.normalized;

            if (Vector3.Cross(forward, up).sqrMagnitude < 0.0001f)
            {
                up = Vector3.Cross(forward, Vector3.right);
                if (up.sqrMagnitude < 0.0001f)
                {
                    up = Vector3.up;
                }
            }

            up.Normalize();
            axisCorrection = Quaternion.LookRotation(forward, up);
            axisCorrectionValid = true;
        }
    }
}

