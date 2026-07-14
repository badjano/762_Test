using UnityEngine;

namespace DistrictControl.Units
{
    public static class SolidColor
    {
        private static Material _shared;
        private static Shader _urpShader;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly MaterialPropertyBlock Block = new();

        public static Material SharedMaterial
        {
            get
            {
                EnsureShared();
                return _shared;
            }
        }

        public static void Apply(Renderer renderer, Color color)
        {
            if (renderer == null) return;

            EnsureShared();
            if (!ReferenceEquals(renderer.sharedMaterial, _shared))
                renderer.sharedMaterial = _shared;

            renderer.GetPropertyBlock(Block);
            Block.SetColor(BaseColorId, color);
            Block.SetColor(ColorId, color);
            renderer.SetPropertyBlock(Block);
        }

        private static void EnsureShared()
        {
            if (_shared != null) return;

            var fromResources = Resources.Load<Material>("UnitBase");
            if (fromResources != null)
            {
                _shared = new Material(fromResources)
                {
                    name = "UnitColor_Shared",
                    enableInstancing = true
                };
                return;
            }

            _shared = new Material(GetUrpShader())
            {
                name = "UnitColor_Shared",
                enableInstancing = true
            };
            SetColor(_shared, Color.white);
        }

        private static void SetColor(Material mat, Color color)
        {
            if (mat.HasProperty(BaseColorId))
                mat.SetColor(BaseColorId, color);
            if (mat.HasProperty(ColorId))
                mat.SetColor(ColorId, color);
        }

        private static Shader GetUrpShader()
        {
            if (_urpShader != null) return _urpShader;

            string[] candidates =
            {
                "Universal Render Pipeline/Unlit",
                "Universal Render Pipeline/Lit",
                "Universal Render Pipeline/Simple Lit",
                "Sprites/Default",
                "Unlit/Color"
            };

            foreach (var name in candidates)
            {
                var shader = Shader.Find(name);
                if (shader == null) continue;
                if (shader.name == "Standard" || shader.name.StartsWith("Legacy Shaders"))
                    continue;
                _urpShader = shader;
                return _urpShader;
            }

            Debug.LogError(
                "[SolidColor] No URP Unlit/Lit shader found. Use Unity 6000.3.11f1 with a 3D (URP) project.");
            _urpShader = Shader.Find("Hidden/InternalErrorShader");
            return _urpShader;
        }
    }
}
