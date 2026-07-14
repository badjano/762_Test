using UnityEngine;

namespace DistrictControl.Fight
{
    [CreateAssetMenu(fileName = "FightConfig", menuName = "District Control/Fight Config")]
    public sealed class FightConfig : ScriptableObject
    {
        [SerializeField] private float mergeRadius = 40f;
        [SerializeField] private float maxFightSeconds = 120f;

        // Target frame budget hint for the TA slice (mid-range PC reference on the PDF).
        // If you miss 60 FPS, prefer cutting ArenaStressLights / ShotFx first —
        // FightConfig is the wrong place to tune art cost.
        [SerializeField] private int targetFpsHint = 60;

        public float MergeRadius => mergeRadius;
        public float MaxFightSeconds => maxFightSeconds;
        public int TargetFpsHint => targetFpsHint;
    }
}
