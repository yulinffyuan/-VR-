using UnityEngine;

/// <summary>Place on a trigger volume representing a restricted contact area.</summary>
[RequireComponent(typeof(Collider))]
public class ForbiddenContactZone : MonoBehaviour
{
    [SerializeField] private BurstEventManager eventManager;
    [SerializeField] private string ruleId = "avoid_floor_zone";

    private void Reset()
    {
        Collider zoneCollider = GetComponent<Collider>();
        zoneCollider.isTrigger = true;
    }

    private void Awake()
    {
        if (eventManager == null) eventManager = FindFirstObjectByType<BurstEventManager>();
        Collider zoneCollider = GetComponent<Collider>();
        if (zoneCollider != null && !zoneCollider.isTrigger)
            Debug.LogWarning("ForbiddenContactZone needs a trigger collider. Use a trigger volume just above the restricted surface.", this);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (eventManager != null)
            eventManager.NotifyForbiddenContact(ruleId, other.gameObject);
    }
}
