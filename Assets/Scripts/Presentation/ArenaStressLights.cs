using UnityEngine;

namespace DistrictControl.Presentation
{
    public sealed class ArenaStressLights : MonoBehaviour
    {
        [SerializeField] private int lightCount = 4;
        [SerializeField] private float radius = 14f;
        [SerializeField] private float height = 3.5f;
        [SerializeField] private float intensity = 1.4f;
        [SerializeField] private float range = 10f;
        [SerializeField] private bool castShadows;

        private void Awake()
        {
            for (var i = 0; i < lightCount; i++)
            {
                var angle = (Mathf.PI * 2f * i) / Mathf.Max(1, lightCount);
                var pos = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
                var go = new GameObject($"StressLight_{i}");
                go.transform.SetParent(transform, false);
                go.transform.position = pos;

                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = Color.HSVToRGB(i / (float)Mathf.Max(1, lightCount), 0.35f, 1f);
                light.intensity = intensity;
                light.range = range;
                light.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
            }
        }
    }
}
