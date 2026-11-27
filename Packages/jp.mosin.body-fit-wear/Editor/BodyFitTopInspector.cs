using UnityEditor;
using UnityEngine;

namespace BodyFitWear.Editor
{
    [CustomEditor(typeof(BodyFitTop))]
    public class BodyFitTopInspector : UnityEditor.Editor
    {
        void Prop(string name, string label)
        {
            var p = serializedObject.FindProperty(name);
            EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip));
        }

        static void Header(string text)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            Header("対象");
            Prop(nameof(BodyFitTop.body), "素体のメッシュ");

            Header("範囲");
            Prop(nameof(BodyFitTop.hemHeight), "裾の高さ");
            Prop(nameof(BodyFitTop.neckWidth), "首回りの幅");
            Prop(nameof(BodyFitTop.neckDepthFront), "首回りの深さ（前）");
            Prop(nameof(BodyFitTop.neckDepthBack), "首回りの深さ（後ろ）");
            Prop(nameof(BodyFitTop.strapOuter), "肩ひもの外側");
            Prop(nameof(BodyFitTop.armholeDepth), "袖ぐりの深さ");

            Header("形");
            Prop(nameof(BodyFitTop.offset), "体からの距離（mm）");
            Prop(nameof(BodyFitTop.edgeThickness), "縁の厚み（mm）");
            Prop(nameof(BodyFitTop.bridge), "くぼみをまたぐ");
            Prop(nameof(BodyFitTop.fit), "胸から下の沿い方");

            Header("マテリアル");
            Prop(nameof(BodyFitTop.material), "マテリアル");
            bool noMaterial = serializedObject.FindProperty(nameof(BodyFitTop.material)).objectReferenceValue == null;
            bool binding = serializedObject.FindProperty(nameof(BodyFitTop.binding)).boolValue;
            bool noBindingMaterial = serializedObject.FindProperty(nameof(BodyFitTop.bindingMaterial)).objectReferenceValue == null;
            if (noMaterial || (binding && noBindingMaterial))
                Prop(nameof(BodyFitTop.finish), "質感（未指定時）");
            if (noMaterial)
            {
                Prop(nameof(BodyFitTop.color), "色（未指定時）");
                Prop(nameof(BodyFitTop.pattern), "生地の凹凸（未指定時）");
                if (serializedObject.FindProperty(nameof(BodyFitTop.pattern)).enumValueIndex != (int)FabricPattern.None)
                {
                    EditorGUI.indentLevel++;
                    Prop(nameof(BodyFitTop.patternSize), "1 目の幅（mm）");
                    Prop(nameof(BodyFitTop.patternStrength), "強さ");
                    EditorGUI.indentLevel--;
                }
            }
            else
            {
                EditorGUILayout.HelpBox("UV は胴の周りの角度（U、背中の中心が継ぎ目）と高さ（V）。U・V の 1 は胴の平均の周の長さ。", MessageType.None);
            }

            Header("縁取り");
            Prop(nameof(BodyFitTop.binding), "縁取りを付ける");
            if (binding)
            {
                Prop(nameof(BodyFitTop.bindingWidth), "幅（mm）");
                Prop(nameof(BodyFitTop.bindingHem), "裾にも付ける");
                Prop(nameof(BodyFitTop.bindingMaterial), "マテリアル");
                if (noBindingMaterial) Prop(nameof(BodyFitTop.bindingColor), "色（未指定時）");
            }

            Header("メニュー");
            Prop(nameof(BodyFitTop.menuToggle), "表示の切り替えを足す");
            if (serializedObject.FindProperty(nameof(BodyFitTop.menuToggle)).boolValue)
            {
#if BFW_MA
                Prop(nameof(BodyFitTop.menuName), "名前");
                Prop(nameof(BodyFitTop.menuDefaultOn), "最初から着ている");
                Prop(nameof(BodyFitTop.menuSaved), "状態を保存する");
#else
                EditorGUILayout.HelpBox("Modular Avatar が無いため使えない", MessageType.Warning);
#endif
            }

            Header("シェイプキー");
            Prop(nameof(BodyFitTop.syncBlendShapes), "素体と連動");
            Prop(nameof(BodyFitTop.excludeBlendShapes), "除外する名前");

            serializedObject.ApplyModifiedProperties();

            var c = (BodyFitTop)target;
            Header("生成結果（プレビュー）");
            var r = BodyFitPreview.LastResult(c);
            if (r == null)
            {
                EditorGUILayout.LabelField("未生成");
            }
            else
            {
                if (r.mesh != null)
                {
                    EditorGUILayout.LabelField("素体", r.body != null ? r.body.name : "-");
                    EditorGUILayout.LabelField("頂点 / ポリゴン", $"{r.mesh.vertexCount} / {r.mesh.triangles.Length / 3}");
                }
                foreach (var w in r.warnings) EditorGUILayout.HelpBox(w, MessageType.Warning);
            }
            if (GUILayout.Button("プレビューを作り直す")) BodyFitPreview.Refresh(c);
        }
    }
}
