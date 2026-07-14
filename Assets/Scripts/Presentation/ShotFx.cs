using System.Collections.Generic;
using DistrictControl.Fight;
using UnityEngine;

namespace DistrictControl.Presentation
{
    public sealed class ShotFx : IShotPresentation
    {
        public static ShotFx Shared { get; } = new();

        public static bool Enabled
        {
            get => Shared._enabled;
            set => Shared._enabled = value;
        }

        public static void Play(Battler shooter, Battler victim)
        {
            if (shooter == null) return;
            Shared.Present(ShotEvent.From(shooter, victim));
        }

        public static void Play(in ShotEvent shot) => Shared.Present(shot);

        public static int LiveLightCount => Shared.CountLiveLights();
        public static int PoolChildCount => Shared._poolRoot != null ? Shared._poolRoot.childCount : 0;
        public static int ParticleInUse =>
            (Shared._muzzlePool?.InUseCount ?? 0)
            + (Shared._impactPool?.InUseCount ?? 0)
            + (Shared._tracerPool?.InUseCount ?? 0);

        private bool _enabled = true;
        private ShotFxBudget _budget;
        private Material _particleMat;
        private Material _tracerMat;
        private ComponentPool<ParticleSystem> _muzzlePool;
        private ComponentPool<ParticleSystem> _impactPool;
        private ComponentPool<Transform> _tracerPool;
        private ComponentPool<Light> _lightPool;
        private readonly List<Light> _activeLights = new();
        private Transform _poolRoot;
        private ShotFxRunner _runner;
        private bool _ready;

        bool IShotPresentation.Enabled
        {
            get => _enabled;
            set => _enabled = value;
        }

        public void Present(in ShotEvent shot)
        {
            if (!_enabled || shot.Shooter == null) return;
            EnsureReady();
            SpawnMuzzle(shot.Muzzle);
            SpawnTracer(shot.Muzzle, shot.Impact);
            SpawnImpact(shot.Impact);
            SpawnMuzzleLight(shot.Muzzle);
        }

        private void EnsureReady()
        {
            if (_ready) return;
            _budget = ShotFxBudget.LoadOrDefault();

            if (_poolRoot == null)
            {
                var go = new GameObject("ShotFx_Pool");
                Object.DontDestroyOnLoad(go);
                _poolRoot = go.transform;
                _runner = go.AddComponent<ShotFxRunner>();
            }

            EnsureMaterials();

            _muzzlePool = new ComponentPool<ParticleSystem>(_budget.ParticlePoolSize, CreateMuzzle);
            _impactPool = new ComponentPool<ParticleSystem>(_budget.ParticlePoolSize, CreateImpact);
            _tracerPool = new ComponentPool<Transform>(_budget.ParticlePoolSize, CreateTracer);
            _lightPool = new ComponentPool<Light>(_budget.MaxActiveLights, CreateLight);

            _muzzlePool.Prewarm(_budget.ParticlePoolSize);
            _impactPool.Prewarm(_budget.ParticlePoolSize);
            _tracerPool.Prewarm(_budget.ParticlePoolSize);
            _lightPool.Prewarm(_budget.MaxActiveLights);
            _ready = true;
        }

        private void EnsureMaterials()
        {
            if (_particleMat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                             ?? Shader.Find("Particles/Standard Unlit")
                             ?? Shader.Find("Sprites/Default");
                _particleMat = new Material(shader) { name = "ShotFx_ParticleShared" };
            }

            if (_tracerMat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit")
                             ?? Shader.Find("Unlit/Color")
                             ?? Shader.Find("Sprites/Default");
                _tracerMat = new Material(shader) { name = "ShotFx_TracerShared" };
                if (_tracerMat.HasProperty("_BaseColor"))
                    _tracerMat.SetColor("_BaseColor", new Color(1f, 0.9f, 0.4f, 1f));
                if (_tracerMat.HasProperty("_Color"))
                    _tracerMat.color = new Color(1f, 0.9f, 0.4f, 1f);
            }
        }

        private void SpawnMuzzle(Vector3 pos)
        {
            if (!_muzzlePool.TryRent(out var ps)) return;
            var go = ps.gameObject;
            go.transform.position = pos;
            go.SetActive(true);
            ps.Clear(true);
            ps.Play(true);
            _runner.ReturnAfter(_budget.MuzzleLife, () =>
            {
                if (ps == null) return;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                go.SetActive(false);
                _muzzlePool.Return(ps);
            });
        }

        private void SpawnImpact(Vector3 pos)
        {
            if (!_impactPool.TryRent(out var ps)) return;
            var go = ps.gameObject;
            go.transform.position = pos;
            go.SetActive(true);
            ps.Clear(true);
            ps.Play(true);
            _runner.ReturnAfter(_budget.ImpactLife, () =>
            {
                if (ps == null) return;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                go.SetActive(false);
                _impactPool.Return(ps);
            });
        }

        private void SpawnTracer(Vector3 from, Vector3 to)
        {
            if (!_tracerPool.TryRent(out var tr)) return;
            var go = tr.gameObject;
            var mid = (from + to) * 0.5f;
            var dir = to - from;
            var len = Mathf.Max(dir.magnitude, 0.1f);
            tr.SetPositionAndRotation(mid, Quaternion.LookRotation(dir.normalized));
            tr.localScale = new Vector3(0.06f, 0.06f, len);
            go.SetActive(true);
            _runner.ReturnAfter(_budget.TracerLife, () =>
            {
                if (tr == null) return;
                go.SetActive(false);
                _tracerPool.Return(tr);
            });
        }

        private void SpawnMuzzleLight(Vector3 pos)
        {
            PruneLights();
            while (_activeLights.Count >= _budget.MaxActiveLights)
            {
                var oldest = _activeLights[0];
                _activeLights.RemoveAt(0);
                if (oldest == null) continue;
                oldest.enabled = false;
                oldest.gameObject.SetActive(false);
                _lightPool.Return(oldest);
            }

            if (!_lightPool.TryRent(out var light)) return;

            var go = light.gameObject;
            go.transform.position = pos;
            light.intensity = _budget.LightIntensity;
            light.range = _budget.LightRange;
            light.enabled = true;
            go.SetActive(true);
            _activeLights.Add(light);
            _runner.ReturnAfter(_budget.LightLife, () =>
            {
                if (light == null) return;
                light.enabled = false;
                go.SetActive(false);
                _activeLights.Remove(light);
                _lightPool.Return(light);
            });
        }

        private ParticleSystem CreateMuzzle()
        {
            var go = new GameObject("FX_Muzzle");
            go.transform.SetParent(_poolRoot, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = 0.15f;
            main.startSize = 0.45f;
            main.startColor = new Color(1f, 0.85f, 0.35f, 1f);
            main.maxParticles = 12;
            main.loop = false;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)_budget.MuzzleBurst) });

            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = _particleMat;
            go.SetActive(false);
            return ps;
        }

        private ParticleSystem CreateImpact()
        {
            var go = new GameObject("FX_Impact");
            go.transform.SetParent(_poolRoot, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = 0.2f;
            main.startSize = 0.25f;
            main.startColor = new Color(1f, 0.55f, 0.2f, 0.9f);
            main.maxParticles = 16;
            main.loop = false;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)_budget.ImpactBurst) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.2f;

            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = _particleMat;
            go.SetActive(false);
            return ps;
        }

        private Transform CreateTracer()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "FX_Tracer";
            go.transform.SetParent(_poolRoot, false);
            Object.Destroy(go.GetComponent<Collider>());
            if (go.TryGetComponent<Renderer>(out var skin))
                skin.sharedMaterial = _tracerMat;
            go.SetActive(false);
            return go.transform;
        }

        private Light CreateLight()
        {
            var go = new GameObject("FX_MuzzleLight");
            go.transform.SetParent(_poolRoot, false);
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.75f, 0.35f);
            light.intensity = _budget.LightIntensity;
            light.range = _budget.LightRange;
            light.shadows = LightShadows.None;
            light.enabled = false;
            go.SetActive(false);
            return light;
        }

        private int CountLiveLights()
        {
            PruneLights();
            return _activeLights.Count;
        }

        private void PruneLights()
        {
            for (var i = _activeLights.Count - 1; i >= 0; i--)
            {
                if (_activeLights[i] == null)
                    _activeLights.RemoveAt(i);
            }
        }
    }

    internal sealed class ShotFxRunner : MonoBehaviour
    {
        private readonly List<(float at, System.Action action)> _jobs = new();

        public void ReturnAfter(float delay, System.Action action)
        {
            _jobs.Add((Time.unscaledTime + delay, action));
        }

        private void Update()
        {
            var now = Time.unscaledTime;
            for (var i = _jobs.Count - 1; i >= 0; i--)
            {
                if (_jobs[i].at > now) continue;
                var action = _jobs[i].action;
                _jobs.RemoveAt(i);
                action?.Invoke();
            }
        }
    }
}
