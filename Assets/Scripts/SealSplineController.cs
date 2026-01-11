using System.Collections.Generic;
using UnityEngine;

namespace Seal2.Snakes
{
    public class SealSplineController : MonoBehaviour
    {
        [Header("Spline Shape")]
        [SerializeField] private int segmentCount = 20;
        [SerializeField] private float segmentLength = 0.5f;
        [SerializeField] [Range(0f, 180f)] private float targetBendAngle = 90f;
        [SerializeField] private float bendSpeed = 2f;
        [SerializeField] [Range(0.05f, 1f)] private float bendRegionPercent = 0.5f;
        [SerializeField] private bool autoRecenter = true;

        [Header("Movement")]
        [SerializeField] private float moveSpeed = 2f;

        [Header("Debug")]
        [SerializeField] private LineRenderer lineRenderer;
        [SerializeField] private Color gizmoColor = Color.yellow;

        private readonly List<Vector3> points = new List<Vector3>();
        private float bendFactor;

        private void Awake()
        {
            // 初始化直线点集
            Vector3 origin = transform.position;
            Vector3 forward = transform.forward;

            for (int i = 0; i < segmentCount; i++)
            {
                points.Add(origin - forward * (i * segmentLength));
            }

            UpdateLineRenderer();
        }

        private void Update()
        {
            HandleInput();

            // ⬇️ 只有按住空格时才前进
            if (Input.GetKey(KeyCode.Space))
            {
                MoveForwardBySlidingWindow();
            }

            ApplyBendOnHeadSegment();
            UpdateLineRenderer();
        }

        // --------------------------
        // 1. 处理输入
        // --------------------------
        private void HandleInput()
        {
            float axis = Mathf.Clamp(Input.GetAxis("Horizontal"), -1f, 1f);
            float target = axis;

            if (!autoRecenter && Mathf.Abs(axis) < 0.001f)
                target = bendFactor;

            bendFactor = Mathf.MoveTowards(bendFactor, target, bendSpeed * Time.deltaTime);
        }

        // --------------------------
        // 2. 滑动窗口：前进（核心）
        // --------------------------
        private void MoveForwardBySlidingWindow()
        {
            Vector3 head = points[0];

            // 新头部 = 旧头部 + 前进方向 * 速度
            Vector3 forward = transform.forward;
            Vector3 newHead = head + forward * moveSpeed * Time.deltaTime;

            // 插入到最前
            points.Insert(0, newHead);

            // 删除末尾，保持 segmentCount
            points.RemoveAt(points.Count - 1);
        }

        // --------------------------
        // 3. 对前半部施加弯曲
        // --------------------------
        private void ApplyBendOnHeadSegment()
        {
            // 从头开始，给前 bendRegionPercent 的那部分加弯曲角度
            float bendStart = Mathf.Clamp01(1f - bendRegionPercent);

            for (int i = 1; i < points.Count; i++)
            {
                float normalized = i / (float)(segmentCount - 1);

                if (normalized < bendStart)
                    continue; //这一段不弯

                float region = Mathf.Max(0.0001f, bendRegionPercent);
                float bendWeight = Mathf.Clamp01((normalized - bendStart) / region);

                // 弯曲角度
                float angle = targetBendAngle * bendFactor * bendWeight;

                // 绕 Y 轴旋转
                Quaternion rot = Quaternion.AngleAxis(angle, Vector3.up);

                // 让该点围绕 head 旋转（不要改变距离，只改变方向）
                Vector3 dir = points[i] - points[0];
                dir = rot * dir;

                points[i] = points[0] + dir;
            }
        }

        // --------------------------
        // 4. Debug 显示
        // --------------------------
        private void UpdateLineRenderer()
        {
            if (lineRenderer == null) return;

            lineRenderer.positionCount = points.Count;
            for (int i = 0; i < points.Count; i++)
                lineRenderer.SetPosition(i, points[i]);
        }

        private void OnDrawGizmos()
        {
            if (points == null || points.Count < 2) return;

            Gizmos.color = gizmoColor;
            for (int i = 1; i < points.Count; i++)
                Gizmos.DrawLine(points[i - 1], points[i]);
        }
    }
}
