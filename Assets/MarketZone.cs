using System.Collections.Generic;
using UnityEngine;
using BigFish;

/// <summary>
/// Put this on the market's dock area (any collider - it is switched to a trigger automatically).
/// While the boat is inside, the player can press M to open the MarketUI. Leaving closes it.
/// </summary>
[RequireComponent(typeof(Collider))]
[AddComponentMenu("UI/Market Zone")]
public class MarketZone : MonoBehaviour
{
    [Tooltip("Which market this zone opens. Auto-found if left empty.")]
    [SerializeField] MarketUI market;

    // the boat can have several colliders; only count it once
    readonly HashSet<Collider> _boatColliders = new HashSet<Collider>();
    BoatController _boat;

    void Reset() => Setup();

    void Awake()
    {
        Setup();
        if (market == null) market = FindAnyObjectByType<MarketUI>();
        if (market == null) Debug.LogWarning("MarketZone: no MarketUI in the scene.", this);
    }

    void Setup()
    {
        GetComponent<Collider>().isTrigger = true;

        // The boat moves by setting its transform and has no Rigidbody. Unity only sends trigger
        // events if one side has a Rigidbody, so the zone carries a kinematic one.
        var rb = GetComponent<Rigidbody>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
    }

    void OnTriggerEnter(Collider other)
    {
        var boat = other.GetComponentInParent<BoatController>();
        if (boat == null || !_boatColliders.Add(other) || _boatColliders.Count > 1) return;
        _boat = boat;
        if (market != null) market.EnterZone(boat);
    }

    void OnTriggerExit(Collider other)
    {
        if (!_boatColliders.Remove(other) || _boatColliders.Count > 0) return;
        if (market != null) market.ExitZone(_boat);
        _boat = null;
    }

    // Draw the zone in the Scene view so it's easy to see and resize.
    void OnDrawGizmos()
    {
        if (!TryGetComponent(out BoxCollider box)) return;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.12f);
        Gizmos.DrawCube(box.center, box.size);
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.9f);
        Gizmos.DrawWireCube(box.center, box.size);
    }

    void OnDisable()
    {
        if (_boatColliders.Count == 0) return;
        _boatColliders.Clear();
        if (market != null) market.ExitZone(_boat);
        _boat = null;
    }
}
