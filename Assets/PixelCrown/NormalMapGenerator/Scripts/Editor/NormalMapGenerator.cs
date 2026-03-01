using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PixelCrown
{
    public class NormalMapGenerator : EditorWindow
    {
        private string sourceFolderPath = "Assets";
        private List<string> pngFiles = new List<string>();
        private List<int> selectedIndices = new List<int>();
        private float blurShapeForce = 5.0f;
        private int blurShapePasses = 5;
        private float blurDetailsForce = 0.1f;
        private float detailsAmount = 0.5f;
        private float maskBorderWidth = 1f;
        private bool getFilesRecursively = false;
        private bool excludeProcessedImages = true;

        private bool saveAlphaImages = false;
        private bool saveBlurredShapeImages = false;
        private bool saveDetailsImages = false;
        private bool saveHeightMapImages = true;
        private bool saveNormalMapImages = false;
        private bool saveMaskMapImages = false;
        private bool createMaterial = false;

        private List<Texture2D> originalThumbnails = new List<Texture2D>();
        private List<Texture2D> alphaThumbnails = new List<Texture2D>();
        private List<Texture2D> blurThumbnails = new List<Texture2D>();
        private List<Texture2D> detailsThumbnails = new List<Texture2D>();
        private List<Texture2D> heightMapThumbnails = new List<Texture2D>();
        private List<Texture2D> normalMapThumbnails = new List<Texture2D>();
        private List<Texture2D> maskMapThumbnails = new List<Texture2D>();

        private Vector2 scrollPosition;

        [MenuItem("Window/Normal Map Generator")]
        public static void ShowWindow()
        {
            GetWindow<NormalMapGenerator>("Normal Map Generator");
        }

        private void OnGUI()
        {
            GUILayout.Space(10);

            // UI for selecting source folder
            EditorGUILayout.BeginVertical();
            GUILayout.Label("Select Source Folder", EditorStyles.boldLabel);
            GUILayout.Space(10); // Space after the label
            getFilesRecursively = EditorGUILayout.ToggleLeft("Get files recursively", getFilesRecursively);
            excludeProcessedImages = EditorGUILayout.ToggleLeft("Exclude processed images", excludeProcessedImages);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace(); // Add space to center the buttons

            // Select Source Folder button
            if (GUILayout.Button((sourceFolderPath == "" ? "Select Source Folder" : "Selected folder: " + sourceFolderPath), GUILayout.Width(300), GUILayout.Height(32)))
            {
                sourceFolderPath = EditorUtility.OpenFolderPanel("Select Source Folder", sourceFolderPath, "");
                if (sourceFolderPath.StartsWith(Application.dataPath))
                {
                    sourceFolderPath = "Assets" + sourceFolderPath.Substring(Application.dataPath.Length);
                }
                LoadPngFiles();
            }

            GUILayout.FlexibleSpace(); // Add space to center the buttons

            // Refresh PNG list button
            if (GUILayout.Button("Refresh PNG list", GUILayout.Width(300), GUILayout.Height(32)))
            {
                if (!string.IsNullOrEmpty(sourceFolderPath) && Directory.Exists(sourceFolderPath))
                {
                    LoadPngFiles();
                }
                else
                {
                    Debug.LogError("Invalid source folder path.");
                }
            }

            GUILayout.FlexibleSpace(); // Add space to center the buttons
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(16);

            // UI for selecting PNG files to process
            int countSelected = 0;
            if (pngFiles.Count > 0)
            {
                GUILayout.Label("Select PNG Files to Process", EditorStyles.boldLabel);
                GUILayout.Space(10);
                scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.Height(150));

                // Split the files into columns
                int columns = Mathf.Min(3, (int)Mathf.Ceil(pngFiles.Count / 10.0f)); // Adjust the number of columns as needed
                int rows = Mathf.CeilToInt(pngFiles.Count / (float)columns);

                for (int row = 0; row < rows; row++)
                {
                    EditorGUILayout.BeginHorizontal();
                    for (int col = 0; col < columns; col++)
                    {
                        int index = row + col * rows;
                        if (index < pngFiles.Count)
                        {
                            bool isSelected = selectedIndices.Contains(index);
                            bool newIsSelected = EditorGUILayout.ToggleLeft(Path.GetFileName(pngFiles[index]), isSelected, GUILayout.Width(200));
                            if (isSelected && newIsSelected)
                            {
                                countSelected++;
                            }
                            if (newIsSelected != isSelected)
                            {
                                if (newIsSelected)
                                {
                                    selectedIndices.Add(index);
                                }
                                else
                                {
                                    selectedIndices.Remove(index);
                                }
                            }
                        }
                    }
                    EditorGUILayout.EndHorizontal();
                }

                EditorGUILayout.EndScrollView();
                GUILayout.Space(16);
            }

            if (pngFiles.Count > 0 && countSelected > 0)
            {
                // UI for generation parameters
                GUILayout.Label("Generation Parameters", EditorStyles.boldLabel);
                GUILayout.Space(10);
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label("Blur shape force", GUILayout.Width(200));
                blurShapeForce = EditorGUILayout.Slider(blurShapeForce, 0.0f, 20.0f);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label("Number of blur shape passes", GUILayout.Width(200));
                blurShapePasses = EditorGUILayout.IntSlider(blurShapePasses, 1, 50);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label("Blur details force", GUILayout.Width(200)); // Changed label to "Blur details force"
                blurDetailsForce = EditorGUILayout.Slider(blurDetailsForce, 0.0f, 20.0f);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label("Details amount", GUILayout.Width(200));
                detailsAmount = EditorGUILayout.Slider(detailsAmount, 0.0f, 2.0f);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label("Mask border width", GUILayout.Width(200));
                maskBorderWidth = EditorGUILayout.Slider(maskBorderWidth, 0.0f, 50.0f);
                EditorGUILayout.EndHorizontal();
                saveAlphaImages = EditorGUILayout.ToggleLeft("Save alpha images", saveAlphaImages);
                saveBlurredShapeImages = EditorGUILayout.ToggleLeft("Save blurred shape images", saveBlurredShapeImages);
                saveDetailsImages = EditorGUILayout.ToggleLeft("Save detail images", saveDetailsImages);
                saveHeightMapImages = EditorGUILayout.ToggleLeft("Save height map images", saveHeightMapImages);
                saveNormalMapImages = EditorGUILayout.ToggleLeft("Save normal map images", saveNormalMapImages);
                saveMaskMapImages = EditorGUILayout.ToggleLeft("Save mask map images", saveMaskMapImages);
                createMaterial = EditorGUILayout.ToggleLeft("Create material from Sprite-Lit-Default", createMaterial);
                GUILayout.Space(16);

                // Button to process selected PNG files
                if (GUILayout.Button("Process Selected PNG Files"))
                {
                    ProcessSelectedPngFiles();
                }

                GUILayout.Space(16);

                // Display processed image thumbnails
                if (originalThumbnails.Count > 0)
                {
                    GUILayout.Label("Processed Image Thumbnails", EditorStyles.boldLabel);
                    for (int i = 0; i < originalThumbnails.Count; i++)
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label(originalThumbnails[i], GUILayout.Width(70), GUILayout.Height(70));
                        GUILayout.Label(alphaThumbnails[i], GUILayout.Width(70), GUILayout.Height(70));
                        GUILayout.Label(blurThumbnails[i], GUILayout.Width(70), GUILayout.Height(70));
                        GUILayout.Label(detailsThumbnails[i], GUILayout.Width(70), GUILayout.Height(70));
                        GUILayout.Label(heightMapThumbnails[i], GUILayout.Width(70), GUILayout.Height(70));
                        GUILayout.Label(normalMapThumbnails[i], GUILayout.Width(70), GUILayout.Height(70));
                        GUILayout.Label(maskMapThumbnails[i], GUILayout.Width(70), GUILayout.Height(70));
                        GUILayout.EndHorizontal();
                    }
                }
            }

            EditorGUILayout.EndVertical();
        }


        private void LoadPngFiles()
        {
            pngFiles.Clear();
            selectedIndices.Clear();
            originalThumbnails.Clear();
            alphaThumbnails.Clear();
            blurThumbnails.Clear();
            detailsThumbnails.Clear();
            heightMapThumbnails.Clear();
            normalMapThumbnails.Clear();
            maskMapThumbnails.Clear();

            if (Directory.Exists(sourceFolderPath))
            {
                string[] files = Directory.GetFiles(sourceFolderPath, "*.png", getFilesRecursively ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly);
                foreach (string file in files)
                {
                    if (excludeProcessedImages && (file.Contains("_mask") || file.Contains("_blur") || file.Contains("_details") || file.Contains("_height") || file.Contains("_normal")))
                    {
                        continue;
                    }
                    pngFiles.Add(file);
                }
            }
            else
            {
                Debug.LogError("Folder path does not exist: " + sourceFolderPath);
            }
        }

        private void ProcessSelectedPngFiles()
        {
            if (pngFiles.Count == 0)
            {
                Debug.Log("No PNG files found in the source folder.");
                return;
            }

            originalThumbnails.Clear();
            alphaThumbnails.Clear();
            blurThumbnails.Clear();
            detailsThumbnails.Clear();
            heightMapThumbnails.Clear();
            normalMapThumbnails.Clear();
            maskMapThumbnails.Clear();

            foreach (int index in selectedIndices)
            {
                string filePath = pngFiles[index];
                Debug.Log($"Processing: {filePath}");

                Texture2D texture = TextureUtility.LoadTexture(filePath);
                if (texture != null)
                {
                    Texture2D alphaMask = TextureUtility.GenerateAlphaMask(texture);
                    if (saveAlphaImages)
                    {
                        SaveTexture(alphaMask, filePath, "_mask.png");
                    }

                    Texture2D blurredShape = TextureUtility.PerformBlurPasses(alphaMask, texture, blurShapeForce, blurShapePasses);
                    RemoveAlpha(blurredShape);
                    if (saveBlurredShapeImages)
                    {
                        SaveTexture(blurredShape, filePath, "_blur.png");
                    }

                    Texture2D detailsImage = TextureUtility.GenerateDetailsImage(texture, blurDetailsForce);
                    if (saveDetailsImages)
                    {
                        SaveTexture(detailsImage, filePath, "_details.png");
                    }

                    Texture2D heightMapImage = TextureUtility.GenerateHeightMap(blurredShape, detailsImage, detailsAmount);
                    string heightMapPath = "";
                    if (saveHeightMapImages)
                    {
                        heightMapPath = SaveTexture(heightMapImage, filePath, "_height.png");
                    }

                    Texture2D normalMapImage = TextureUtility.GenerateNormalMap(heightMapImage);
                    string normalMapPath = "";
                    if (saveNormalMapImages)
                    {
                        normalMapPath = SaveTexture(normalMapImage, filePath, "_normal.png");
                    }

                    Texture2D maskMapImage = TextureUtility.GenerateMaskMap(heightMapImage, maskBorderWidth, 0.1f);
                    string maskMapPath = "";
                    if (saveMaskMapImages)
                    {
                        maskMapPath = SaveTexture(maskMapImage, filePath, "_mask.png");
                    }

                    originalThumbnails.Add(CreateThumbnail(texture));
                    alphaThumbnails.Add(CreateThumbnail(alphaMask));
                    blurThumbnails.Add(CreateThumbnail(blurredShape));
                    detailsThumbnails.Add(CreateThumbnail(detailsImage));
                    heightMapThumbnails.Add(CreateThumbnail(heightMapImage));
                    normalMapThumbnails.Add(CreateThumbnail(normalMapImage));
                    maskMapThumbnails.Add(CreateThumbnail(maskMapImage));

                    DestroyImmediate(texture);
                    DestroyImmediate(alphaMask);
                    DestroyImmediate(blurredShape);
                    DestroyImmediate(detailsImage);
                    DestroyImmediate(heightMapImage);
                    DestroyImmediate(normalMapImage);
                    DestroyImmediate(maskMapImage);

                    AssetDatabase.Refresh();

                    if (saveNormalMapImages)
                    {
                        SetImportSettingsToNormalMap(normalMapPath, false);
                    }
                    if (saveHeightMapImages)
                    {
                        SetImportSettingsToNormalMap(heightMapPath, true);
                    }
                    if (saveMaskMapImages)
                    {
                        // SetImportSettingsToNormalMap(heightMapPath, true);
                    }
                    if (createMaterial && (normalMapPath != "" || heightMapPath != ""))
                    {
                        CreateMaterial(filePath, normalMapPath != "" ? normalMapPath : heightMapPath);
                    }
                }
            }

            AssetDatabase.Refresh();
        }

        private void RemoveAlpha(Texture2D texture)
        {
            for (int y = 0; y < texture.height; y++)
            {
                for (int x = 0; x < texture.width; x++)
                {
                    Color color = texture.GetPixel(x, y);
                    texture.SetPixel(x, y, new Color(color.r, color.g, color.b, 1.0f));
                }
            }

            texture.Apply();
        }

        private Texture2D CreateThumbnail(Texture2D original)
        {
            Texture2D thumbnail = new Texture2D(original.width, original.height, TextureFormat.RGBA32, false);
            thumbnail.SetPixels(original.GetPixels());
            thumbnail.Apply();
            return thumbnail;
        }

        private string SaveTexture(Texture2D texture, string originalPath, string suffix)
        {
            byte[] bytes = texture.EncodeToPNG();
            string directory = Path.GetDirectoryName(originalPath);
            string filename = Path.GetFileNameWithoutExtension(originalPath) + suffix;
            string fullPath = Path.Combine(directory, filename);

            File.WriteAllBytes(fullPath, bytes);
            Debug.Log($"Saved: {fullPath}");

            return fullPath;
        }

        private void SetImportSettingsToNormalMap(string assetPath, bool createFromGrayScale)
        {
            AssetImporter importer = AssetImporter.GetAtPath(assetPath);
            if (importer is TextureImporter textureImporter)
            {
                textureImporter.textureType = TextureImporterType.NormalMap;
                textureImporter.convertToNormalmap = createFromGrayScale;
                if (createFromGrayScale)
                {
                    textureImporter.alphaSource = TextureImporterAlphaSource.FromGrayScale;
                }
                else
                {
                    textureImporter.alphaSource = TextureImporterAlphaSource.None;
                }
                textureImporter.textureShape = TextureImporterShape.Texture2D;
                textureImporter.mipmapEnabled = createFromGrayScale;
                textureImporter.SaveAndReimport();
            }
        }

        private void CreateMaterial(string originalTexturePath, string normalMapPath)
        {
            // Load the original texture importer
            TextureImporter originalImporter = AssetImporter.GetAtPath(originalTexturePath) as TextureImporter;
            if (originalImporter != null)
            {
                // Load the original texture
                Texture2D originalTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(originalTexturePath);

                // Load the normal map texture
                Texture2D normalMap = AssetDatabase.LoadAssetAtPath<Texture2D>(normalMapPath);

                // Check if the original texture and normal map were loaded correctly
                if (originalTexture == null)
                {
                    Debug.LogError("Original texture not found: " + originalTexturePath);
                    return;
                }

                if (normalMap == null)
                {
                    Debug.LogError("Normal map texture not found: " + normalMapPath);
                    return;
                }

                // Check if the original texture has a material
                string materialPath = Path.ChangeExtension(originalTexturePath, ".mat");
                Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);

                if (material == null)
                {
                    // If no material exists, create a new one with Lit Sprite shader
                    material = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default"));
                    AssetDatabase.CreateAsset(material, materialPath);
                }

                // Set the diffuse texture (main texture) and the normal map on the material
                material.SetTexture("_MainTex", originalTexture);
                material.SetTexture("_NormalMap", normalMap);

                // Ensure the material is updated in the database
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssets();
            }
        }

    }

}
