using UnityEngine;

namespace DistrictControl.Presentation
{
    [CreateAssetMenu(fileName = "ShotFxBudget", menuName = "District Control/Shot FX Budget")]
    public sealed class ShotFxBudget : ScriptableObject
    {
        [SerializeField] private int particlePoolSize = 16;
        [SerializeField] private int maxActiveLights = 4;
        [SerializeField] private int maxTracers = 64;
        [SerializeField] private int maxHeavyFxPerFrame = 24;
        [SerializeField] private float muzzleLife = 0.2f;
        [SerializeField] private float impactLife = 0.25f;
        [SerializeField] private float tracerLife = 0.06f;
        [SerializeField] private float lightLife = 0.05f;
        [SerializeField] private float lightIntensity = 1.8f;
        [SerializeField] private float lightRange = 4f;
        [SerializeField] private int muzzleBurst = 4;
        [SerializeField] private int impactBurst = 5;

        public int ParticlePoolSize => particlePoolSize;
        public int MaxActiveLights => maxActiveLights;
        public int MaxTracers => maxTracers;
        /// <summary>Max muzzle+impact+light presents per frame; tracers are always drawn (instanced).</summary>
        public int MaxHeavyFxPerFrame => maxHeavyFxPerFrame;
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
