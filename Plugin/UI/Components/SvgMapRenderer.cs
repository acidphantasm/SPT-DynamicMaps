using System;
using System.Collections.Generic;
using DynamicMaps.Svg;
using DynamicMaps.Utils;
using UnityEngine;

namespace DynamicMaps.UI.Components
{
    internal sealed class SvgMapRenderer : IDisposable
    {
        private const int QuadsPerMesh = 4096;
        private const double FeatherSettleSeconds = 0.10;
        private sealed class Batch(SvgMeshGraphic graphic, Mesh mesh, Vector3[] positions, List<(int Vertex, Vector3 Normal)> feathers)
        {
            internal readonly SvgMeshGraphic Graphic = graphic;
            internal readonly Mesh Mesh = mesh;
            internal readonly Vector3[] Positions = positions;
            internal readonly List<(int Vertex, Vector3 Normal)> Feathers = feathers;
            internal float FeatherWidth;
        }

        private readonly List<Batch> _batches = [];
        private readonly RectTransform _rectTransform;
        private float _observedFeatherWidth;
        private double _lastFeatherScaleChange;
        private bool _screenProjectionAvailable = true;

        internal SvgMapRenderer(GameObject parent, string imagePath)
        {
            _rectTransform = parent.GetRectTransform();
            var rect = _rectTransform.rect;
            try
            {
                var (viewBox, quads) = SvgMap.Load(imagePath);
                for (var first = 0; first < quads.Count; first += QuadsPerMesh)
                {
                    var count = Math.Min(QuadsPerMesh, quads.Count - first);
                    var positions = new Vector3[count * 4];
                    var colors = new Color32[count * 4];
                    var indices = new int[count * 6];
                    var feathers = new List<(int Vertex, Vector3 Normal)>();
                    for (var i = 0; i < count; i++)
                    {
                        var quad = quads[first + i];
                        var vertexIndex = i * 4;
                        var triangleIndex = i * 6;
                        positions[vertexIndex] = ToMap(quad.A, viewBox, rect);
                        positions[vertexIndex + 1] = ToMap(quad.B, viewBox, rect);
                        positions[vertexIndex + 2] = ToMap(quad.C, viewBox, rect);
                        positions[vertexIndex + 3] = ToMap(quad.D, viewBox, rect);
                        colors[vertexIndex] = colors[vertexIndex + 1] = colors[vertexIndex + 2] = colors[vertexIndex + 3] = quad.Color;
                        if (quad.Feather)
                        {
                            var edge = positions[vertexIndex + 1] - positions[vertexIndex];
                            var magnitude = edge.magnitude;
                            if (magnitude > 0f)
                            {
                                feathers.Add((vertexIndex, new Vector3(-edge.y / magnitude, edge.x / magnitude)));
                            }

                            colors[vertexIndex + 2].a = colors[vertexIndex + 3].a = 0;
                        }

                        indices[triangleIndex] = vertexIndex;
                        indices[triangleIndex + 1] = quad.Feather ? vertexIndex + 1 : vertexIndex + 2;
                        indices[triangleIndex + 2] = quad.Feather ? vertexIndex + 2 : vertexIndex + 1;
                        indices[triangleIndex + 3] = vertexIndex;
                        indices[triangleIndex + 4] = quad.Feather ? vertexIndex + 2 : vertexIndex + 3;
                        indices[triangleIndex + 5] = quad.Feather ? vertexIndex + 3 : vertexIndex + 2;
                    }

                    AddBatch(parent, positions, colors, indices, feathers);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Submit(Color color)
        {
            if (_batches.Count == 0)
            {
                return;
            }

            var featherWidth = GetFeatherWidth();
            var now = Time.unscaledTimeAsDouble;
            var firstSubmit = _observedFeatherWidth <= 0f;
            if (Math.Abs(featherWidth - _observedFeatherWidth) > _observedFeatherWidth * 0.005f)
            {
                _observedFeatherWidth = featherWidth;
                _lastFeatherScaleChange = now;
            }

            var resizeFeathers = firstSubmit || now - _lastFeatherScaleChange >= FeatherSettleSeconds;
            foreach (var batch in _batches)
            {
                batch.Graphic.SetTint(color);

                if (resizeFeathers && batch.Feathers.Count > 0 &&
                    Math.Abs(featherWidth - batch.FeatherWidth) > batch.FeatherWidth * 0.125f)
                {
                    foreach (var (vertex, normal) in batch.Feathers)
                    {
                        var offset = normal * featherWidth;
                        batch.Positions[vertex + 2] = batch.Positions[vertex + 1] + offset;
                        batch.Positions[vertex + 3] = batch.Positions[vertex] + offset;
                    }
                    batch.Mesh.vertices = batch.Positions;
                    batch.Mesh.RecalculateBounds();
                    batch.Graphic.SetVerticesDirty();
                    batch.FeatherWidth = featherWidth;
                    resizeFeathers = firstSubmit;
                }
            }
        }

        private float GetFeatherWidth()
        {
            if (_screenProjectionAvailable)
            {
                try
                {
                    var canvas = _batches[0].Graphic.canvas;
                    if (canvas != null)
                    {
                        canvas = canvas.rootCanvas;
                    }
                    var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                    var start = RectTransformUtility.WorldToScreenPoint(camera, _rectTransform.TransformPoint(Vector3.zero));
                    var end = RectTransformUtility.WorldToScreenPoint(camera, _rectTransform.TransformPoint(new Vector3(16f, 0f)));
                    var distance = (end - start).magnitude;
                    if (distance > 0.001f && float.IsFinite(distance))
                    {
                        return Math.Clamp(16f / distance, 0.001f, 8f);
                    }
                }
                catch (Exception e)
                {
                    _screenProjectionAvailable = false;
                    Plugin.Log.LogDebug($"Using a fixed-width SVG edge because screen projection failed: {e.Message}");
                }
            }

            return 1f;
        }

        public void Dispose()
        {
            foreach (var batch in _batches)
            {
                var graphic = batch.Graphic;
                if (graphic != null)
                {
                    graphic.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(graphic.gameObject);
                }

                UnityEngine.Object.Destroy(batch.Mesh);
            }
            _batches.Clear();
        }

        private void AddBatch(GameObject parent, Vector3[] positions, Color32[] colors, int[] indices,
            List<(int Vertex, Vector3 Normal)> feathers)
        {
            var mesh = new Mesh();
            GameObject go = null;
            try
            {
                mesh.vertices = positions;
                mesh.colors32 = colors;
                mesh.uv = new Vector2[positions.Length];
                mesh.triangles = indices;
                mesh.RecalculateBounds();

                go = UIUtils.CreateUIGameObject(parent, "SVG layer mesh");
                var rect = go.GetRectTransform();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                var graphic = go.AddComponent<SvgMeshGraphic>();
                graphic.raycastTarget = false;
                graphic.SetMesh(mesh);
                _batches.Add(new Batch(graphic, mesh, positions, feathers));
            }
            catch
            {
                if (go != null)
                {
                    UnityEngine.Object.Destroy(go);
                }

                UnityEngine.Object.Destroy(mesh);
                throw;
            }
        }

        private static Vector3 ToMap(Vector2 point, Rect source, Rect target)
        {
            return new Vector3(target.xMin + (point.x - source.xMin) / source.width * target.width,
                target.yMax - (point.y - source.yMin) / source.height * target.height);
        }
    }
}
