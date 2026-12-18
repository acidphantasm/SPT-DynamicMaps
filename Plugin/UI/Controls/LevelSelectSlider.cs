using System;
using System.Collections.Generic;
using System.Linq;
using DynamicMaps.Data;
using DynamicMaps.Utils;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DynamicMaps.UI.Controls
{
    public class LevelSelectSlider : MonoBehaviour
    {
        public LevelSelectSlider(IntPtr pointer) : base(pointer)
        {
        }

        private static readonly float LevelTextSize = 15f;
        private static readonly Vector2 LevelTextOffset = new Vector2(10f, 0f);

        public event Action<int> OnLevelSelectedBySlider;
        public RectTransform RectTransform => gameObject.transform as RectTransform;

        private int _selectedLevel = int.MinValue;
        public int SelectedLevel
        {
            get
            {
                return _selectedLevel;
            }

            set
            {
                if (!_levels.Contains(value))
                {
                    return;
                }

                if (_levels.Count == 1)
                {
                    _scrollbar.SetValueWithoutNotify(0.5f);
                }
                else
                {
                    _scrollbar.SetValueWithoutNotify(_levels.IndexOf(value) / (_levels.Count - 1f));
                }

                _text.text = $"Level {value}";
                _selectedLevel = value;
            }
        }

        private TextMeshProUGUI _text;
        private Scrollbar _scrollbar;
        private List<int> _levels = [];
        private bool _hasSetOutline;

        public static LevelSelectSlider Create(GameObject prefab, Transform parent)
        {
            var go = Instantiate(prefab, parent, true);
            go.name = "LevelSelectScrollbar";
            go.transform.localScale = Vector3.one;

            // remove useless component
            Destroy(go.GetComponent<MapZoomer>());

            var slider = go.AddComponent<LevelSelectSlider>();
            return slider;
        }

        private void Awake()
        {
            // create layer text
            var slidingArea = gameObject.transform.Find("Scrollbar/Sliding Area/Handle").gameObject;
            var layerTextGo = UIUtils.CreateUIGameObject(slidingArea, "SlidingLayerText");
            _text = layerTextGo.AddComponent<TextMeshProUGUI>();
            _text.fontSize = LevelTextSize;
            _text.alignment = TextAlignmentOptions.Left;
            _text.GetRectTransform().offsetMin = Vector2.zero;
            _text.GetRectTransform().offsetMax = Vector2.zero;
            _text.GetRectTransform().anchoredPosition = LevelTextOffset;

            _hasSetOutline = UIUtils.TrySetTMPOutline(_text);

            // setup the scrollbar component
            var actualScrollbarGo = gameObject.transform.Find("Scrollbar").gameObject;
            _scrollbar = actualScrollbarGo.GetComponent<Scrollbar>();
            _scrollbar.direction = Scrollbar.Direction.BottomToTop;
            _scrollbar.onValueChanged.AddListener(OnScrollbarChanged);
            _scrollbar.onValueChanged.SetPersistentListenerState(0, UnityEngine.Events.UnityEventCallState.Off);

            // setup the +/- buttons
            var plusButton = gameObject.transform.Find("Plus").gameObject.GetComponent<Button>();
            plusButton.onClick.AddListener(() => ChangeLevelBy(1));
            plusButton.onClick.SetPersistentListenerState(0, UnityEngine.Events.UnityEventCallState.Off);

            var minusButton = gameObject.transform.Find("Minus").gameObject.GetComponent<Button>();
            minusButton.onClick.AddListener(() => ChangeLevelBy(-1));
            minusButton.onClick.SetPersistentListenerState(0, UnityEngine.Events.UnityEventCallState.Off);

            // initially hide until map loaded
            gameObject.SetActive(false);

        }

        private void OnEnable()
        {
            if (_hasSetOutline || _text == null)
            {
                return;
            }

            _hasSetOutline = UIUtils.TrySetTMPOutline(_text);
            _text.text = _text.text;  // try resetting text, since it seems like if outline fails, it doesn't size properly
        }

        private void OnDestroy()
        {
            OnLevelSelectedBySlider = null;
        }

        private void OnScrollbarChanged(float newValue)
        {
            if (_levels.Count == 0)
                return;

            if (_levels.Count == 1)
            {
                _scrollbar.SetValueWithoutNotify(0.5f);
                return;
            }

            var levelIndex = Mathf.Clamp(Mathf.RoundToInt(newValue * (_levels.Count - 1)), 0, _levels.Count - 1);
            var level = _levels[levelIndex];
            if (_selectedLevel != int.MinValue && _selectedLevel != level)
            {
                OnLevelSelectedBySlider?.Invoke(level);
            }
        }

        public void ChangeLevelBy(int delta)
        {
            var newIndex = _levels.IndexOf(_selectedLevel) + delta;
            if (newIndex < 0 || newIndex >= _levels.Count)
            {
                return;
            }

            OnLevelSelectedBySlider?.Invoke(_levels[newIndex]);
        }

        public void OnLoadMap(MapDef mapDef, int initialLevel)
        {
            _levels.Clear();
            _selectedLevel = int.MinValue;

            // extract the unique levels from mapDef layers
            var uniqueLevels = new HashSet<int>();
            foreach (var layerDef in mapDef.Layers.Values)
            {
                uniqueLevels.Add(layerDef.Level);
            }

            _levels = uniqueLevels.ToList();
            _levels.Sort();

            _scrollbar.numberOfSteps = _levels.Count();
            SelectedLevel = initialLevel;

            gameObject.SetActive(_levels.Count > 1);
        }
    }
}
