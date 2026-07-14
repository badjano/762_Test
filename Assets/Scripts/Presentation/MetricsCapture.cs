#if UNITY_EDITOR
using System.Collections.Generic;
using DistrictControl.Arena;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DistrictControl.Presentation
{
    public static class MetricsCapture
    {
        private const string ActiveKey = "DC.MetricsCapture.Active";
        private const string TagKey = "DC.MetricsCapture.Tag";

        private static float _nextLog;
        private static float _endAt;
        private static bool _spawned;
        private static bool _running;
        private static int _samples;
        private static int _sumBatches;
        private static int _sumSetPass;
        private static int _maxLights;
        private static int _maxPoolKids;

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        public static void BatchCaptureAfter()
        {
            SessionState.SetString(TagKey, "AFTER");
            SessionState.SetBool(ActiveKey, true);
            EditorSceneManager.OpenScene("Assets/Scenes/Assessment_CombatArena.unity");
            EditorApplication.isPlaying = true;
        }

        public static void BatchCaptureBefore()
        {
            SessionState.SetString(TagKey, "BEFORE");
            SessionState.SetBool(ActiveKey, true);
            EditorSceneManager.OpenScene("Assets/Scenes/Assessment_CombatArena.unity");
            EditorApplication.isPlaying = true;
        }

        [MenuItem("District Control/Start Stress Metrics (60s)")]
        public static void StartCapture()
        {
            SessionState.SetString(TagKey, "MANUAL");
            SessionState.SetBool(ActiveKey, true);
            if (!EditorApplication.isPlaying)
                EditorApplication.isPlaying = true;
        }

        private static void OnPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            if (!SessionState.GetBool(ActiveKey, false)) return;

            _spawned = false;
            _running = true;
            _nextLog = 0f;
            _endAt = 0f;
            _samples = 0;
            _sumBatches = 0;
            _sumSetPass = 0;
            _maxLights = 0;
            _maxPoolKids = 0;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            Debug.Log($"[MetricsCapture] EnteredPlayMode tag={SessionState.GetString(TagKey, "?")}");
        }

        private static void Tick()
        {
            if (!_running) return;
            if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;

            var tag = SessionState.GetString(TagKey, "?");

            if (!_spawned)
            {
                var keys = Object.FindFirstObjectByType<PlaytestKeys>();
                if (keys == null) return;
                keys.SpawnStressWave();
                _spawned = true;
                _endAt = Time.realtimeSinceStartup + 40f;
                _nextLog = Time.realtimeSinceStartup + 6f;
                Debug.Log($"[MetricsCapture:{tag}] Stress 256 spawned.");
                return;
            }

            var now = Time.realtimeSinceStartup;
            if (now >= _nextLog)
            {
                _nextLog = now + 2f;
                var batches = UnityStats.batches;
                var setPass = UnityStats.setPassCalls;
                var lights = ShotFx.LiveLightCount;
                var kids = ShotFx.PoolChildCount;
                var uniqueMats = CountUniqueUnitMaterials();
                if (lights > _maxLights) _maxLights = lights;
                if (kids > _maxPoolKids) _maxPoolKids = kids;
                _sumBatches += batches;
                _sumSetPass += setPass;
                _samples++;
                Debug.Log(
                    $"[MetricsCapture:{tag}] t={now:F1}s frameMs={UnityStats.frameTime:F2} " +
                    $"batches={batches} setPass={setPass} drawCalls={UnityStats.drawCalls} " +
                    $"uniqueUnitMats={uniqueMats} liveLights={lights} poolChildren={kids}");
            }

            if (now >= _endAt)
            {
                _running = false;
                EditorApplication.update -= Tick;
                SessionState.SetBool(ActiveKey, false);
                var avgB = _samples > 0 ? _sumBatches / _samples : 0;
                var avgS = _samples > 0 ? _sumSetPass / _samples : 0;
                var uniqueMats = CountUniqueUnitMaterials();
                Debug.Log(
                    $"[MetricsCapture:{tag}] SUMMARY samples={_samples} avgBatches={avgB} " +
                    $"avgSetPass={avgS} uniqueUnitMats={uniqueMats} " +
                    $"maxLiveLights={_maxLights} maxPoolChildren={_maxPoolKids}");
                EditorApplication.isPlaying = false;
                EditorApplication.delayCall += () => EditorApplication.Exit(0);
            }
        }

        private static int CountUniqueUnitMaterials()
        {
            var set = new HashSet<Material>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null || r.sharedMaterial == null) continue;
                if (r.GetComponentInParent<DistrictControl.Units.StreetUnit>() == null) continue;
                set.Add(r.sharedMaterial);
            }
            return set.Count;
        }
    }
}
#endif
