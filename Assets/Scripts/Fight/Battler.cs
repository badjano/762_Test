using System;
using System.Collections.Generic;
using System.Linq;
using DistrictControl.Units;
using UnityEngine;

namespace DistrictControl.Fight
{
    public sealed class UnitAim
    {
        private Battler _self;
        private Func<Squad, IEnumerable<Battler>> _pool;
        private Battler _pin;

        public void Own(Battler self) => _self = self;
        public void SetPool(Func<Squad, IEnumerable<Battler>> pool) => _pool = pool;
        public void Pin(Battler target) => _pin = target;
        public Battler Now => _pin ?? Pick();

        public void OnSquadTargetChanged()
        {
            if (_pin != null && !_pin.Alive) _pin = null;
            if (_pin == null) _pin = Pick();
        }

        public Battler Pick()
        {
            if (_self?.Unit?.Squad?.Aim == null || _pool == null) return null;
            var enemy = _self.Unit.Squad.Aim.GetFocus();
            if (enemy == null) return null;
            _pin = _pool(enemy).FirstOrDefault(b => b != null && b.Alive);
            return _pin;
        }
    }

    [DisallowMultipleComponent]
    public sealed class Battler : MonoBehaviour
    {
        private enum Step { Off, Move, Shoot, Cooldown }

        [SerializeField] private float hp = 100f;
        [SerializeField] private float hitChance = 0.55f;

        private float _hp;
        private bool _up = true;
        private FightSlot _slot;
        private Step _step;
        private int _burst;
        private float _wait;

        public event Action Down;
        public StreetUnit Unit { get; private set; }
        public UnitAim Aim { get; } = new();
        public bool Alive => _up && _hp > 0f;
        public bool AtSlot { get; set; }
        public float HitChance => hitChance;

        private void Awake()
        {
            _hp = hp;
            Aim.Own(this);
        }

        private void Update()
        {
            if (_slot != null && FightHub.Instance != null && !FightHub.Instance.IsInFight(this))
                Leave();

            if (_step == Step.Off || _slot?.Brawl == null || !_slot.Brawl.Running) return;

            switch (_step)
            {
                case Step.Move: TickMove(); break;
                case Step.Shoot: TickShoot(); break;
                case Step.Cooldown: TickCooldown(); break;
            }
        }

        public void Attach(StreetUnit unit) => Unit = unit;
        public void SetEnemyPool(Func<Squad, IEnumerable<Battler>> pool) => Aim.SetPool(pool);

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
            if (Unit != null) Unit.EngagementFilter = null;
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
            Destroy(gameObject, 0.1f);
        }

        private void TickMove()
        {
            var pos = transform.position;
            var goal = _slot.StandSpot;
            if (Vector3.Distance(pos, goal) > 0.3f)
            {
                transform.position = Vector3.MoveTowards(pos, goal, 4f * Time.deltaTime);
                return;
            }
            AtSlot = true;
            _slot.Brawl.UnitReady();
            _step = Step.Shoot;
            _burst = 0;
            _wait = Time.time;
        }

        private void TickShoot()
        {
            var target = Aim.Now;
            if (target == null || _burst >= 3)
            {
                _step = Step.Cooldown;
                _wait = Time.time + 0.35f;
                return;
            }
            if (Time.time < _wait) return;
            // Hot path: if FPS tanks under Stress 256, raise cooldown / cut burst size here
            // before touching presentation code — fewer shots means fewer FX allocates.
            _slot.Brawl.FireShot(this, target);
            _burst++;
            _wait = Time.time + UnityEngine.Random.Range(0f, 0.2f);
        }

        private void TickCooldown()
        {
            if (Time.time < _wait) return;
            _step = Step.Shoot;
            _burst = 0;
            _wait = Time.time;
        }
    }
}
