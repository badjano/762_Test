using System.Collections.Generic;
using DistrictControl.Units;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;

namespace DistrictControl.Fight
{
    /// <summary>
    /// Jobs + Burst driver for the crowd:
    ///   1. <see cref="MoveToSlotJob"/> — sole transform mover (Burst / parallel).
    ///   2. <see cref="ProximityScanJob"/> — engagement candidates (Burst / parallel).
    ///   3. Batched <see cref="Battler.TickCombat"/> — shoot/cooldown without per-unit Update.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class CombatSimSystem : MonoBehaviour
    {
        public static CombatSimSystem Instance { get; private set; }

        private const float ScanInterval = 0.15f;
        private const int InitialCapacity = 256;

        private readonly List<StreetUnit> _units = new();
        private readonly List<Battler> _battlers = new();
        private readonly Dictionary<StreetUnit, int> _index = new();
        private TransformAccessArray _xforms;

        private NativeArray<float3> _positions;
        private NativeArray<float3> _goals;
        private NativeArray<int> _factions;
        private NativeArray<int> _onlyEngage;
        private NativeArray<byte> _alive;
        private NativeArray<byte> _inFight;
        private NativeArray<byte> _moving;
        private NativeArray<byte> _arrived;
        private NativeArray<float> _radius;
        private NativeArray<int> _nearestEnemy;
        private NativeArray<int> _nearestAlly;
        private int _capacity;

        private float _scanAt;

        public int UnitCount => _units.Count;

        public static CombatSimSystem Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("SYS_CombatSim");
            return go.AddComponent<CombatSimSystem>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            _xforms = new TransformAccessArray(InitialCapacity);
            EnsureCapacity(InitialCapacity);
        }

        public void Register(StreetUnit unit)
        {
            if (unit == null || _index.ContainsKey(unit)) return;
            _index[unit] = _units.Count;
            _units.Add(unit);
            _battlers.Add(unit.Battler);
            _xforms.Add(unit.transform);
        }

        public void Unregister(StreetUnit unit)
        {
            if (unit == null || !_index.TryGetValue(unit, out var idx)) return;

            var last = _units.Count - 1;
            var moved = _units[last];
            _units[idx] = moved;
            _battlers[idx] = _battlers[last];
            _units.RemoveAt(last);
            _battlers.RemoveAt(last);
            if (moved != null) _index[moved] = idx;
            _index.Remove(unit);

            if (_xforms.isCreated) _xforms.RemoveAtSwapBack(idx);
        }

        private void Update()
        {
            int n = _units.Count;
            if (n == 0) return;

            EnsureCapacity(n);

            var hub = FightHub.Instance;
            bool doScan = Time.time >= _scanAt;
            if (doScan) _scanAt = Time.time + ScanInterval;

            // Gather job inputs on the main thread (managed state → NativeArrays).
            for (int i = 0; i < n; i++)
            {
                var unit = _units[i];
                var battler = _battlers[i];
                if (battler == null && unit != null)
                {
                    battler = unit.Battler;
                    _battlers[i] = battler;
                }

                bool alive = battler != null && battler.Alive;
                _alive[i] = alive ? (byte)1 : (byte)0;
                _factions[i] = unit != null ? (int)unit.Tag : 0;
                _radius[i] = unit != null ? unit.ScanRadius : 0f;
                _onlyEngage[i] = unit != null ? (int)unit.OnlyEngage : 0;
                _inFight[i] = (alive && hub != null && hub.IsInFight(battler)) ? (byte)1 : (byte)0;

                bool moving = alive && battler.IsMovingToSlot;
                _moving[i] = moving ? (byte)1 : (byte)0;
                _goals[i] = moving ? (float3)battler.SlotGoal : float3.zero;
            }

            // Jobs own all transform movement.
            var moveHandle = new MoveToSlotJob
            {
                Goals = _goals,
                Moving = _moving,
                Arrived = _arrived,
                Positions = _positions,
                Speed = Battler.MoveSpeed,
                Dt = Time.deltaTime,
                ArriveDist = Battler.ArriveDist
            }.Schedule(_xforms);

            // Scan depends on Positions written by the move job.
            JobHandle scanHandle = moveHandle;
            if (doScan)
            {
                scanHandle = new ProximityScanJob
                {
                    Positions = _positions,
                    Factions = _factions,
                    Alive = _alive,
                    InFight = _inFight,
                    Radius = _radius,
                    OnlyEngage = _onlyEngage,
                    Count = n,
                    NearestEnemy = _nearestEnemy,
                    NearestAlly = _nearestAlly
                }.Schedule(n, 32, moveHandle);
            }

            scanHandle.Complete();

            for (int i = 0; i < n; i++)
            {
                if (_moving[i] == 1 && _arrived[i] == 1)
                {
                    var b = _battlers[i];
                    if (b != null) b.OnReachedSlot();
                }
            }

            if (doScan) ResolveEngagements(n);

            // One batched combat pass instead of 256 Battler.Update callbacks.
            float now = Time.time;
            for (int i = 0; i < n; i++)
            {
                var b = _battlers[i];
                if (b != null && b.NeedsCombatTick)
                    b.TickCombat(now);
            }
        }

        private void ResolveEngagements(int n)
        {
            var hub = FightHub.Instance;
            if (hub == null) return;

            for (int i = 0; i < n; i++)
            {
                var self = _units[i];
                if (self == null || self.Battler == null || !self.Battler.Alive) continue;

                int enemy = _nearestEnemy[i];
                if (enemy >= 0 && enemy < _units.Count && TryStart(hub, self, _units[enemy]))
                    continue;

                int ally = _nearestAlly[i];
                if (ally >= 0 && ally < _units.Count)
                    TryStart(hub, self, _units[ally]);
            }
        }

        private static bool TryStart(FightHub hub, StreetUnit self, StreetUnit other)
        {
            if (other == null || other == self) return false;
            if (!JoinRules.ShouldJoin(self, other, hub)) return false;
            return hub.TryEngage(self, other);
        }

        private void EnsureCapacity(int n)
        {
            if (_capacity >= n && _positions.IsCreated) return;

            DisposeArrays();

            _capacity = Mathf.NextPowerOfTwo(Mathf.Max(InitialCapacity, n));
            _positions = new NativeArray<float3>(_capacity, Allocator.Persistent);
            _goals = new NativeArray<float3>(_capacity, Allocator.Persistent);
            _factions = new NativeArray<int>(_capacity, Allocator.Persistent);
            _onlyEngage = new NativeArray<int>(_capacity, Allocator.Persistent);
            _alive = new NativeArray<byte>(_capacity, Allocator.Persistent);
            _inFight = new NativeArray<byte>(_capacity, Allocator.Persistent);
            _moving = new NativeArray<byte>(_capacity, Allocator.Persistent);
            _arrived = new NativeArray<byte>(_capacity, Allocator.Persistent);
            _radius = new NativeArray<float>(_capacity, Allocator.Persistent);
            _nearestEnemy = new NativeArray<int>(_capacity, Allocator.Persistent);
            _nearestAlly = new NativeArray<int>(_capacity, Allocator.Persistent);
        }

        private void DisposeArrays()
        {
            if (_positions.IsCreated) _positions.Dispose();
            if (_goals.IsCreated) _goals.Dispose();
            if (_factions.IsCreated) _factions.Dispose();
            if (_onlyEngage.IsCreated) _onlyEngage.Dispose();
            if (_alive.IsCreated) _alive.Dispose();
            if (_inFight.IsCreated) _inFight.Dispose();
            if (_moving.IsCreated) _moving.Dispose();
            if (_arrived.IsCreated) _arrived.Dispose();
            if (_radius.IsCreated) _radius.Dispose();
            if (_nearestEnemy.IsCreated) _nearestEnemy.Dispose();
            if (_nearestAlly.IsCreated) _nearestAlly.Dispose();
        }

        private void OnDestroy()
        {
            DisposeArrays();
            if (_xforms.isCreated) _xforms.Dispose();
            if (Instance == this) Instance = null;
        }
    }
}
