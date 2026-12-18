using System;
using UnityEngine;
using UnityEngine.UI;

namespace DynamicMaps.UI.Components
{
    internal sealed class CircleMapOutline : MonoBehaviour
    {
        public CircleMapOutline(IntPtr pointer) : base(pointer)
        {
        }

        private const int Segments = 128;
        private readonly Vector3[] _positions = new Vector3[Segments * 4];
        private Mesh _mesh;
        private Image _image;
        private Rect _meshRect;
        private float _thickness = 3f;
        private bool _meshDirty = true;
        private bool _submitted;

        internal float Thickness
        {
            get => _thickness;
            set
            {
                if (Mathf.Approximately(_thickness, value))
                {
                    return;
                }
                _thickness = value;
                _meshDirty = true;
            }
        }

        private void Awake()
        {
            _image = gameObject.AddComponent<Image>();
            _image.color = Color.clear;
            _image.raycastTarget = false;
        }

        private void OnEnable()
        {
            _image.enabled = true;
            _submitted = false;
        }

        private void OnDisable()
        {
            _image.enabled = false;
        }

        private void OnDestroy()
        {
            if (_mesh != null)
            {
                Destroy(_mesh);
            }
        }

        private void LateUpdate()
        {
            var rect = _image.rectTransform.rect;
            var radius = Mathf.Min(rect.width, rect.height) * 0.5f - 0.5f;
            if (radius <= 0f || _thickness <= 0f)
            {
                _image.enabled = false;
                _submitted = false;
                return;
            }

            _image.enabled = true;
            var geometryDirty = _image.m_VertsDirty;
            if (_meshDirty || _meshRect != rect)
            {
                UpdateMesh(rect, radius);
            }

            if (_submitted && !geometryDirty)
            {
                return;
            }

            _image.Rebuild(CanvasUpdate.PreRender);
            _image.canvasRenderer.SetMesh(_mesh);
            _submitted = true;
        }

        private void UpdateMesh(Rect rect, float radius)
        {
            var innerRadius = Mathf.Max(0f, radius - _thickness * 0.75f);
            var outerRadius = innerRadius + _thickness;
            var radii = new[] { Mathf.Max(0f, innerRadius - 0.5f), innerRadius, outerRadius, outerRadius + 0.5f };

            for (var ring = 0; ring < radii.Length; ring++)
            {
                for (var segment = 0; segment < Segments; segment++)
                {
                    var angle = segment * Mathf.PI * 2f / Segments;
                    _positions[ring * Segments + segment] = new Vector3(
                        rect.center.x + Mathf.Cos(angle) * radii[ring], rect.center.y + Mathf.Sin(angle) * radii[ring]);
                }
            }

            if (_mesh == null)
            {
                CreateMesh();
            }
            else
            {
                _mesh.vertices = _positions;
            }

            _mesh.RecalculateBounds();
            _meshRect = rect;
            _meshDirty = false;
            _submitted = false;
        }

        private void CreateMesh()
        {
            var colors = new Color32[_positions.Length];
            var indices = new int[3 * Segments * 6];
            for (var i = Segments; i < Segments * 3; i++)
            {
                colors[i] = Color.black;
            }

            for (var ring = 0; ring < 3; ring++)
            {
                for (var segment = 0; segment < Segments; segment++)
                {
                    var next = (segment + 1) % Segments;
                    var inner = ring * Segments + segment;
                    var innerNext = ring * Segments + next;
                    var outer = inner + Segments;
                    var outerNext = innerNext + Segments;
                    var index = inner * 6;
                    indices[index] = inner;
                    indices[index + 1] = outer;
                    indices[index + 2] = innerNext;
                    indices[index + 3] = innerNext;
                    indices[index + 4] = outer;
                    indices[index + 5] = outerNext;
                }
            }

            _mesh = new Mesh();
            _mesh.vertices = _positions;
            _mesh.colors32 = colors;
            _mesh.uv = new Vector2[_positions.Length];
            _mesh.triangles = indices;
        }
    }
}
