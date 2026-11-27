using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace BodyFitWear.Editor
{
    /// <summary>生成結果</summary>
    public class TopBuildResult
    {
        public Mesh mesh;
        public SkinnedMeshRenderer body;
        public Transform avatarRoot;
        /// <summary>写したシェイプキーの名前と、素体の今の値</summary>
        public List<string> shapeNames = new List<string>();
        public List<float> shapeWeights = new List<float>();
        public List<string> warnings = new List<string>();
        /// <summary>縁取りのサブメッシュ（1 番）がある</summary>
        public bool hasBinding;
        /// <summary>UV の 1 の長さ（m）。胴の平均の周の長さ</summary>
        public float uvMeters = 1f;
    }

    /// <summary>
    /// 素体のメッシュからタンクトップのメッシュを作る。
    /// 1. 素体の今の形（シェイプキーの値を含む）を、アバターのルートを基準にした座標へ変換する
    /// 2. 首回り・袖ぐり・裾の線（ボーンの位置から決める関数の 0 の所）で三角形を切り、内側だけを残す
    /// 3. 背中の中心で頂点を分け（UV の継ぎ目）、胴から離れた小さな部分（手など）を除く
    /// 4. 胴の軸の周りの角度と高さの格子に表面の半径を書き、水平方向のくぼみを凸包でまたぎ、上から下へ傾きを付けて落とす
    /// 5. 押し出した頂点はウェイトを押し出し元の頂点から受け継ぎ、法線の方向へ体からの距離だけ離す
    /// 6. シェイプキーは、素体のキーを 0 と 100 にした形でそれぞれ 4〜5 を行い、その差を入れる
    /// </summary>
    public static class TopMeshBuilder
    {
        const int ThetaBins = 256;

        class Landmarks
        {
            public Vector3 hips, neck, shoulder;
            public float shoulderX, H, cx, cz, rAvg, hemY;
        }

        /// <summary>body の頂点の線形結合</summary>
        class Src
        {
            public int[] idx;
            public float[] w;
            public string key;

            public static Src Of(int i) => new Src { idx = new[] { i }, w = new[] { 1f }, key = "v" + i };

            public static Src Lerp(Src a, Src b, float t, string key)
            {
                var d = new Dictionary<int, float>();
                for (int i = 0; i < a.idx.Length; i++) d[a.idx[i]] = d.TryGetValue(a.idx[i], out var x) ? x + a.w[i] * (1 - t) : a.w[i] * (1 - t);
                for (int i = 0; i < b.idx.Length; i++) d[b.idx[i]] = d.TryGetValue(b.idx[i], out var x) ? x + b.w[i] * t : b.w[i] * t;
                return new Src { idx = d.Keys.ToArray(), w = d.Values.ToArray(), key = key };
            }

            public Vector3 Eval(Vector3[] p)
            {
                var r = Vector3.zero;
                for (int i = 0; i < idx.Length; i++) r += p[idx[i]] * w[i];
                return r;
            }
        }

        public static Transform FindAvatarRoot(Component c)
        {
            var d = c.GetComponentInParent<VRC.SDKBase.VRC_AvatarDescriptor>(true);
            return d != null ? d.transform : null;
        }

        public static SkinnedMeshRenderer FindBody(Transform root, Animator anim)
        {
            var torso = new HashSet<Transform>();
            foreach (var hb in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
            {
                var t = anim.GetBoneTransform(hb);
                if (t != null) torso.Add(t);
            }
            SkinnedMeshRenderer best = null;
            int bestCount = 0;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null || smr.GetComponentInParent<BodyFitTop>(true) != null) continue;
                var bones = smr.bones;
                var isTorso = bones.Select(b => b != null && torso.Contains(b)).ToArray();
                int count = 0;
                foreach (var w in smr.sharedMesh.boneWeights)
                    if (w.boneIndex0 < isTorso.Length && isTorso[w.boneIndex0] && w.weight0 > 0) count++;
                if (count > bestCount) { bestCount = count; best = smr; }
            }
            return best;
        }

        public static TopBuildResult Build(BodyFitTop c, bool withBlendShapes)
        {
            var res = new TopBuildResult();
            var root = FindAvatarRoot(c);
            if (root == null) { res.warnings.Add("VRC Avatar Descriptor が親に無い"); return res; }
            res.avatarRoot = root;
            var anim = root.GetComponent<Animator>();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman) { res.warnings.Add("アバターの Animator が Humanoid ではない"); return res; }
            var body = c.body != null ? c.body : FindBody(root, anim);
            if (body == null || body.sharedMesh == null) { res.warnings.Add("素体のメッシュが見つからない"); return res; }
            res.body = body;
            var mesh = body.sharedMesh;
            if (!mesh.isReadable) { res.warnings.Add($"{mesh.name}: Read/Write が無効"); return res; }

            var toFrame = Matrix4x4.TRS(root.position, root.rotation, Vector3.one).inverse;
            Vector3 F(HumanBodyBones hb) { var t = anim.GetBoneTransform(hb); return t != null ? toFrame.MultiplyPoint3x4(t.position) : Vector3.zero; }
            var lm = new Landmarks();
            lm.hips = F(HumanBodyBones.Hips);
            lm.neck = F(HumanBodyBones.Neck);
            var lua = F(HumanBodyBones.LeftUpperArm);
            var rua = F(HumanBodyBones.RightUpperArm);
            lm.cx = lm.hips.x;
            lm.shoulder = (lua + rua) * 0.5f;
            lm.shoulderX = (Mathf.Abs(lua.x - lm.cx) + Mathf.Abs(rua.x - lm.cx)) * 0.5f;
            lm.H = lm.neck.y - lm.hips.y;
            if (lm.H <= 0 || lm.shoulderX <= 0) { res.warnings.Add("Hips・Neck・UpperArm の位置から体の大きさを決められない"); return res; }
            lm.hemY = lm.hips.y + c.hemHeight * lm.H;

            // --- 1. 素体の今の形 ---
            var bones = body.bones;
            var bindposes = mesh.bindposes;
            var M = new Matrix4x4[bones.Length];
            bool missingBone = false;
            for (int b = 0; b < bones.Length; b++)
            {
                if (bones[b] != null) M[b] = toFrame * bones[b].localToWorldMatrix * bindposes[b];
                else { M[b] = toFrame * body.transform.localToWorldMatrix; missingBone = true; }
            }
            if (missingBone) res.warnings.Add($"{body.name}: 空のボーンがある");

            int nV = mesh.vertexCount;
            var v0 = mesh.vertices;
            var n0 = mesh.normals;
            if (n0 == null || n0.Length != nV) { mesh.RecalculateNormals(); n0 = mesh.normals; }
            var bw = mesh.boneWeights;
            int nS = mesh.blendShapeCount;
            var sw = new float[nS];
            var vCur = (Vector3[])v0.Clone();
            var nCur = (Vector3[])n0.Clone();
            var dV = new Vector3[nV];
            var dN = new Vector3[nV];
            var dT = new Vector3[nV];
            var excl = (c.excludeBlendShapes ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            for (int s = 0; s < nS; s++)
            {
                // 体を縮めるキーなど除外するキーは、素体に値が入っていても服の形に入れない
                var shapeName = mesh.GetBlendShapeName(s);
                if (excl.Any(x => shapeName.Contains(x))) continue;
                sw[s] = body.GetBlendShapeWeight(s);
                if (Mathf.Abs(sw[s]) < 1e-4f) continue;
                int fr = mesh.GetBlendShapeFrameCount(s) - 1;
                float k = sw[s] / mesh.GetBlendShapeFrameWeight(s, fr);
                mesh.GetBlendShapeFrameVertices(s, fr, dV, dN, dT);
                for (int i = 0; i < nV; i++) { vCur[i] += dV[i] * k; nCur[i] += dN[i] * k; }
            }
            var Mi = new Matrix4x4[nV];
            var P = new Vector3[nV];
            var NB = new Vector3[nV];
            for (int i = 0; i < nV; i++)
            {
                Mi[i] = Blend(M, bw[i]);
                P[i] = Mi[i].MultiplyPoint3x4(vCur[i]);
                NB[i] = Mi[i].MultiplyVector(nCur[i]).normalized;
            }

            // --- 2. 切り取り ---
            var fv = new float[nV];
            for (int i = 0; i < nV; i++) fv[i] = Field(P[i], lm, c);
            var polys = new List<List<Src>>();
            var cutCache = new Dictionary<string, Src>();
            var srcOf = new Src[nV];
            Src V(int i) => srcOf[i] ?? (srcOf[i] = Src.Of(i));
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                if (mesh.GetTopology(sm) != MeshTopology.Triangles) continue;
                var tris = mesh.GetTriangles(sm);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], d = tris[t + 2];
                    if (fv[a] < 0 && fv[b] < 0 && fv[d] < 0) continue;
                    var poly = new List<Src>(4);
                    var tri = new[] { a, b, d };
                    for (int k = 0; k < 3; k++)
                    {
                        int i0 = tri[k], i1 = tri[(k + 1) % 3];
                        bool in0 = fv[i0] >= 0, in1 = fv[i1] >= 0;
                        if (in0) poly.Add(V(i0));
                        if (in0 != in1)
                        {
                            int lo = Math.Min(i0, i1), hi = Math.Max(i0, i1);
                            string key = "c" + lo + "_" + hi;
                            if (!cutCache.TryGetValue(key, out var cs))
                            {
                                float tt = fv[lo] / (fv[lo] - fv[hi]);
                                cs = Src.Lerp(V(lo), V(hi), tt, key);
                                cutCache[key] = cs;
                            }
                            poly.Add(cs);
                        }
                    }
                    if (poly.Count >= 3) polys.Add(poly);
                }
            }
            if (polys.Count == 0) { res.warnings.Add("範囲に入る素体の面が無い"); return res; }

            // 胴の中心（前後）: 裾〜袖ぐりの下の高さの頂点の前後の範囲の中央
            {
                float zmin = float.MaxValue, zmax = float.MinValue;
                float armBottom = lm.shoulder.y - c.armholeDepth * lm.H;
                foreach (var poly in polys)
                    foreach (var s in poly)
                    {
                        var p = s.Eval(P);
                        if (p.y < lm.hemY || p.y > armBottom) continue;
                        zmin = Mathf.Min(zmin, p.z);
                        zmax = Mathf.Max(zmax, p.z);
                    }
                lm.cz = zmin <= zmax ? (zmin + zmax) * 0.5f : lm.hips.z;
            }

            // --- 3. 背中の中心で分ける ---
            float seamEps = 1e-5f * Mathf.Max(lm.H, 1e-3f);
            var seamCache = new Dictionary<string, Src>();
            var finalPolys = new List<(List<Src> poly, int side)>();
            foreach (var poly in polys)
            {
                var pts = poly.Select(s => s.Eval(P)).ToList();
                var cen = pts.Aggregate(Vector3.zero, (x, y) => x + y) / pts.Count;
                var g = pts.Select(p => p.x - lm.cx).ToList();
                bool back = cen.z < lm.cz;
                bool hasPos = g.Any(x => x > seamEps), hasNeg = g.Any(x => x < -seamEps);
                if (!back || !(hasPos && hasNeg))
                {
                    finalPolys.Add((poly, cen.x - lm.cx >= 0 ? 1 : -1));
                    continue;
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    var outp = new List<Src>();
                    for (int k = 0; k < poly.Count; k++)
                    {
                        int k1 = (k + 1) % poly.Count;
                        float g0 = g[k] * side, g1 = g[k1] * side;
                        if (g0 >= -seamEps) outp.Add(poly[k]);
                        if ((g0 > seamEps && g1 < -seamEps) || (g0 < -seamEps && g1 > seamEps))
                        {
                            var ka = poly[k].key; var kb = poly[k1].key;
                            string key = string.CompareOrdinal(ka, kb) < 0 ? "s" + ka + "|" + kb : "s" + kb + "|" + ka;
                            if (!seamCache.TryGetValue(key, out var ss))
                            {
                                // 位置の x が中心になる所
                                bool aFirst = string.CompareOrdinal(ka, kb) < 0;
                                var sa = aFirst ? poly[k] : poly[k1];
                                var sb = aFirst ? poly[k1] : poly[k];
                                float ga = sa.Eval(P).x - lm.cx, gb = sb.Eval(P).x - lm.cx;
                                ss = Src.Lerp(sa, sb, ga / (ga - gb), key);
                                seamCache[key] = ss;
                            }
                            outp.Add(ss);
                        }
                    }
                    if (outp.Count >= 3) finalPolys.Add((outp, side));
                }
            }

            // 頂点の番号を付ける（背中の中心の頂点は左右で別にする）
            var vIndex = new Dictionary<string, int>();
            var gSrc = new List<Src>();
            var gSide = new List<int>();
            var triList = new List<int>();
            foreach (var (poly, side) in finalPolys)
            {
                var ids = new int[poly.Count];
                for (int k = 0; k < poly.Count; k++)
                {
                    var s = poly[k];
                    var p = s.Eval(P);
                    bool onSeam = p.z < lm.cz && Mathf.Abs(p.x - lm.cx) <= seamEps * 10f;
                    string id = onSeam ? s.key + (side > 0 ? "R" : "L") : s.key;
                    if (!vIndex.TryGetValue(id, out var vi))
                    {
                        vi = gSrc.Count;
                        vIndex[id] = vi;
                        gSrc.Add(s);
                        gSide.Add(onSeam ? side : 0);
                    }
                    ids[k] = vi;
                }
                for (int k = 1; k + 1 < ids.Length; k++)
                {
                    if (ids[0] == ids[k] || ids[k] == ids[k + 1] || ids[0] == ids[k + 1]) continue;
                    triList.Add(ids[0]); triList.Add(ids[k]); triList.Add(ids[k + 1]);
                }
            }

            // 胴から離れた小さな部分を除く
            KeepTorsoComponents(ref gSrc, ref gSide, ref triList, P, lm);
            int nG = gSrc.Count;
            if (nG == 0) { res.warnings.Add("範囲に入る素体の面が無い"); return res; }
            var tri3 = triList.ToArray();

            var Q = new Vector3[nG];
            var NQ = new Vector3[nG];
            for (int i = 0; i < nG; i++) { Q[i] = gSrc[i].Eval(P); NQ[i] = gSrc[i].Eval(NB).normalized; }
            var ownW = new BoneWeight[nG];
            for (int i = 0; i < nG; i++)
            {
                var d = new Dictionary<int, float>();
                var s = gSrc[i];
                for (int k = 0; k < s.idx.Length; k++) AddWeights(d, bw[s.idx[k]], s.w[k]);
                ownW[i] = ToBoneWeight(d);
            }
            {
                float sum = 0; int cnt = 0;
                foreach (var q in Q)
                {
                    var dx = q.x - lm.cx; var dz = q.z - lm.cz;
                    sum += Mathf.Sqrt(dx * dx + dz * dz); cnt++;
                }
                lm.rAvg = Mathf.Max(sum / Mathf.Max(cnt, 1), 1e-3f);
            }

            // --- 4・5. 形 ---
            var shape = Shape(Q, NQ, tri3, lm, c);
            var finalW = new BoneWeight[nG];
            for (int i = 0; i < nG; i++)
            {
                float t = Mathf.Clamp01(shape.push[i] / (0.02f * lm.H));
                if (t <= 0 || shape.sa[i] < 0) { finalW[i] = ownW[i]; continue; }
                var d = new Dictionary<int, float>();
                AddWeights(d, ownW[i], 1 - t);
                AddWeights(d, ownW[shape.sa[i]], t * (1 - shape.sf[i]));
                AddWeights(d, ownW[shape.sb[i]], t * shape.sf[i]);
                finalW[i] = ToBoneWeight(d);
            }

            // --- 6. シェイプキー ---
            var shapeDeltas = new List<Vector3[]>();
            if (withBlendShapes && c.syncBlendShapes && nS > 0)
            {
                for (int s = 0; s < nS; s++)
                {
                    var name = mesh.GetBlendShapeName(s);
                    if (excl.Any(x => name.Contains(x))) continue;
                    int fr = mesh.GetBlendShapeFrameCount(s) - 1;
                    float fw = mesh.GetBlendShapeFrameWeight(s, fr);
                    mesh.GetBlendShapeFrameVertices(s, fr, dV, dN, dT);
                    var Dq = new Vector3[nG];
                    float maxD = 0;
                    for (int i = 0; i < nG; i++)
                    {
                        var src = gSrc[i];
                        var d = Vector3.zero;
                        for (int k = 0; k < src.idx.Length; k++)
                        {
                            int bi = src.idx[k];
                            if (dV[bi] != Vector3.zero) d += Mi[bi].MultiplyVector(dV[bi]) * src.w[k];
                        }
                        Dq[i] = d * (100f / fw);
                        maxD = Mathf.Max(maxD, Dq[i].sqrMagnitude);
                    }
                    if (maxD < 1e-12f) continue;
                    var q0 = new Vector3[nG];
                    var q1 = new Vector3[nG];
                    for (int i = 0; i < nG; i++)
                    {
                        q0[i] = Q[i] + Dq[i] * ((0 - sw[s]) / 100f);
                        q1[i] = Q[i] + Dq[i] * ((100 - sw[s]) / 100f);
                    }
                    var g0 = Shape(q0, NQ, tri3, lm, c).pos;
                    var g1 = Shape(q1, NQ, tri3, lm, c).pos;
                    var delta = new Vector3[nG];
                    for (int i = 0; i < nG; i++) delta[i] = g1[i] - g0[i];
                    res.shapeNames.Add(name);
                    res.shapeWeights.Add(sw[s]);
                    shapeDeltas.Add(delta);
                }
            }
            var rest = (Vector3[])shape.pos.Clone();
            for (int s = 0; s < shapeDeltas.Count; s++)
            {
                float k = res.shapeWeights[s] / 100f;
                if (Mathf.Abs(k) < 1e-6f) continue;
                for (int i = 0; i < nG; i++) rest[i] -= shapeDeltas[s][i] * k;
            }

            // UV（胴の周りの角度と高さ。1 = 胴の平均の周の長さ）
            var uv = new Vector2[nG];
            for (int i = 0; i < nG; i++)
            {
                var q = Q[i];
                float th = Mathf.Atan2(q.x - lm.cx, q.z - lm.cz);
                if (gSide[i] > 0) th = Mathf.PI;
                else if (gSide[i] < 0) th = -Mathf.PI;
                uv[i] = new Vector2(th / (2 * Mathf.PI) + 0.5f, (q.y - lm.hemY) / (2 * Mathf.PI * lm.rAvg));
            }
            res.uvMeters = 2 * Mathf.PI * lm.rAvg;

            // 頂点の属性（縁取りの境目で三角形を切ると増える）
            var vPos = new List<Vector3>(shape.pos);
            var vRest = new List<Vector3>(rest);
            var vNrm = new List<Vector3>(shape.nrm);
            var vUV = new List<Vector2>(uv);
            var vW = new List<BoneWeight>(finalW);
            var vY = Q.Select(q => q.y).ToList();
            var vKey = gSrc.Select(s => s.key).ToList();
            // 範囲の線（首回り・袖ぐり・裾）の上の頂点。素体の部品の境目や UV の継ぎ目にできる縁と分けるため
            // （切り取りで作った頂点の名前は "c…"、それを背中の中心で分けた頂点は "sc…|c…"）
            bool OnCut(string key) => key.StartsWith("c") || (key.StartsWith("sc") && key.Contains("|c"));
            var vCut = gSrc.Select(s => OnCut(s.key)).ToList();
            var vD = shapeDeltas.Select(d => new List<Vector3>(d)).ToList();
            var mainTri = new List<int>(tri3);
            var bindTri = new List<int>();

            // 背中の中心で分けた頂点は同じ辺として数える
            string EK(int a, int b) { var ka = vKey[a]; var kb = vKey[b]; return string.CompareOrdinal(ka, kb) < 0 ? ka + "#" + kb : kb + "#" + ka; }
            List<(int a, int b, int o)> BoundaryEdges(params List<int>[] lists)
            {
                var count = new Dictionary<string, int>();
                foreach (var tl in lists)
                    for (int t = 0; t < tl.Count; t += 3)
                        for (int k = 0; k < 3; k++)
                        {
                            var key = EK(tl[t + k], tl[t + (k + 1) % 3]);
                            count[key] = count.TryGetValue(key, out var x) ? x + 1 : 1;
                        }
                var r = new List<(int, int, int)>();
                foreach (var tl in lists)
                    for (int t = 0; t < tl.Count; t += 3)
                        for (int k = 0; k < 3; k++)
                        {
                            int a = tl[t + k], b = tl[t + (k + 1) % 3];
                            if (count[EK(a, b)] == 1 && vCut[a] && vCut[b]) r.Add((a, b, tl[t + (k + 2) % 3]));
                        }
                return r;
            }
            float hemTol = 0.004f * lm.H;
            bool IsBindingEdge(int a, int b) => c.binding && (c.bindingHem || Mathf.Abs(vY[a] - lm.hemY) > hemTol || Mathf.Abs(vY[b] - lm.hemY) > hemTol);

            // --- 縁取り: 縁からの距離が幅より近い所を別のサブメッシュにする ---
            float bindW = c.bindingWidth * 0.001f;
            if (c.binding && bindW > 0)
            {
                var segs = new List<(Vector3 p, Vector3 e, float ee)>();
                foreach (var (a, b, _) in BoundaryEdges(mainTri))
                {
                    if (!IsBindingEdge(a, b)) continue;
                    var e = vPos[b] - vPos[a];
                    segs.Add((vPos[a], e, Mathf.Max(e.sqrMagnitude, 1e-12f)));
                }
                if (segs.Count > 0)
                {
                    int nBase = vPos.Count;
                    var f = new float[nBase];
                    for (int i = 0; i < nBase; i++)
                    {
                        var p = vPos[i];
                        float best = float.MaxValue;
                        foreach (var (sp, e, ee) in segs)
                        {
                            float t = Mathf.Clamp01(Vector3.Dot(p - sp, e) / ee);
                            best = Mathf.Min(best, (sp + e * t - p).sqrMagnitude);
                        }
                        f[i] = Mathf.Sqrt(best) - bindW;
                    }
                    var cut = new Dictionary<long, int>();
                    int Cut(int i, int j)
                    {
                        int lo = Math.Min(i, j), hi = Math.Max(i, j);
                        long key = (long)lo * nBase + hi;
                        if (cut.TryGetValue(key, out var k)) return k;
                        float t = f[lo] / (f[lo] - f[hi]);
                        k = vPos.Count;
                        vPos.Add(Vector3.Lerp(vPos[lo], vPos[hi], t));
                        vRest.Add(Vector3.Lerp(vRest[lo], vRest[hi], t));
                        vNrm.Add(Vector3.Lerp(vNrm[lo], vNrm[hi], t).normalized);
                        vUV.Add(Vector2.Lerp(vUV[lo], vUV[hi], t));
                        vY.Add(Mathf.Lerp(vY[lo], vY[hi], t));
                        var d = new Dictionary<int, float>();
                        AddWeights(d, vW[lo], 1 - t);
                        AddWeights(d, vW[hi], t);
                        vW.Add(ToBoneWeight(d));
                        vKey.Add("b" + EK(lo, hi));
                        vCut.Add(false);
                        foreach (var dl in vD) dl.Add(Vector3.Lerp(dl[lo], dl[hi], t));
                        cut[key] = k;
                        return k;
                    }
                    var newMain = new List<int>();
                    var poly = new List<int>(4);
                    for (int t = 0; t < mainTri.Count; t += 3)
                    {
                        for (int side = 0; side < 2; side++)
                        {
                            // side 0 = 本体（距離が幅以上）、1 = 縁取り
                            poly.Clear();
                            for (int k = 0; k < 3; k++)
                            {
                                int i0 = mainTri[t + k], i1 = mainTri[t + (k + 1) % 3];
                                bool in0 = (f[i0] >= 0) == (side == 0), in1 = (f[i1] >= 0) == (side == 0);
                                if (in0) poly.Add(i0);
                                if (in0 != in1) poly.Add(Cut(i0, i1));
                            }
                            var dst = side == 0 ? newMain : bindTri;
                            for (int k = 1; k + 1 < poly.Count; k++)
                            {
                                if (poly[0] == poly[k] || poly[k] == poly[k + 1] || poly[0] == poly[k + 1]) continue;
                                dst.Add(poly[0]); dst.Add(poly[k]); dst.Add(poly[k + 1]);
                            }
                        }
                    }
                    mainTri = newMain;
                }
            }

            // --- 縁の厚み ---
            float thick = c.edgeThickness * 0.001f;
            if (thick > 0)
            {
                var edges = BoundaryEdges(mainTri, bindTri);
                var inner = new Dictionary<int, int>();
                int Inner(int i)
                {
                    if (inner.TryGetValue(i, out var j)) return j;
                    j = vPos.Count;
                    vPos.Add(vPos[i] - vNrm[i] * thick);
                    vRest.Add(vRest[i] - vNrm[i] * thick);
                    vNrm.Add(vNrm[i]);
                    vUV.Add(vUV[i]);
                    vY.Add(vY[i]);
                    vW.Add(vW[i]);
                    vKey.Add("i" + vKey[i]);
                    vCut.Add(false);
                    foreach (var dl in vD) dl.Add(dl[i]);
                    inner[i] = j;
                    return j;
                }
                foreach (var (a, b, o) in edges)
                {
                    int a2 = Inner(a), b2 = Inner(b);
                    var pa = vPos[a]; var pb = vPos[b];
                    var pb2 = pb - vNrm[b] * thick;
                    var eOut = (pa + pb) * 0.5f - vPos[o];
                    var n = Vector3.Cross(pb - pa, pb2 - pa);
                    var dst = IsBindingEdge(a, b) ? bindTri : mainTri;
                    if (Vector3.Dot(n, eOut) >= 0) dst.AddRange(new[] { a, b, b2, a, b2, a2 });
                    else dst.AddRange(new[] { a, b2, b, a, a2, b2 });
                }
            }

            // --- メッシュの座標へ戻す ---
            int nOut = vRest.Count;
            var mv = new Vector3[nOut];
            var mn = new Vector3[nOut];
            var inv = new Matrix4x4[nOut];
            for (int i = 0; i < nOut; i++)
            {
                inv[i] = Blend(M, vW[i]).inverse;
                mv[i] = inv[i].MultiplyPoint3x4(vRest[i]);
                mn[i] = inv[i].MultiplyVector(vNrm[i]).normalized;
            }
            var outMesh = new Mesh { name = c.name + "_" + mesh.name };
            if (nOut > 65000) outMesh.indexFormat = IndexFormat.UInt32;
            outMesh.vertices = mv;
            outMesh.normals = mn;
            outMesh.uv = vUV.ToArray();
            outMesh.boneWeights = vW.ToArray();
            outMesh.bindposes = bindposes;
            res.hasBinding = c.binding;
            outMesh.subMeshCount = c.binding ? 2 : 1;
            outMesh.SetTriangles(mainTri, 0);
            if (c.binding) outMesh.SetTriangles(bindTri, 1);
            for (int s = 0; s < shapeDeltas.Count; s++)
            {
                var d = new Vector3[nOut];
                for (int i = 0; i < nOut; i++) d[i] = inv[i].MultiplyVector(vD[s][i]);
                outMesh.AddBlendShapeFrame(res.shapeNames[s], 100f, d, null, null);
            }
            outMesh.RecalculateTangents();
            outMesh.RecalculateBounds();
            res.mesh = outMesh;
            return res;
        }

        /// <summary>残す範囲の関数（0 以上が残す所）</summary>
        static float Field(Vector3 p, Landmarks lm, BodyFitTop c)
        {
            float H = lm.H;
            float px = p.x - lm.cx;
            float ax = Mathf.Abs(px);
            float neckTop = lm.neck.y + 0.02f * H;
            float f = p.y - lm.hemY;
            f = Mathf.Min(f, neckTop + 0.05f * H - p.y);
            // 首回り: 前後で深さを変えた楕円
            float tz = Mathf.Clamp01((p.z - (lm.neck.z - 0.07f * H)) / (0.18f * H));
            float d = Mathf.Lerp(c.neckDepthBack, c.neckDepthFront, tz) * H;
            float nW = Mathf.Max(c.neckWidth * H, 1e-4f);
            float ny = (neckTop - p.y) / (d + 0.02f * H);
            float nx = px / nW;
            f = Mathf.Min(f, (Mathf.Sqrt(nx * nx + ny * ny) - 1f) * 0.1f * H);
            // 袖ぐり: 肩ひもより外の肩の上と、肩の関節を中心にした楕円
            float strapX = lm.shoulderX * c.strapOuter;
            float armBottom = lm.shoulder.y - c.armholeDepth * H;
            float xC = Mathf.Max(lm.shoulderX * 1.15f, strapX + 0.01f * H);
            float ex = (ax - xC) / Mathf.Max(xC - strapX, 1e-4f);
            float ey = (p.y - lm.shoulder.y) / Mathf.Max(lm.shoulder.y - armBottom, 1e-4f);
            float gE = (1f - Mathf.Sqrt(ex * ex + ey * ey)) * 0.07f * H;
            float gB = Mathf.Min(ax - strapX, p.y - lm.shoulder.y);
            f = Mathf.Min(f, -Mathf.Max(gE, gB));
            // 腕
            f = Mathf.Min(f, Mathf.Max(xC - ax, armBottom - p.y));
            return f;
        }

        static void KeepTorsoComponents(ref List<Src> gSrc, ref List<int> gSide, ref List<int> tris, Vector3[] P, Landmarks lm)
        {
            int n = gSrc.Count;
            var parent = Enumerable.Range(0, n).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            var byKey = new Dictionary<string, int>();
            for (int i = 0; i < n; i++)
            {
                if (byKey.TryGetValue(gSrc[i].key, out var j)) parent[Find(i)] = Find(j);
                else byKey[gSrc[i].key] = i;
            }
            for (int t = 0; t < tris.Count; t += 3)
            {
                parent[Find(tris[t + 1])] = Find(tris[t]);
                parent[Find(tris[t + 2])] = Find(tris[t]);
            }
            var area = new Dictionary<int, float>();
            var cen = new Dictionary<int, Vector3>();
            for (int t = 0; t < tris.Count; t += 3)
            {
                var a = gSrc[tris[t]].Eval(P); var b = gSrc[tris[t + 1]].Eval(P); var d = gSrc[tris[t + 2]].Eval(P);
                float ar = Vector3.Cross(b - a, d - a).magnitude * 0.5f;
                int r = Find(tris[t]);
                area[r] = area.TryGetValue(r, out var x) ? x + ar : ar;
                cen[r] = (cen.TryGetValue(r, out var y) ? y : Vector3.zero) + (a + b + d) / 3f * ar;
            }
            if (area.Count == 0) return;
            float maxA = area.Values.Max();
            var keep = new HashSet<int>();
            foreach (var kv in area)
            {
                var cc = cen[kv.Key] / Mathf.Max(kv.Value, 1e-12f);
                // 胴の幅の中の部分は小さくても残す（乳首などが別の部品になっている素体があるため）。外は手など
                if (kv.Value >= maxA - 1e-12f || Mathf.Abs(cc.x - lm.cx) < lm.shoulderX) keep.Add(kv.Key);
            }
            var remap = new int[n];
            var ns = new List<Src>(); var nside = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (keep.Contains(Find(i))) { remap[i] = ns.Count; ns.Add(gSrc[i]); nside.Add(gSide[i]); }
                else remap[i] = -1;
            }
            var nt = new List<int>();
            for (int t = 0; t < tris.Count; t += 3)
            {
                if (remap[tris[t]] < 0) continue;
                nt.Add(remap[tris[t]]); nt.Add(remap[tris[t + 1]]); nt.Add(remap[tris[t + 2]]);
            }
            gSrc = ns; gSide = nside; tris = nt;
        }

        class ShapeResult
        {
            public Vector3[] pos, nrm;
            public float[] push, sf;
            public int[] sa, sb;
        }

        /// <summary>水平方向のくぼみをまたぎ、上から傾きを付けて落とし、体から離す</summary>
        static ShapeResult Shape(Vector3[] Q, Vector3[] N, int[] tris, Landmarks lm, BodyFitTop c)
        {
            int n = Q.Length;
            float dy = lm.H / 120f;
            float dth = 2 * Mathf.PI / ThetaBins;
            float yMin = float.MaxValue, yMax = float.MinValue;
            foreach (var q in Q) { yMin = Mathf.Min(yMin, q.y); yMax = Mathf.Max(yMax, q.y); }
            float y0 = yMin - dy;
            int rows = Mathf.CeilToInt((yMax - y0) / dy) + 2;
            int cells = rows * ThetaBins;
            var rB = new float[cells];
            var sB = new int[cells];
            for (int i = 0; i < cells; i++) { rB[i] = -1; sB[i] = -1; }

            float cellSize = Mathf.Min(dy, dth * lm.rAvg);
            for (int t = 0; t < tris.Length; t += 3)
            {
                int ia = tris[t], ib = tris[t + 1], ic = tris[t + 2];
                var a = Q[ia]; var b = Q[ib]; var d = Q[ic];
                float L = Mathf.Max((b - a).magnitude, Mathf.Max((d - b).magnitude, (a - d).magnitude));
                int m = Mathf.Clamp(Mathf.CeilToInt(L / (cellSize * 0.5f)), 1, 64);
                for (int i = 0; i <= m; i++)
                    for (int j = 0; j <= m - i; j++)
                    {
                        float u = i / (float)m, v = j / (float)m, w = 1 - u - v;
                        var p = a * w + b * u + d * v;
                        float x = p.x - lm.cx, z = p.z - lm.cz;
                        float r = Mathf.Sqrt(x * x + z * z);
                        int col = ((int)Mathf.Floor((Mathf.Atan2(x, z) + Mathf.PI) / dth)) % ThetaBins;
                        int row = (int)((p.y - y0) / dy);
                        if (row < 0 || row >= rows) continue;
                        int idx = row * ThetaBins + col;
                        if (r > rB[idx]) { rB[idx] = r; sB[idx] = w >= u && w >= v ? ia : (u >= v ? ib : ic); }
                    }
            }

            var R = (float[])rB.Clone();
            var sa = (int[])sB.Clone();
            var sb = (int[])sB.Clone();
            var sf = new float[cells];

            // 水平方向: 行ごとの凸包
            if (c.bridge)
            {
                var pts = new List<Vector2>();
                var pidx = new List<int>();
                for (int row = 0; row < rows; row++)
                {
                    pts.Clear(); pidx.Clear();
                    for (int col = 0; col < ThetaBins; col++)
                    {
                        int idx = row * ThetaBins + col;
                        if (rB[idx] < 0) continue;
                        float th = (col + 0.5f) * dth - Mathf.PI;
                        pts.Add(new Vector2(Mathf.Sin(th), Mathf.Cos(th)) * rB[idx]);
                        pidx.Add(idx);
                    }
                    if (pts.Count < 3) continue;
                    var hull = ConvexHull(pts);
                    if (hull.Count < 3 || !InsideConvex(pts, hull, Vector2.zero)) continue;
                    for (int col = 0; col < ThetaBins; col++)
                    {
                        int idx = row * ThetaBins + col;
                        if (rB[idx] < 0) continue;
                        float th = (col + 0.5f) * dth - Mathf.PI;
                        var dir = new Vector2(Mathf.Sin(th), Mathf.Cos(th));
                        for (int k = 0; k < hull.Count; k++)
                        {
                            var p0 = pts[hull[k]]; var p1 = pts[hull[(k + 1) % hull.Count]];
                            if (!RaySegment(dir, p0, p1, out float tt, out float s)) continue;
                            if (tt > R[idx])
                            {
                                R[idx] = tt;
                                sa[idx] = sB[pidx[hull[k]]];
                                sb[idx] = sB[pidx[hull[(k + 1) % hull.Count]]];
                                sf[idx] = s;
                            }
                            break;
                        }
                    }
                }
            }

            // 縦方向: 上から傾きを付けて落とす
            float slope = Mathf.Lerp(0f, 1.5f, c.fit);
            for (int col = 0; col < ThetaBins; col++)
            {
                float carry = -1; int ca = -1, cb = -1; float cf = 0;
                for (int row = rows - 1; row >= 0; row--)
                {
                    if (carry > 0) carry -= slope * dy;
                    int idx = row * ThetaBins + col;
                    if (R[idx] < 0) continue;
                    if (carry > R[idx]) { R[idx] = carry; sa[idx] = ca; sb[idx] = cb; sf[idx] = cf; }
                    else { carry = R[idx]; ca = sa[idx]; cb = sb[idx]; cf = sf[idx]; }
                }
            }

            var outR = new ShapeResult
            {
                pos = new Vector3[n], nrm = new Vector3[n], push = new float[n],
                sa = new int[n], sb = new int[n], sf = new float[n]
            };
            float offset = c.offset * 0.001f;
            float tolAbs = 0.0003f;
            for (int i = 0; i < n; i++)
            {
                var q = Q[i];
                float x = q.x - lm.cx, z = q.z - lm.cz;
                float r = Mathf.Sqrt(x * x + z * z);
                float th = Mathf.Atan2(x, z);
                var er = new Vector3(Mathf.Sin(th), 0, Mathf.Cos(th));
                var et = new Vector3(Mathf.Cos(th), 0, -Mathf.Sin(th));
                float colf = (th + Mathf.PI) / dth - 0.5f;
                float rowf = (q.y - y0) / dy - 0.5f;
                float rb = Sample(rB, rows, rowf, colf);
                float rr = Sample(R, rows, rowf, colf);
                float push = 0;
                if (rb >= 0 && rr >= 0)
                {
                    var nv = N[i];
                    float nr = Mathf.Abs(Vector3.Dot(nv, er)), nt = Mathf.Abs(Vector3.Dot(nv, et)), nyy = Mathf.Abs(nv.y);
                    float den = Mathf.Max(nr, 0.15f);
                    float tol = 0.75f * dy * nyy / den + 0.75f * dth * r * nt / den + tolAbs;
                    float hidden = rb - r > tol ? rb - r : 0f;
                    push = Mathf.Max(rr - rb, 0f) + hidden;
                }
                var pos = q + er * push;
                var nrm = N[i];
                float tw = Mathf.Clamp01(push / (0.005f * lm.H));
                if (tw > 0)
                {
                    float rTh0 = Sample(R, rows, rowf, colf - 1), rTh1 = Sample(R, rows, rowf, colf + 1);
                    float rY0 = Sample(R, rows, rowf - 1, colf), rY1 = Sample(R, rows, rowf + 1, colf);
                    float Rc = r + push;
                    float dRdth = (rTh0 >= 0 && rTh1 >= 0) ? (rTh1 - rTh0) / (2 * dth) : 0;
                    float dRdy = (rY0 >= 0 && rY1 >= 0) ? (rY1 - rY0) / (2 * dy) : 0;
                    var sTh = er * dRdth + et * Rc;
                    var sY = er * dRdy + Vector3.up;
                    var ng = Vector3.Cross(sY, sTh).normalized;
                    if (Vector3.Dot(ng, er) < 0) ng = -ng;
                    nrm = Vector3.Slerp(nrm, ng, tw).normalized;
                }
                outR.pos[i] = pos + nrm * offset;
                outR.nrm[i] = nrm;
                outR.push[i] = push;
                int ci = Nearest(R, rows, rowf, colf);
                if (ci >= 0 && sa[ci] >= 0)
                {
                    outR.sa[i] = sa[ci]; outR.sb[i] = sb[ci] >= 0 ? sb[ci] : sa[ci]; outR.sf[i] = sf[ci];
                }
                else { outR.sa[i] = -1; outR.sb[i] = -1; }
            }
            return outR;
        }

        static float Sample(float[] F, int rows, float rowf, float colf)
        {
            int r0 = Mathf.FloorToInt(rowf), c0 = Mathf.FloorToInt(colf);
            float fr = rowf - r0, fc = colf - c0;
            float sum = 0, wsum = 0;
            for (int dr = 0; dr <= 1; dr++)
                for (int dc = 0; dc <= 1; dc++)
                {
                    int rr = r0 + dr;
                    if (rr < 0 || rr >= rows) continue;
                    int cc = ((c0 + dc) % ThetaBins + ThetaBins) % ThetaBins;
                    float v = F[rr * ThetaBins + cc];
                    if (v < 0) continue;
                    float w = (dr == 0 ? 1 - fr : fr) * (dc == 0 ? 1 - fc : fc);
                    sum += v * w; wsum += w;
                }
            return wsum > 1e-6f ? sum / wsum : -1f;
        }

        static int Nearest(float[] F, int rows, float rowf, float colf)
        {
            int r0 = Mathf.RoundToInt(rowf), c0 = Mathf.RoundToInt(colf);
            for (int rad = 0; rad <= 1; rad++)
                for (int dr = -rad; dr <= rad; dr++)
                    for (int dc = -rad; dc <= rad; dc++)
                    {
                        int rr = r0 + dr;
                        if (rr < 0 || rr >= rows) continue;
                        int cc = ((c0 + dc) % ThetaBins + ThetaBins) % ThetaBins;
                        int idx = rr * ThetaBins + cc;
                        if (F[idx] >= 0) return idx;
                    }
            return -1;
        }

        static List<int> ConvexHull(List<Vector2> pts)
        {
            var order = Enumerable.Range(0, pts.Count).OrderBy(i => pts[i].x).ThenBy(i => pts[i].y).ToList();
            var h = new List<int>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = h.Count;
                foreach (var i in order)
                {
                    while (h.Count >= start + 2)
                    {
                        var a = pts[h[h.Count - 2]]; var b = pts[h[h.Count - 1]]; var q = pts[i];
                        if ((b.x - a.x) * (q.y - a.y) - (b.y - a.y) * (q.x - a.x) <= 0) h.RemoveAt(h.Count - 1);
                        else break;
                    }
                    h.Add(i);
                }
                h.RemoveAt(h.Count - 1);
                order.Reverse();
            }
            return h;
        }

        static bool InsideConvex(List<Vector2> pts, List<int> hull, Vector2 p)
        {
            for (int k = 0; k < hull.Count; k++)
            {
                var a = pts[hull[k]]; var b = pts[hull[(k + 1) % hull.Count]];
                if ((b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x) < 0) return false;
            }
            return true;
        }

        static bool RaySegment(Vector2 dir, Vector2 p0, Vector2 p1, out float t, out float s)
        {
            var e = p1 - p0;
            float den = dir.x * (-e.y) - dir.y * (-e.x);
            t = 0; s = 0;
            if (Mathf.Abs(den) < 1e-12f) return false;
            t = (p0.x * (-e.y) - p0.y * (-e.x)) / den;
            s = (dir.x * p0.y - dir.y * p0.x) / den;
            return t > 0 && s >= -1e-4f && s <= 1 + 1e-4f;
        }

        static Matrix4x4 Blend(Matrix4x4[] M, BoneWeight w)
        {
            var r = new Matrix4x4();
            void Add(int b, float k)
            {
                if (k <= 0 || b < 0 || b >= M.Length) return;
                var m = M[b];
                for (int i = 0; i < 16; i++) r[i] += m[i] * k;
            }
            Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1);
            Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
            return r;
        }

        static void AddWeights(Dictionary<int, float> d, BoneWeight w, float k)
        {
            if (k <= 0) return;
            void A(int b, float x) { if (x > 0) d[b] = d.TryGetValue(b, out var y) ? y + x * k : x * k; }
            A(w.boneIndex0, w.weight0); A(w.boneIndex1, w.weight1);
            A(w.boneIndex2, w.weight2); A(w.boneIndex3, w.weight3);
        }

        static BoneWeight ToBoneWeight(Dictionary<int, float> d)
        {
            var top = d.OrderByDescending(kv => kv.Value).Take(4).ToArray();
            float sum = top.Sum(kv => kv.Value);
            var r = new BoneWeight();
            if (sum <= 0) return r;
            if (top.Length > 0) { r.boneIndex0 = top[0].Key; r.weight0 = top[0].Value / sum; }
            if (top.Length > 1) { r.boneIndex1 = top[1].Key; r.weight1 = top[1].Value / sum; }
            if (top.Length > 2) { r.boneIndex2 = top[2].Key; r.weight2 = top[2].Value / sum; }
            if (top.Length > 3) { r.boneIndex3 = top[3].Key; r.weight3 = top[3].Value / sum; }
            return r;
        }
    }
}
