using UnityEngine;

namespace BodyFitWear.Editor
{
    /// <summary>生成したメッシュを SkinnedMeshRenderer に設定する（プレビューとビルドで共通）</summary>
    public static class TopRenderer
    {
        /// <summary>マテリアル未指定時のマテリアル（lilToon の単色、両面表示）</summary>
        public static Material CreateDefaultMaterial(BodyFitTop c)
        {
            var shader = Shader.Find("lilToon");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader) { name = c.name + "_Material" };
            UpdateDefaultMaterial(m, c);
            return m;
        }

        public static void UpdateDefaultMaterial(Material m, BodyFitTop c)
        {
            if (m.HasProperty("_Color")) m.SetColor("_Color", c.color);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        }

        public static void Apply(SkinnedMeshRenderer smr, TopBuildResult r, Material material)
        {
            smr.sharedMesh = r.mesh;
            smr.bones = r.body.bones;
            smr.rootBone = r.body.rootBone;
            smr.sharedMaterials = new[] { material };
            smr.localBounds = r.body.localBounds;
            smr.probeAnchor = r.body.probeAnchor;
            smr.updateWhenOffscreen = false;
            for (int i = 0; i < r.shapeNames.Count; i++) smr.SetBlendShapeWeight(i, r.shapeWeights[i]);
        }
    }
}
