using System;
using System.Collections.Generic;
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

        public bool Wiped
        {
            get
            {
                for (var i = 0; i < Members.Count; i++)
                {
                    var m = Members[i];
                    if (m != null && m.Alive) return false;
                }
                return true;
            }
        }

        public int CountAlive()
        {
            var n = 0;
            for (var i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                if (m != null && m.Alive) n++;
            }
            return n;
        }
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
        private readonly List<Squad> _rivalScratch = new();
        private bool _over;
        private bool _ready;
        private bool _slotsDirty;
        private bool _targetsDirty;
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
            _slotsDirty = false;
            _targetsDirty = false;
            _since = Time.time;
        }

        public void UnitReady()
        {
            if (_ready) return;
            for (var s = 0; s < _sides.Count; s++)
            {
                var members = _sides[s].Members;
                for (var i = 0; i < members.Count; i++)
                {
                    var f = members[i];
                    if (f != null && f.Alive && !f.AtSlot) return;
                }
            }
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
            // Debounce: one ShiftSlots/RefreshTargets per frame max, not per kill.
            // Per-kill ShiftSlots was O(N²) and dominated FPS once fire started landing hits.
            _slotsDirty = true;
            _targetsDirty = true;
            if (AliveSideCount() <= 1) Stop();
        }

        public void ShiftSlots()
        {
            for (var i = 0; i < _sides.Count; i++)
            {
                var ours = _sides[i];
                var theirs = ResolveOpponent(ours);
                if (theirs == null) continue;

                var livingCount = ours.CountAlive();
                if (livingCount == 0) continue;

                // Build layout ONCE per side (old StandSpot-in-loop recomputed mids every unit).
                var layout = Formation.Build(ours, theirs, livingCount);
                var index = 0;
                var members = ours.Members;
                for (var m = 0; m < members.Count; m++)
                {
                    var fighter = members[m];
                    if (fighter == null || !fighter.Alive) continue;
                    if (!_slots.TryGetValue(fighter, out var slot)) continue;
                    slot.Theirs = theirs;
                    slot.StandSpot = layout.Spot(index);
                    index++;
                }
            }
        }

        private FightSide ResolveOpponent(FightSide ours)
        {
            if (_slots.Count > 0)
            {
                var members = ours.Members;
                for (var i = 0; i < members.Count; i++)
                {
                    var member = members[i];
                    if (member == null || !member.Alive) continue;
                    if (!_slots.TryGetValue(member, out var slot) || slot.Theirs == null) continue;
                    if (!slot.Theirs.Wiped && slot.Theirs.Tag != ours.Tag)
                        return slot.Theirs;
                }
            }

            for (var i = 0; i < _sides.Count; i++)
            {
                var s = _sides[i];
                if (s != ours && s.Tag != ours.Tag && !s.Wiped) return s;
            }
            return null;
        }

        public void RefreshTargets()
        {
            for (var i = 0; i < _sides.Count; i++)
            {
                var side = _sides[i];
                if (side.Squad == null) continue;

                _rivalScratch.Clear();
                for (var r = 0; r < _sides.Count; r++)
                {
                    var other = _sides[r];
                    if (other.Tag != side.Tag && other.Squad != null)
                        _rivalScratch.Add(other.Squad);
                }

                side.Squad.Aim.SetRivals(_rivalScratch);
                side.Squad.Aim.PickNextIfNeeded();

                var members = side.Members;
                for (var m = 0; m < members.Count; m++)
                {
                    var f = members[m];
                    if (f != null && f.Alive) f.Aim.OnSquadTargetChanged();
                }
            }
        }

        public void Tick()
        {
            var changed = false;
            for (var i = 0; i < _sides.Count; i++)
            {
                var side = _sides[i];
                var n = side.Members.Count;
                side.Members.RemoveAll(m => m == null || !m.Alive);
                if (side.Members.Count != n) changed = true;
            }

            if (changed)
            {
                _slotsDirty = true;
                _targetsDirty = true;
            }

            if (_slotsDirty)
            {
                ShiftSlots();
                _slotsDirty = false;
            }

            if (_targetsDirty)
            {
                RefreshTargets();
                _targetsDirty = false;
            }

            if (AliveSideCount() <= 1) Stop();
        }

        private int AliveSideCount()
        {
            var n = 0;
            for (var i = 0; i < _sides.Count; i++)
            {
                if (!_sides[i].Wiped) n++;
            }
            return n;
        }

        public void Stop()
        {
            if (_over) return;
            _over = true;
            Finished?.Invoke();
        }
    }
}
