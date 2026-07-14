using UnityEngine;

namespace DistrictControl.Presentation
{
    public sealed class PresentStats : MonoBehaviour
    {
        private float _nextLog;
        private int _peakLights;
        private int _peakChildren;

        private void Update()
        {
            if (Time.unscaledTime < _nextLog) return;
            _nextLog = Time.unscaledTime + 2f;

            var lights = ShotFx.LiveLightCount;
            if (lights > _peakLights) _peakLights = lights;

            var pool = GameObject.Find("ShotFx_Pool");
            var kids = pool != null ? pool.transform.childCount : 0;
            if (kids > _peakChildren) _peakChildren = kids;

            Debug.Log(
                $"[PresentStats] liveMuzzleLights={lights} peakLights={_peakLights} " +
                $"poolChildren={kids} peakPoolChildren={_peakChildren}");
        }
    }
}
