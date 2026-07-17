using UnityEngine;

namespace DistrictControl.Arena
{
    /// <summary>
    /// Ready-made playtest panel so candidates do not spend time building Canvas UI.
    /// Wires buttons to PlaytestKeys public actions.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class PlaytestUI : MonoBehaviour
    {
        private PlaytestKeys _keys;
        private GUIStyle _titleStyle;
        private GUIStyle _buttonStyle;

        private void Start()
        {
            _keys = GetComponent<PlaytestKeys>() ?? FindFirstObjectByType<PlaytestKeys>();
            if (_keys == null)
                Debug.LogWarning("[PlaytestUI] PlaytestKeys not found.");
        }

        private void OnGUI()
        {
            if (_keys == null) return;

            EnsureStyles();

            const float w = 200f;
            const float h = 28f;
            var x = 12f;
            var y = 12f;

            GUI.Box(new Rect(x - 6f, y - 6f, w + 12f, 316f), GUIContent.none);
            GUI.Label(new Rect(x, y, w, 22f), "District Control TA", _titleStyle);
            y += 28f;

            if (GUI.Button(new Rect(x, y, w, h), "Spawn Red (1)", _buttonStyle))
                _keys.SpawnGang(Units.Faction.Red);
            y += h + 4f;

            if (GUI.Button(new Rect(x, y, w, h), "Spawn Blue (2)", _buttonStyle))
                _keys.SpawnGang(Units.Faction.Blue);
            y += h + 4f;

            if (GUI.Button(new Rect(x, y, w, h), "Spawn Green (3)", _buttonStyle))
                _keys.SpawnGang(Units.Faction.Green);
            y += h + 4f;

            if (GUI.Button(new Rect(x, y, w, h), "R Reinforce", _buttonStyle))
                _keys.ReinforceRed();
            y += h + 4f;

            if (GUI.Button(new Rect(x, y, w, h), "T Focus Blue", _buttonStyle))
                _keys.FocusRedOnBlue();
            y += h + 4f;

            if (GUI.Button(new Rect(x, y, w, h), "Y Three Gangs", _buttonStyle))
                _keys.SpawnThreeGangs();
            y += h + 4f;

            if (GUI.Button(new Rect(x, y, w, h), "F Stress 256", _buttonStyle))
                _keys.SpawnStressWave();
            y += h + 4f;

            if (GUI.Button(new Rect(x, y, w, h), "C Clear All", _buttonStyle))
                _keys.ClearAll();
        }

        private void EnsureStyles()
        {
            if (_titleStyle != null) return;
            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter
            };
        }
    }
}
