using System.Collections.Generic;
using UnityEngine;

namespace BodyFitWear.Editor
{
    /// <summary>生成したメッシュを SkinnedMeshRenderer に設定する（プレビューとビルドで共通）</summary>
    public static class TopRenderer
    {
        /// <summary>マテリアル未指定時のマテリアル（lilToon、両面表示）。binding = true は縁取り用</summary>
        public static Material CreateDefaultMaterial(BodyFitTop c, bool binding)
        {
            var shader = Shader.Find("lilToon");
            if (shader == null) shader = Shader.Find("Standard");
            return new Material(shader) { name = c.name + (binding ? "_Binding" : "_Material") };
        }

        /// <summary>
        /// 色・質感・生地の凹凸を設定する。normalMap は生地の凹凸のテクスチャ（無しなら null）。
        /// 凹凸の繰り返しは UV の 1（= 胴の平均の周の長さ uvMeters）に対して決める。
        /// </summary>
        public static void UpdateDefaultMaterial(Material m, BodyFitTop c, bool binding, Texture2D normalMap, float uvMeters)
        {
            void F(string name, float v) { if (m.HasProperty(name)) m.SetFloat(name, v); }
            void C(string name, Color v) { if (m.HasProperty(name)) m.SetColor(name, v); }

            C("_Color", binding ? c.bindingColor : c.color);
            F("_Cull", 0f);

            // 影（凹凸が見えるように、弱い影を付ける）
            F("_UseShadow", 1f);
            F("_ShadowStrength", 0.5f);
            F("_ShadowBorder", 0.5f);
            F("_ShadowBlur", 0.3f);

            bool gloss = c.finish == FabricFinish.Glossy;
            // 反射・ハイライト（ピチスーツ風は強いつや、布は無し）
            F("_UseReflection", gloss ? 1f : 0f);
            F("_Smoothness", 0.88f);
            F("_Metallic", 0f);
            F("_Reflectance", 0.08f);
            F("_ApplySpecular", 1f);
            F("_SpecularToon", 0f);
            F("_ApplyReflection", 1f);
            // 縁の光（体の輪郭に沿ったつや）
            F("_UseRim", gloss ? 1f : 0f);
            C("_RimColor", new Color(0.75f, 0.75f, 0.8f, 1f));
            F("_RimMainStrength", 0.4f);
            F("_RimBorder", 0.55f);
            F("_RimBlur", 0.5f);
            F("_RimFresnelPower", 3f);

            // 生地の凹凸（縁取りの帯は細いので付けない）
            var tex = binding ? null : normalMap;
            F("_UseBumpMap", tex != null ? 1f : 0f);
            if (m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", tex);
                if (tex != null)
                {
                    float tile = FabricTextures.Repeats * Mathf.Max(c.patternSize, 0.1f) * 0.001f;
                    float n = Mathf.Max(1f, Mathf.Round(uvMeters / tile)); // 背中の継ぎ目で目がずれないよう、周方向は整数
                    float aspect = c.pattern == FabricPattern.Knit ? FabricTextures.KnitAspect : 1f;
                    m.SetTextureScale("_BumpMap", new Vector2(n, n / aspect));
                    m.SetTextureOffset("_BumpMap", Vector2.zero);
                }
            }
            F("_BumpScale", c.patternStrength);
        }

        public static void Apply(SkinnedMeshRenderer smr, TopBuildResult r, Material material, Material bindingMaterial)
        {
            smr.sharedMesh = r.mesh;
            smr.bones = r.body.bones;
            smr.rootBone = r.body.rootBone;
            smr.sharedMaterials = r.hasBinding ? new[] { material, bindingMaterial } : new[] { material };
            smr.localBounds = r.body.localBounds;
            smr.probeAnchor = r.body.probeAnchor;
            smr.updateWhenOffscreen = false;
            for (int i = 0; i < r.shapeNames.Count; i++) smr.SetBlendShapeWeight(i, r.shapeWeights[i]);
        }
    }

    /// <summary>生地の凹凸のノーマルマップを作る（画像のファイルは使わない）</summary>
    public static class FabricTextures
    {
        const int Size = 128;
        /// <summary>1 枚のテクスチャの横に入る目の数</summary>
        public const int Repeats = 8;
        /// <summary>天竺編みの 1 目の高さ / 幅</summary>
        public const float KnitAspect = 0.8f;

        static readonly Dictionary<FabricPattern, Texture2D> previewCache = new Dictionary<FabricPattern, Texture2D>();

        /// <summary>プレビュー用（保存されない、使い回す）</summary>
        public static Texture2D GetPreview(FabricPattern p)
        {
            if (p == FabricPattern.None) return null;
            if (previewCache.TryGetValue(p, out var t) && t != null) return t;
            t = Create(p);
            t.hideFlags = HideFlags.HideAndDontSave;
            previewCache[p] = t;
            return t;
        }

        /// <summary>ビルド用（NDMF がアバターのアセットとして保存する）</summary>
        public static Texture2D Create(FabricPattern p)
        {
            if (p == FabricPattern.None) return null;
            var h = new float[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size * Repeats, v = (y + 0.5f) / Size * Repeats;
                    h[y * Size + x] = p == FabricPattern.Rib ? Rib(u) : Knit(u, v);
                }
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
            {
                name = "BodyFitWear_" + p,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            var px = new Color32[Size * Size];
            const float k = 3f;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float hx = h[y * Size + (x + 1) % Size] - h[y * Size + (x + Size - 1) % Size];
                    float hy = h[(y + 1) % Size * Size + x] - h[(y + Size - 1) % Size * Size + x];
                    var n = new Vector3(-hx * k, -hy * k, 1f).normalized;
                    // PC（DXT5nm の読み方: x = A×R, y = G）と Quest（RGB）のどちらでも読めるように、R = x、A = 1 にする
                    px[y * Size + x] = new Color32(
                        (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255),
                        (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255), 255);
                }
            tex.SetPixels32(px);
            tex.Apply(true, false);
            return tex;
        }

        /// <summary>縦の畝。山を広く、谷を細くする</summary>
        static float Rib(float u)
        {
            float s = Mathf.Abs(Mathf.Sin(Mathf.PI * u));
            return Mathf.Sqrt(s);
        }

        /// <summary>天竺編みの表目（V 字に並ぶ 2 本の足）</summary>
        static float Knit(float u, float v)
        {
            float cu = u - Mathf.Floor(u), cv = v - Mathf.Floor(v);
            float best = 0;
            // 隣の目にはみ出す分も見る
            for (int dv = -1; dv <= 1; dv++)
                for (int leg = 0; leg < 2; leg++)
                {
                    float sx = leg == 0 ? 0.27f : 0.73f;
                    float ang = (leg == 0 ? 1 : -1) * 0.5f;
                    // 1 目の幅を 1 とした実際の長さで回す
                    float px = cu - sx, py = (cv + dv - 0.5f) * KnitAspect;
                    float rx = px * Mathf.Cos(ang) - py * Mathf.Sin(ang);
                    float ry = px * Mathf.Sin(ang) + py * Mathf.Cos(ang);
                    float d = (rx / 0.2f) * (rx / 0.2f) + (ry / 0.42f) * (ry / 0.42f);
                    if (d < 1) best = Mathf.Max(best, Mathf.Sqrt(1 - d));
                }
            return best;
        }
    }
}
