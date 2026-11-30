using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class SceneryTreeWind : MonoBehaviour
{
    [Serializable]
    private struct Tree
    {
        public Transform target;
        [Range(0f, 5f)] public float tiltDegrees;
        [Range(0f, 1f)] public float phase;
    }

    private struct RestPose
    {
        public Transform Target;
        public Quaternion Rotation;
    }

    [SerializeField, Min(0.5f)] private float windPeriod = 5.4f;
    [SerializeField] private Tree[] trees = Array.Empty<Tree>();

    private RestPose[] restPoses;
    private double startedAt;

    private void OnEnable()
    {
        restPoses = new RestPose[trees.Length];
        for (int i = 0; i < trees.Length; i++)
        {
            Transform target = trees[i].target;
            if (target != null) restPoses[i] = new RestPose { Target = target, Rotation = target.localRotation };
        }
        startedAt = Time.timeAsDouble;
    }

    private void LateUpdate()
    {
        float elapsed = (float)(Time.timeAsDouble - startedAt);
        float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.8f));
        float phase = elapsed * (2f * Mathf.PI / Mathf.Max(0.5f, windPeriod));
        for (int i = 0, count = Mathf.Min(trees.Length, restPoses.Length); i < count; i++)
        {
            Tree tree = trees[i];
            if (tree.target == null || tree.target != restPoses[i].Target || !tree.target.gameObject.activeInHierarchy) continue;
            float amplitude = Mathf.Clamp(tree.tiltDegrees, 0f, 5f) * fadeIn;
            Vector2 tilt = WindTilt(phase, tree.phase) * amplitude;
            // The FBX pivots are at the trunk base. Tilt in parent space so differently
            // oriented imports sway together without moving their planted positions.
            tree.target.localRotation = Quaternion.Euler(tilt.x, 0f, tilt.y) * restPoses[i].Rotation;
        }
    }

    internal static Vector2 WindTilt(float phase, float treePhase)
    {
        float offset = treePhase * (2f * Mathf.PI);
        float breeze = Mathf.Sin(phase + offset) * 0.74f + Mathf.Sin(phase * 0.48f + offset * 0.4f + 0.4f) * 0.18f;
        float eddy = Mathf.Sin(phase * 0.81f + offset + 1.4f) * 0.22f;
        return new Vector2(breeze * 0.6f + eddy * 0.8f, breeze * 0.8f - eddy * 0.6f);
    }

    private void OnDisable()
    {
        if (restPoses == null) return;
        foreach (RestPose pose in restPoses)
            if (pose.Target != null) pose.Target.localRotation = pose.Rotation;
    }
}
