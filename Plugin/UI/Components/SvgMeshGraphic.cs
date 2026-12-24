using System;
using UnityEngine;
using UnityEngine.UI;

namespace DynamicMaps.UI.Components
{
    internal sealed class SvgMeshGraphic : MaskableGraphic
    {
        public SvgMeshGraphic(IntPtr pointer) : base(pointer)
        {
        }

        private Mesh _mesh;
        private Color _tint = Color.white;

        internal void SetMesh(Mesh mesh)
        {
            _mesh = mesh;
            SetVerticesDirty();
        }

        internal void SetTint(Color tint)
        {
            if (_tint != tint)
            {
                _tint = tint;
                canvasRenderer.SetColor(tint);
            }
        }

        public override void UpdateGeometry()
        {
            if (_mesh != null)
            {
                canvasRenderer.SetMesh(_mesh);
                canvasRenderer.SetColor(_tint);
            }
        }
    }
}
