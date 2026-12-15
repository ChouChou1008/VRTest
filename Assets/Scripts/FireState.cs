using System;
using System.Collections.Generic;
using UnityEngine;

public class FireState : MonoBehaviour
{
    public event Action<FireState> OnExtinguished;
    public bool IsExtinguished => _isExtinguished;

    [SerializeField] private ParticleSystem _flamesBig;
    [SerializeField] private ParticleSystem _flamesSecondary;
    [SerializeField] private ParticleSystem _burningDark;
    [SerializeField] private ParticleSystem _light;
    [SerializeField] private ParticleSystem _sparklesHandler;
    [SerializeField] private ParticleSystem _ashes;
    [SerializeField] private ParticleSystem _heatDistortion;
    [SerializeField] private ParticleSystem _burningSmoke;
    [SerializeField] private ParticleSystem _smokeColumn;
    [SerializeField] private float _damagePerDrop = 0.02f;
    [SerializeField] private float _recoverPerSecond = 0.02f;
    [SerializeField] private float _smoothSpeed = 0.5f;
    [SerializeField] private float _steamPerDrop = 0.02f;
    [SerializeField] private float _steamFadeSpeed = 0.5f;
    [SerializeField] private float _smokeAfterTime = 3f;

    private ParticleSystem _particleSystem;
    private Collider _collider;
    private Dictionary<ParticleSystem, float> _rates = new ();
    private Dictionary<ParticleSystem, float> _sizes = new ();
    private float _intensity = 1f;
    private float _visualIntensity = 1f;
    private float _steam;
    private bool _isDying;
    private bool _isExtinguished;

    private void Awake()
    {
        _particleSystem = GetComponent<ParticleSystem>();
        _collider = GetComponent<Collider>();
    }
    private void Start()
    {
        Check(_flamesBig);
        Check(_flamesSecondary);
        Check(_burningDark);
        Check(_light);
        Check(_sparklesHandler);
        Check(_ashes);
        Check(_heatDistortion);
        Check(_burningSmoke);
        Check(_smokeColumn);
    }
    private void Update()
    {
        if (_isExtinguished) return;

        if (!_isDying)
        {
            _intensity = Mathf.Min(1f, _intensity + _recoverPerSecond * Time.deltaTime);
        }
        _visualIntensity = Mathf.MoveTowards(_visualIntensity, _intensity, _smoothSpeed * Time.deltaTime);
        _steam = Mathf.MoveTowards(_steam, 0f, _steamFadeSpeed * Time.deltaTime);
        ApplyAll();

        if (_isDying && _visualIntensity <= 0f)
        {
            PutOut();
        }
    }

    public void Delete(int count)
    {
        if (_isExtinguished) return;

        _intensity = Mathf.Max(0f, _intensity - _damagePerDrop * count);
        _steam = Mathf.Min(1f, _steam + _steamPerDrop * count);

        if (_intensity <= 0f)
        {
            _isDying = true;
        }
    }

    private void Check(ParticleSystem ps)
    {
        _rates[ps] = ps.emission.rateOverTimeMultiplier;
        _sizes[ps] = ps.main.startSizeMultiplier;
    }

    private void ApplyAll()
    {
        float v = _visualIntensity;

        Flame(_flamesBig, v);
        Flame(_flamesSecondary, v);
        Flame(_burningDark, v);
        Flame(_light, v);
        Apply(_sparklesHandler, v, 1f);

        Apply(_ashes, v, 1f);
        Apply(_heatDistortion, v, 1f);

        Smoke(_burningSmoke, v);
        Smoke(_smokeColumn, v);
    }

    private void Flame(ParticleSystem ps, float v)
    {
        Apply(ps, 0.5f + 0.5f * v, 0.2f + 0.8f * v);
    }

    private void Smoke(ParticleSystem ps, float v)
    {
        Apply(ps, 0.5f + 0.5f * v + _steam, 1f);
    }

    private void Apply(ParticleSystem ps, float rate, float size)
    {
        var emission = ps.emission;
        emission.rateOverTimeMultiplier = _rates[ps] * rate;

        var main = ps.main;
        main.startSizeMultiplier = _sizes[ps] * size;
    }

    private void PutOut()
    {
        _isExtinguished = true;
        _collider.enabled = false;
        OnExtinguished?.Invoke(this);

        _flamesBig.Stop();
        _flamesSecondary.Stop();
        _burningDark.Stop();
        _light.Stop();
        _sparklesHandler.Stop();
        _ashes.Stop();
        _heatDistortion.Stop();

        Smoke(_burningSmoke, 0f);
        Smoke(_smokeColumn, 0f);
        Invoke(nameof(StopSmoke), _smokeAfterTime);
    }

    private void StopSmoke()
    {
        _particleSystem.Stop();
    }
}
