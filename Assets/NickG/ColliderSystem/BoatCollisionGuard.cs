using System.Collections.Generic;
using UnityEngine;

namespace BigFish.NickG.Collisions
{
    // Correct the transform proposed by BoatController.Update before the follow camera runs.
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    public sealed class BoatCollisionGuard : MonoBehaviour
    {
        private const float Skin = 0.04f;
        private const float Epsilon = 0.0001f;
        private const float MaxRotationStep = 2f;
        private const int MaxSteps = 128;
        private const int RefinementSteps = 7;

        private readonly RaycastHit[] casts = new RaycastHit[32];
        private readonly Collider[] overlaps = new Collider[32];
        private readonly HashSet<Collider> obstacles = new HashSet<Collider>();
        private Bounds hull;
        private Vector3 acceptedPosition;
        private Quaternion acceptedRotation;
        private Vector3 centerOffset;
        private Vector3 halfSize;

        public Collider LastObstacle { get; private set; }
        public bool IsConfigured { get; private set; }
        public int ObstacleCount => obstacles.Count;

        public void Configure(Bounds localHull, IEnumerable<Collider> solidObstacles)
        {
            hull = localHull;
            obstacles.Clear();
            if (solidObstacles != null)
            {
                foreach (Collider obstacle in solidObstacles)
                    if (obstacle != null && !obstacle.transform.IsChildOf(transform))
                        obstacles.Add(obstacle);
            }

            IsConfigured = obstacles.Count > 0 && hull.size.x > 0f && hull.size.y > 0f && hull.size.z > 0f;
            ResetSafePose();
        }

        // Also call this after an intentional teleport to clear water.
        public void ResetSafePose()
        {
            acceptedPosition = transform.position;
            acceptedRotation = transform.rotation;
            LastObstacle = null;
        }

        private void LateUpdate() => ResolveCurrentPose();

        public bool ResolveCurrentPose()
        {
            if (!IsConfigured) return false;

            Vector3 proposedPosition = transform.position;
            Quaternion proposedRotation = transform.rotation;
            Vector3 movement = proposedPosition - acceptedPosition;
            float angle = Quaternion.Angle(acceptedRotation, proposedRotation);
            LastObstacle = null;
            if (movement.sqrMagnitude < Epsilon * Epsilon && angle < 0.01f)
                return false;

            Physics.SyncTransforms();
            Vector3 scale = transform.lossyScale;
            centerOffset = Vector3.Scale(hull.center, scale);
            halfSize = Vector3.Scale(hull.extents, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            if (halfSize.x <= Epsilon || halfSize.y <= Epsilon || halfSize.z <= Epsilon)
                return false;

            // Sweep translation and check rotation in the same increments. Checking only
            // the final pose can miss a thin post when the boat turns as it moves.
            float linearStep = Mathf.Clamp(Mathf.Min(halfSize.x, halfSize.z) * 0.4f, 0.2f, 0.8f);
            int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(movement.magnitude / linearStep, angle / MaxRotationStep)),
                1, MaxSteps);
            Vector3 position = acceptedPosition;
            Quaternion rotation = acceptedRotation;
            Vector3 step = movement / steps;
            for (int i = 1; i <= steps; i++)
            {
                MoveAndSlide(ref position, rotation, step);
                var desiredRotation = Quaternion.Slerp(acceptedRotation, proposedRotation, (float)i / steps);
                if (Quaternion.Angle(rotation, desiredRotation) > 0.01f)
                    TurnToward(position, ref rotation, desiredRotation);
            }

            bool blocked = LastObstacle != null;
            acceptedPosition = blocked ? position : proposedPosition;
            acceptedRotation = blocked ? rotation : proposedRotation;
            if (blocked) transform.SetPositionAndRotation(position, rotation);
            return blocked;
        }

        private void MoveAndSlide(ref Vector3 position, Quaternion rotation, Vector3 movement)
        {
            for (int pass = 0; pass < 2 && movement.sqrMagnitude > Epsilon * Epsilon; pass++)
            {
                float distance = movement.magnitude;
                Vector3 direction = movement / distance;
                if (!FirstHit(position, rotation, direction, distance, out RaycastHit hit))
                {
                    Vector3 candidate = position + movement;
                    Collider obstacle = Overlap(candidate, rotation);
                    if (obstacle == null)
                        position = candidate;
                    else
                    {
                        LastObstacle = obstacle;
                        position = LastClearPosition(position, candidate, rotation);
                    }
                    return;
                }

                LastObstacle = hit.collider;
                float travel = Mathf.Clamp(hit.distance - Skin, 0f, distance);
                Vector3 reached = position + direction * travel;
                if (Overlap(reached, rotation) == null)
                    position = reached;
                else
                    position = LastClearPosition(position, reached, rotation);

                Vector3 horizontalNormal = new Vector3(hit.normal.x, 0f, hit.normal.z);
                if (horizontalNormal.sqrMagnitude < Epsilon) return;
                Vector3 remainder = movement - direction * travel;
                remainder.y = 0f;
                movement = Vector3.ProjectOnPlane(remainder, horizontalNormal.normalized);
            }
        }

        private Vector3 LastClearPosition(Vector3 clear, Vector3 blocked, Quaternion rotation)
        {
            if (Overlap(clear, rotation) != null) return clear;
            Vector3 start = clear;
            for (int step = 0; step < RefinementSteps; step++)
            {
                Vector3 midpoint = (clear + blocked) * 0.5f;
                if (Overlap(midpoint, rotation) == null) clear = midpoint;
                else blocked = midpoint;
            }
            // Keep a small gap so the next sweep doesn't begin exactly in contact.
            return Vector3.MoveTowards(clear, start, Skin);
        }

        private void TurnToward(Vector3 position, ref Quaternion rotation, Quaternion desired)
        {
            // A previously blocked turn can leave the requested angle several steps ahead.
            int checks = Mathf.Clamp(Mathf.CeilToInt(Quaternion.Angle(rotation, desired) / MaxRotationStep), 1, MaxSteps);
            Quaternion start = rotation;
            for (int i = 1; i <= checks; i++)
            {
                var candidate = Quaternion.Slerp(start, desired, (float)i / checks);
                Collider obstacle = Overlap(position, candidate);
                if (obstacle != null)
                {
                    LastObstacle = obstacle;
                    return;
                }
                rotation = candidate;
            }
        }

        private bool IsObstacle(Collider collider) =>
            collider != null && collider.enabled && !collider.isTrigger &&
            collider.gameObject.activeInHierarchy && obstacles.Contains(collider);

        private bool FirstHit(Vector3 position, Quaternion rotation, Vector3 direction, float distance, out RaycastHit nearest)
        {
            Vector3 center = position + rotation * centerOffset;
            int count = Physics.BoxCastNonAlloc(center, halfSize, direction, casts, rotation, distance,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            RaycastHit[] hits = casts;
            if (count == casts.Length)
            {
                hits = Physics.BoxCastAll(center, halfSize, direction, rotation, distance,
                    Physics.AllLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            nearest = default;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (!IsObstacle(hit.collider) || hit.distance >= bestDistance ||
                    Vector3.Dot(direction, hit.normal) >= -Epsilon)
                    continue;

                nearest = hit;
                bestDistance = hit.distance;
            }
            return nearest.collider != null;
        }

        private Collider Overlap(Vector3 position, Quaternion rotation)
        {
            Vector3 center = position + rotation * centerOffset;
            int count = Physics.OverlapBoxNonAlloc(center, halfSize, overlaps, rotation,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            Collider[] hits = overlaps;
            if (count == overlaps.Length)
            {
                hits = Physics.OverlapBox(center, halfSize, rotation, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            for (int i = 0; i < count; i++)
                if (IsObstacle(hits[i]))
                    return hits[i];
            return null;
        }
    }
}
