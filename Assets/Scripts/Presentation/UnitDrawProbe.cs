using System.Collections.Generic;
using DistrictControl.Units;
using UnityEngine;

namespace DistrictControl.Presentation
{
    public static class UnitDrawProbe
    {
        private static readonly HashSet<Material> Materials = new();

        public static int CountUniqueUnitMaterials()
        {
            Materials.Clear();
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (var i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || r.sharedMaterial == null) continue;
                if (r.GetComponentInParent<StreetUnit>() == null) continue;
                Materials.Add(r.sharedMaterial);
            }

            return Materials.Count;
        }

        public static int CountLivingUnits()
        {
            var n = 0;
            var units = Object.FindObjectsByType<StreetUnit>(FindObjectsSortMode.None);
            for (var i = 0; i < units.Length; i++)
            {
                var u = units[i];
                if (u != null && u.Battler != null && u.Battler.Alive) n++;
            }

            return n;
        }
    }
}
