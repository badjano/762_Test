using System.Collections.Generic;
using DistrictControl.Fight;
using DistrictControl.Presentation;
using DistrictControl.Units;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DistrictControl.Arena
{
    public class PlaytestKeys : MonoBehaviour
    {
        public GameObject unitPrefab;
        public Transform unitsRoot;

        private readonly Dictionary<Faction, Squad> _squads = new();
        private SpawnDesk _desk;
        private FocusOrder _order;

        private void Awake()
        {
            if (FightHub.Instance == null)
            {
                var sys = new GameObject("SYS_Game");
                sys.AddComponent<FightHub>();
            }

            if (unitsRoot == null) unitsRoot = transform;

            if (unitPrefab == null)
            {
                Debug.LogWarning("[PlaytestKeys] UnitTemplate prefab not assigned — assign Assets/Prefabs/UnitTemplate.prefab");
                unitPrefab = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                unitPrefab.name = "UnitTemplate";
                unitPrefab.SetActive(false);
                unitPrefab.AddComponent<StreetUnit>();
                unitPrefab.AddComponent<Battler>();
                DontDestroyOnLoad(unitPrefab);
            }

            _desk = new SpawnDesk(unitPrefab, unitsRoot);

            if (GetComponent<ArenaStressLights>() == null)
                gameObject.AddComponent<ArenaStressLights>();

            if (GetComponent<ShotPresenter>() == null)
            {
                var presenter = gameObject.AddComponent<ShotPresenter>();
                presenter.Bind(ShotFx.Shared);
            }

            if (GetComponent<PerfOverlay>() == null)
                gameObject.AddComponent<PerfOverlay>();

            if (GetComponent<PresentStats>() == null)
                gameObject.AddComponent<PresentStats>();

            if (GetComponent<PlaytestUI>() == null)
                gameObject.AddComponent<PlaytestUI>();

            var cam = Camera.main;
            if (cam != null)
                cam.transform.SetPositionAndRotation(new Vector3(0f, 14f, -12f), Quaternion.Euler(55f, 0f, 0f));

            var ground = GameObject.Find("Ground");
            if (ground != null && ground.TryGetComponent<Renderer>(out var groundSkin))
                SolidColor.Apply(groundSkin, new Color(0.35f, 0.38f, 0.35f));

            if (unitPrefab != null && unitPrefab.TryGetComponent<Renderer>(out var prefabSkin))
                SolidColor.Apply(prefabSkin, Color.white);

            var activeRp = GraphicsSettings.currentRenderPipeline
                           ?? GraphicsSettings.defaultRenderPipeline
                           ?? QualitySettings.renderPipeline;
            if (activeRp == null)
            {
                Debug.LogError(
                    "[PlaytestKeys] No Scriptable Render Pipeline assigned (Built-in active). "
                    + "This assessment requires URP.\n"
                    + "Open/create the project with the 3D (URP) template on Unity 6000.3.11f1, "
                    + "ensure Packages includes com.unity.render-pipelines.universal, "
                    + "and assign a URP Asset in Project Settings > Graphics.");
            }
        }

        private bool _warnedNoKeyboard;

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                PollKeys(
                    kb.digit1Key.wasPressedThisFrame,
                    kb.digit2Key.wasPressedThisFrame,
                    kb.digit3Key.wasPressedThisFrame,
                    kb.rKey.wasPressedThisFrame,
                    kb.tKey.wasPressedThisFrame,
                    kb.yKey.wasPressedThisFrame,
                    kb.fKey.wasPressedThisFrame);
                return;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            PollKeys(
                Input.GetKeyDown(KeyCode.Alpha1),
                Input.GetKeyDown(KeyCode.Alpha2),
                Input.GetKeyDown(KeyCode.Alpha3),
                Input.GetKeyDown(KeyCode.R),
                Input.GetKeyDown(KeyCode.T),
                Input.GetKeyDown(KeyCode.Y),
                Input.GetKeyDown(KeyCode.F));
#elif ENABLE_INPUT_SYSTEM
            if (!_warnedNoKeyboard)
            {
                _warnedNoKeyboard = true;
                Debug.LogWarning("[PlaytestKeys] No keyboard device. Use on-screen buttons or click the Game view.");
            }
#endif
        }

        private void PollKeys(bool k1, bool k2, bool k3, bool r, bool t, bool y, bool f)
        {
            if (k1) SpawnLine(Faction.Red, new Vector3(-8, 0, 0), 3);
            if (k2) SpawnLine(Faction.Blue, new Vector3(8, 0, 0), 3);
            if (k3) SpawnLine(Faction.Green, new Vector3(0, 0, 8), 3);
            if (r) ReinforceRed();
            if (t) FocusRedOnBlue();
            if (y) SpawnThreeGangs();
            if (f) SpawnStressWave();
        }

        public void ReinforceRed()
        {
            if (_squads.TryGetValue(Faction.Red, out var red))
                _desk.DropLate(red, new Vector3(-5, 0, 2));
            else
                SpawnLine(Faction.Red, new Vector3(-8, 0, 0), 1);
        }

        public void FocusRedOnBlue()
        {
            if (!_squads.TryGetValue(Faction.Red, out var red))
                SpawnLine(Faction.Red, new Vector3(-8, 0, 0), 3);
            red = _squads[Faction.Red];
            _order?.Reset();
            _order = new FocusOrder(red, Faction.Blue);
            _order.Apply();
        }

        public void SpawnThreeGangs()
        {
            SpawnLine(Faction.Red, new Vector3(-8, 0, 0), 2);
            SpawnLine(Faction.Blue, new Vector3(8, 0, 0), 2);
            SpawnLine(Faction.Green, new Vector3(0, 0, 8), 2);
        }

        /// <summary>
        /// Stress harness for profiling: 128 Red + 128 Blue (256 units).
        /// If the editor hitch makes Stats unreadable, temporarily spawn fewer —
        /// relative Before/After still holds and is easier to screenshot.
        /// </summary>
        public void SpawnStressWave()
        {
            // 8 rows x 16 units per side = 256 total.
            for (var row = 0; row < 8; row++)
            {
                var z = -7f + row * 2f;
                SpawnLine(Faction.Red, new Vector3(-14f, 0f, z), 16);
                SpawnLine(Faction.Blue, new Vector3(14f, 0f, z), 16);
            }
        }

        public void SpawnGang(Faction tag)
        {
            var center = tag switch
            {
                Faction.Red => new Vector3(-8, 0, 0),
                Faction.Blue => new Vector3(8, 0, 0),
                Faction.Green => new Vector3(0, 0, 8),
                _ => Vector3.zero
            };
            SpawnLine(tag, center, 3);
        }

        private void SpawnLine(Faction tag, Vector3 center, int count)
        {
            var squad = SquadOf(tag);
            _desk.RememberSquad(squad);
            FightHub.Instance?.TrackSquad(squad);
            for (var i = 0; i < count; i++)
                _desk.DropUnit(squad, center + Vector3.right * (i - (count - 1) * 0.5f) * 1.6f);
        }

        private Squad SquadOf(Faction tag)
        {
            if (!_squads.TryGetValue(tag, out var squad))
            {
                squad = new Squad(tag);
                _squads[tag] = squad;
            }
            return squad;
        }
    }
}
