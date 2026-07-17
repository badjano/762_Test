using System.Collections.Generic;
using DistrictControl.Fight;
using UnityEngine;
using UnityEngine.Rendering;

namespace DistrictControl.Units
{
    public enum Faction { None = 0, Red = 1, Blue = 2, Green = 3 }

    public sealed class Squad
    {
        public Faction Tag { get; }
        public SquadAim Aim { get; } = new();
        public List<Battler> Fighters { get; } = new();

        public Squad(Faction tag) => Tag = tag;

        // Index loop instead of LINQ Any() — the boxed enumerator alloc showed up under Battler.Update.
        public bool AnyoneAlive()
        {
            for (var i = 0; i < Fighters.Count; i++)
            {
                var f = Fighters[i];
                if (f != null && f.Alive) return true;
            }
            return false;
        }
    }

    public sealed class SquadAim
    {
        private Squad _focus;
        private readonly List<Squad> _rivals = new();

        public void Focus(Squad squad) => _focus = squad;

        public Squad GetFocus()
        {
            if (_focus != null && !_focus.AnyoneAlive())
                _focus = null;
            return _focus;
        }

        // Reuse the backing list instead of allocating a new one each RefreshTargets.
        public void SetRivals(IEnumerable<Squad> rivals)
        {
            _rivals.Clear();
            if (rivals == null) return;
            foreach (var r in rivals) _rivals.Add(r);
        }

        public void PickNextIfNeeded()
        {
            if (_focus != null && _focus.AnyoneAlive()) return;
            _focus = null;
            for (var i = 0; i < _rivals.Count; i++)
            {
                var r = _rivals[i];
                if (r != null && r.AnyoneAlive())
                {
                    _focus = r;
                    return;
                }
            }
        }

        public void LockTargets(Squad ours, Squad theirs)
        {
            if (ours == null || theirs == null) return;

            var mark = FirstAlive(theirs.Fighters);
            if (mark == null) return;

            for (var i = 0; i < ours.Fighters.Count; i++)
            {
                var f = ours.Fighters[i];
                if (f == null || !f.Alive) continue;
                f.Aim.Pin(mark);
            }
        }

        private static Battler FirstAlive(List<Battler> list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (b != null && b.Alive) return b;
            }
            return null;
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

        public Faction Tag => tag;
        public Squad Squad => _squad;
        public Battler Battler => _battler;
        public float ScanRadius => scanRadius;

        /// <summary>
        /// Optional engagement focus. <see cref="Faction.None"/> means "any enemy"; otherwise only
        /// that faction is a valid target. Replaces the old delegate filter so the proximity scan
        /// can honor it inside Burst without a managed callback.
        /// </summary>
        public Faction OnlyEngage { get; set; } = Faction.None;

        private void Awake()
        {
            _skin = GetComponentInChildren<Renderer>();

            // 256 real-time shadow casters flood the directional light's shadow pass.
            // Crowd units don't need to cast; this is a targeted TA call, not a global quality drop.
            if (_skin != null)
                _skin.shadowCastingMode = ShadowCastingMode.Off;

            // The Burst proximity scan runs on transforms, so unit colliders are unused. A collider
            // with no Rigidbody that moves every frame forces PhysX to rebuild its static broadphase —
            // the dominant remaining CPU cost at Stress 256. Strip it.
            if (TryGetComponent<Collider>(out var body))
                Destroy(body);

            Paint();
        }

        // Proximity scanning and engagement now happen in CombatSimSystem's Burst job,
        // replacing the per-unit Physics.OverlapSphere that dominated Stress 256.
        private void OnEnable() => CombatSimSystem.Ensure().Register(this);

        private void OnDisable() => CombatSimSystem.Instance?.Unregister(this);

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
