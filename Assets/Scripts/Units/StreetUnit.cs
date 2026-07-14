using System.Collections.Generic;
using System.Linq;
using DistrictControl.Fight;
using UnityEngine;

namespace DistrictControl.Units
{
    public enum Faction { None = 0, Red = 1, Blue = 2, Green = 3 }

    public sealed class Squad
    {
        public Faction Tag { get; }
        public SquadAim Aim { get; } = new();
        public List<Battler> Fighters { get; } = new();

        public Squad(Faction tag) => Tag = tag;

        public bool AnyoneAlive() => Fighters.Any(f => f != null && f.Alive);
    }

    public sealed class SquadAim
    {
        private Squad _focus;
        private List<Squad> _rivals = new();

        public void Focus(Squad squad) => _focus = squad;

        public Squad GetFocus()
        {
            if (_focus != null && !_focus.AnyoneAlive())
                _focus = null;
            return _focus;
        }

        public void SetRivals(IEnumerable<Squad> rivals) => _rivals = rivals?.ToList() ?? new List<Squad>();

        public void PickNextIfNeeded()
        {
            if (_focus != null && _focus.AnyoneAlive()) return;
            _focus = _rivals.FirstOrDefault(r => r != null && r.AnyoneAlive());
        }

        public void LockTargets(Squad ours, Squad theirs)
        {
            if (ours == null || theirs == null) return;
            foreach (var f in ours.Fighters)
            {
                if (f == null || !f.Alive) continue;
                var mark = theirs.Fighters.FirstOrDefault(t => t != null && t.Alive);
                if (mark != null) f.Aim.Pin(mark);
            }
        }
    }

    [DisallowMultipleComponent]
    public sealed class StreetUnit : MonoBehaviour
    {
        [SerializeField] private Faction tag = Faction.Red;
        [SerializeField] private float scanRadius = 28f;

        private Battler _battler;
        private Squad _squad;
        private Renderer _skin;
        private float _scanAt;

        public Faction Tag => tag;
        public Squad Squad => _squad;
        public Battler Battler => _battler;
        public System.Func<StreetUnit, bool> EngagementFilter { get; set; }

        private void Awake()
        {
            _skin = GetComponentInChildren<Renderer>();
            Paint();
        }

        private void Update()
        {
            if (_battler == null || !_battler.Alive) return;
            if (Time.time < _scanAt) return;
            // 0.15s is already a perf compromise. Batching/VFX work rarely beats just
            // raising this interval when Stats show Main Thread spikes.
            _scanAt = Time.time + 0.15f;

            foreach (var hit in Physics.OverlapSphere(transform.position, scanRadius))
            {
                var other = hit.GetComponentInParent<StreetUnit>();
                if (other == null || other == this) continue;

                var hub = FightHub.Instance;
                if (hub == null) return;
                if (EngagementFilter != null && !EngagementFilter(other)) continue;
                if (!JoinRules.ShouldJoin(this, other, hub)) continue;
                if (hub.TryEngage(this, other)) return;
            }
        }

        public void Wire(Battler battler)
        {
            _battler = battler;
            battler.Attach(this);
        }

        public void JoinSquad(Squad squad) => _squad = squad;

        public void SetTag(Faction value)
        {
            tag = value;
            Paint();
        }

        private void Paint()
        {
            if (_skin == null) return;
            var color = tag switch
            {
                Faction.Red => new Color(0.8f, 0.2f, 0.2f),
                Faction.Blue => new Color(0.2f, 0.4f, 0.9f),
                Faction.Green => new Color(0.2f, 0.75f, 0.35f),
                _ => Color.gray
            };
            SolidColor.Apply(_skin, color);
        }
    }
}
