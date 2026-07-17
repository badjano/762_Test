using System.Collections.Generic;
using DistrictControl.Fight;
using UnityEngine;
using UnityEngine.Rendering;

namespace DistrictControl.Presentation
{
    /// <summary>
    /// Shot presentation. Yellow tracers are GPU-instanced (no per-ray GameObjects);
    /// particles/lights stay pooled and hard-capped so Stress fire rate cannot spawn
    /// hundreds of MeshRenderers / ParticleSystems per frame.
    /// </summary>
    public sealed class ShotFx : IShotPresentation
    {
        public static ShotFx Shared { get; } = new();

        public static bool Enabled
        {
            get => Shared._enabled;
            set => Shared._enabled = value;
        }

        public static bool LightsEnabled
        {
            get => Shared._lightsEnabled;
            set => Shared._lightsEnabled = value;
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
            + (Shared._impactPool?.InUseCount ?? 0);
        public static int LiveTracerCount => Shared._liveTracers;

        private enum FxKind : byte { Muzzle, Impact, Light }

        private struct Pending
        {
            public float At;
            public FxKind Kind;
            public Component Obj;
        }

        private struct Tracer
        {
            public Matrix4x4 Matrix;
            public float ExpireAt;
        }

        private bool _enabled = true;
        private bool _lightsEnabled = true;
        private readonly List<Pending> _pending = new();
        private ShotFxBudget _budget;
        private Material _particleMat;
        private Material _tracerMat;
        private Mesh _tracerMesh;
        private ComponentPool<ParticleSystem> _muzzlePool;
        private ComponentPool<ParticleSystem> _impactPool;
        private ComponentPool<Light> _lightPool;
        private readonly List<Light> _activeLights = new();
        private Transform _poolRoot;
        private ShotFxRunner _runner;
        private bool _ready;

        private Tracer[] _tracers;
        private Matrix4x4[] _drawBatch;
        private int _liveTracers;
        private int _fxFrame = -1;
        private int _fxThisFrame;
        private int _tracersThisFrame;

        private static readonly Vector3 TracerThickness = new(0.05f, 0.05f, 1f);

        bool IShotPresentation.Enabled
        {
            get => _enabled;
            set => _enabled = value;
        }

        public void Present(in ShotEvent shot)
        {
            if (!_enabled || shot.Shooter == null) return;
            EnsureReady();

            if (Time.frameCount != _fxFrame)
            {
                _fxFrame = Time.frameCount;
                _fxThisFrame = 0;
                _tracersThisFrame = 0;
            }

            var units = CombatSimSystem.Instance != null ? CombatSimSystem.Instance.UnitCount : 0;

            // Tracers: hard per-frame cap. At 256+ units, subsample so we never flood the ring.
            var tracerBudget = units <= 128 ? 48 : units <= 256 ? 24 : 12;
            if (_tracersThisFrame < tracerBudget)
            {
                // Above 256 units only keep every Nth shot visually.
                var keep = units <= 256 || ((_tracersThisFrame & 1) == 0);
                if (keep)
                {
                    SpawnTracer(shot.Muzzle, shot.Impact);
                    _tracersThisFrame++;
                }
            }

            // Particles + lights are far more expensive than instanced tracers.
            // Disable them entirely once the crowd is past a small skirmish.
            if (units > 64) return;
            if (_fxThisFrame >= _budget.MaxHeavyFxPerFrame) return;
            _fxThisFrame++;

            SpawnMuzzle(shot.Muzzle);
            SpawnImpact(shot.Impact);
            SpawnMuzzleLight(shot.Muzzle);
        }

        public static void Warm() => Shared.EnsureReady();

        /// <summary>Drops live tracers/particles/lights — call when resetting a stress wave.</summary>
        public static void ClearLive() => Shared.ClearLiveInternal();

        private void ClearLiveInternal()
        {
            if (!_ready) return;

            _liveTracers = 0;
            _fxThisFrame = 0;
            _tracersThisFrame = 0;

            for (var i = _pending.Count - 1; i >= 0; i--)
            {
                Retire(_pending[i].Kind, _pending[i].Obj);
            }
            _pending.Clear();

            for (var i = _activeLights.Count - 1; i >= 0; i--)
            {
                var light = _activeLights[i];
                if (light == null) continue;
                light.enabled = false;
                light.gameObject.SetActive(false);
                _lightPool.Return(light);
            }
            _activeLights.Clear();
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
                _runner.Owner = this;
            }

            EnsureMaterials();
            EnsureTracerMesh();

            var tracerCap = Mathf.Max(16, _budget.MaxTracers);
            _tracers = new Tracer[tracerCap];
            _drawBatch = new Matrix4x4[tracerCap];
            _liveTracers = 0;

            _muzzlePool = new ComponentPool<ParticleSystem>(_budget.ParticlePoolSize, CreateMuzzle);
            _impactPool = new ComponentPool<ParticleSystem>(_budget.ParticlePoolSize, CreateImpact);
            _lightPool = new ComponentPool<Light>(_budget.MaxActiveLights, CreateLight);

            _muzzlePool.Prewarm(_budget.ParticlePoolSize);
            _impactPool.Prewarm(_budget.ParticlePoolSize);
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
                _tracerMat = new Material(shader)
                {
                    name = "ShotFx_TracerInstanced",
                    enableInstancing = true,
                    hideFlags = HideFlags.HideAndDontSave
                };
                var yellow = new Color(1f, 0.9f, 0.4f, 1f);
                if (_tracerMat.HasProperty("_BaseColor"))
                    _tracerMat.SetColor("_BaseColor", yellow);
                if (_tracerMat.HasProperty("_Color"))
                    _tracerMat.color = yellow;
            }
        }

        private void EnsureTracerMesh()
        {
            if (_tracerMesh != null) return;
            // Shared built-in cube mesh — no CreatePrimitive GameObjects.
            var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _tracerMesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(temp);
        }

        private void SpawnTracer(Vector3 from, Vector3 to)
        {
            var dir = to - from;
            var len = dir.magnitude;
            if (len < 0.05f) return;

            var mid = (from + to) * 0.5f;
            var rot = Quaternion.LookRotation(dir / len);
            var scale = new Vector3(TracerThickness.x, TracerThickness.y, len);
            var matrix = Matrix4x4.TRS(mid, rot, scale);
            var expire = Time.unscaledTime + _budget.TracerLife;

            if (_liveTracers < _tracers.Length)
            {
                _tracers[_liveTracers++] = new Tracer { Matrix = matrix, ExpireAt = expire };
                return;
            }

            // Steal oldest when at capacity — never grow past budget.
            var oldest = 0;
            var oldestAt = _tracers[0].ExpireAt;
            for (var i = 1; i < _tracers.Length; i++)
            {
                if (_tracers[i].ExpireAt >= oldestAt) continue;
                oldestAt = _tracers[i].ExpireAt;
                oldest = i;
            }
            _tracers[oldest] = new Tracer { Matrix = matrix, ExpireAt = expire };
        }

        private void SpawnMuzzle(Vector3 pos)
        {
            if (!_muzzlePool.TryRent(out var ps)) return;
            var go = ps.gameObject;
            go.transform.position = pos;
            go.SetActive(true);
            ps.Play(true);
            Schedule(FxKind.Muzzle, ps, _budget.MuzzleLife);
        }

        private void SpawnImpact(Vector3 pos)
        {
            if (!_impactPool.TryRent(out var ps)) return;
            var go = ps.gameObject;
            go.transform.position = pos;
            go.SetActive(true);
            ps.Play(true);
            Schedule(FxKind.Impact, ps, _budget.ImpactLife);
        }

        private void SpawnMuzzleLight(Vector3 pos)
        {
            if (!_lightsEnabled) return;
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
            Schedule(FxKind.Light, light, _budget.LightLife);
        }

        private void Schedule(FxKind kind, Component obj, float life)
        {
            _pending.Add(new Pending { At = Time.unscaledTime + life, Kind = kind, Obj = obj });
        }

        internal void Tick(float now)
        {
            ProcessReturns(now);
            ExpireTracers(now);
            DrawTracers();
        }

        private void ProcessReturns(float now)
        {
            for (var i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].At > now) continue;
                var job = _pending[i];
                _pending.RemoveAt(i);
                Retire(job.Kind, job.Obj);
            }
        }

        private void ExpireTracers(float now)
        {
            var w = 0;
            for (var i = 0; i < _liveTracers; i++)
            {
                if (_tracers[i].ExpireAt <= now) continue;
                _tracers[w++] = _tracers[i];
            }
            _liveTracers = w;
        }

        private void DrawTracers()
        {
            if (_liveTracers == 0 || _tracerMesh == null || _tracerMat == null) return;

            for (var i = 0; i < _liveTracers; i++)
                _drawBatch[i] = _tracers[i].Matrix;

            // One (or few) draw calls for all yellow rays — replaces N MeshRenderers.
            const int batchMax = 1023;
            var remaining = _liveTracers;
            var offset = 0;
            while (remaining > 0)
            {
                var count = Mathf.Min(remaining, batchMax);
                if (offset == 0)
                {
                    Graphics.DrawMeshInstanced(_tracerMesh, 0, _tracerMat, _drawBatch, count);
                }
                else
                {
                    // Rare: >1023 live tracers — copy slice into front of batch buffer.
                    for (var i = 0; i < count; i++)
                        _drawBatch[i] = _tracers[offset + i].Matrix;
                    Graphics.DrawMeshInstanced(_tracerMesh, 0, _tracerMat, _drawBatch, count);
                }
                remaining -= count;
                offset += count;
            }
        }

        private void Retire(FxKind kind, Component obj)
        {
            if (obj == null) return;
            switch (kind)
            {
                case FxKind.Muzzle:
                {
                    var ps = (ParticleSystem)obj;
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.gameObject.SetActive(false);
                    _muzzlePool.Return(ps);
                    break;
                }
                case FxKind.Impact:
                {
                    var ps = (ParticleSystem)obj;
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.gameObject.SetActive(false);
                    _impactPool.Return(ps);
                    break;
                }
                case FxKind.Light:
                {
                    var light = (Light)obj;
                    light.enabled = false;
                    light.gameObject.SetActive(false);
                    _activeLights.Remove(light);
                    _lightPool.Return(light);
                    break;
                }
            }
        }

        private ParticleSystem CreateMuzzle()
        {
            var go = new GameObject("FX_Muzzle");
            go.transform.SetParent(_poolRoot, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = 0.12f;
            main.startSize = 0.35f;
            main.startColor = new Color(1f, 0.85f, 0.35f, 1f);
            main.maxParticles = 8;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)_budget.MuzzleBurst) });

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _particleMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.SetActive(false);
            return ps;
        }

        private ParticleSystem CreateImpact()
        {
            var go = new GameObject("FX_Impact");
            go.transform.SetParent(_poolRoot, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = 0.15f;
            main.startSize = 0.2f;
            main.startColor = new Color(1f, 0.55f, 0.2f, 0.9f);
            main.maxParticles = 8;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)_budget.ImpactBurst) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _particleMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.SetActive(false);
            return ps;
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
        public ShotFx Owner;

        private void Update()
        {
            Owner?.Tick(Time.unscaledTime);
        }
    }
}
