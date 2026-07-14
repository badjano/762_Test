using DistrictControl.Units;

namespace DistrictControl.Fight
{
    public static class JoinRules
    {
        public static bool ShouldJoin(StreetUnit observer, StreetUnit target, FightHub hub)
        {
            if (observer?.Battler == null || target?.Battler == null)
                return false;
            if (!observer.Battler.Alive || !target.Battler.Alive)
                return false;
            if (observer.Tag == Faction.None || target.Tag == Faction.None)
                return false;

            var oIn = hub.IsInFight(observer.Battler);
            var tIn = hub.IsInFight(target.Battler);

            if (observer.Tag == target.Tag)
            {
                if (oIn && tIn) return false;
                return tIn;
            }

            if (oIn && tIn) return false;

            return true;
        }
    }
}
