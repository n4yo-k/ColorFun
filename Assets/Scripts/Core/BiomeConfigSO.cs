using UnityEngine;

namespace ColorFun.Core
{
    [CreateAssetMenu(fileName = "BiomeConfig", menuName = "ColorFun/MVP/Biome Config")]
    public class BiomeConfigSO : ScriptableObject
    {
        [Header("Identidad del Bioma")]
        public BiomeType biomeType = BiomeType.Lava;
        public string biomeDisplayName = "Volcán de Lava";

        [Header("Físicas de Movimiento (NetworkCharacterController)")]
        [Tooltip("Desaceleración en suelo. Alto = control seco (Lava). Bajo = deslizamiento (Hielo).")]
        public float groundDeceleration = 25f;
        public float groundAcceleration = 45f;

        [Header("Visuales y Peligro (Modular FBX/Materiales)")]
        public Material hazardPitMaterial;
        public Color fogColor = new Color(0.25f, 0.08f, 0.03f);
        public float fogDensity = 0.015f;

        [Header("Prefabs Visuales de Power-Ups según Bioma (Opcionales)")]
        public GameObject blowerVisualPrefab;
        public GameObject hammerVisualPrefab;
        public GameObject slimeVisualPrefab;
    }
}
