using System;
using UnityEngine;

namespace BodyFitWear
{
    /// <summary>マテリアル未指定時の質感</summary>
    public enum FabricFinish
    {
        /// <summary>布（つや消し）</summary>
        Matte,
        /// <summary>つやのある伸縮素材（ピチスーツ風）。反射・ハイライト・リムライトを強める</summary>
        Glossy,
    }

    /// <summary>マテリアル未指定時の生地の凹凸</summary>
    public enum FabricPattern
    {
        None,
        /// <summary>縦の畝（リブ編み）</summary>
        Rib,
        /// <summary>V 字の編み目（天竺編み）</summary>
        Knit,
    }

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

        [Tooltip("マテリアル未指定時の質感")]
        public FabricFinish finish = FabricFinish.Matte;

        [Tooltip("マテリアル未指定時の生地の凹凸（ノーマルマップ）")]
        public FabricPattern pattern = FabricPattern.None;

        [Tooltip("生地の凹凸の 1 目の幅（mm）")]
        [Range(1f, 20f)] public float patternSize = 3f;

        [Tooltip("生地の凹凸の強さ")]
        [Range(0f, 2f)] public float patternStrength = 0.6f;

        [Tooltip("首回り・袖ぐりに縁取りを付ける（別のマテリアルの帯）")]
        public bool binding = false;

        [Tooltip("縁取りの幅（mm）")]
        [Range(1f, 30f)] public float bindingWidth = 6f;

        [Tooltip("裾にも縁取りを付ける")]
        public bool bindingHem = false;

        [Tooltip("縁取りのマテリアル。未指定時は縁取りの色で lilToon のマテリアルを作る（質感は本体と同じ）")]
        public Material bindingMaterial;

        [Tooltip("縁取りのマテリアル未指定時の色")]
        public Color bindingColor = new Color(0.2f, 0.22f, 0.3f, 1f);

        [Tooltip("Expression Menu に表示の切り替えを足す（Modular Avatar）")]
        public bool menuToggle = false;

        [Tooltip("メニューの名前。空ならこの GameObject の名前")]
        public string menuName = "";

        [Tooltip("最初から着ている（メニューの初期値をオン）")]
        public bool menuDefaultOn = true;

        [Tooltip("アバターを変えても切り替えの状態を残す")]
        public bool menuSaved = true;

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
