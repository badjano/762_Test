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
            foreach (var f in a.Squad.Fighters.Where(x => x != null && !_busy.Contains(x)))
                Enlist(brawl, mine, foe, f);
            brawl.ShiftSlots();
            return true;
        }

        private void SignUp(Brawl brawl, FightSide ours, FightSide theirs)
        {
            if (ours.Squad == null) return;
            var i = 0;
            foreach (var f in ours.Squad.Fighters.Where(x => x != null && x.Alive))
                Enlist(brawl, ours, theirs, f, i++);
        }

        private void Enlist(Brawl brawl, FightSide ours, FightSide theirs, Battler f, int index = 0)
        {
            if (_busy.Contains(f)) return;
            ours.Members.Add(f);
            var count = Mathf.Max(1, ours.Squad.Fighters.Count(x => x != null && x.Alive));
            var spot = Formation.StandSpot(ours, theirs, index, count);
            var slot = new FightSlot(brawl, ours, theirs, spot);
            brawl.Map(f, slot);
            _busy.Add(f);
            f.Enter(slot);
            f.Down += () => brawl.FighterDown();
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
                var all = brawl.Sides.SelectMany(s => s.Up()).ToList();
                if (all.Count == 0) continue;
                var dist = Vector3.Distance(Mid(all), anchor);
                if (dist <= _cfg.MergeRadius && dist < bestDist)
                {
                    bestDist = dist;
                    best = brawl;
                }
            }
            return best;
        }

        private void Release(Brawl brawl)
        {
            foreach (var side in brawl.Sides)
                foreach (var f in side.Members)
                {
                    if (f == null) continue;
                    _busy.Remove(f);
                    f.Leave();
                }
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

    /// <summary>
    /// Compact facing formation so Stress 256 does not line units up for hundreds of meters on +X.
    /// </summary>
    public static class Formation
    {
        private const int Cols = 16;
        private const float ColSpacing = 1.25f;
        private const float RowSpacing = 1.25f;
        private const float EngageDistance = 3.2f;

        public static Vector3 StandSpot(FightSide ours, FightSide theirs, int index, int count)
        {
            var ourMid = Mid(Positions(ours));
            var theirMid = Mid(Positions(theirs));

            if (ourMid == Vector3.zero && theirMid == Vector3.zero)
                return new Vector3((index % Cols) * ColSpacing, 0f, 0f);

            if (theirMid == Vector3.zero) theirMid = ourMid + Vector3.right * 8f;
            if (ourMid == Vector3.zero) ourMid = theirMid + Vector3.left * 8f;

            var toEnemy = theirMid - ourMid;
            toEnemy.y = 0f;
            if (toEnemy.sqrMagnitude < 0.01f) toEnemy = Vector3.forward;
            toEnemy.Normalize();

            var right = Vector3.Cross(Vector3.up, toEnemy).normalized;
            var front = theirMid - toEnemy * EngageDistance;

            var cols = Mathf.Min(Cols, Mathf.Max(1, count));
            var col = index % cols;
            var row = index / cols;
            var x = (col - (cols - 1) * 0.5f) * ColSpacing;
            var back = -row * RowSpacing;

            return front + right * x + toEnemy * back;
        }

        public static IEnumerable<Battler> Positions(FightSide side)
        {
            if (side == null) yield break;

            var anyMember = false;
            foreach (var m in side.Up())
            {
                anyMember = true;
                yield return m;
            }

            if (anyMember || side.Squad == null) yield break;

            // During first SignUp the foe Members list is still empty — use squad roster.
            foreach (var f in side.Squad.Fighters)
            {
                if (f != null && f.Alive) yield return f;
            }
        }

        public static Vector3 Mid(IEnumerable<Battler> group)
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
}
