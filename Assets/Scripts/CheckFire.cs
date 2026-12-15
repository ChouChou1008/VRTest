using System;
using System.Collections.Generic;
using UnityEngine;

public class CheckFire
    : MonoBehaviour
{
    [SerializeField] private FireState _fireState;
    [SerializeField] private FireState _fireState2;
    [SerializeField] private FireState _fireState3;



    private ParticleSystem _particleSystem;
    private List<ParticleSystem.Particle> _currentParticles = new ();
    private Dictionary<Collider, FireState> _fires = new ();
    private Dictionary<FireState, int> _hitCounts = new ();

    private void Awake()
    {
        _particleSystem = GetComponent<ParticleSystem>();

        Register(_fireState);
        Register(_fireState2);
        Register(_fireState3);

        var trigger = _particleSystem.trigger;
        trigger.colliderQueryMode = ParticleSystemColliderQueryMode.One;

        int index = 0;
        foreach (Collider fireCollider in _fires.Keys)
        {
            trigger.SetCollider(index, fireCollider);
            index++;
        }
    }

    private void Register(FireState fireState)
    {
        if (fireState == null) return;

        Collider fireCollider = fireState.GetComponent<Collider>();
        if (fireCollider == null) return;

        _fires[fireCollider] = fireState;
    }

    private void OnParticleTrigger()
    {
        int count  = _particleSystem.GetTriggerParticles(
            ParticleSystemTriggerEventType.Enter,
            _currentParticles,
            out var colliderData);
        if (count <= 0) return;

        _hitCounts.Clear();

        for (int i = 0; i < count; i++)
        {
            if (colliderData.GetColliderCount(i) == 0) continue;

            Component hit = colliderData.GetCollider(i, 0);
            if (hit is Collider hitCollider && _fires.TryGetValue(hitCollider, out FireState fireState))
            {
                _hitCounts.TryGetValue(fireState, out int hitCount);
                _hitCounts[fireState] = hitCount + 1;
            }
        }

        foreach (var pair in _hitCounts)
        {
            pair.Key.Delete(pair.Value);
        }
    }
}
