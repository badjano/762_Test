using System;
using System.Collections.Generic;
using System.Linq;
using DistrictControl.Fight;
using UnityEngine;

namespace DistrictControl.Units
{
    public sealed class SpawnDesk
    {
        private readonly GameObject _template;
        private readonly Transform _parent;
        private readonly Dictionary<Squad, List<Battler>> _roster = new();

        public SpawnDesk(GameObject template, Transform parent)
        {
            _template = template;
            _parent = parent;
        }

        public StreetUnit DropUnit(Squad squad, Vector3 spot) => Spawn(squad, spot, true);

        public StreetUnit DropLate(Squad squad, Vector3 spot)
        {
            return Spawn(squad, spot, true);
        }

        public void RememberSquad(Squad squad)
        {
            if (!_roster.ContainsKey(squad))
                _roster[squad] = new List<Battler>();
        }

        private StreetUnit Spawn(Squad squad, Vector3 spot, bool wirePool)
        {
            var go = UnityEngine.Object.Instantiate(_template, spot, Quaternion.identity, _parent);
            go.name = squad.Tag + (wirePool ? "_guy" : "_backup");

            var unit = go.GetComponent<StreetUnit>() ?? go.AddComponent<StreetUnit>();
            var battler = go.GetComponent<Battler>() ?? go.AddComponent<Battler>();

            unit.SetTag(squad.Tag);
            unit.JoinSquad(squad);
            unit.Wire(battler);

            if (wirePool)
            {
                Track(squad, battler);
                battler.SetEnemyPool(enemy =>
                {
                    if (enemy != null && _roster.TryGetValue(enemy, out var list))
                        return list.Where(b => b != null && b.Alive);
                    return Enumerable.Empty<Battler>();
                });
            }

            squad.Fighters.Add(battler);
            return unit;
        }

        private void Track(Squad squad, Battler battler)
        {
            if (!_roster.TryGetValue(squad, out var list))
            {
                list = new List<Battler>();
                _roster[squad] = list;
            }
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
            var rule = new Func<StreetUnit, bool>(u => u != null && u.Tag == _only);
            foreach (var f in _squad.Fighters)
            {
                if (f?.Unit == null) continue;
                f.Unit.EngagementFilter = rule;
                _touched.Add(f.Unit);
            }
        }

        public void Reset()
        {
            foreach (var u in _touched)
                if (u != null) u.EngagementFilter = null;
            _touched.Clear();
        }
    }
}
