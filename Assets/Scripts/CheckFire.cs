using System;
using System.Collections.Generic;
using UnityEngine;

public class CheckFire
    : MonoBehaviour
{
    [SerializeField] private FireState _fireState;

    private ParticleSystem _particleSystem;
    private List<ParticleSystem.Particle> _currentParticles = new ();

    private void Awake()
    {
        _particleSystem = GetComponent<ParticleSystem>();
    }
    private void OnParticleTrigger()
    {
        int count  = _particleSystem.GetTriggerParticles(
            ParticleSystemTriggerEventType.Enter,
            _currentParticles);
        if (count > 0)
        {
            _fireState.Delete(count);
        }
    }
}
