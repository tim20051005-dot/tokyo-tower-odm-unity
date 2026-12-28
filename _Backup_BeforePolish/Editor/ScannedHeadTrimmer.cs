using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using UMesh = UnityEngine.Mesh;

namespace ODM101Draft.EditorTools
{
    public static class ScannedHeadTrimmer
    {
        public const string DefaultSourceFbxPath = "Assets/ODM101Draft/Models/3DModel.fbx";
        public const string DefaultOutputMeshPath = "Assets/ODM101Draft/Models/FaceScan/ScannedHead_Trimmed.asset";

        [MenuItem("ODM101Draft/Trim Scanned Head Mesh (Clean Head)")]
        public static void TrimDefaultMenu()
        {
            TrimAndSave(
                DefaultSourceFbxPath,
                DefaultOutputMeshPath,
                0.42f,
                new Vector3(-90f, 0f, 0f),
                new Vector3(16f, -10f, -11f),
                0.08f,
                true);
        }

        /// <summary>
        /// Reads the KIRI Engine scanned mesh, rotates it upright & leveled facing +Z, trims lower triangles
        /// (black vest & shoulders), optionally keeps only the largest connected triangle island,
        /// recenters bounds at origin, normalizes height to 1m, and saves ScannedHead_Trimmed.asset.
        /// </summary>
        public static UMesh TrimAndSave(
            string sourceFbxPath,
            string outputAssetPath,
            float keepTopFraction = 0.42f,
            Vector3 uprightEuler = default,
            Vector3 levelEuler = default,
            float extraBackNeckSlope = 0.08f,
            bool keepLargestIsland = true,
            float lowerSideTrimFactor = 0.0f)
        {
            UMesh srcMesh = LoadFirstMesh(sourceFbxPath);
            if (srcMesh == null)
            {
                Debug.LogError($"[ScannedHeadTrimmer] No Mesh found at {sourceFbxPath}");
                return null;
            }

            Vector3[] srcVerts = srcMesh.vertices;
            Vector3[] srcNormals = srcMesh.normals;
            Vector2[] srcUvs = srcMesh.uv;
            int[] srcTris = srcMesh.triangles;

            Quaternion rot = Quaternion.Euler(levelEuler) * Quaternion.Euler(uprightEuler);
            Vector3[] rotVerts = new Vector3[srcVerts.Length];
            Vector3[] rotNormals = srcNormals != null && srcNormals.Length == srcVerts.Length
                ? new Vector3[srcVerts.Length]
                : null;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;

            for (int i = 0; i < srcVerts.Length; i++)
            {
                Vector3 v = rot * srcVerts[i];
                rotVerts[i] = v;
                if (rotNormals != null) rotNormals[i] = (rot * srcNormals[i]).normalized;

                if (v.x < minX) minX = v.x;
                if (v.x > maxX) maxX = v.x;
                if (v.y < minY) minY = v.y;
                if (v.y > maxY) maxY = v.y;
                if (v.z < minZ) minZ = v.z;
                if (v.z > maxZ) maxZ = v.z;
            }

            float totalHeight = Mathf.Max(0.00001f, maxY - minY);
            float baseCutY = maxY - totalHeight * Mathf.Clamp(keepTopFraction, 0.1f, 1.0f);
            float midX = (minX + maxX) * 0.5f;
            float midZ = (minZ + maxZ) * 0.5f;
            float depthZ = Mathf.Max(0.00001f, maxZ - minZ);

            // First pass: collect surviving triangle indices in source vertex index space
            List<int> survivingSrcTris = new List<int>(srcTris.Length / 2);
            for (int t = 0; t < srcTris.Length; t += 3)
            {
                int i0 = srcTris[t];
                int i1 = srcTris[t + 1];
                int i2 = srcTris[t + 2];

                Vector3 v0 = rotVerts[i0];
                Vector3 v1 = rotVerts[i1];
                Vector3 v2 = rotVerts[i2];

                Vector3 centroid = (v0 + v1 + v2) * (1f / 3f);
                float backFactor = Mathf.Clamp01((midZ - centroid.z) / (depthZ * 0.5f));
                float sideDist = Mathf.Abs(centroid.x - midX) / Mathf.Max(0.00001f, (maxX - minX) * 0.5f);
                float cutY = baseCutY
                           + backFactor * totalHeight * extraBackNeckSlope
                           + Mathf.Pow(Mathf.Clamp01(sideDist), 1.6f) * totalHeight * lowerSideTrimFactor;

                if (v0.y < cutY || v1.y < cutY || v2.y < cutY)
                {
                    continue;
                }

                survivingSrcTris.Add(i0);
                survivingSrcTris.Add(i1);
                survivingSrcTris.Add(i2);
            }

            // Optional second pass: keep only the largest connected component (removes stray floaters)
            if (keepLargestIsland && survivingSrcTris.Count > 0)
            {
                survivingSrcTris = FilterLargestConnectedComponent(survivingSrcTris, srcVerts.Length);
            }

            // Remap vertices cleanly
            int[] oldToNew = new int[srcVerts.Length];
            for (int i = 0; i < oldToNew.Length; i++) oldToNew[i] = -1;

            List<int> keptTris = new List<int>(survivingSrcTris.Count);
            List<Vector3> newVerts = new List<Vector3>(survivingSrcTris.Count / 2);
            List<Vector3> newNormals = rotNormals != null ? new List<Vector3>(survivingSrcTris.Count / 2) : null;
            List<Vector2> newUvs = srcUvs != null && srcUvs.Length == srcVerts.Length
                ? new List<Vector2>(survivingSrcTris.Count / 2)
                : null;

            for (int t = 0; t < survivingSrcTris.Count; t += 3)
            {
                keptTris.Add(RemapVertex(survivingSrcTris[t], oldToNew, rotVerts, rotNormals, srcUvs, newVerts, newNormals, newUvs));
                keptTris.Add(RemapVertex(survivingSrcTris[t + 1], oldToNew, rotVerts, rotNormals, srcUvs, newVerts, newNormals, newUvs));
                keptTris.Add(RemapVertex(survivingSrcTris[t + 2], oldToNew, rotVerts, rotNormals, srcUvs, newVerts, newNormals, newUvs));
            }

            // Recenter trimmed head vertices cleanly at (0, 0, 0) and normalize height to 1.0m
            Bounds trimBounds = new Bounds(newVerts.Count > 0 ? newVerts[0] : Vector3.zero, Vector3.zero);
            for (int i = 1; i < newVerts.Count; i++) trimBounds.Encapsulate(newVerts[i]);

            float normScale = trimBounds.size.y > 0.00001f ? (1.0f / trimBounds.size.y) : 1.0f;
            Vector3 center = trimBounds.center;
            for (int i = 0; i < newVerts.Count; i++)
            {
                newVerts[i] = (newVerts[i] - center) * normScale;
            }

            UMesh trimmed = AssetDatabase.LoadAssetAtPath<UMesh>(outputAssetPath);
            bool isNew = trimmed == null;
            if (isNew)
            {
                trimmed = new UMesh();
                trimmed.name = "ScannedHead_Trimmed";
            }
            else
            {
                trimmed.Clear();
            }

            trimmed.indexFormat = newVerts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            trimmed.SetVertices(newVerts);
            if (newNormals != null) trimmed.SetNormals(newNormals);
            if (newUvs != null) trimmed.SetUVs(0, newUvs);
            trimmed.SetTriangles(keptTris, 0);
            if (newNormals == null) trimmed.RecalculateNormals();
            trimmed.RecalculateTangents();
            trimmed.RecalculateBounds();

            if (isNew)
            {
                AssetDatabase.CreateAsset(trimmed, outputAssetPath);
            }
            else
            {
                EditorUtility.SetDirty(trimmed);
            }
            AssetDatabase.SaveAssets();

            Debug.Log($"[ScannedHeadTrimmer] Saved {outputAssetPath}: verts={newVerts.Count} (from {srcVerts.Length}), tris={keptTris.Count / 3} (from {srcTris.Length / 3}), keepTop={keepTopFraction:P0}, level={levelEuler}, backSlope={extraBackNeckSlope:F2}, sideTrim={lowerSideTrimFactor:F2}, size={trimmed.bounds.size}");
            return trimmed;
        }

        private static List<int> FilterLargestConnectedComponent(List<int> tris, int totalVertexCount)
        {
            int triCount = tris.Count / 3;
            List<int>[] vertToTris = new List<int>[totalVertexCount];
            for (int t = 0; t < triCount; t++)
            {
                int baseIdx = t * 3;
                for (int k = 0; k < 3; k++)
                {
                    int v = tris[baseIdx + k];
                    if (vertToTris[v] == null) vertToTris[v] = new List<int>(6);
                    vertToTris[v].Add(t);
                }
            }

            bool[] visited = new bool[triCount];
            List<int> bestComponent = new List<int>();
            List<int> currentComponent = new List<int>();
            Queue<int> queue = new Queue<int>();

            for (int t = 0; t < triCount; t++)
            {
                if (visited[t]) continue;
                visited[t] = true;
                currentComponent.Clear();
                queue.Enqueue(t);

                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    currentComponent.Add(cur);
                    int baseIdx = cur * 3;
                    for (int k = 0; k < 3; k++)
                    {
                        List<int> neighbors = vertToTris[tris[baseIdx + k]];
                        if (neighbors == null) continue;
                        for (int n = 0; n < neighbors.Count; n++)
                        {
                            int nt = neighbors[n];
                            if (!visited[nt])
                            {
                                visited[nt] = true;
                                queue.Enqueue(nt);
                            }
                        }
                    }
                }

                if (currentComponent.Count > bestComponent.Count)
                {
                    bestComponent.Clear();
                    bestComponent.AddRange(currentComponent);
                }
            }

            List<int> filtered = new List<int>(bestComponent.Count * 3);
            for (int i = 0; i < bestComponent.Count; i++)
            {
                int baseIdx = bestComponent[i] * 3;
                filtered.Add(tris[baseIdx]);
                filtered.Add(tris[baseIdx + 1]);
                filtered.Add(tris[baseIdx + 2]);
            }
            return filtered;
        }

        private static int RemapVertex(
            int oldIdx, int[] oldToNew,
            Vector3[] verts, Vector3[] normals, Vector2[] uvs,
            List<Vector3> outVerts, List<Vector3> outNormals, List<Vector2> outUvs)
        {
            int idx = oldToNew[oldIdx];
            if (idx >= 0) return idx;

            idx = outVerts.Count;
            oldToNew[oldIdx] = idx;
            outVerts.Add(verts[oldIdx]);
            if (outNormals != null && normals != null) outNormals.Add(normals[oldIdx]);
            if (outUvs != null && uvs != null) outUvs.Add(uvs[oldIdx]);
            return idx;
        }

        private static UMesh LoadFirstMesh(string assetPath)
        {
            UMesh direct = AssetDatabase.LoadAssetAtPath<UMesh>(assetPath);
            if (direct != null) return direct;
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is UMesh m) return m;
            }
            return null;
        }
    }
}
