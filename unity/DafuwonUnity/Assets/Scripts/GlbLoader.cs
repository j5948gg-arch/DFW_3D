using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Dafuwon
{
    // 解析好的 3D 角色（網格、貼圖、骨架、跑步動畫）。同一個角色只解析一次，之後可以重複產生。
    public class GlbModel
    {
        public Mesh mesh;
        public Material material;
        public AnimationClip clip;
        public string[] names;
        public int[] parent;
        public Vector3[] pos;
        public Quaternion[] rot;
        public Vector3[] scl;
        public int[] joints;       // skin.joints：骨頭是哪幾個節點
        public int meshNode;       // 掛網格的節點
        public int skinRoot;       // 骨架根節點
    }

    // 自製的 .glb 載入器（不需要 glTFast 之類的外部套件）。
    // 只支援這批角色用的格式：Blender 匯出的 glTF 2.0，單一網格＋單一骨架＋一段動畫，貼圖內嵌。
    // glTF 是右手座標系，Unity 是左手座標系：這裡統一把 Z 軸取負，並把三角形繞向反過來。
    public static class GlbLoader
    {
        static byte[] data;
        static int binOff;
        static JObject js;

        public static GlbModel Load(string path) { return Load(File.ReadAllBytes(path), path); }

        public static GlbModel Load(byte[] bytes, string label)
        {
            data = bytes;
            if (data == null || data.Length < 20 || BitConverter.ToUInt32(data, 0) != 0x46546C67u) throw new Exception("不是 GLB 檔：" + label);

            int off = 12;
            js = null; binOff = -1;
            while (off + 8 <= data.Length)
            {
                int len = (int)BitConverter.ToUInt32(data, off);
                uint type = BitConverter.ToUInt32(data, off + 4);
                off += 8;
                if (type == 0x4E4F534Au) js = JObject.Parse(Encoding.UTF8.GetString(data, off, len));
                else if (type == 0x004E4942u) binOff = off;
                off += len;
            }
            if (js == null || binOff < 0) throw new Exception("GLB 缺少 JSON 或二進位區塊");

            var m = new GlbModel();
            ReadNodes(m);
            ReadSkinAndMesh(m);
            ReadAnimation(m);
            return m;
        }

        // ---------- 讀取 accessor ----------
        static int CompCount(string type)
        {
            switch (type)
            {
                case "SCALAR": return 1; case "VEC2": return 2; case "VEC3": return 3; case "VEC4": return 4;
                case "MAT4": return 16; default: throw new Exception("不支援的 accessor 型別：" + type);
            }
        }

        static int CompSize(int ct)
        {
            switch (ct)
            {
                case 5120: case 5121: return 1; case 5122: case 5123: return 2; case 5125: case 5126: return 4;
                default: throw new Exception("不支援的 componentType：" + ct);
            }
        }

        static float ReadComp(int p, int ct, bool norm)
        {
            switch (ct)
            {
                case 5126: return BitConverter.ToSingle(data, p);
                case 5121: return norm ? data[p] / 255f : data[p];
                case 5123: { ushort v = BitConverter.ToUInt16(data, p); return norm ? v / 65535f : v; }
                case 5125: return BitConverter.ToUInt32(data, p);
                case 5120: { sbyte v = (sbyte)data[p]; return norm ? Mathf.Max(v / 127f, -1f) : v; }
                default: { short v = BitConverter.ToInt16(data, p); return norm ? Mathf.Max(v / 32767f, -1f) : v; }
            }
        }

        static float[] ReadAccessor(int ai, out int count, out int comps)
        {
            var a = (JObject)js["accessors"][ai];
            count = (int)a["count"];
            comps = CompCount((string)a["type"]);
            int ct = (int)a["componentType"];
            bool norm = a["normalized"] != null && (bool)a["normalized"];
            var bv = (JObject)js["bufferViews"][(int)a["bufferView"]];
            int off = binOff + (bv["byteOffset"] != null ? (int)bv["byteOffset"] : 0) + (a["byteOffset"] != null ? (int)a["byteOffset"] : 0);
            int cs = CompSize(ct);
            int stride = bv["byteStride"] != null ? (int)bv["byteStride"] : comps * cs;
            var res = new float[count * comps];
            for (int i = 0; i < count; i++)
                for (int c = 0; c < comps; c++)
                    res[i * comps + c] = ReadComp(off + i * stride + c * cs, ct, norm);
            return res;
        }

        // ---------- 節點（骨架階層） ----------
        static void ReadNodes(GlbModel m)
        {
            var jn = (JArray)js["nodes"];
            int n = jn.Count;
            m.names = new string[n]; m.parent = new int[n];
            m.pos = new Vector3[n]; m.rot = new Quaternion[n]; m.scl = new Vector3[n];
            for (int i = 0; i < n; i++) m.parent[i] = -1;
            for (int i = 0; i < n; i++)
            {
                var o = (JObject)jn[i];
                m.names[i] = o["name"] != null ? (string)o["name"] : "node" + i;
                var ch = o["children"] as JArray;
                if (ch != null) foreach (var c in ch) m.parent[(int)c] = i;

                var t = o["translation"] as JArray;
                m.pos[i] = t == null ? Vector3.zero : new Vector3((float)t[0], (float)t[1], -(float)t[2]);
                var r = o["rotation"] as JArray;
                m.rot[i] = r == null ? Quaternion.identity : new Quaternion(-(float)r[0], -(float)r[1], (float)r[2], (float)r[3]);
                var s = o["scale"] as JArray;
                m.scl[i] = s == null ? Vector3.one : new Vector3((float)s[0], (float)s[1], (float)s[2]);
                if (o["matrix"] != null) Debug.LogWarning("[GlbLoader] 節點 " + m.names[i] + " 使用 matrix，這個載入器不支援，可能會變形");
            }
        }

        // ---------- 網格、貼圖、蒙皮 ----------
        static void ReadSkinAndMesh(GlbModel m)
        {
            var jn = (JArray)js["nodes"];
            m.meshNode = -1;
            for (int i = 0; i < jn.Count; i++)
                if (jn[i]["mesh"] != null && jn[i]["skin"] != null) { m.meshNode = i; break; }
            if (m.meshNode < 0) throw new Exception("找不到帶骨架的網格節點");

            var skin = (JObject)js["skins"][(int)jn[m.meshNode]["skin"]];
            var jarr = (JArray)skin["joints"];
            m.joints = new int[jarr.Count];
            var isJoint = new bool[jn.Count];
            for (int i = 0; i < jarr.Count; i++) { m.joints[i] = (int)jarr[i]; isJoint[m.joints[i]] = true; }
            m.skinRoot = m.joints[0];
            foreach (int j in m.joints) if (m.parent[j] < 0 || !isJoint[m.parent[j]]) { m.skinRoot = j; break; }

            // 反向綁定矩陣：glTF 為欄優先；轉成左手座標系 = 兩邊各乘一次 diag(1,1,-1)
            int cnt, comps;
            var ibm = ReadAccessor((int)skin["inverseBindMatrices"], out cnt, out comps);
            var bind = new Matrix4x4[cnt];
            for (int k = 0; k < cnt; k++)
            {
                var M = new Matrix4x4();
                for (int c = 0; c < 4; c++)
                    for (int r = 0; r < 4; r++)
                    {
                        float v = ibm[k * 16 + c * 4 + r];
                        if ((r == 2) != (c == 2)) v = -v;
                        M[r, c] = v;
                    }
                bind[k] = M;
            }

            var prim = (JObject)js["meshes"][(int)jn[m.meshNode]["mesh"]]["primitives"][0];
            var at = (JObject)prim["attributes"];
            int n, c2;
            var pos = ReadAccessor((int)at["POSITION"], out n, out c2);
            var nor = at["NORMAL"] != null ? ReadAccessor((int)at["NORMAL"], out n, out c2) : null;
            var uv = at["TEXCOORD_0"] != null ? ReadAccessor((int)at["TEXCOORD_0"], out n, out c2) : null;
            var jt = ReadAccessor((int)at["JOINTS_0"], out n, out c2);
            var wt = ReadAccessor((int)at["WEIGHTS_0"], out n, out c2);
            int idxCount;
            var idx = ReadAccessor((int)prim["indices"], out idxCount, out c2);

            int vc = pos.Length / 3;
            var verts = new Vector3[vc]; var norms = new Vector3[vc]; var uvs = new Vector2[vc]; var bw = new BoneWeight[vc];
            for (int i = 0; i < vc; i++)
            {
                verts[i] = new Vector3(pos[i * 3], pos[i * 3 + 1], -pos[i * 3 + 2]);
                if (nor != null) norms[i] = new Vector3(nor[i * 3], nor[i * 3 + 1], -nor[i * 3 + 2]);
                if (uv != null) uvs[i] = new Vector2(uv[i * 2], 1f - uv[i * 2 + 1]);
                var b = new BoneWeight();
                b.boneIndex0 = (int)jt[i * 4]; b.boneIndex1 = (int)jt[i * 4 + 1]; b.boneIndex2 = (int)jt[i * 4 + 2]; b.boneIndex3 = (int)jt[i * 4 + 3];
                b.weight0 = wt[i * 4]; b.weight1 = wt[i * 4 + 1]; b.weight2 = wt[i * 4 + 2]; b.weight3 = wt[i * 4 + 3];
                bw[i] = b;
            }
            var tris = new int[idxCount];
            for (int i = 0; i + 2 < idxCount; i += 3)
            {
                tris[i] = (int)idx[i]; tris[i + 1] = (int)idx[i + 2]; tris[i + 2] = (int)idx[i + 1];   // Z 取負後，三角形繞向要反過來
            }

            var mesh = new Mesh();
            mesh.name = "glb_mesh";
            if (vc > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            if (nor != null) mesh.normals = norms; 
            if (uv != null) mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.boneWeights = bw;
            mesh.bindposes = bind;
            if (nor == null) mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            m.mesh = mesh;

            m.material = MakeMaterial(prim);
        }

        static Material baseMat;

        static Material MakeMaterial(JObject prim)
        {
            if (baseMat == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);   // 借用預設材質，Built-in／URP 都能用
                baseMat = tmp.GetComponent<Renderer>().sharedMaterial;
                UnityEngine.Object.Destroy(tmp);
            }
            var mat = new Material(baseMat);
            mat.name = "glb_material";
            try
            {
                if (prim["material"] != null)
                {
                    var jm = (JObject)js["materials"][(int)prim["material"]];
                    var pbr = jm["pbrMetallicRoughness"] as JObject;
                    if (pbr != null)
                    {
                        var f = pbr["baseColorFactor"] as JArray;
                        if (f != null) mat.color = new Color((float)f[0], (float)f[1], (float)f[2], (float)f[3]);
                        var bt = pbr["baseColorTexture"];
                        if (bt != null)
                        {
                            var tex = ReadTexture((int)bt["index"]);
                            if (tex != null) mat.mainTexture = tex;
                        }
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("[GlbLoader] 材質讀取失敗：" + e.Message); }
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.15f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.15f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            return mat;
        }

        static Texture2D ReadTexture(int texIndex)
        {
            int src = (int)js["textures"][texIndex]["source"];
            var img = (JObject)js["images"][src];
            if (img["bufferView"] == null) return null;   // 外部圖片檔不支援
            var bv = (JObject)js["bufferViews"][(int)img["bufferView"]];
            int off = binOff + (bv["byteOffset"] != null ? (int)bv["byteOffset"] : 0);
            int len = (int)bv["byteLength"];
            var bytes = new byte[len];
            Buffer.BlockCopy(data, off, bytes, 0, len);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!tex.LoadImage(bytes)) return null;
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            return tex;
        }

        // ---------- 動畫 ----------
        static string PathOf(GlbModel m, int node)
        {
            var parts = new List<string>();
            for (int c = node; c >= 0; c = m.parent[c]) parts.Add(m.names[c]);
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        static void ReadAnimation(GlbModel m)
        {
            var anims = js["animations"] as JArray;
            if (anims == null || anims.Count == 0) return;
            var an = (JObject)anims[0];
            var samplers = (JArray)an["samplers"];
            var clip = new AnimationClip();
            clip.name = "run";
            clip.legacy = true;
            clip.wrapMode = WrapMode.Loop;

            foreach (JObject ch in (JArray)an["channels"])
            {
                int node = (int)ch["target"]["node"];
                string path = (string)ch["target"]["path"];
                var smp = (JObject)samplers[(int)ch["sampler"]];
                string interp = smp["interpolation"] != null ? (string)smp["interpolation"] : "LINEAR";
                bool step = interp == "STEP";
                if (interp == "CUBICSPLINE") continue;   // 這批檔案沒有用到

                int n, c1, c2;
                var times = ReadAccessor((int)smp["input"], out n, out c1);
                var vals = ReadAccessor((int)smp["output"], out n, out c2);
                string rel = PathOf(m, node);

                if (path == "rotation")
                {
                    var q = new Quaternion[n];
                    for (int i = 0; i < n; i++)
                    {
                        q[i] = new Quaternion(-vals[i * 4], -vals[i * 4 + 1], vals[i * 4 + 2], vals[i * 4 + 3]);
                        if (i > 0 && Quaternion.Dot(q[i - 1], q[i]) < 0f) q[i] = new Quaternion(-q[i].x, -q[i].y, -q[i].z, -q[i].w);   // 避免四元數翻面造成旋轉突跳
                    }
                    SetCurve(clip, rel, "localRotation.x", times, n, i => q[i].x, step);
                    SetCurve(clip, rel, "localRotation.y", times, n, i => q[i].y, step);
                    SetCurve(clip, rel, "localRotation.z", times, n, i => q[i].z, step);
                    SetCurve(clip, rel, "localRotation.w", times, n, i => q[i].w, step);
                }
                else if (path == "translation")
                {
                    SetCurve(clip, rel, "localPosition.x", times, n, i => vals[i * 3], step);
                    SetCurve(clip, rel, "localPosition.y", times, n, i => vals[i * 3 + 1], step);
                    SetCurve(clip, rel, "localPosition.z", times, n, i => -vals[i * 3 + 2], step);
                }
                else if (path == "scale")
                {
                    SetCurve(clip, rel, "localScale.x", times, n, i => vals[i * 3], step);
                    SetCurve(clip, rel, "localScale.y", times, n, i => vals[i * 3 + 1], step);
                    SetCurve(clip, rel, "localScale.z", times, n, i => vals[i * 3 + 2], step);
                }
            }
            m.clip = clip;
        }

        // 建立一條曲線：LINEAR 用「前後線段斜率」當切線，這樣就是折線；STEP 用無限大切線，值會直接跳。
        static void SetCurve(AnimationClip clip, string rel, string prop, float[] times, int n, Func<int, float> val, bool step)
        {
            var keys = new Keyframe[n];
            for (int i = 0; i < n; i++)
            {
                float t = times[i], v = val(i);
                float inT = 0f, outT = 0f;
                if (step) outT = float.PositiveInfinity;
                else
                {
                    if (i > 0) inT = (v - val(i - 1)) / Mathf.Max(1e-5f, t - times[i - 1]);
                    if (i < n - 1) outT = (val(i + 1) - v) / Mathf.Max(1e-5f, times[i + 1] - t);
                }
                keys[i] = new Keyframe(t, v, inT, outT);
            }
            clip.SetCurve(rel, typeof(Transform), prop, new AnimationCurve(keys));
        }

        // ---------- 產生場景物件 ----------
        public static GameObject Instantiate(GlbModel m, Transform parent, string name, float scale, out Animation anim)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localScale = Vector3.one * scale;

            int n = m.names.Length;
            var tr = new Transform[n];
            for (int i = 0; i < n; i++) tr[i] = new GameObject(m.names[i]).transform;
            for (int i = 0; i < n; i++)
            {
                tr[i].SetParent(m.parent[i] >= 0 ? tr[m.parent[i]] : root.transform, false);
                tr[i].localPosition = m.pos[i];
                tr[i].localRotation = m.rot[i];
                tr[i].localScale = m.scl[i];
            }

            var smr = tr[m.meshNode].gameObject.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = m.mesh;
            smr.sharedMaterial = m.material;
            var bones = new Transform[m.joints.Length];
            for (int i = 0; i < bones.Length; i++) bones[i] = tr[m.joints[i]];
            smr.bones = bones;
            smr.rootBone = tr[m.skinRoot];
            smr.updateWhenOffscreen = true;

            anim = null;
            if (m.clip != null)
            {
                anim = root.AddComponent<Animation>();
                anim.playAutomatically = false;
                anim.cullingType = AnimationCullingType.AlwaysAnimate;
                anim.AddClip(m.clip, "run");
            }
            return root;
        }
    }
}
