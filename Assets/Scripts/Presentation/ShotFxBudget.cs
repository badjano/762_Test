using UnityEngine;

namespace DistrictControl.Presentation
{
    [CreateAssetMenu(fileName = "ShotFxBudget", menuName = "District Control/Shot FX Budget")]
    public sealed class ShotFxBudget : ScriptableObject
    {
        [SerializeField] private int particlePoolSize = 48;
        [SerializeField] private int maxActiveLights = 8;
        [SerializeField] private float muzzleLife = 0.35f;
        [SerializeField] private float impactLife = 0.4f;
        [SerializeField] private float tracerLife = 0.1f;
        [SerializeField] private float lightLife = 0.08f;
        [SerializeField] private float lightIntensity = 2.5f;
        [SerializeField] private float lightRange = 5f;
        [SerializeField] private int muzzleBurst = 8;
        [SerializeField] private int impactBurst = 10;

        public int ParticlePoolSize => particlePoolSize;
        public int MaxActiveLights => maxActiveLights;
        public float MuzzleLife => muzzleLife;
        public float ImpactLife => impactLife;
        public float TracerLife => tracerLife;
        public float LightLife => lightLife;
        public float LightIntensity => lightIntensity;
        public float LightRange => lightRange;
        public int MuzzleBurst => muzzleBurst;
        public int ImpactBurst => impactBurst;

        public static ShotFxBudget LoadOrDefault()
        {
            var fromResources = Resources.Load<ShotFxBudget>("ShotFxBudget");
            if (fromResources != null) return fromResources;

            var runtime = CreateInstance<ShotFxBudget>();
            runtime.name = "ShotFxBudget_RuntimeDefault";
            return runtime;
        }
    }
}
