using System.Collections.Generic;
using UnityEngine;

namespace Seal2.Snakes
{
    /// <summary>
    /// FABRIK-based spline prototype: bends only the front portion of a chain without
    /// assuming the underlying shape is straight. Good for testing snake/tentacle sway.
    /// </summary>
    public class SealSplineController2 : MonoBehaviour
    {
        [Header("Chain Settings")]
        [SerializeField] private int segmentCount = 25;
        [SerializeField] private float segmentLength = 0.4f;

        [Header("Bend Controls")]
        [SerializeField] private KeyCode bendLeftKey = KeyCode.A;
        [SerializeField] private KeyCode bendRightKey = KeyCode.B;
        [SerializeField] private KeyCode bendUpKey = KeyCode.W;
        [SerializeField] [Range(0.05f, 1f)] private float bendRegionPercent = 0.5f;
        [SerializeField] [Range(0f, 180f)] private float maxBendAngle = 90f;
        [SerializeField] private AnimationCurve bendProfile = AnimationCurve.Linear(0f, 1f, 1f, 0f);
        [SerializeField] private float bendSpeed = 4f;
        [SerializeField] [Range(0f, 90f)] private float verticalMaxAngle = 30f;
        [SerializeField] private float verticalBendSpeed = 4f;

        [Header("Movement")]
        [SerializeField] private KeyCode moveKey = KeyCode.Space;
        [SerializeField] private float advanceSpeed = 2f;

        [Header("Grounding")]
        [SerializeField] private LayerMask groundMask = ~0;
        [SerializeField] private float raycastHeight = 1f;
        [SerializeField] private float raycastDistance = 2f;

        [Header("Rig/Bone Setup")]
        [SerializeField] private bool initializeFromBonesOnAwake = false;
        [SerializeField] private Transform[] boneTransforms;
        [SerializeField] private bool autoAssignFollowersOnAwake = false;

        [Header("Debug")]
        [SerializeField] private LineRenderer lineRenderer;
        [SerializeField] private Color gizmoColor = Color.magenta;

        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<float> segmentLengths = new List<float>();
        private readonly List<float> localAngles = new List<float>(); // yaw per segment
        private readonly List<float> localVerticalAngles = new List<float>(); // pitch per segment
        private float bendFactor;
        private bool hasBendInput;
        private float advanceBuffer;
        private Vector3 tailDirection;
        private float verticalBendFactor;
        private bool hasVerticalInput;

        private void Awake()
        {
            bool initializedFromBones = false;
            if (initializeFromBonesOnAwake && boneTransforms != null && boneTransforms.Length >= 2)
            {
                initializedFromBones = InitializeFromBones(boneTransforms);
            }

            if (!initializedFromBones)
            {
                InitializeChain();
            }

            if (autoAssignFollowersOnAwake)
            {
                AutoAssignBoneFollowers();
            }

            UpdateLineRenderer();
        }

        private void Update()
        {
            EnsureChain();
            ApplyRootAttachment();
            UpdateHorizontalBendFactor();
            UpdateVerticalBendFactor();
            ApplyHeadBend(Time.deltaTime);
            ApplyVerticalHeadBend(Time.deltaTime);
            HandleAdvance(Time.deltaTime);
            RebuildPointsFromAngles();
            UpdateLineRenderer();
        }

        private void InitializeChain()
        {
            segmentCount = Mathf.Max(2, segmentCount);
            segmentLength = Mathf.Max(0.01f, segmentLength);

            points.Clear();
            Vector3 current = transform.position;
            Vector3 forward = transform.forward.sqrMagnitude > 0.001f ? transform.forward.normalized : Vector3.forward;
            points.Add(current);

            for (int i = 1; i < segmentCount; i++)
            {
                current += forward * segmentLength;
                points.Add(current);
            }

            tailDirection = forward;
            segmentLengths.Clear();
            localAngles.Clear();
            localVerticalAngles.Clear();
            for (int i = 0; i < segmentCount - 1; i++)
            {
                segmentLengths.Add(segmentLength);
                localAngles.Add(0f);
                localVerticalAngles.Add(0f);
            }
        }

        private void EnsureChain()
        {
            segmentCount = Mathf.Max(2, segmentCount);

            if (points.Count != segmentCount)
            {
                InitializeChain();
            }

            if (segmentLengths.Count != segmentCount - 1)
            {
                segmentLengths.Clear();
                for (int i = 0; i < segmentCount - 1; i++)
                {
                    segmentLengths.Add(segmentLength);
                }
            }

            if (localAngles.Count != segmentCount - 1)
            {
                localAngles.Clear();
                for (int i = 0; i < segmentCount - 1; i++)
                {
                    localAngles.Add(0f);
                }
            }

            if (localVerticalAngles.Count != segmentCount - 1)
            {
                localVerticalAngles.Clear();
                for (int i = 0; i < segmentCount - 1; i++)
                {
                    localVerticalAngles.Add(0f);
                }
            }
        }

        private void ApplyRootAttachment()
        {
            if (points.Count == 0) return;

            Vector3 tail = points[0];
            Vector3 desiredTail = transform.position;
            Vector3 delta = desiredTail - tail;

            if (delta.sqrMagnitude < 0.000001f) return;

            for (int i = 0; i < points.Count; i++)
            {
                points[i] += delta;
            }

        }

        private void HandleAdvance(float deltaTime)
        {
            if (!Input.GetKey(moveKey)) return;
            if (IsVerticalActive()) return;
            if (points.Count < 2 || segmentLengths.Count == 0) return;

            advanceBuffer += advanceSpeed * deltaTime;

            int safety = 0;
            while (segmentLengths.Count > 0 && advanceBuffer >= segmentLengths[0] && safety < 1024)
            {
                float step = segmentLengths[0];
                advanceBuffer -= step;

                float removedAngle = 0f;
                float headAngle = 0f;
                if (localAngles.Count > 0)
                {
                    removedAngle = localAngles[0];
                    headAngle = localAngles[localAngles.Count - 1];
                    localAngles.RemoveAt(0);
                    localAngles.Add(headAngle);
                }

                float removedPitch = 0f;
                float headPitch = 0f;
                if (localVerticalAngles.Count > 0)
                {
                    removedPitch = localVerticalAngles[0];
                    headPitch = localVerticalAngles[localVerticalAngles.Count - 1];
                    localVerticalAngles.RemoveAt(0);
                    localVerticalAngles.Add(headPitch);
                }

                if (Mathf.Abs(removedAngle) > 0.0001f)
                {
                    tailDirection = Quaternion.AngleAxis(removedAngle, Vector3.up) * tailDirection;
                }

                if (Mathf.Abs(removedPitch) > 0.0001f)
                {
                    Vector3 rightAxis = Vector3.Cross(tailDirection, Vector3.up);
                    if (rightAxis.sqrMagnitude < 0.0001f)
                    {
                        rightAxis = Vector3.Cross(tailDirection, Vector3.right);
                    }

                    rightAxis.Normalize();
                    tailDirection = Quaternion.AngleAxis(removedPitch, rightAxis) * tailDirection;
                }

                if (tailDirection.sqrMagnitude < 0.0001f)
                {
                    tailDirection = transform.forward.sqrMagnitude > 0.001f ? transform.forward.normalized : Vector3.forward;
                }
                else
                {
                    tailDirection.Normalize();
                }

                transform.position += tailDirection * step;

                safety++;
            }
        }

        private void UpdateHorizontalBendFactor()
        {
            hasBendInput = false;
            if (Input.GetKey(bendLeftKey))
            {
                bendFactor = Mathf.MoveTowards(bendFactor, -1f, bendSpeed * Time.deltaTime);
                hasBendInput = true;
            }
            else if (Input.GetKey(bendRightKey))
            {
                bendFactor = Mathf.MoveTowards(bendFactor, 1f, bendSpeed * Time.deltaTime);
                hasBendInput = true;
            }
            else
            {
                bendFactor = Mathf.MoveTowards(bendFactor, 0f, bendSpeed * Time.deltaTime);
            }
        }

        private void UpdateVerticalBendFactor()
        {
            hasVerticalInput = false;
            if (Input.GetKey(bendUpKey))
            {
                verticalBendFactor = Mathf.MoveTowards(verticalBendFactor, 1f, verticalBendSpeed * Time.deltaTime);
                hasVerticalInput = true;
            }
            else
            {
                verticalBendFactor = Mathf.MoveTowards(verticalBendFactor, 0f, verticalBendSpeed * Time.deltaTime);
            }
        }

        private void ApplyHeadBend(float deltaTime)
        {
            if (!hasBendInput) return;

            int totalSegments = localAngles.Count;
            if (totalSegments == 0) return;

            int bendSegments = Mathf.Clamp(Mathf.RoundToInt(bendRegionPercent * totalSegments), 1, totalSegments);
            int startIndex = totalSegments - bendSegments;

            for (int i = 0; i < bendSegments; i++)
            {
                int segmentIndex = startIndex + i;
                float t = bendSegments <= 1 ? 1f : i / (bendSegments - 1f);
                float strength = bendProfile.Evaluate(t);
                float targetAngle = maxBendAngle * bendFactor * strength;

                localAngles[segmentIndex] = Mathf.MoveTowards(localAngles[segmentIndex], targetAngle, bendSpeed * deltaTime * 60f);
            }
        }

        private void ApplyVerticalHeadBend(float deltaTime)
        {
            int totalSegments = localVerticalAngles.Count;
            if (totalSegments == 0) return;

            int bendSegments = Mathf.Clamp(Mathf.RoundToInt(bendRegionPercent * totalSegments), 1, totalSegments);
            int startIndex = totalSegments - bendSegments;

            for (int i = 0; i < bendSegments; i++)
            {
                int segmentIndex = startIndex + i;
                float t = bendSegments <= 1 ? 1f : i / (bendSegments - 1f);
                float strength = bendProfile.Evaluate(t);
                float targetAngle = hasVerticalInput ? verticalMaxAngle * verticalBendFactor * strength : 0f;

                localVerticalAngles[segmentIndex] = Mathf.MoveTowards(
                    localVerticalAngles[segmentIndex],
                    targetAngle,
                    verticalBendSpeed * deltaTime * 60f);
            }
        }

        private bool IsVerticalActive()
        {
            if (hasVerticalInput) return true;
            if (Mathf.Abs(verticalBendFactor) > 0.001f) return true;
            for (int i = 0; i < localVerticalAngles.Count; i++)
            {
                if (Mathf.Abs(localVerticalAngles[i]) > 0.5f) return true;
            }

            return false;
        }

        private void RebuildPointsFromAngles()
        {
            if (points.Count < 2) return;
            Vector3 origin = transform.position;
            Vector3 direction = tailDirection.sqrMagnitude > 0.0001f
                ? tailDirection.normalized
                : (transform.forward.sqrMagnitude > 0.001f ? transform.forward.normalized : Vector3.forward);

            bool allowGroundSnap = !IsVerticalActive();

            points[0] = origin;
            for (int i = 1; i < points.Count; i++)
            {
                float yaw = (i - 1) < localAngles.Count ? localAngles[i - 1] : 0f;
                if (Mathf.Abs(yaw) > 0.0001f)
                {
                    direction = Quaternion.AngleAxis(yaw, Vector3.up) * direction;
                }

                float pitch = (i - 1) < localVerticalAngles.Count ? localVerticalAngles[i - 1] : 0f;
                if (Mathf.Abs(pitch) > 0.0001f)
                {
                    Vector3 rightAxis = Vector3.Cross(direction, Vector3.up);
                    if (rightAxis.sqrMagnitude < 0.0001f)
                    {
                        rightAxis = Vector3.Cross(direction, Vector3.right);
                    }

                    rightAxis.Normalize();
                    direction = Quaternion.AngleAxis(pitch, rightAxis) * direction;
                }

                direction.Normalize();
                float len = i - 1 < segmentLengths.Count ? segmentLengths[i - 1] : segmentLength;
                Vector3 targetPos = points[i - 1] + direction * len;

                if (allowGroundSnap)
                {
                    Vector3 castOrigin = targetPos + Vector3.up * raycastHeight;
                    if (Physics.Raycast(castOrigin, Vector3.down, out RaycastHit hit, raycastHeight + raycastDistance, groundMask, QueryTriggerInteraction.Ignore))
                    {
                        targetPos = hit.point;
                        Vector3 projectedDir = Vector3.ProjectOnPlane(direction, hit.normal);
                        if (projectedDir.sqrMagnitude > 0.0001f)
                        {
                            direction = projectedDir.normalized;
                        }
                    }
                }

                points[i] = targetPos;
            }
        }

        private void UpdateLineRenderer()
        {
            if (lineRenderer == null || points.Count == 0) return;

            lineRenderer.positionCount = points.Count;
            for (int i = 0; i < points.Count; i++)
            {
                lineRenderer.SetPosition(i, points[i]);
            }
        }

        /// <summary>
        /// Returns the world-space points of the spline. Used by SnakeBoneFollower to track positions.
        /// </summary>
        public IReadOnlyList<Vector3> GetWorldPoints()
        {
            return points;
        }

        /// <summary>
        /// Initializes spline points and segment lengths from the provided bones.
        /// </summary>
        public bool InitializeFromBones(Transform[] bones)
        {
            if (bones == null || bones.Length < 2)
            {
                Debug.LogWarning("SealSplineController2: Not enough bones provided for initialization.", this);
                return false;
            }

            points.Clear();
            for (int i = 0; i < bones.Length; i++)
            {
                Vector3 pos = bones[i] != null ? bones[i].position : (i == 0 ? transform.position : points[i - 1]);
                points.Add(pos);
            }

            segmentCount = points.Count;

            segmentLengths.Clear();
            localAngles.Clear();
            localVerticalAngles.Clear();

            for (int i = 1; i < points.Count; i++)
            {
                float len = Vector3.Distance(points[i - 1], points[i]);
                if (len < 0.0001f)
                {
                    len = segmentLength;
                }
                segmentLengths.Add(len);
            }

            if (segmentLengths.Count == 0)
            {
                Debug.LogWarning("SealSplineController2: Unable to compute segment lengths from bones.", this);
                InitializeChain();
                return false;
            }

            segmentLength = segmentLengths[0];

            if (points.Count >= 2)
            {
                tailDirection = points[1] - points[0];
                if (tailDirection.sqrMagnitude > 0.0001f)
                {
                    tailDirection.Normalize();
                }
                else
                {
                    tailDirection = transform.forward.sqrMagnitude > 0.001f ? transform.forward.normalized : Vector3.forward;
                }
            }

            Vector3 prevDir = tailDirection;
            for (int segIndex = 0; segIndex < segmentLengths.Count; segIndex++)
            {
                Vector3 segDir = points[segIndex + 1] - points[segIndex];
                if (segDir.sqrMagnitude > 0.0001f)
                {
                    segDir.Normalize();
                }
                else
                {
                    segDir = prevDir;
                }

                float yaw = segIndex == 0 ? 0f : SignedAngleOnPlane(prevDir, segDir, Vector3.up);
                Vector3 yawApplied = Quaternion.AngleAxis(yaw, Vector3.up) * prevDir;

                float pitch = 0f;
                if (segIndex > 0)
                {
                    Vector3 rightAxis = Vector3.Cross(yawApplied, Vector3.up);
                    if (rightAxis.sqrMagnitude > 0.0001f)
                    {
                        rightAxis.Normalize();
                        pitch = Vector3.SignedAngle(yawApplied, segDir, rightAxis);
                    }
                }

                localAngles.Add(yaw);
                localVerticalAngles.Add(pitch);
                prevDir = segDir;
            }

            return true;
        }

        /// <summary>
        /// Automatically finds all SnakeBoneFollower components in children and sets their indices and controller reference.
        /// Bones should be ordered from tail to head in the hierarchy.
        /// </summary>
        public void AutoAssignBoneFollowers()
        {
            SnakeBoneFollower[] followers = GetComponentsInChildren<SnakeBoneFollower>();
            if (followers.Length == 0)
            {
                Debug.LogWarning("SealSplineController2: No SnakeBoneFollower components found in children.", this);
                return;
            }

            System.Array.Sort(followers, (a, b) =>
            {
                int depthA = GetDepth(a.transform);
                int depthB = GetDepth(b.transform);
                if (depthA != depthB) return depthA.CompareTo(depthB);
                return a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex());
            });

            Transform[] followerBones = new Transform[followers.Length];
            for (int i = 0; i < followers.Length; i++)
            {
                followerBones[i] = followers[i].transform;
            }

            bool initialized = InitializeFromBones(followerBones);
            if (!initialized)
            {
                Debug.LogWarning("SealSplineController2: Failed to initialize from bone followers.", this);
            }

            for (int i = 0; i < followers.Length && i < points.Count; i++)
            {
                followers[i].SetController(this);
                followers[i].SetPointIndex(i);
            }

            if (followers.Length != points.Count)
            {
                Debug.LogWarning($"SealSplineController2: Bone count ({followers.Length}) doesn't match point count ({points.Count}).", this);
            }
        }

        private int GetDepth(Transform t)
        {
            int depth = 0;
            while (t.parent != null)
            {
                depth++;
                t = t.parent;
            }
            return depth;
        }

        private float SignedAngleOnPlane(Vector3 from, Vector3 to, Vector3 planeNormal)
        {
            Vector3 fromProj = Vector3.ProjectOnPlane(from, planeNormal);
            Vector3 toProj = Vector3.ProjectOnPlane(to, planeNormal);

            if (fromProj.sqrMagnitude < 0.0001f || toProj.sqrMagnitude < 0.0001f)
            {
                return 0f;
            }

            fromProj.Normalize();
            toProj.Normalize();
            return Vector3.SignedAngle(fromProj, toProj, planeNormal);
        }

        private void OnDrawGizmos()
        {
            if (points == null || points.Count < 2) return;

            Gizmos.color = gizmoColor;
            for (int i = 1; i < points.Count; i++)
            {
                Gizmos.DrawLine(points[i - 1], points[i]);
            }
        }
    }
}

