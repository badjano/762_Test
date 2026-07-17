using System;
using System.Collections.Generic;
using DistrictControl.Units;
using UnityEngine;

namespace DistrictControl.Fight
{
    public sealed class UnitAim
    {
        private Battler _self;
        private Func<Squad, List<Battler>> _pool;
        private Battler _pin;

        public void Own(Battler self) => _self = self;

        // Pool returns the raw roster List so targeting can iterate by index with zero allocation
        // (the old IEnumerable/Where/FirstOrDefault path allocated an iterator on every shot).
        public void SetPool(Func<Squad, List<Battler>> pool) => _pool = pool;
        public void Pin(Battler target) => _pin = target;
        public void Clear() => _pin = null;

        public Battler Now => (_pin != null && _pin.Alive) ? _pin : Pick();

        public void OnSquadTargetChanged()
        {
            if (_pin != null && !_pin.Alive) _pin = null;
            if (_pin == null) Pick();
        }

        public Battler Pick()
        {
            _pin = null;
            var squad = _self != null ? _self.Unit != null ? _self.Unit.Squad : null : null;
            if (squad?.Aim == null || _pool == null) return null;

            var enemy = squad.Aim.GetFocus();
            if (enemy == null) return null;

            var list = _pool(enemy);
            if (list == null) return null;

            for (var i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (b != null && b.Alive)
                {
                    _pin = b;
                    return b;
                }
            }
            return null;
        }
    }

    [DisallowMultipleComponent]
    public sealed class Battler : MonoBehaviour
    {
        private enum Step { Off, Move, Shoot }

        public const float MoveSpeed = 4f;
        public const float ArriveDist = 0.3f;

        /// <summary>Base fire rate (shots/sec). Interval is 1/rate with ±10% jitter per shot.</summary>
        public const float ShotsPerSecond = 2f;
        public const float FireIntervalJitter = 0.1f;

        [SerializeField] private float hp = 100f;
        [SerializeField] private float hitChance = 0.55f;

        private float _hp;
        private bool _up = true;
        private FightSlot _slot;
        private Step _step;
        private float _nextShotAt;

        /// <summary>
        /// When set, dead units are handed back for pooling instead of being <c>Destroy</c>ed.
        /// Wired by <see cref="DistrictControl.Units.SpawnDesk"/>; null falls back to Destroy.
        /// </summary>
        public static Action<Battler> Recycle;

        public event Action Down;
        public StreetUnit Unit { get; private set; }
        public UnitAim Aim { get; } = new();
        public bool Alive => _up && _hp > 0f;
        public bool AtSlot { get; set; }
        public float HitChance => hitChance;

        /// <summary>True while this unit still needs the movement job to close on its slot.</summary>
        public bool IsMovingToSlot =>
            _step == Step.Move && _slot?.Brawl != null && _slot.Brawl.Running;

        /// <summary>Formation target consumed by <see cref="MoveToSlotJob"/>.</summary>
        public Vector3 SlotGoal => _slot != null ? _slot.StandSpot : transform.position;

        /// <summary>True when this unit is in the independent fire loop.</summary>
        public bool NeedsCombatTick =>
            _step == Step.Shoot && _slot?.Brawl != null && _slot.Brawl.Running;

        private void Awake()
        {
            _hp = hp;
            Aim.Own(this);
        }

        // No MonoBehaviour.Update — CombatSimSystem batches combat ticks after the movement job.
        // Movement is owned exclusively by MoveToSlotJob.

        public void Attach(StreetUnit unit) => Unit = unit;
        public void SetEnemyPool(Func<Squad, List<Battler>> pool) => Aim.SetPool(pool);

        /// <summary>Restores a pooled unit to a fresh, alive state before it is re-deployed.</summary>
        public void ResetForPool()
        {
            CancelInvoke(nameof(ReturnToPool));
            _hp = hp;
            _up = true;
            _slot = null;
            _step = Step.Off;
            _nextShotAt = 0f;
            AtSlot = false;
            Down = null;
            Aim.Clear();
        }

        public void Enter(FightSlot slot)
        {
            _slot = slot;
            AtSlot = false;
            _step = Step.Move;
        }

        public void Leave()
        {
            _slot = null;
            AtSlot = false;
            _step = Step.Off;
            if (Unit != null) Unit.OnlyEngage = Units.Faction.None;
        }

        public void Damage(float amount)
        {
            if (!Alive) return;
            _hp -= amount;
            if (_hp <= 0f) KnockOut();
        }

        public void KnockOut()
        {
            if (!_up) return;
            _up = false;
            Down?.Invoke();
            if (Recycle != null)
                Invoke(nameof(ReturnToPool), 0.1f);
            else
                Destroy(gameObject, 0.1f);
        }

        private void ReturnToPool() => Recycle?.Invoke(this);

        /// <summary>Called by the Burst movement job once this unit reaches its formation spot.</summary>
        public void OnReachedSlot()
        {
            if (_step != Step.Move) return;
            AtSlot = true;
            _slot?.Brawl?.UnitReady();
            _step = Step.Shoot;
            // Independent start offset so the crowd does not synchronize into one mega-volley.
            _nextShotAt = Time.time + NextShotInterval() * UnityEngine.Random.value;
        }

        /// <summary>
        /// Batched by <see cref="CombatSimSystem"/> after Jobs movement — avoids N Update callbacks.
        /// Each unit fires on its own timer (~2 shots/sec ±10%).
        /// </summary>
        public void TickCombat(float now)
        {
            if (_slot != null && FightHub.Instance != null && !FightHub.Instance.IsInFight(this))
            {
                Leave();
                return;
            }

            if (_step != Step.Shoot || _slot?.Brawl == null || !_slot.Brawl.Running) return;
            if (now < _nextShotAt) return;

            var target = Aim.Now;
            if (target == null)
            {
                // Retry soon; keep independence without a shared cooldown phase.
                _nextShotAt = now + NextShotInterval() * 0.5f;
                return;
            }

            _slot.Brawl.FireShot(this, target);
            _nextShotAt = now + NextShotInterval();
        }

        private static float NextShotInterval()
        {
            var baseInterval = 1f / ShotsPerSecond;
            var jitter = FireIntervalJitter;
            return baseInterval * UnityEngine.Random.Range(1f - jitter, 1f + jitter);
        }
    }
}
