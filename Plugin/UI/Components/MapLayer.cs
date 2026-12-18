using Il2CppInterop.Runtime;
using System;
using System.IO;
using DynamicMaps.Data;
using DynamicMaps.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace DynamicMaps.UI.Components
{
    public enum LayerStatus
    {
        Hidden,
        Underneath,
        OnTop,
        FullReveal
    }

    public interface ILayerBound
    {
        Vector3 Position { get; set; }
        void HandleNewLayerStatus(LayerStatus status);
    }

    public class MapLayer : MonoBehaviour
    {
        public MapLayer(IntPtr pointer) : base(pointer)
        {
        }

        private static readonly float FadeMultiplierPerLayer = 0.5f;
        private static readonly float DefaultLevelFallbackAlpha = 0.1f;

        private string Name { get; set; }
        private MaskableGraphic Image { get; set; }
        public RectTransform RectTransform
        {
            get => gameObject.transform as RectTransform;
        }

        public int Level
        {
            get => _def.Level;
        }
        public LayerStatus Status { get; private set; }
        public bool IsOnDefaultLevel { get; set; }

        private MapLayerDef _def = new MapLayerDef();
        private SvgMapRenderer _vectorRenderer;
        private bool _loadVector;
        private Color _tint = Color.white;

        public static MapLayer Create(GameObject parent, string name, MapLayerDef def, float degreesRotation)
        {
            var go = new GameObject(name, Il2CppType.Of<RectTransform>(), Il2CppType.Of<CanvasRenderer>());
            go.layer = parent.layer;
            go.transform.SetParent(parent.transform);
            go.ResetRectTransform();

            var rectTransform = go.GetRectTransform();
            var layer = go.AddComponent<MapLayer>();

            // set layer size
            var size = def.ImageBounds.Max - def.ImageBounds.Min;
            var rotatedSize = MathUtils.GetRotatedRectangle(size, degreesRotation);
            rectTransform.sizeDelta = rotatedSize;

            // set layer offset
            var offset = MathUtils.GetMidpoint(def.ImageBounds.Min, def.ImageBounds.Max);
            rectTransform.anchoredPosition = offset;

            // set rotation to combat when we rotate the whole map content
            rectTransform.localRotation = Quaternion.Euler(0, 0, degreesRotation);

            layer.Name = name;
            layer._def = def;

            layer._loadVector = string.Equals(Path.GetExtension(def.ImagePath), ".svg", StringComparison.OrdinalIgnoreCase);
            if (!layer._loadVector)
            {
                layer.LoadImageLayer();
            }

            return layer;
        }

        private void LateUpdate()
        {
            if (!_loadVector && _vectorRenderer == null)
            {
                return;
            }

            try
            {
                if (_loadVector)
                {
                    _loadVector = false;
                    _vectorRenderer = new SvgMapRenderer(gameObject, _def.ImagePath);
                    _vectorRenderer.Submit(_tint);
                    Plugin.Log.LogInfo($"Loaded vector SVG layer {_def.ImagePath}");
                    return;
                }

                _vectorRenderer.Submit(_tint);
            }
            catch (Exception e)
            {
                _vectorRenderer?.Dispose();
                _vectorRenderer = null;
                Plugin.Log.LogWarning($"Unable to render vector SVG layer {_def.ImagePath}: {e}");
            }
        }

        private void LoadImageLayer()
        {
            var sprite = TextureUtils.GetOrLoadMapSprite(_def);
            var image = gameObject.AddComponent<Image>();
            image.preserveAspect = false;
            image.sprite = sprite;
            image.raycastTarget = false;
            image.color = _tint;
            Image = image;
        }

        private void OnDestroy()
        {
            _vectorRenderer?.Dispose();
        }

        public bool IsCoordinateInLayer(Vector3 coordinate)
        {
            foreach (var gameBound in _def.GameBounds)
            {
                if (coordinate.x > gameBound.Min.x && coordinate.x < gameBound.Max.x
                 && coordinate.y > gameBound.Min.y && coordinate.y < gameBound.Max.y
                 && coordinate.z > gameBound.Min.z && coordinate.z < gameBound.Max.z)
                {
                    return true;
                }
            }

            return false;
        }

        public float GetMatchingBoundVolume(Vector3 coordinate)
        {
            // a bit scuffed formatting
            // this assumes that a layer wouldn't have multiple overlapping game bounds
            foreach (var gameBound in _def.GameBounds)
            {
                if (coordinate.x > gameBound.Min.x && coordinate.x < gameBound.Max.x
                 && coordinate.y > gameBound.Min.y && coordinate.y < gameBound.Max.y
                 && coordinate.z > gameBound.Min.z && coordinate.z < gameBound.Max.z)
                {
                    return (gameBound.Max.x - gameBound.Min.x) *
                           (gameBound.Max.y - gameBound.Min.y) *
                           (gameBound.Max.z - gameBound.Min.z);
                }
            }

            return float.MinValue;
        }

        public void OnTopLevelSelected(int newLevel)
        {
            Status = LayerStatus.Hidden;
            if (Level == newLevel)
            {
                Status = LayerStatus.OnTop;
            }
            else if (Level < newLevel)
            {
                Status = LayerStatus.Underneath;
            }

            var isActive = true;
            var levelDelta = newLevel - Level;
            var brightness = Mathf.Clamp01(Mathf.Pow(FadeMultiplierPerLayer, levelDelta));
            var alpha = 1f;

            if (Status == LayerStatus.Hidden)
            {
                isActive = false;

                if (IsOnDefaultLevel)
                {
                    alpha = DefaultLevelFallbackAlpha;
                    isActive = true;
                }
            }

            gameObject.SetActive(isActive);
            _tint = new Color(brightness, brightness, brightness, alpha);
            if (Image != null)
            {
                Image.color = _tint;
            }
        }
    }
}
