#if BFW_NDMF
using System.Collections.Generic;
using BodyFitWear.Editor;
using nadena.dev.ndmf;
using UnityEngine;
#if BFW_MA
using nadena.dev.modular_avatar.core;
using VRC.SDK3.Avatars.ScriptableObjects;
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
            Texture2D normalMap = null;
            Material DefaultMaterial(bool binding)
            {
                if (!binding && normalMap == null) normalMap = FabricTextures.Create(c.pattern);
                var m = TopRenderer.CreateDefaultMaterial(c, binding);
                TopRenderer.UpdateDefaultMaterial(m, c, binding, normalMap, r.uvMeters);
                return m;
            }
            var mat = c.material != null ? c.material : DefaultMaterial(false);
            var bindMat = !r.hasBinding ? null : c.bindingMaterial != null ? c.bindingMaterial : DefaultMaterial(true);
            TopRenderer.Apply(smr, r, mat, bindMat);
#if BFW_MA
            if (c.menuToggle) AddMenuToggle(c, r.avatarRoot);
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

#if BFW_MA
        /// <summary>
        /// アバターの直下にメニューの項目（MA Menu Installer ＋ Menu Item ＋ Object Toggle）を作る。
        /// 服の GameObject 自身に付けると、服を消したときに項目も消えるため、別の GameObject にする。
        /// 服は非表示で置き、トグルがオンの間だけ表示する（初期値は menuDefaultOn）。
        /// </summary>
        static void AddMenuToggle(BodyFitTop c, Transform root)
        {
            var go = new GameObject(c.name + " (BodyFitWear Menu)");
            go.transform.SetParent(root, false);
            go.AddComponent<ModularAvatarMenuInstaller>();
            var item = go.AddComponent<ModularAvatarMenuItem>();
            // コードから追加すると MA の初期設定（Reset）は行われないので、すべて入れる
            item.Control = new VRCExpressionsMenu.Control
            {
                name = "",
                type = VRCExpressionsMenu.Control.ControlType.Toggle,
                value = 1,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = "" },
                subParameters = new VRCExpressionsMenu.Control.Parameter[0],
                labels = new VRCExpressionsMenu.Control.Label[0],
            };
            item.label = string.IsNullOrEmpty(c.menuName) ? c.name : c.menuName;
            item.MenuSource = SubmenuSource.Children;
            item.isSynced = true;
            item.isSaved = c.menuSaved;
            item.isDefault = c.menuDefaultOn;
            item.automaticValue = true;
            var toggle = go.AddComponent<ModularAvatarObjectToggle>();
            var reference = new AvatarObjectReference();
            reference.Set(c.gameObject);
            toggle.Objects = new List<ToggledObject> { new ToggledObject { Object = reference, Active = true } };
            c.gameObject.SetActive(false);
        }
#endif
    }
}
#endif
