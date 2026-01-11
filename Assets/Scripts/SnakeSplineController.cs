using System.Collections.Generic;
using UnityEngine;

namespace Seal2.Snakes
{
    /// <summary>
    /// Minimal prototype for driving a chain of bones along a spline-like history so it
    /// behaves like a top-down snake controlled with WASD.
    /// Head motion feeds a trailing path; the rest of the bones sample that path at
    /// fixed distances to keep spacing.
    /// </summary>
    public class SnakeSplineController : MonoBehaviour
    {
        [Header("Chain References")]
        [Tooltip("Transform that acts as the snake head. Must be assigned.")]
        [SerializeField] private Transform head;

        [Tooltip("Ordered body bones (excluding the head). Index 0 is the first bone after the head.")]
        [SerializeField] private Transform[] bodyBones = System.Array.Empty<Transform>();

        [Header("Spacing")]
        [SerializeField] private float segmentSpacing = 0.4f;

        [Header("Movement")]
        [SerializeField] private float moveSpeed = 4f;

        [SerializeField] private float turnSpeed = 180f;

        [Tooltip("Set true to keep moving even without explicit input.")]
        [SerializeField] private bool constantForward = false;

        [SerializeField] private KeyCode moveKey = KeyCode.Space;

        [Header("Idle Steering")]
        [SerializeField] [Range(0.05f, 1f)] private float idleBendRegionPercent = 0.5f;

        [SerializeField] [Range(0f, 180f)] private float idleTargetBendAngle = 90f;

        [SerializeField] private float idleBendSpeed = 2f;

        [SerializeField] private bool idleAutoRecenter = true;

        [Header("Debug")]
        [SerializeField] private LineRenderer debugLine;
        [SerializeField] private Color gizmoColor = Color.cyan;
        [SerializeField] private float gizmoHeightOffset = 0.02f;

        private readonly List<Vector3> pathPoints = new List<Vector3>();
        private readonly List<Vector3> idleRestPoints = new List<Vector3>();
        private readonly List<float> idleRestSegmentLengths = new List<float>();
        private float cachedPathLength;
        private Vector3 forwardDir;
        private float idleBendFactor;
        private bool idleRestDirty = true;
        private float idleRestLength;

        private void Awake()
        {
            if (head == null)
            {
                Debug.LogError("SnakeSplineController requires a head Transform.", this);
                enabled = false;
                return;
            }

            forwardDir = head.forward.sqrMagnitude > 0.01f ? head.forward.normalized : Vector3.forward;

            pathPoints.Clear();
            pathPoints.Add(head.position);
            pathPoints.Add(head.position - forwardDir * 0.01f);
            RecalculateCachedPathLength();
            CaptureIdleRestState();
        }

        private void Update()
        {
            HandleMovement();
            UpdateBody();
            UpdateDebugLine();
        }

        private void HandleMovement()
        {
            float turnInput = Input.GetAxis("Horizontal"); // Axis clamps internally
            float verticalInput = Mathf.Max(0f, Input.GetAxisRaw("Vertical"));
            bool movePressed = Input.GetKey(moveKey);
            float forwardInput = constantForward ? 1f : Mathf.Max(verticalInput, movePressed ? 1f : 0f);
            bool isMoving = forwardInput > 0f || constantForward;

            UpdateIdleBendFactor(turnInput, isMoving);

            if (isMoving)
            {
                ApplyHeadingTurn(turnInput);
                Vector3 headPos = pathPoints[pathPoints.Count - 1];
                Vector3 newHeadPos = headPos + forwardDir * moveSpeed * forwardInput * Time.deltaTime;
                AppendHeadSample(newHeadPos);
                idleRestDirty = true;
            }
            else if (Mathf.Abs(idleBendFactor) > 0.001f)
            {
                ApplySealStyleBend();
            }
            else if (Mathf.Abs(turnInput) < 0.001f)
            {
                EnsureIdleRestState();
            }

            SyncHeadToPath();
        }

        private void UpdateBody()
        {
            if (bodyBones == null || bodyBones.Length == 0) return;

            float distanceFromHead = segmentSpacing;
            for (int i = 0; i < bodyBones.Length; i++)
            {
                Vector3 tangent;
                Vector3 pos = SamplePoint(distanceFromHead, out tangent);
                if (bodyBones[i] != null)
                {
                    Quaternion rotation = tangent.sqrMagnitude > 0.001f
                        ? Quaternion.LookRotation(tangent, Vector3.up)
                        : bodyBones[i].rotation;

                    bodyBones[i].SetPositionAndRotation(pos, rotation);
                }

                distanceFromHead += segmentSpacing;
            }
        }

        private Vector3 SamplePoint(float distanceFromHead, out Vector3 tangent)
        {
            tangent = forwardDir;

            if (pathPoints.Count < 2)
            {
                return head.position;
            }

            Vector3 current = pathPoints[pathPoints.Count - 1];
            float remaining = distanceFromHead;

            for (int i = pathPoints.Count - 2; i >= 0; i--)
            {
                Vector3 next = pathPoints[i];
                float segLen = Vector3.Distance(current, next);

                if (segLen > Mathf.Epsilon)
                {
                    if (remaining <= segLen)
                    {
                        float t = remaining / segLen;
                        Vector3 pos = Vector3.Lerp(current, next, t);
                        tangent = (current - next).normalized;
                        return pos;
                    }

                    remaining -= segLen;
                }

                current = next;
            }

            tangent = (pathPoints[1] - pathPoints[0]).normalized;
            return pathPoints[0];
        }

        private void AppendHeadSample(Vector3 newHeadPos)
        {
            Vector3 lastPoint = pathPoints[pathPoints.Count - 1];
            float delta = Vector3.Distance(lastPoint, newHeadPos);

            if (delta > 0.0001f)
            {
                pathPoints.Add(newHeadPos);
                cachedPathLength += delta;
                TrimPath();
                idleRestDirty = true;
            }
            else
            {
                pathPoints[pathPoints.Count - 1] = newHeadPos;
            }
        }

        private void TrimPath()
        {
            float maxLength = segmentSpacing * (bodyBones.Length + 1) + segmentSpacing;

            while (pathPoints.Count > 2 && cachedPathLength > maxLength)
            {
                Vector3 first = pathPoints[0];
                Vector3 second = pathPoints[1];
                float segLen = Vector3.Distance(first, second);
                cachedPathLength -= segLen;
                pathPoints.RemoveAt(0);
                idleRestDirty = true;
            }
        }

        private void RecalculateCachedPathLength()
        {
            cachedPathLength = 0f;
            for (int i = 1; i < pathPoints.Count; i++)
            {
                cachedPathLength += Vector3.Distance(pathPoints[i - 1], pathPoints[i]);
            }
        }

        private void EnsureIdleRestState()
        {
            if (!idleRestDirty && idleRestPoints.Count == pathPoints.Count) return;
            CaptureIdleRestState();
        }

        private void CaptureIdleRestState()
        {
            idleRestPoints.Clear();
            idleRestPoints.AddRange(pathPoints);

            idleRestSegmentLengths.Clear();
            for (int i = 1; i < pathPoints.Count; i++)
            {
                idleRestSegmentLengths.Add(Vector3.Distance(pathPoints[i - 1], pathPoints[i]));
            }

            idleRestLength = cachedPathLength;
            idleRestDirty = false;
        }

        private void UpdateIdleBendFactor(float turnInput, bool isMoving)
        {
            float clampedTurn = Mathf.Clamp(turnInput, -1f, 1f);
            float target = isMoving ? 0f : clampedTurn;

            if (!isMoving && !idleAutoRecenter && Mathf.Abs(clampedTurn) < 0.001f)
            {
                target = idleBendFactor;
            }

            idleBendFactor = Mathf.MoveTowards(idleBendFactor, target, idleBendSpeed * Time.deltaTime);
        }

        private void ApplySealStyleBend()
        {
            EnsureIdleRestState();
            if (idleRestPoints.Count < 2) return;

            float bendPercent = Mathf.Clamp01(idleBendRegionPercent);
            if (bendPercent <= 0f) return;

            float bendLength = idleRestLength * bendPercent;
            if (bendLength <= 0f) return;

            int headIndex = idleRestPoints.Count - 1;
            int anchorIndex = headIndex;
            float accumulated = 0f;

            while (anchorIndex > 0 && accumulated < bendLength)
            {
                float segLen = idleRestSegmentLengths[anchorIndex - 1];
                accumulated += segLen;
                anchorIndex--;
            }

            float effectiveLength = Mathf.Max(0.0001f, Mathf.Min(accumulated, bendLength));
            if (anchorIndex >= headIndex) return;

            for (int i = 0; i <= anchorIndex; i++)
            {
                pathPoints[i] = idleRestPoints[i];
            }

            Vector3 currentPos = pathPoints[anchorIndex];
            Vector3 currentDir = anchorIndex < idleRestPoints.Count - 1
                ? (idleRestPoints[anchorIndex + 1] - idleRestPoints[anchorIndex]).normalized
                : forwardDir;

            if (currentDir.sqrMagnitude < 0.0001f)
            {
                currentDir = forwardDir;
            }

            float processed = 0f;
            float previousAngle = 0f;

            for (int i = anchorIndex + 1; i <= headIndex; i++)
            {
                float segLen = idleRestSegmentLengths[i - 1];
                processed += segLen;
                float normalized = Mathf.Clamp01(processed / effectiveLength);
                float targetAngle = idleTargetBendAngle * idleBendFactor * normalized;
                float deltaAngle = targetAngle - previousAngle;
                currentDir = Quaternion.AngleAxis(deltaAngle, Vector3.up) * currentDir;
                currentPos += currentDir * segLen;
                pathPoints[i] = currentPos;
                previousAngle = targetAngle;
            }

            EnforceDistanceConstraints(anchorIndex);
            RecalculateCachedPathLength();
        }

        private void EnforceDistanceConstraints(int startIndex)
        {
            if (idleRestSegmentLengths.Count != pathPoints.Count - 1) return;
            int clampedStart = Mathf.Clamp(startIndex, 0, pathPoints.Count - 2);

            for (int i = clampedStart + 1; i < pathPoints.Count; i++)
            {
                Vector3 prev = pathPoints[i - 1];
                Vector3 dir = pathPoints[i] - prev;
                float targetLength = idleRestSegmentLengths[i - 1];

                if (dir.sqrMagnitude < 0.000001f)
                {
                    dir = forwardDir;
                }
                else
                {
                    dir.Normalize();
                }

                pathPoints[i] = prev + dir * targetLength;
            }
        }

        private void ApplyHeadingTurn(float turnInput)
        {
            if (Mathf.Abs(turnInput) < 0.001f) return;

            float angle = turnInput * turnSpeed * Time.deltaTime;
            forwardDir = Quaternion.AngleAxis(angle, Vector3.up) * forwardDir;
            forwardDir.Normalize();
        }

        private void SyncHeadToPath()
        {
            if (head == null || pathPoints.Count == 0) return;

            Vector3 headPos = pathPoints[pathPoints.Count - 1];
            Vector3 tangent = forwardDir;

            if (pathPoints.Count >= 2)
            {
                Vector3 prev = pathPoints[pathPoints.Count - 2];
                Vector3 dir = headPos - prev;
                if (dir.sqrMagnitude > 0.0001f)
                {
                    tangent = dir.normalized;
                }
            }

            head.SetPositionAndRotation(headPos, Quaternion.LookRotation(tangent, Vector3.up));
        }

        private void UpdateDebugLine()
        {
            if (debugLine == null) return;

            debugLine.positionCount = pathPoints.Count;
            for (int i = 0; i < pathPoints.Count; i++)
            {
                debugLine.SetPosition(i, pathPoints[i]);
            }
        }

        private void OnDrawGizmos()
        {
            if (pathPoints == null || pathPoints.Count < 2) return;

            Gizmos.color = gizmoColor;
            for (int i = 1; i < pathPoints.Count; i++)
            {
                Vector3 a = pathPoints[i - 1];
                Vector3 b = pathPoints[i];
                a.y += gizmoHeightOffset;
                b.y += gizmoHeightOffset;
                Gizmos.DrawLine(a, b);
            }
        }
    }
}

