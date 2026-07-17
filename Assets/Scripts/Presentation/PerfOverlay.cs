using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DistrictControl.Presentation
{
    [DefaultExecutionOrder(100)]
    public sealed class PerfOverlay : MonoBehaviour
    {
        [SerializeField] private bool visible = true;
        [SerializeField] private float sampleInterval = 0.5f;

        private float _nextSample;
        private int _uniqueMats;
        private int _livingUnits;
        private int _liveLights;
        private int _poolChildren;
        private int _particleInUse;
        private int _batches;
        private int _setPass;
        private float _fps;
        private GUIStyle _boxStyle;
        private GUIStyle _labelStyle;

        private void Update()
        {
            if (!visible) return;
            if (Time.unscaledTime < _nextSample) return;
            _nextSample = Time.unscaledTime + sampleInterval;

            _uniqueMats = UnitDrawProbe.CountUniqueUnitMaterials();
            _livingUnits = UnitDrawProbe.CountLivingUnits();
            _liveLights = ShotFx.LiveLightCount;
            _poolChildren = ShotFx.PoolChildCount;
            _particleInUse = ShotFx.ParticleInUse;
            _fps = 1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f);

#if UNITY_EDITOR
            _batches = UnityStats.batches;
            _setPass = UnityStats.setPassCalls;
#endif
        }

        private void OnGUI()
        {
            if (!visible) return;
            EnsureStyles();

            const float w = 280f;
            const float h = 186f;
            var x = Screen.width - w - 12f;
            var y = 12f;

            GUI.Box(new Rect(x, y, w, h), GUIContent.none, _boxStyle);
            var line = y + 8f;
            GUI.Label(new Rect(x + 10f, line, w - 20f, 20f), "Perf Overlay (Stress harness)", _labelStyle);
            line += 22f;
            GUI.Label(new Rect(x + 10f, line, w - 20f, 18f), $"FPS ~ {_fps:0}");
            line += 18f;
#if UNITY_EDITOR
            GUI.Label(new Rect(x + 10f, line, w - 20f, 18f), $"Batches {_batches}   SetPass {_setPass}");
            line += 18f;
#endif
            GUI.Label(new Rect(x + 10f, line, w - 20f, 18f), $"Living units {_livingUnits}");
            line += 18f;
            GUI.Label(new Rect(x + 10f, line, w - 20f, 18f), $"Unique unit materials {_uniqueMats}");
            line += 18f;
            GUI.Label(new Rect(x + 10f, line, w - 20f, 18f), $"FX pool children {_poolChildren}   in-use {_particleInUse}");
            line += 18f;
            GUI.Label(new Rect(x + 10f, line, w - 20f, 18f), $"Live tracers {ShotFx.LiveTracerCount}   lights {_liveLights}");
        }

        private void EnsureStyles()
        {
            if (_boxStyle != null) return;
            _boxStyle = new GUIStyle(GUI.skin.box);
            _labelStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        }
    }
}
