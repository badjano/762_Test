using System;
using System.Collections.Generic;
using DistrictControl.Fight;
using UnityEngine;

namespace DistrictControl.Units
{
    /// <summary>
    /// Spawns and recycles units from a prewarmed inactive pool so Stress 256 never
    /// Instantiates on the fight frame (only SetActive + reposition).
    /// </summary>
    public sealed class SpawnDesk
    {
        public const int StressCapacity = 256;
        /// <summary>Prewarm enough for several stacked Stress F presses without Instantiate hitch.</summary>
        public const int PrewarmCapacity = 1024;

        private readonly GameObject _template;
        private readonly Transform _parent;
        private readonly Dictionary<Squad, List<Battler>> _roster = new();
        private readonly Stack<GameObject> _pool = new();
        private readonly Func<Squad, List<Battler>> _enemyPool;
        private int _created;

        public int PoolFree => _pool.Count;
        public int Created => _created;
        public int ActiveCount => _created - _pool.Count;

        public SpawnDesk(GameObject template, Transform parent)
        {
            _template = template;
            _parent = parent;
            _enemyPool = GetEnemies;
            Battler.Recycle = ReturnBattler;
        }

        /// <summary>
        /// Returns every living/active unit to the pool. Used by Stress F so a second press
        /// resets to 256 instead of stacking another wave (512+ units = FPS collapse on fire).
        /// </summary>
        public void ReclaimAll()
        {
            var toReturn = new List<Battler>(ActiveCount);
            foreach (var kv in _roster)
            {
                var list = kv.Value;
                for (var i = 0; i < list.Count; i++)
                {
                    var b = list[i];
                    if (b != null) toReturn.Add(b);
                }
            }

            for (var i = 0; i < toReturn.Count; i++)
                ReturnBattler(toReturn[i]);
        }

        /// <summary>
        /// Instantiates inactive units into the pool up front. Call at bootstrap (optionally
        /// spread across frames) so Stress F only rents from the pool.
        /// </summary>
        public void Prewarm(int count)
        {
            count = Mathf.Max(0, count);
            var wasActive = _template != null && _template.activeSelf;
            if (_template != null && wasActive)
                _template.SetActive(false);

            while (_created < count)
            {
                var go = UnityEngine.Object.Instantiate(_template, _parent);
                go.name = "PooledUnit";
                go.SetActive(false);
                _pool.Push(go);
                _created++;
            }

            if (_template != null && wasActive)
                _template.SetActive(true);
        }

        /// <summary>Creates up to <paramref name="budget"/> new pooled instances this call.</summary>
        public int PrewarmStep(int targetTotal, int budget)
        {
            if (_created >= targetTotal || budget <= 0) return 0;
            var wasActive = _template != null && _template.activeSelf;
            if (_template != null && wasActive)
                _template.SetActive(false);

            var made = 0;
            while (_created < targetTotal && made < budget)
            {
                var go = UnityEngine.Object.Instantiate(_template, _parent);
                go.name = "PooledUnit";
                go.SetActive(false);
                _pool.Push(go);
                _created++;
                made++;
            }

            if (_template != null && wasActive)
                _template.SetActive(true);
            return made;
        }

        public StreetUnit DropUnit(Squad squad, Vector3 spot) => Spawn(squad, spot);

        public StreetUnit DropLate(Squad squad, Vector3 spot) => Spawn(squad, spot);

        public void RememberSquad(Squad squad)
        {
            if (!_roster.ContainsKey(squad))
                _roster[squad] = new List<Battler>();
        }

        private List<Battler> GetEnemies(Squad enemy)
            => enemy != null && _roster.TryGetValue(enemy, out var list) ? list : null;

        private StreetUnit Spawn(Squad squad, Vector3 spot)
        {
            GameObject go;
            if (_pool.Count > 0)
            {
                go = _pool.Pop();
                go.transform.SetParent(_parent, false);
                go.transform.SetPositionAndRotation(spot, Quaternion.identity);
                go.SetActive(true);
            }
            else
            {
                // Fallback only if stress exceeds prewarm; still Instantiates but should be rare.
                var wasActive = _template.activeSelf;
                if (wasActive) _template.SetActive(false);
                go = UnityEngine.Object.Instantiate(_template, spot, Quaternion.identity, _parent);
                if (wasActive) _template.SetActive(true);
                go.SetActive(true);
                _created++;
            }

            go.name = squad.Tag + "_guy";

            var unit = go.GetComponent<StreetUnit>() ?? go.AddComponent<StreetUnit>();
            var battler = go.GetComponent<Battler>() ?? go.AddComponent<Battler>();

            battler.ResetForPool();
            unit.OnlyEngage = Faction.None;
            unit.SetTag(squad.Tag);
            unit.JoinSquad(squad);
            unit.Wire(battler);

            Track(squad, battler);
            battler.SetEnemyPool(_enemyPool);
            squad.Fighters.Add(battler);
            return unit;
        }

        private void ReturnBattler(Battler battler)
        {
            if (battler == null) return;

            var go = battler.gameObject;
            // Already inactive = already reclaimed / still in pool.
            if (!go.activeSelf) return;

            var squad = battler.Unit != null ? battler.Unit.Squad : null;
            squad?.Fighters.Remove(battler);
            foreach (var kv in _roster)
                kv.Value.Remove(battler);

            FightHub.Instance?.Forget(battler);

            battler.Leave();
            battler.ResetForPool();

            go.SetActive(false);
            _pool.Push(go);
        }

        private void Track(Squad squad, Battler battler)
        {
            if (!_roster.TryGetValue(squad, out var list))
            {
                list = new List<Battler>();
                _roster[squad] = list;
            }
            if (!list.Contains(battler))
                list.Add(battler);
        }
    }

    public sealed class FocusOrder
    {
        private readonly Squad _squad;
        private readonly Faction _only;
        private readonly List<StreetUnit> _touched = new();

        public FocusOrder(Squad squad, Faction only)
        {
            _squad = squad;
            _only = only;
        }

        public void Apply()
        {
            for (var i = 0; i < _squad.Fighters.Count; i++)
            {
                var f = _squad.Fighters[i];
                if (f?.Unit == null) continue;
                f.Unit.OnlyEngage = _only;
                _touched.Add(f.Unit);
            }
        }

        public void Reset()
        {
            for (var i = 0; i < _touched.Count; i++)
            {
                var u = _touched[i];
                if (u != null) u.OnlyEngage = Faction.None;
            }
            _touched.Clear();
        }
    }
}
