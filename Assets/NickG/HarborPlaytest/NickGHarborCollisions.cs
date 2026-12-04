using System;
using System.Collections.Generic;
using BigFish.NickG.Collisions;
using UnityEngine;

namespace BigFish.NickG.HarborPlaytest
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-350)]
    public sealed class NickGHarborCollisions : MonoBehaviour
    {
        [Tooltip("The transform-driven player boat in this harbor scene.")]
        public Transform playerBoat;

        [Tooltip("The BigFishWorld model containing the coast, docks, and rocks.")]
        public Transform worldRoot;

        [Tooltip("The ocean group, including any terrain or water meshes, excluded from solid obstacles.")]
        public Transform waterSurface;

        [Tooltip("Optional solid scene models, such as the idle boat.")]
        public Transform[] extraObstacles;

        [Tooltip("Fraction of the boat model height used by collision checks, measured upward from its lowest point.")]
        [Range(0.05f, 1f)]
        public float hullHeightFraction = 0.31f;

        [SerializeField, TextArea(2, 4)]
        private string status = "Waiting for Play Mode.";
        [SerializeField]
        private int solidCount;

        public BoatCollisionGuard Guard { get; private set; }
        public int SolidCount => solidCount;
        public string LastError { get; private set; } = "";
        public bool IsReady => ready && Guard != null && Guard.isActiveAndEnabled;

        private static int playSession;
        private int installedSession = -1;
        private bool ready;
        private float nextRetry;
        private Rigidbody boatBody;
        private bool madeKinematic;
        private CollisionDetectionMode originalDetectionMode;
        private readonly HashSet<Collider> obstacles = new HashSet<Collider>();

        // These callbacks run for every Play session, including when both Editor reloads are disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void BeginPlaySession()
        {
            playSession = unchecked(playSession + 1);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RefreshLoadedAdapters()
        {
            foreach (NickGHarborCollisions adapter in FindObjectsByType<NickGHarborCollisions>())
            {
                if (adapter.isActiveAndEnabled)
                    adapter.Install();
            }
        }

        private void OnEnable()
        {
            ready = false;
            nextRetry = 0f;
            if (Application.isPlaying)
                Install();
        }

        private void Update()
        {
            if (installedSession != playSession)
                ready = false;

            if (IsReady && AllObstaclesAvailable())
                return;

            if (Time.unscaledTime >= nextRetry)
                Install();
        }

        public bool Refresh() => Install();

        /// <summary>Refreshes the selected live objects and configures their existing collision guard.</summary>
        public bool Install()
        {
            if (!Application.isPlaying || !isActiveAndEnabled)
                return false;

            nextRetry = Time.unscaledTime + 0.5f;
            ready = false;

            if (installedSession != playSession)
            {
                ReleaseBoat();
                Guard = null;
                obstacles.Clear();
                solidCount = 0;
                installedSession = playSession;
            }

            if (!IsSceneObject(playerBoat))
                return Fail("Assign the active player boat from this scene.");
            if (!IsSolidRoot(worldRoot))
                return Fail("Assign the active BigFishWorld root, separate from the player and ocean groups.");
            if (!ColliderGeometry.TryGetBoatBounds(playerBoat, out Bounds hull, hullHeightFraction))
                return Fail("The selected boat has no usable hull mesh or its height setting is invalid.");

            try
            {
                var currentObstacles = new HashSet<Collider>();
                AddObstacles(worldRoot, currentObstacles);
                if (extraObstacles != null)
                {
                    foreach (Transform root in extraObstacles)
                    {
                        if (IsSolidRoot(root))
                            AddObstacles(root, currentObstacles);
                    }
                }

                if (currentObstacles.Count == 0)
                    return Fail("No usable solid colliders were found in the selected world models.");

                if (Guard != null && Guard.transform != playerBoat)
                    ReleaseBoat();

                boatBody = playerBoat.GetComponent<Rigidbody>();
                UseTransformMotion();
                ColliderGeometry.EnsureBoatHull(playerBoat, hullHeightFraction);
                Physics.SyncTransforms();

                Guard = playerBoat.GetComponent<BoatCollisionGuard>();
                if (Guard == null)
                    Guard = playerBoat.gameObject.AddComponent<BoatCollisionGuard>();

                Guard.Configure(hull, currentObstacles);
                Guard.enabled = true;
                obstacles.Clear();
                obstacles.UnionWith(currentObstacles);
                solidCount = obstacles.Count;
                ready = true;
                LastError = "";
                status = "Ready. " + playerBoat.name + " checks " + solidCount + " solid collider(s).";
                Debug.Log("[NickG Collider] " + status + " World: " + worldRoot.name, this);
                return true;
            }
            catch (Exception error)
            {
                return Fail("Collision setup failed: " + error.Message);
            }
        }

        private bool Fail(string message)
        {
            ReleaseBoat();
            ready = false;
            solidCount = 0;
            status = message;
            if (LastError != message)
                Debug.LogWarning("[NickG Collider] " + message, this);
            LastError = message;
            return false;
        }

        private void OnDisable()
        {
            ready = false;
            ReleaseBoat();
        }

        private void ReleaseBoat()
        {
            if (Guard != null)
                Guard.enabled = false;

            if (madeKinematic && boatBody != null)
            {
                boatBody.isKinematic = false;
                boatBody.collisionDetectionMode = originalDetectionMode;
            }

            madeKinematic = false;
            boatBody = null;
        }

        private void UseTransformMotion()
        {
            if (boatBody == null || boatBody.isKinematic)
                return;

            originalDetectionMode = boatBody.collisionDetectionMode;
            boatBody.collisionDetectionMode = CollisionDetectionMode.Discrete;
            boatBody.isKinematic = true;
            madeKinematic = true;
        }

        private void AddObstacles(Transform root, HashSet<Collider> destination)
        {
            ColliderGeometry.EnsureStaticObstacles(root);
            foreach (Collider collider in root.GetComponentsInChildren<Collider>())
            {
                if (IsAllowedObstacle(collider))
                    destination.Add(collider);
            }
        }

        private bool AllObstaclesAvailable()
        {
            if (obstacles.Count == 0 || !IsSceneObject(playerBoat) || !IsSolidRoot(worldRoot))
                return false;

            foreach (Collider collider in obstacles)
            {
                if (!IsAllowedObstacle(collider))
                    return false;
            }

            return true;
        }

        private bool IsAllowedObstacle(Collider collider)
        {
            return ColliderGeometry.IsSolid(collider) && collider.attachedRigidbody == null &&
                   collider.attachedArticulationBody == null && collider.gameObject.scene == gameObject.scene &&
                   !collider.transform.IsChildOf(playerBoat) &&
                   (waterSurface == null || !collider.transform.IsChildOf(waterSurface));
        }

        private bool IsSolidRoot(Transform root)
        {
            return IsSceneObject(root) && !root.IsChildOf(playerBoat) && !playerBoat.IsChildOf(root) &&
                   (waterSurface == null || (!root.IsChildOf(waterSurface) && !waterSurface.IsChildOf(root)));
        }

        private bool IsSceneObject(Transform target)
        {
            return target != null && target.gameObject.scene == gameObject.scene && target.gameObject.activeInHierarchy;
        }
    }
}
