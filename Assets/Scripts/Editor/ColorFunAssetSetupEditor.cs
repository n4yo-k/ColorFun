using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using ColorFun.Grid;

namespace ColorFun.Editor
{
    public static class ColorFunAssetSetupEditor
    {
        private const string MaterialsFolder = "Assets/Materials";
        private const string VisualsFolder = "Assets/Prefabs/Visuals";
        private const string UrpLitShaderName = "Universal Render Pipeline/Lit";

        private static readonly string[] AssetCategories =
        {
            "quantumgateway",
            "blaster",
            "hammer",
            "venom",
            "frostisland"
        };

        [MenuItem("Tools/ColorFun/Generar Materiales URP y Prefabs")]
        private static void GenerateMaterialsAndPrefabs()
        {
            Shader shader = Shader.Find(UrpLitShaderName);
            if (shader == null)
            {
                Debug.LogError($"No se encontró el shader '{UrpLitShaderName}'. Verifica que URP esté instalado y configurado.");
                return;
            }

            EnsureFolder(MaterialsFolder);
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(VisualsFolder);

            int generated = 0;
            foreach (string category in AssetCategories)
            {
                if (TryGenerateAssets(category, shader))
                {
                    generated++;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"ColorFun: se generaron o actualizaron {generated} de {AssetCategories.Length} materiales y prefabs visuales.");
        }

        private static bool TryGenerateAssets(string category, Shader shader)
        {
            string sourceFolder = $"Assets/3dDesign/{category}";
            if (!AssetDatabase.IsValidFolder(sourceFolder))
            {
                Debug.LogError($"No existe la carpeta de modelos requerida: {sourceFolder}");
                return false;
            }

            GameObject model = FindFbxModel(sourceFolder);
            if (model == null)
            {
                Debug.LogError($"No se encontró ningún archivo FBX en {sourceFolder}.");
                return false;
            }

            List<Texture2D> textures = FindTextures(sourceFolder);
            Material material = CreateMaterial(category, textures, shader);
            if (material == null)
            {
                return false;
            }

            string prefabPath = $"{VisualsFolder}/{category}_Visual.prefab";
            GameObject instance = PrefabUtility.InstantiatePrefab(model) as GameObject;
            if (instance == null)
            {
                Debug.LogError($"No se pudo instanciar el modelo {AssetDatabase.GetAssetPath(model)}.");
                return false;
            }

            try
            {
                instance.name = $"{category}_Visual";
                AssignMaterial(instance, material);

                if (category == "quantumgateway" && !ConfigureTilePrefab(instance))
                {
                    return false;
                }

                bool success;
                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath, out success);
                if (!success)
                {
                    Debug.LogError($"No se pudo guardar el prefab en {prefabPath}.");
                    return false;
                }

                return true;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static GameObject FindFbxModel(string sourceFolder)
        {
            string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { sourceFolder });
            Array.Sort(modelGuids, StringComparer.Ordinal);

            for (int i = 0; i < modelGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
                if (string.Equals(Path.GetExtension(path), ".fbx", StringComparison.OrdinalIgnoreCase))
                {
                    return AssetDatabase.LoadAssetAtPath<GameObject>(path);
                }
            }

            return null;
        }

        private static List<Texture2D> FindTextures(string sourceFolder)
        {
            string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { sourceFolder });
            Array.Sort(textureGuids, StringComparer.Ordinal);

            List<Texture2D> textures = new List<Texture2D>();
            for (int i = 0; i < textureGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(textureGuids[i]);
                string extension = Path.GetExtension(path);
                if (!string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture != null)
                {
                    textures.Add(texture);
                }
            }

            return textures;
        }

        private static Material CreateMaterial(string category, List<Texture2D> textures, Shader shader)
        {
            string materialPath = $"{MaterialsFolder}/Mat_{category}_URP.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            else
            {
                material.shader = shader;
            }

            Texture2D baseTexture = FindTextureByName(textures, "albedo", "basecolor", "base_color", "diffuse");
            if (baseTexture == null)
            {
                for (int i = 0; i < textures.Count; i++)
                {
                    string name = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(textures[i]));
                    if (name.IndexOf("normal", StringComparison.OrdinalIgnoreCase) < 0 &&
                        name.IndexOf("metallic", StringComparison.OrdinalIgnoreCase) < 0 &&
                        name.IndexOf("roughness", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        baseTexture = textures[i];
                        break;
                    }
                }
            }

            Texture2D normalTexture = FindTextureByName(textures, "normal");
            Texture2D metallicTexture = FindTextureByName(textures, "metallic");
            if (metallicTexture == null)
            {
                metallicTexture = FindTextureByName(textures, "roughness");
            }

            if (baseTexture != null)
            {
                material.SetTexture("_BaseMap", baseTexture);
            }

            if (normalTexture != null)
            {
                ConfigureNormalMap(normalTexture);
                material.SetTexture("_BumpMap", normalTexture);
                material.EnableKeyword("_NORMALMAP");
            }

            if (metallicTexture != null)
            {
                material.SetTexture("_MetallicGlossMap", metallicTexture);
                material.EnableKeyword("_METALLICGLOSSMAP");
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        private static Texture2D FindTextureByName(List<Texture2D> textures, params string[] keywords)
        {
            for (int i = 0; i < textures.Count; i++)
            {
                string name = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(textures[i]));
                for (int keywordIndex = 0; keywordIndex < keywords.Length; keywordIndex++)
                {
                    if (name.IndexOf(keywords[keywordIndex], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return textures[i];
                    }
                }
            }

            return null;
        }

        private static void ConfigureNormalMap(Texture2D texture)
        {
            string path = AssetDatabase.GetAssetPath(texture);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null || importer.textureType == TextureImporterType.NormalMap)
            {
                return;
            }

            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }

        private static void AssignMaterial(GameObject root, Material material)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Debug.LogWarning($"El modelo '{root.name}' no contiene Renderer.");
                return;
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] materials = renderers[i].sharedMaterials;
                if (materials.Length == 0)
                {
                    renderers[i].sharedMaterial = material;
                    continue;
                }

                for (int slot = 0; slot < materials.Length; slot++)
                {
                    materials[slot] = material;
                }

                renderers[i].sharedMaterials = materials;
            }
        }

        private static bool ConfigureTilePrefab(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Debug.LogError("El modelo quantumgateway no contiene Renderer; no se puede normalizar su tamaño.");
                return false;
            }

            Bounds bounds = GetCombinedBounds(renderers);
            Vector3 currentSize = bounds.size;
            if (currentSize.x <= Mathf.Epsilon || currentSize.y <= Mathf.Epsilon || currentSize.z <= Mathf.Epsilon)
            {
                Debug.LogError("El modelo quantumgateway tiene dimensiones inválidas; no se pudo normalizar.");
                return false;
            }

            Vector3 targetSize = new Vector3(4.2f, 0.3f, 4.2f);
            Vector3 multiplier = new Vector3(
                targetSize.x / currentSize.x,
                targetSize.y / currentSize.y,
                targetSize.z / currentSize.z);
            root.transform.localScale = Vector3.Scale(root.transform.localScale, multiplier);

            Collider[] existingColliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < existingColliders.Length; i++)
            {
                UnityEngine.Object.DestroyImmediate(existingColliders[i]);
            }

            Bounds normalizedBounds = GetCombinedBounds(renderers);
            BoxCollider boxCollider = root.AddComponent<BoxCollider>();
            Vector3 scale = root.transform.lossyScale;
            boxCollider.size = new Vector3(
                targetSize.x / Mathf.Abs(scale.x),
                targetSize.y / Mathf.Abs(scale.y),
                targetSize.z / Mathf.Abs(scale.z));
            boxCollider.center = root.transform.InverseTransformPoint(normalizedBounds.center);

            if (root.GetComponent<TileController>() == null)
            {
                root.AddComponent<TileController>();
            }

            return true;
        }

        private static Bounds GetCombinedBounds(Renderer[] renderers)
        {
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return bounds;
        }

        private static void EnsureFolder(string folderPath)
        {
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }
    }
}
