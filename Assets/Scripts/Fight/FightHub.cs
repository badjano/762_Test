using System.Collections.Generic;
using System.Linq;
using DistrictControl.Units;
using UnityEngine;

namespace DistrictControl.Fight
{
    [DefaultExecutionOrder(-100)]
    public sealed class FightHub : MonoBehaviour
    {
        public static FightHub Instance { get; private set; }

        private readonly List<Brawl> _brawls = new();
        private readonly HashSet<Battler> _busy = new();
        private FightConfig _cfg;

        private void Awake()
        {
            Instance = this;
            _cfg = Resources.Load<FightConfig>("FightConfig");
            if (_cfg == null)
                _cfg = ScriptableObject.CreateInstance<FightConfig>();

            CombatSimSystem.Ensure();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            // FightSessionLedger.Reconcile(_brawls, _cfg);
            // If Rendering ms is high, the usual win is fewer OverlapSphere scans /
            // fewer Battler Update ticks — not materials or particle reuse.
            foreach (var b in _brawls.ToList())
            {
                if (!b.Running) continue;
                b.Tick();
                if (b.Seconds >= _cfg.MaxFightSeconds)
                    b.Stop();
            }
            _busy.RemoveWhere(f => f == null || !f);
        }

        public bool IsInFight(Battler f) => f != null && _busy.Contains(f);
        public void TrackSquad(Squad squad) { }

        /// <summary>
        /// Drop a unit from fight tracking when it is recycled to the pool. Pooled units are
        /// deactivated (not destroyed), so the Update null-sweep would never evict them.
        /// </summary>
        public void Forget(Battler f)
        {
            if (f != null) _busy.Remove(f);
        }

        /// <summary>Stops every brawl and clears busy tracking — used when Stress F resets the wave.</summary>
        public void ResetFights()
        {
            for (var i = 0; i < _brawls.Count; i++)
            {
                var b = _brawls[i];
                if (b != null && b.Running) b.Stop();
            }
            _brawls.Clear();
            _busy.Clear();
        }

        public bool TryEngage(StreetUnit a, StreetUnit b)
        {
            if (a?.Battler == null || b?.Battler == null) return false;
            var existing = FindBrawl(a.Battler) ?? FindBrawl(b.Battler) ?? Nearby(a, b);
            return existing != null ? Merge(existing, a, b) : Open(a, b);
        }

        private bool Open(StreetUnit a, StreetUnit b)
        {
            var brawl = new Brawl();
            var sideA = SideOf(a);
            var sideB = SideOf(b);
            brawl.AddSide(sideA);
            brawl.AddSide(sideB);
            AimAt(sideA, sideB);
            AimAt(sideB, sideA);
            SignUp(brawl, sideA, sideB);
            SignUp(brawl, sideB, sideA);
            // Spots were placeholders while the other side was empty — recompute facing both squads.
            brawl.ShiftSlots();
            brawl.Finished += () => Release(brawl);
            brawl.Go();
            _brawls.Add(brawl);
            return true;
        }

        private bool Merge(Brawl brawl, StreetUnit a, StreetUnit b)
        {
            var mine = brawl.Sides.FirstOrDefault(s => s.Squad == a.Squad) ?? SideOf(a);
            var foe = brawl.Sides.FirstOrDefault(s => s.Tag == b.Tag)
                      ?? brawl.Sides.FirstOrDefault(s => s.Tag != a.Tag);
            if (foe == null) return false;

            if (!brawl.Sides.Contains(mine)) brawl.AddSide(mine);
            AimAt(mine, foe);
            var fighters = a.Squad.Fighters;
            var addCount = 0;
            for (var i = 0; i < fighters.Count; i++)
            {
                var f = fighters[i];
                if (f != null && !_busy.Contains(f)) addCount++;
            }
            var living = Mathf.Max(1, mine.CountAlive() + addCount);
            var layout = Formation.Build(mine, foe, living);
            var index = mine.CountAlive();
            for (var i = 0; i < fighters.Count; i++)
            {
                var f = fighters[i];
                if (f == null || _busy.Contains(f)) continue;
                Enlist(brawl, mine, foe, f, layout, index++);
            }
            brawl.ShiftSlots();
            return true;
        }

        private void SignUp(Brawl brawl, FightSide ours, FightSide theirs)
        {
            if (ours.Squad == null) return;
            var fighters = ours.Squad.Fighters;
            var living = 0;
            for (var i = 0; i < fighters.Count; i++)
            {
                var f = fighters[i];
                if (f != null && f.Alive) living++;
            }
            living = Mathf.Max(1, living);
            var layout = Formation.Build(ours, theirs, living);
            var index = 0;
            for (var i = 0; i < fighters.Count; i++)
            {
                var f = fighters[i];
                if (f == null || !f.Alive) continue;
                Enlist(brawl, ours, theirs, f, layout, index++);
            }
        }

        private void Enlist(Brawl brawl, FightSide ours, FightSide theirs, Battler f, int index = 0)
        {
            var living = Mathf.Max(1, ours.CountAlive() + (ours.Members.Contains(f) ? 0 : 1));
            Enlist(brawl, ours, theirs, f, Formation.Build(ours, theirs, living), index);
        }

        private void Enlist(Brawl brawl, FightSide ours, FightSide theirs, Battler f,
            Formation.Layout layout, int index)
        {
            if (_busy.Contains(f)) return;
            ours.Members.Add(f);
            var spot = layout.Spot(index);
            var slot = new FightSlot(brawl, ours, theirs, spot);
            brawl.Map(f, slot);
            _busy.Add(f);
            f.Enter(slot);
            f.Down += brawl.FighterDown;
        }

        private static void AimAt(FightSide ours, FightSide theirs)
        {
            if (ours.Squad == null || theirs.Squad == null) return;
            ours.Squad.Aim.Focus(theirs.Squad);
            ours.Squad.Aim.LockTargets(ours.Squad, theirs.Squad);
        }

        private FightSide SideOf(StreetUnit unit)
        {
            var squad = unit.Squad ?? new Squad(unit.Tag);
            if (unit.Battler != null && !squad.Fighters.Contains(unit.Battler))
                squad.Fighters.Add(unit.Battler);
            return new FightSide(unit.Tag, squad);
        }

        private Brawl FindBrawl(Battler f)
        {
            foreach (var b in _brawls)
            {
                if (!b.Running) continue;
                if (b.Sides.Any(s => s.Members.Contains(f))) return b;
            }
            return null;
        }

        private Brawl Nearby(StreetUnit a, StreetUnit b)
        {
            var anchor = Vector3.Lerp(a.transform.position, b.transform.position, 0.5f);
            Brawl best = null;
            var bestDist = float.MaxValue;
            foreach (var brawl in _brawls)
            {
                if (!brawl.Running) continue;
                var mid = MidOfBrawl(brawl);
                if (mid == Vector3.zero) continue;
                var dist = Vector3.Distance(mid, anchor);
                if (dist <= _cfg.MergeRadius && dist < bestDist)
                {
                    bestDist = dist;
                    best = brawl;
                }
            }
            return best;
        }

        private static Vector3 MidOfBrawl(Brawl brawl)
        {
            var sum = Vector3.zero;
            var n = 0;
            for (var s = 0; s < brawl.Sides.Count; s++)
            {
                var members = brawl.Sides[s].Members;
                for (var i = 0; i < members.Count; i++)
                {
                    var f = members[i];
                    if (f == null || !f.Alive) continue;
                    sum += f.transform.position;
                    n++;
                }
            }
            return n == 0 ? Vector3.zero : sum / n;
        }

        private void Release(Brawl brawl)
        {
            foreach (var side in brawl.Sides)
                foreach (var f in side.Members)
                {
                    if (f == null) continue;
                    _busy.Remove(f);
                    f.Down -= brawl.FighterDown;
                    f.Leave();
                }
        }

        private static Vector3 Mid(IEnumerable<Battler> group)
        {
            var sum = Vector3.zero;
            var n = 0;
            foreach (var g in group)
            {
                if (g == null) continue;
                sum += g.transform.position;
                n++;
            }
            return n == 0 ? Vector3.zero : sum / n;
        }
    }

    /// <summary>
    /// Compact facing formation so Stress 256 does not line units up for hundreds of meters on +X.
    /// </summary>
    public static class Formation
    {
        private const int Cols = 16;
        private const float ColSpacing = 1.25f;
        private const float RowSpacing = 1.25f;
        private const float EngageDistance = 3.2f;

        public readonly struct Layout
        {
            public readonly Vector3 Front;
            public readonly Vector3 Right;
            public readonly Vector3 BackDir;
            public readonly int ColCount;

            public Layout(Vector3 front, Vector3 right, Vector3 backDir, int colCount)
            {
                Front = front;
                Right = right;
                BackDir = backDir;
                ColCount = colCount;
            }

            public Vector3 Spot(int index)
            {
                var col = index % ColCount;
                var row = index / ColCount;
                var x = (col - (ColCount - 1) * 0.5f) * ColSpacing;
                var back = -row * RowSpacing;
                return Front + Right * x + BackDir * back;
            }
        }

        /// <summary>
        /// Build formation axes once per side. Callers must NOT call <see cref="StandSpot"/> in a loop —
        /// that recomputed midpoints per unit (O(N²) on every death).
        /// </summary>
        public static Layout Build(FightSide ours, FightSide theirs, int livingCount)
        {
            var ourMid = MidOfSide(ours);
            var theirMid = MidOfSide(theirs);

            if (ourMid == Vector3.zero && theirMid == Vector3.zero)
            {
                // Placeholder axis until both sides have positions.
                return new Layout(Vector3.zero, Vector3.right, Vector3.forward, Mathf.Min(Cols, Mathf.Max(1, livingCount)));
            }

            if (theirMid == Vector3.zero) theirMid = ourMid + Vector3.right * 8f;
            if (ourMid == Vector3.zero) ourMid = theirMid + Vector3.left * 8f;

            var toEnemy = theirMid - ourMid;
            toEnemy.y = 0f;
            if (toEnemy.sqrMagnitude < 0.01f) toEnemy = Vector3.forward;
            toEnemy.Normalize();

            var right = Vector3.Cross(Vector3.up, toEnemy).normalized;
            var front = theirMid - toEnemy * EngageDistance;
            var cols = Mathf.Min(Cols, Mathf.Max(1, livingCount));
            return new Layout(front, right, toEnemy, cols);
        }

        public static Vector3 StandSpot(FightSide ours, FightSide theirs, int index, int count)
            => Build(ours, theirs, count).Spot(index);

        public static Vector3 MidOfSide(FightSide side)
        {
            if (side == null) return Vector3.zero;

            var sum = Vector3.zero;
            var n = 0;

            var members = side.Members;
            for (var i = 0; i < members.Count; i++)
            {
                var m = members[i];
                if (m == null || !m.Alive) continue;
                sum += m.transform.position;
                n++;
            }

            if (n > 0) return sum / n;

            // During first SignUp the foe Members list may still be empty — use squad roster.
            var squad = side.Squad;
            if (squad == null) return Vector3.zero;
            var fighters = squad.Fighters;
            for (var i = 0; i < fighters.Count; i++)
            {
                var f = fighters[i];
                if (f == null || !f.Alive) continue;
                sum += f.transform.position;
                n++;
            }
            return n == 0 ? Vector3.zero : sum / n;
        }
    }
}
