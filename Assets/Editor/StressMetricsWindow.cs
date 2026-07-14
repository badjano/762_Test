#if UNITY_EDITOR
using DistrictControl.Arena;
using DistrictControl.Presentation;
using UnityEditor;
using UnityEngine;

namespace DistrictControl.EditorTools
{
    public sealed class StressMetricsWindow : EditorWindow
    {
        private Vector2 _scroll;
        private string _lastSummary = "Press Start Capture in Play Mode (or use menu while not playing).";

        [MenuItem("District Control/Stress Metrics Window")]
        public static void Open()
        {
            GetWindow<StressMetricsWindow>("Stress Metrics");
        }

        private void OnEnable()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayMode;
        }

        private void OnPlayMode(PlayModeStateChange state)
        {
            Repaint();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("District Control — Stress Metrics", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Live counters match PerfOverlay. Use Start Capture for a 40s Stress 256 automated run that logs a SUMMARY to the Console.",
                MessageType.Info);

            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
            {
                if (GUILayout.Button("Spawn Stress 256 now"))
                {
                    var keys = Object.FindFirstObjectByType<PlaytestKeys>();
                    if (keys != null) keys.SpawnStressWave();
                    else Debug.LogWarning("[StressMetrics] PlaytestKeys missing.");
                }
            }

            if (GUILayout.Button("Start Capture (menu / executeMethod)"))
                MetricsCapture.StartCapture();

            EditorGUILayout.Space();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            if (EditorApplication.isPlaying)
            {
                EditorGUILayout.LabelField("Living units", UnitDrawProbe.CountLivingUnits().ToString());
                EditorGUILayout.LabelField("Unique unit materials", UnitDrawProbe.CountUniqueUnitMaterials().ToString());
                EditorGUILayout.LabelField("FX pool children", ShotFx.PoolChildCount.ToString());
                EditorGUILayout.LabelField("FX particles in use", ShotFx.ParticleInUse.ToString());
                EditorGUILayout.LabelField("Live muzzle lights", ShotFx.LiveLightCount.ToString());
                EditorGUILayout.LabelField("Batches (UnityStats)", UnityStats.batches.ToString());
                EditorGUILayout.LabelField("SetPass (UnityStats)", UnityStats.setPassCalls.ToString());
            }
            else
            {
                EditorGUILayout.LabelField("Enter Play Mode to sample live values.");
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Notes", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(_lastSummary, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();

            if (GUILayout.Button("Open Game Stats tip"))
            {
                EditorUtility.DisplayDialog(
                    "Measuring batches",
                    "Focus the Game view, press F for Stress 256, open Stats overlay. Compare Batches / SetPass before vs after Stage 1.",
                    "OK");
            }

            Repaint();
        }
    }
}
#endif
