using UnityEngine;

namespace CyclesHell.FX
{
    /// <summary>
    /// Biblioteca centralizada de texturas suaves y materiales 100% URP para VFX (chispas, polvo, humo, flash UV)
    /// y fragmentos destructibles (madera, concreto, vidrio). Garantiza cero partículas rosas o cuadradas.
    /// </summary>
    public static class VfxMaterialLibrary
    {
        private static Texture2D softCircleTex;
        private static Texture2D sparkStreakTex;

        private static Material cachedSparkAdditive;
        private static Material cachedUvAdditive;
        private static Material cachedDustTransparent;
        private static Material cachedSmokeTransparent;

        private static Material cachedWoodShard;
        private static Material cachedConcreteShard;
        private static Material cachedGlassShard;

        public static Texture2D GetSoftCircleTexture()
        {
            if (softCircleTex != null) return softCircleTex;
            const int size = 64;
            softCircleTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            softCircleTex.name = "Tex_VFX_SoftCircle";
            softCircleTex.wrapMode = TextureWrapMode.Clamp;

            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * (3f - 2f * a);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            softCircleTex.SetPixels(pixels);
            softCircleTex.Apply(false, true);
            return softCircleTex;
        }

        public static Texture2D GetSparkTexture()
        {
            if (sparkStreakTex != null) return sparkStreakTex;
            const int size = 64;
            sparkStreakTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            sparkStreakTex.name = "Tex_VFX_SparkGlow";
            sparkStreakTex.wrapMode = TextureWrapMode.Clamp;

            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Exp(-r * r * 7.5f);
                    float halo = Mathf.Clamp01(1f - r) * 0.35f;
                    float a = Mathf.Clamp01(core + halo);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            sparkStreakTex.SetPixels(pixels);
            sparkStreakTex.Apply(false, true);
            return sparkStreakTex;
        }

        public static Material GetSparkAdditiveMaterial()
        {
            if (cachedSparkAdditive != null) return cachedSparkAdditive;
            cachedSparkAdditive = CreateUrpParticleMaterial("Mat_Runtime_VFX_SparkAdd", additive: true, GetSparkTexture(), new Color(1f, 0.78f, 0.35f, 1f));
            return cachedSparkAdditive;
        }

        public static Material GetUvAdditiveMaterial()
        {
            if (cachedUvAdditive != null) return cachedUvAdditive;
            cachedUvAdditive = CreateUrpParticleMaterial("Mat_Runtime_VFX_UvAdd", additive: true, GetSparkTexture(), new Color(0.75f, 0.35f, 1f, 1f));
            return cachedUvAdditive;
        }

        public static Material GetDustTransparentMaterial()
        {
            if (cachedDustTransparent != null) return cachedDustTransparent;
            cachedDustTransparent = CreateUrpParticleMaterial("Mat_Runtime_VFX_Dust", additive: false, GetSoftCircleTexture(), new Color(0.82f, 0.78f, 0.70f, 0.55f));
            return cachedDustTransparent;
        }

        public static Material GetSmokeTransparentMaterial()
        {
            if (cachedSmokeTransparent != null) return cachedSmokeTransparent;
            cachedSmokeTransparent = CreateUrpParticleMaterial("Mat_Runtime_VFX_Smoke", additive: false, GetSoftCircleTexture(), new Color(0.28f, 0.26f, 0.25f, 0.75f));
            return cachedSmokeTransparent;
        }

        public static Material GetWoodShardMaterial()
        {
            if (cachedWoodShard != null) return cachedWoodShard;
            cachedWoodShard = CreateUrpLitMaterial("Mat_Runtime_WoodShard", new Color(0.26f, 0.17f, 0.10f, 1f), 0.14f, 0f);
            return cachedWoodShard;
        }

        public static Material GetConcreteShardMaterial()
        {
            if (cachedConcreteShard != null) return cachedConcreteShard;
            cachedConcreteShard = CreateUrpLitMaterial("Mat_Runtime_ConcreteShard", new Color(0.30f, 0.30f, 0.28f, 1f), 0.12f, 0f);
            return cachedConcreteShard;
        }

        public static Material GetGlassShardMaterial()
        {
            if (cachedGlassShard != null) return cachedGlassShard;
            cachedGlassShard = CreateUrpLitMaterial("Mat_Runtime_GlassShard", new Color(0.74f, 0.84f, 0.86f, 0.65f), 0.88f, 0.15f, transparent: true);
            return cachedGlassShard;
        }

        public static Material CreateUrpParticleMaterial(string matName, bool additive, Texture2D tex, Color baseColor)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = new Material(shader);
            mat.name = matName;

            // Surface = Transparent (1)
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f); // 0=Alpha, 2=Additive
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_BaseMap") && tex != null) mat.SetTexture("_BaseMap", tex);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive)
            {
                mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            }
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return mat;
        }

        public static Material CreateUrpLitMaterial(string matName, Color baseColor, float smoothness, float metallic, bool transparent = false)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            Material mat = new Material(shader);
            mat.name = matName;

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

            if (transparent)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            return mat;
        }
    }
}
