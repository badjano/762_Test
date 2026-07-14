using UnityEngine;

namespace DistrictControl.Fight
{
    public readonly struct ShotEvent
    {
        public readonly Battler Shooter;
        public readonly Battler Victim;
        public readonly Vector3 Muzzle;
        public readonly Vector3 Impact;

        public ShotEvent(Battler shooter, Battler victim, Vector3 muzzle, Vector3 impact)
        {
            Shooter = shooter;
            Victim = victim;
            Muzzle = muzzle;
            Impact = impact;
        }

        public static ShotEvent From(Battler shooter, Battler victim)
        {
            var muzzle = shooter.transform.position + Vector3.up * 1.2f;
            var impact = victim != null
                ? victim.transform.position + Vector3.up * 1.0f
                : muzzle + shooter.transform.forward * 2f;
            return new ShotEvent(shooter, victim, muzzle, impact);
        }
    }
}
