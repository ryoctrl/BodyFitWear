using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BodyFitWear.Editor
{
    /// <summary>
    /// 編集中のプレビュー。BodyFitTop ごとに、保存されない非表示の GameObject に SkinnedMeshRenderer を作り、
    /// 素体と同じボーンで描く（シーン・プレハブには何も足さない）。シェイプキーは写さず、素体の今の形で作る。
    /// </summary>
    [InitializeOnLoad]
    public static class BodyFitPreview
    {
        class Entry
        {
            public GameObject go;
            public Material defaultMaterial;
            public TopBuildResult result;
        }

        static readonly Dictionary<BodyFitTop, Entry> entries = new Dictionary<BodyFitTop, Entry>();
        static readonly HashSet<BodyFitTop> dirty = new HashSet<BodyFitTop>();
        static bool scheduled, scanNeeded;

        static BodyFitPreview()
        {
            BodyFitTop.Changed += c => { dirty.Add(c); Schedule(); };
            EditorApplication.hierarchyChanged += () => { scanNeeded = true; Schedule(); };
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.ExitingEditMode) ClearAll();
                else if (s == PlayModeStateChange.EnteredEditMode) { scanNeeded = true; Schedule(); }
            };
            AssemblyReloadEvents.beforeAssemblyReload += ClearAll;
            scanNeeded = true;
            Schedule();
        }

        /// <summary>最後に作ったプレビューの結果（Inspector の表示用）</summary>
        public static TopBuildResult LastResult(BodyFitTop c) => c != null && entries.TryGetValue(c, out var e) ? e.result : null;

        /// <summary>すぐに作り直す</summary>
        public static void Refresh(BodyFitTop c)
        {
            dirty.Add(c);
            Flush();
        }

        static void Schedule()
        {
            if (scheduled) return;
            scheduled = true;
            EditorApplication.delayCall += Flush;
        }

        static bool Eligible(BodyFitTop c)
        {
            if (c == null || !c.isActiveAndEnabled || EditorUtility.IsPersistent(c)) return false;
            if (c.gameObject.hideFlags != HideFlags.None) return false;
            var scene = c.gameObject.scene;
            return scene.IsValid() && !scene.name.StartsWith("___");
        }

        static void Flush()
        {
            scheduled = false;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { ClearAll(); return; }
            if (scanNeeded)
            {
                scanNeeded = false;
                foreach (var c in Object.FindObjectsByType<BodyFitTop>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (Eligible(c) && !entries.ContainsKey(c)) dirty.Add(c);
                foreach (var c in entries.Keys.ToList())
                    if (!Eligible(c)) Remove(c);
            }
            foreach (var c in dirty.ToList())
            {
                if (Eligible(c)) Rebuild(c);
                else Remove(c);
            }
            dirty.Clear();
        }

        static void Rebuild(BodyFitTop c)
        {
            TopBuildResult r;
            try { r = TopMeshBuilder.Build(c, false); }
            catch (System.Exception ex)
            {
                Debug.LogException(ex, c);
                r = new TopBuildResult();
                r.warnings.Add("生成エラー: " + ex.Message);
            }
            if (!entries.TryGetValue(c, out var e))
            {
                e = new Entry();
                entries[c] = e;
            }
            e.result = r;
            if (r.mesh == null)
            {
                DestroyGo(e);
                return;
            }
            // 頂点数の違うメッシュに差し替えると描画が止まることがあるので、毎回作り直す
            DestroyGo(e);
            e.go = EditorUtility.CreateGameObjectWithHideFlags("BodyFitTop Preview", HideFlags.HideAndDontSave, typeof(SkinnedMeshRenderer));
            var smr = e.go.GetComponent<SkinnedMeshRenderer>();
            var mat = c.material;
            if (mat == null)
            {
                if (e.defaultMaterial == null)
                {
                    e.defaultMaterial = TopRenderer.CreateDefaultMaterial(c);
                    e.defaultMaterial.hideFlags = HideFlags.HideAndDontSave;
                }
                TopRenderer.UpdateDefaultMaterial(e.defaultMaterial, c);
                mat = e.defaultMaterial;
            }
            r.mesh.hideFlags = HideFlags.HideAndDontSave;
            TopRenderer.Apply(smr, r, mat);
            SceneView.RepaintAll();
        }

        static void DestroyGo(Entry e)
        {
            if (e.go != null)
            {
                var smr = e.go.GetComponent<SkinnedMeshRenderer>();
                if (smr != null && smr.sharedMesh != null) Object.DestroyImmediate(smr.sharedMesh);
                Object.DestroyImmediate(e.go);
            }
            e.go = null;
        }

        static void Remove(BodyFitTop c)
        {
            if (ReferenceEquals(c, null) || !entries.TryGetValue(c, out var e)) return;
            DestroyGo(e);
            if (e.defaultMaterial != null) Object.DestroyImmediate(e.defaultMaterial);
            entries.Remove(c);
        }

        static void ClearAll()
        {
            foreach (var e in entries.Values)
            {
                DestroyGo(e);
                if (e.defaultMaterial != null) Object.DestroyImmediate(e.defaultMaterial);
            }
            entries.Clear();
            dirty.Clear();
        }
    }
}
