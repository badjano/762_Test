using System.Collections.Generic;
using DistrictControl.Fight;
using UnityEngine;

namespace DistrictControl.Presentation
{
    public static class ShotFx
    {
        public static bool Enabled = true;

        private const int MaxActiveLights = 8;
        private const int PoolWarmSize = 48;

        private static Material _particleMat;
        private static Material _tracerMat;
        private static readonly Queue<ParticleSystem> MuzzlePool = new();
        private static readonly Queue<ParticleSystem> ImpactPool = new();
        private static readonly Queue<Transform> TracerPool = new();
        private static readonly Queue<Light> LightPool = new();
        private static readonly List<Light> ActiveLights = new();
        private static Transform _poolRoot;
        private static bool _warmed;
        private static int _muzzleAlive;
        private static int _impactAlive;
        private static int _tracerAlive;

        public static void Play(Battler shooter, Battler victim)
        {
            if (!Enabled || shooter == null) return;

            EnsureReady();

            var origin = shooter.transform.position + Vector3.up * 1.2f;
            var impact = victim != null
                ? victim.transform.position + Vector3.up * 1.0f
                : origin + shooter.transform.forward * 2f;

            SpawnMuzzle(origin);
            SpawnTracer(origin, impact);
            SpawnImpact(impact);
            SpawnMuzzleLight(origin);
        }

        public static int LiveLightCount
        {
            get
            {
                PruneLights();
                return ActiveLights.Count;
            }
        }

        public static int PoolChildCount => _poolRoot != null ? _poolRoot.childCount : 0;

        private static void EnsureReady()
        {
            if (_poolRoot == null)
            {
                var go = new GameObject("ShotFx_Pool");
                Object.DontDestroyOnLoad(go);
                _poolRoot = go.transform;
            }

            EnsureMaterials();
            if (_warmed) return;
            _warmed = true;

            for (var i = 0; i < PoolWarmSize; i++)
            {
                MuzzlePool.Enqueue(CreateMuzzle());
                ImpactPool.Enqueue(CreateImpact());
                TracerPool.Enqueue(CreateTracer());
            }

            for (var i = 0; i < MaxActiveLights; i++)
                LightPool.Enqueue(CreateLight());
        }

        private static void EnsureMaterials()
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

        private static void SpawnMuzzle(Vector3 pos)
        {
            if (MuzzlePool.Count == 0) return;
            var ps = MuzzlePool.Dequeue();
            _muzzleAlive++;
            var go = ps.gameObject;
            go.transform.position = pos;
            go.SetActive(true);
            ps.Clear(true);
            ps.Play(true);
            ReturnLater(go, () =>
            {
                if (ps == null) return;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                go.SetActive(false);
                MuzzlePool.Enqueue(ps);
                _muzzleAlive--;
            }, 0.35f);
        }

        private static void SpawnImpact(Vector3 pos)
        {
            if (ImpactPool.Count == 0) return;
            var ps = ImpactPool.Dequeue();
            _impactAlive++;
            var go = ps.gameObject;
            go.transform.position = pos;
            go.SetActive(true);
            ps.Clear(true);
            ps.Play(true);
            ReturnLater(go, () =>
            {
                if (ps == null) return;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                go.SetActive(false);
                ImpactPool.Enqueue(ps);
                _impactAlive--;
            }, 0.4f);
        }

        private static void SpawnTracer(Vector3 from, Vector3 to)
        {
            if (TracerPool.Count == 0) return;
            var tr = TracerPool.Dequeue();
            _tracerAlive++;
            var go = tr.gameObject;
            var mid = (from + to) * 0.5f;
            var dir = to - from;
            var len = Mathf.Max(dir.magnitude, 0.1f);
            tr.SetPositionAndRotation(mid, Quaternion.LookRotation(dir.normalized));
            tr.localScale = new Vector3(0.06f, 0.06f, len);
            go.SetActive(true);
            ReturnLater(go, () =>
            {
                if (tr == null) return;
                go.SetActive(false);
                TracerPool.Enqueue(tr);
                _tracerAlive--;
            }, 0.1f);
        }

        private static void SpawnMuzzleLight(Vector3 pos)
        {
            PruneLights();
            while (ActiveLights.Count >= MaxActiveLights)
            {
                var oldest = ActiveLights[0];
                ActiveLights.RemoveAt(0);
                if (oldest == null) continue;
                oldest.enabled = false;
                oldest.gameObject.SetActive(false);
                LightPool.Enqueue(oldest);
            }

            if (LightPool.Count == 0) return;

            var light = LightPool.Dequeue();
            var go = light.gameObject;
            go.transform.position = pos;
            light.intensity = 2.5f;
            light.enabled = true;
            go.SetActive(true);
            ActiveLights.Add(light);
            ReturnLater(go, () =>
            {
                if (light == null) return;
                light.enabled = false;
                go.SetActive(false);
                ActiveLights.Remove(light);
                LightPool.Enqueue(light);
            }, 0.08f);
        }

        private static ParticleSystem CreateMuzzle()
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
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 8) });

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _particleMat;
            go.SetActive(false);
            return ps;
        }

        private static ParticleSystem CreateImpact()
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
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 10) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.2f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _particleMat;
            go.SetActive(false);
            return ps;
        }

        private static Transform CreateTracer()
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

        private static Light CreateLight()
        {
            var go = new GameObject("FX_MuzzleLight");
            go.transform.SetParent(_poolRoot, false);
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.75f, 0.35f);
            light.intensity = 2.5f;
            light.range = 5f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            go.SetActive(false);
            return light;
        }

        private static void ReturnLater(GameObject go, System.Action action, float delay)
        {
            if (_poolRoot == null) return;
            var runner = _poolRoot.GetComponent<ShotFxRunner>() ?? _poolRoot.gameObject.AddComponent<ShotFxRunner>();
            runner.ReturnAfter(delay, action);
        }

        private static void PruneLights()
        {
            for (var i = ActiveLights.Count - 1; i >= 0; i--)
            {
                if (ActiveLights[i] == null)
                    ActiveLights.RemoveAt(i);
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
