#if BFW_NDMF
using System.Collections.Generic;
using BodyFitWear.Editor;
using nadena.dev.ndmf;
using UnityEngine;
#if BFW_MA
using nadena.dev.modular_avatar.core;
#endif

[assembly: ExportsPlugin(typeof(BodyFitWearPlugin))]

namespace BodyFitWear.Editor
{
    /// <summary>
    /// アップロード時（と Play Mode）に、BodyFitTop の GameObject に SkinnedMeshRenderer を付けてメッシュを作り、コンポーネントを消す。
    /// シェイプキーを写したときは Modular Avatar の Blendshape Sync を付けて、素体のシェイプキーのアニメーションにも合わせる
    /// （Blendshape Sync は MA の Transforming で処理されるので、その前の Generating で作る）。
    /// </summary>
    public class BodyFitWearPlugin : Plugin<BodyFitWearPlugin>
    {
        public override string QualifiedName => "jp.mosin.body-fit-wear";
        public override string DisplayName => "Body Fit Wear";

        protected override void Configure()
        {
            InPhase(BuildPhase.Generating).Run("Generate body fit wear", ctx =>
            {
                foreach (var c in ctx.AvatarRootObject.GetComponentsInChildren<BodyFitTop>(true))
                {
                    if (c.enabled) Generate(c);
                    Object.DestroyImmediate(c);
                }
            });
        }

        static void Generate(BodyFitTop c)
        {
            var r = TopMeshBuilder.Build(c, true);
            foreach (var w in r.warnings) Debug.LogWarning($"[BodyFitWear] {c.name}: {w}", c);
            if (r.mesh == null) return;
            if (c.GetComponent<Renderer>() != null)
            {
                Debug.LogWarning($"[BodyFitWear] {c.name}: Renderer が既にある GameObject のため未生成", c);
                return;
            }
            var smr = c.gameObject.AddComponent<SkinnedMeshRenderer>();
            var mat = c.material != null ? c.material : TopRenderer.CreateDefaultMaterial(c);
            TopRenderer.Apply(smr, r, mat);
#if BFW_MA
            if (r.shapeNames.Count > 0)
            {
                var sync = c.gameObject.AddComponent<ModularAvatarBlendshapeSync>();
                sync.Bindings = new List<BlendshapeBinding>();
                foreach (var name in r.shapeNames)
                {
                    var reference = new AvatarObjectReference();
                    reference.Set(r.body.gameObject);
                    sync.Bindings.Add(new BlendshapeBinding { ReferenceMesh = reference, Blendshape = name, LocalBlendshape = name });
                }
            }
#endif
            Debug.Log($"[BodyFitWear] {c.name}: 生成（頂点 {r.mesh.vertexCount}、シェイプキー {r.shapeNames.Count}）", c);
        }
    }
}
#endif
