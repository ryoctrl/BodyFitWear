using UnityEditor;
using UnityEngine;

namespace BodyFitWear.Editor
{
    public static class BodyFitWearMenu
    {
        [MenuItem("GameObject/Body Fit Wear/タンクトップを追加", false, 10)]
        static void AddTopMenu(MenuCommand cmd)
        {
            var go = cmd.context as GameObject ?? Selection.activeGameObject;
            var top = AddTop(go);
            if (top != null) Selection.activeGameObject = top.gameObject;
        }

        [MenuItem("GameObject/Body Fit Wear/タンクトップを追加", true)]
        static bool AddTopMenuValidate() =>
            Selection.activeGameObject != null &&
            Selection.activeGameObject.GetComponentInParent<VRC.SDKBase.VRC_AvatarDescriptor>(true) != null;

        /// <summary>アバターの直下にタンクトップの GameObject を足す（Ctrl+Z で取り消せる）。スクリプトからも使う。</summary>
        public static BodyFitTop AddTop(GameObject inAvatar)
        {
            var desc = inAvatar != null ? inAvatar.GetComponentInParent<VRC.SDKBase.VRC_AvatarDescriptor>(true) : null;
            if (desc == null)
            {
                Debug.LogWarning("[BodyFitWear] アバター未選択");
                return null;
            }
            var go = new GameObject("TankTop");
            Undo.RegisterCreatedObjectUndo(go, "タンクトップを追加");
            Undo.SetTransformParent(go.transform, desc.transform, "タンクトップを追加");
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var top = Undo.AddComponent<BodyFitTop>(go);
            Debug.Log($"[BodyFitWear] {desc.name}: タンクトップを追加", top);
            return top;
        }
    }
}
