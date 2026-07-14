using System;
using System.Collections.Generic;
using System.Linq;
using DistrictControl.Units;
using UnityEngine;

namespace DistrictControl.Fight
{
    public sealed class FightSide
    {
        public Faction Tag { get; }
        public Squad Squad { get; }
        public List<Battler> Members { get; } = new();

        public FightSide(Faction tag, Squad squad)
        {
            Tag = tag;
            Squad = squad;
        }

        public bool Wiped => !Members.Any(m => m != null && m.Alive);
        public IEnumerable<Battler> Up() => Members.Where(m => m != null && m.Alive);
    }

    public sealed class FightSlot
    {
        public Brawl Brawl { get; }
        public FightSide Ours { get; }
        public FightSide Theirs { get; set; }
        public Vector3 StandSpot { get; set; }

        public FightSlot(Brawl brawl, FightSide ours, FightSide theirs, Vector3 spot)
        {
            Brawl = brawl;
            Ours = ours;
            Theirs = theirs;
            StandSpot = spot;
        }
    }

    public sealed class Brawl
    {
        public static event Action<ShotEvent> ShotFired;

        public event Action Finished;

        private readonly List<FightSide> _sides = new();
        private readonly Dictionary<Battler, FightSlot> _slots = new();
        private bool _over;
        private bool _ready;
        private float _since;

        public IReadOnlyList<FightSide> Sides => _sides;
        public bool Running => !_over;
        public float Seconds => Time.time - _since;

        public void AddSide(FightSide side)
        {
            if (!_sides.Contains(side)) _sides.Add(side);
        }

        public void Map(Battler f, FightSlot slot) => _slots[f] = slot;

        public void Go()
        {
            _over = false;
            _ready = false;
            _since = Time.time;
        }

        public void UnitReady()
        {
            if (_ready) return;
            foreach (var side in _sides)
                foreach (var f in side.Up())
                    if (!f.AtSlot) return;
            _ready = true;
        }

        public void FireShot(Battler shooter, Battler victim)
        {
            if (shooter == null || victim == null || !victim.Alive) return;

            ShotFired?.Invoke(ShotEvent.From(shooter, victim));

            if (UnityEngine.Random.value <= shooter.HitChance)
                victim.Damage(25);
        }

        public void FighterDown()
        {
            ShiftSlots();
            RefreshTargets();
            if (_sides.Count(s => !s.Wiped) <= 1) Stop();
        }

        public void ShiftSlots()
        {
            for (var i = 0; i < _sides.Count; i++)
            {
                var ours = _sides[i];
                var theirs = ResolveOpponent(ours);
                if (theirs == null) continue;
                var living = ours.Up().ToList();
                for (var m = 0; m < living.Count; m++)
                {
                    if (!_slots.TryGetValue(living[m], out var slot)) continue;
                    slot.Theirs = theirs;
                    slot.StandSpot = Formation.StandSpot(ours, theirs, m, living.Count);
                }
            }
        }

        private FightSide ResolveOpponent(FightSide ours)
        {
            if (_slots.Count > 0)
            {
                foreach (var member in ours.Up())
                {
                    if (!_slots.TryGetValue(member, out var slot) || slot.Theirs == null) continue;
                    if (!slot.Theirs.Wiped && slot.Theirs.Tag != ours.Tag)
                        return slot.Theirs;
                }
            }

            return _sides.FirstOrDefault(s => s != ours && s.Tag != ours.Tag && !s.Wiped);
        }

        public void RefreshTargets()
        {
            foreach (var side in _sides)
            {
                if (side.Squad == null) continue;
                var rivals = _sides.Where(s => s.Tag != side.Tag).Select(s => s.Squad).ToList();
                side.Squad.Aim.SetRivals(rivals);
                side.Squad.Aim.PickNextIfNeeded();
                foreach (var f in side.Up()) f.Aim.OnSquadTargetChanged();
            }
        }

        public void Tick()
        {
            var changed = false;
            foreach (var side in _sides)
            {
                var n = side.Members.Count;
                side.Members.RemoveAll(m => m == null || !m.Alive);
                if (side.Members.Count != n) changed = true;
            }
            if (!changed) return;
            RefreshTargets();
            if (_sides.Count(s => !s.Wiped) <= 1) Stop();
        }

        public void Stop()
        {
            if (_over) return;
            _over = true;
            Finished?.Invoke();
        }

        private static Vector3 Mid(IEnumerable<Battler> group)
        {
            var list = group.ToList();
            if (list.Count == 0) return Vector3.zero;
            var sum = Vector3.zero;
            foreach (var g in list) sum += g.transform.position;
            return sum / list.Count;
        }
    }
}
