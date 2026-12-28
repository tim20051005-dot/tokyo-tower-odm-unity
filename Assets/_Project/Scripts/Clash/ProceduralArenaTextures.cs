using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
using System.IO;
#endif

namespace Project.Clash
{
    public static class ProceduralArenaTextures
    {
        public const string MaterialsFolder = "Assets/_Project/Materials/Arena";

#if UNITY_EDITOR
        public static void GenerateAllArenaMaterials(
            out Material stoneBrickMat,
            out Material arenaGroundMat,
            out Material weatheredWoodMat,
            out Material arenaWaterMat)
        {
            EnsureFolder("Assets/_Project", "Materials");
            EnsureFolder("Assets/_Project/Materials", "Arena");

            Shader hdrpLit = Shader.Find("HDRP/Lit");

            // 1. Stone Brick
            GenerateStoneBrickTextures(256, out Texture2D stoneAlb, out Texture2D stoneNrm, out Texture2D stoneMask);
            stoneBrickMat = CreateOrUpdateLitMat(
                $"{MaterialsFolder}/Mat_StoneBrick.mat", hdrpLit,
                stoneAlb, stoneNrm, stoneMask,
                Color.white, 1.35f, new Vector2(2f, 2f)
            );

            // 2. Arena Ground (Turf + Mottled Soil + Subtle Flagstone)
            GenerateArenaGroundTextures(256, out Texture2D groundAlb, out Texture2D groundNrm, out Texture2D groundMask);
            arenaGroundMat = CreateOrUpdateLitMat(
                $"{MaterialsFolder}/Mat_ArenaGround.mat", hdrpLit,
                groundAlb, groundNrm, groundMask,
                Color.white, 0.9f, new Vector2(5f, 8f)
            );

            // 3. Weathered Wood
            GenerateWeatheredWoodTextures(256, out Texture2D woodAlb, out Texture2D woodNrm, out Texture2D woodMask);
            weatheredWoodMat = CreateOrUpdateLitMat(
                $"{MaterialsFolder}/Mat_WeatheredWood.mat", hdrpLit,
                woodAlb, woodNrm, woodMask,
                Color.white, 1.2f, new Vector2(1f, 1f)
            );

            // 4. Reflective Flowing Water
            Texture2D waterNrm = GenerateWaterNormalTexture(256);
            arenaWaterMat = CreateOrUpdateWaterMat($"{MaterialsFolder}/Mat_ArenaWater.mat", hdrpLit, waterNrm);

            AssetDatabase.SaveAssets();
        }

        private static void GenerateStoneBrickTextures(int size, out Texture2D albedo, out Texture2D normal, out Texture2D mask)
        {
            float[,] height = new float[size, size];
            Color[] albPixels = new Color[size * size];
            Color[] maskPixels = new Color[size * size];

            int rows = 6;
            int cols = 4;

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                int row = Mathf.FloorToInt(v * rows);
                float rowFrac = (v * rows) - row;
                float xOffset = (row % 2 == 0) ? 0f : 0.5f;

                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float shiftedU = (u * cols + xOffset) % cols;
                    int col = Mathf.FloorToInt(shiftedU);
                    float colFrac = shiftedU - col;

                    bool isMortar = rowFrac < 0.08f || rowFrac > 0.92f || colFrac < 0.05f || colFrac > 0.95f;
                    float brickHash = Mathf.PerlinNoise(col * 3.17f + row * 7.31f, row * 5.23f);
                    float grain = Mathf.PerlinNoise(u * 18f, v * 18f) * 0.5f + Mathf.PerlinNoise(u * 42f, v * 42f) * 0.5f;

                    float h = isMortar ? 0.12f : (0.62f + grain * 0.28f + brickHash * 0.10f);
                    height[x, y] = h;

                    float shade = isMortar ? 0.20f : Mathf.Lerp(0.32f, 0.52f, brickHash * 0.6f + grain * 0.4f);
                    Color c = new Color(shade * 1.02f, shade * 0.99f, shade * 0.94f, 1f);
                    albPixels[y * size + x] = c;

                    // HDRP MaskMap: R=Metallic, G=AO, B=Detail, A=Smoothness
                    float ao = isMortar ? 0.35f : 0.92f;
                    float smooth = isMortar ? 0.10f : Mathf.Lerp(0.18f, 0.34f, grain);
                    maskPixels[y * size + x] = new Color(0.02f, ao, 0f, smooth);
                }
            }

            albedo = SaveTextureAsset($"{MaterialsFolder}/Tex_StoneBrick_Albedo.png", size, albPixels, false, true);
            normal = SaveNormalFromHeight($"{MaterialsFolder}/Tex_StoneBrick_Normal.png", size, height, 4.5f);
            mask = SaveTextureAsset($"{MaterialsFolder}/Tex_StoneBrick_Mask.png", size, maskPixels, false, false);
        }

        private static void GenerateArenaGroundTextures(int size, out Texture2D albedo, out Texture2D normal, out Texture2D mask)
        {
            float[,] height = new float[size, size];
            Color[] albPixels = new Color[size * size];
            Color[] maskPixels = new Color[size * size];

            Color turfDark = new Color(0.16f, 0.30f, 0.13f, 1f);
            Color turfLight = new Color(0.24f, 0.42f, 0.18f, 1f);
            Color dirtCol = new Color(0.26f, 0.22f, 0.16f, 1f);
            Color flagstoneCol = new Color(0.30f, 0.31f, 0.29f, 1f);

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float macro = Mathf.PerlinNoise(u * 6f, v * 6f);
                    float fine = Mathf.PerlinNoise(u * 28f, v * 28f);
                    float dirtMask = Mathf.SmoothStep(0.55f, 0.80f, Mathf.PerlinNoise(u * 9f + 4.1f, v * 9f + 2.3f));

                    // Subtle weathered stone tile grid peeking through turf
                    float gx = Mathf.Abs(((u * 4f) % 1f) - 0.5f);
                    float gy = Mathf.Abs(((v * 4f) % 1f) - 0.5f);
                    bool tileSeam = gx > 0.46f || gy > 0.46f;
                    float stonePatch = Mathf.SmoothStep(0.66f, 0.78f, Mathf.PerlinNoise(u * 5f + 11f, v * 5f + 7f));

                    Color baseCol = Color.Lerp(turfDark, turfLight, macro * 0.65f + fine * 0.35f);
                    baseCol = Color.Lerp(baseCol, dirtCol, dirtMask * 0.55f);
                    baseCol = Color.Lerp(baseCol, flagstoneCol, stonePatch * 0.45f);
                    if (tileSeam && stonePatch > 0.25f) baseCol *= 0.72f;

                    albPixels[y * size + x] = baseCol;
                    height[x, y] = (tileSeam && stonePatch > 0.25f) ? 0.25f : (0.5f + fine * 0.35f + stonePatch * 0.12f);

                    float smooth = Mathf.Lerp(0.12f, 0.28f, stonePatch * 0.6f + dirtMask * 0.2f);
                    maskPixels[y * size + x] = new Color(0f, tileSeam ? 0.65f : 0.92f, 0f, smooth);
                }
            }

            albedo = SaveTextureAsset($"{MaterialsFolder}/Tex_ArenaGround_Albedo.png", size, albPixels, false, true);
            normal = SaveNormalFromHeight($"{MaterialsFolder}/Tex_ArenaGround_Normal.png", size, height, 2.8f);
            mask = SaveTextureAsset($"{MaterialsFolder}/Tex_ArenaGround_Mask.png", size, maskPixels, false, false);
        }

        private static void GenerateWeatheredWoodTextures(int size, out Texture2D albedo, out Texture2D normal, out Texture2D mask)
        {
            float[,] height = new float[size, size];
            Color[] albPixels = new Color[size * size];
            Color[] maskPixels = new Color[size * size];

            int planks = 5;
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                int plankIdx = Mathf.FloorToInt(v * planks);
                float plankFrac = (v * planks) - plankIdx;
                bool seam = plankFrac < 0.06f || plankFrac > 0.94f;
                float plankTint = Mathf.PerlinNoise(plankIdx * 4.7f, 1.9f);

                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float grain = Mathf.PerlinNoise(u * 5f + plankIdx * 2.3f, v * 48f);
                    float fine = Mathf.PerlinNoise(u * 22f, v * 80f);

                    float h = seam ? 0.10f : (0.58f + grain * 0.30f + fine * 0.12f);
                    height[x, y] = h;

                    float shade = seam ? 0.12f : Mathf.Lerp(0.24f, 0.44f, grain * 0.65f + plankTint * 0.35f);
                    albPixels[y * size + x] = new Color(shade * 1.15f, shade * 0.78f, shade * 0.48f, 1f);
                    maskPixels[y * size + x] = new Color(0f, seam ? 0.4f : 0.9f, 0f, seam ? 0.08f : Mathf.Lerp(0.16f, 0.32f, fine));
                }
            }

            albedo = SaveTextureAsset($"{MaterialsFolder}/Tex_WeatheredWood_Albedo.png", size, albPixels, false, true);
            normal = SaveNormalFromHeight($"{MaterialsFolder}/Tex_WeatheredWood_Normal.png", size, height, 3.6f);
            mask = SaveTextureAsset($"{MaterialsFolder}/Tex_WeatheredWood_Mask.png", size, maskPixels, false, false);
        }

        private static Texture2D GenerateWaterNormalTexture(int size)
        {
            float[,] height = new float[size, size];
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    // Seamless periodic wave ripples
                    float w1 = Mathf.Sin((u * 4f + v * 2f) * Mathf.PI * 2f) * 0.35f;
                    float w2 = Mathf.Sin((u * 7f - v * 5f) * Mathf.PI * 2f) * 0.25f;
                    float w3 = Mathf.Cos((u * 11f + v * 9f) * Mathf.PI * 2f) * 0.15f;
                    height[x, y] = 0.5f + (w1 + w2 + w3) * 0.4f;
                }
            }
            return SaveNormalFromHeight($"{MaterialsFolder}/Tex_Water_Normal.png", size, height, 2.2f);
        }

        private static Texture2D SaveNormalFromHeight(string assetPath, int size, float[,] height, float strength)
        {
            Color[] nrmPixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                int yPrev = (y - 1 + size) % size;
                int yNext = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xPrev = (x - 1 + size) % size;
                    int xNext = (x + 1) % size;

                    float dx = (height[xNext, y] - height[xPrev, y]) * strength;
                    float dy = (height[x, yNext] - height[x, yPrev]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    nrmPixels[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            return SaveTextureAsset(assetPath, size, nrmPixels, true, false);
        }

        private static Texture2D SaveTextureAsset(string assetPath, int size, Color[] pixels, bool isNormalMap, bool sRGB)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true, !sRGB);
            tex.SetPixels(pixels);
            tex.Apply();

            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            string fullPath = Path.GetFullPath(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, png);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = sRGB && !isNormalMap;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Material CreateOrUpdateLitMat(
            string path, Shader shader,
            Texture2D albedo, Texture2D normal, Texture2D mask,
            Color tint, float normalScale, Vector2 tiling)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetColor("_BaseColor", tint);
            mat.SetTexture("_BaseColorMap", albedo);
            mat.SetTextureScale("_BaseColorMap", tiling);

            if (normal != null)
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
                mat.SetTexture("_NormalMap", normal);
                mat.SetTextureScale("_NormalMap", tiling);
                mat.SetFloat("_NormalScale", normalScale);
            }

            if (mask != null)
            {
                mat.EnableKeyword("_MASKMAP");
                mat.SetTexture("_MaskMap", mask);
                mat.SetTextureScale("_MaskMap", tiling);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateWaterMat(string path, Shader shader, Texture2D waterNormal)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetFloat("_SurfaceType", 1f);
            mat.SetFloat("_BlendMode", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;

            mat.SetColor("_BaseColor", new Color(0.06f, 0.28f, 0.36f, 0.78f));
            mat.SetFloat("_Smoothness", 0.92f);
            mat.SetFloat("_Metallic", 0.08f);

            if (waterNormal != null)
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
                mat.SetTexture("_NormalMap", waterNormal);
                mat.SetTextureScale("_NormalMap", new Vector2(6f, 1.5f));
                mat.SetFloat("_NormalScale", 0.65f);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }
#endif
    }
}
