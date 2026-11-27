using System;
using UnityEngine;

namespace BodyFitWear
{
    /// <summary>
    /// アバターの素体のメッシュから、タンクトップのメッシュを作る。アバターの中の GameObject に付ける。
    /// 範囲の値は、首（Neck）〜腰（Hips）の長さと肩幅（UpperArm の位置）に対する割合で指定するので、
    /// 体の大きさが違うアバターでも同じ値で近い形になる。
    /// 編集中はシーンにプレビューを出し、アップロード時（と Play Mode）に NDMF でメッシュを作ってこのコンポーネントを消す。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Body Fit Wear/タンクトップ")]
    public class BodyFitTop : MonoBehaviour, VRC.SDKBase.IEditorOnly
    {
        [Tooltip("元にする素体のメッシュ。未指定時は胸・背中のボーンのウェイトが最も多いメッシュ")]
        public SkinnedMeshRenderer body;

        [Tooltip("裾の高さ。Hips からの高さ（首〜腰の長さに対する割合）")]
        [Range(-0.6f, 0.6f)] public float hemHeight = -0.08f;

        [Tooltip("首回りの幅（首〜腰の長さに対する割合）")]
        [Range(0.05f, 0.5f)] public float neckWidth = 0.14f;

        [Tooltip("首回りの前の深さ（首〜腰の長さに対する割合）")]
        [Range(0f, 0.7f)] public float neckDepthFront = 0.20f;

        [Tooltip("首回りの後ろの深さ（首〜腰の長さに対する割合）")]
        [Range(0f, 0.7f)] public float neckDepthBack = 0.08f;

        [Tooltip("肩ひもの外側の位置（肩幅に対する割合）")]
        [Range(0.3f, 1.1f)] public float strapOuter = 0.88f;

        [Tooltip("袖ぐりの深さ。肩から下への長さ（首〜腰の長さに対する割合）")]
        [Range(0.05f, 0.7f)] public float armholeDepth = 0.33f;

        [Tooltip("体からの距離（mm）")]
        [Range(0f, 20f)] public float offset = 2.5f;

        [Tooltip("縁の厚み（mm）。首回り・袖ぐり・裾の切り口に付ける")]
        [Range(0f, 10f)] public float edgeThickness = 1.5f;

        [Tooltip("胸の谷間・背骨のくぼみなど、水平方向のくぼみをまたぐ")]
        public bool bridge = true;

        [Tooltip("胸から下の沿い方。0 = 真下に落ちる、1 = 体に沿う")]
        [Range(0f, 1f)] public float fit = 0.1f;

        [Tooltip("マテリアル。未指定時は lilToon の単色マテリアルを作る")]
        public Material material;

        [Tooltip("マテリアル未指定時の色")]
        public Color color = new Color(0.95f, 0.95f, 0.95f, 1f);

        [Tooltip("素体のシェイプキーを写し、素体と同じ値で動かす（Modular Avatar の Blendshape Sync）")]
        public bool syncBlendShapes = true;

        [Tooltip("写さないシェイプキー。名前にこの文字列（カンマ区切り）を含むもの")]
        public string excludeBlendShapes = "OFF,Off,off,Shrink,shrink";

#if UNITY_EDITOR
        /// <summary>値の変更の通知（エディターのプレビュー用）</summary>
        public static event Action<BodyFitTop> Changed;

        void OnValidate() => Changed?.Invoke(this);
#endif
    }
}
