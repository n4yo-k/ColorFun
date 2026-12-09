using UnityEngine;

namespace ColorFun.Maps
{
    public enum MapMechanicType : byte
    {
        Lava = 0,
        Ice = 1,
        Acid = 2,
        ElectricMesh = 3,
        Trampoline = 4,
        AbyssGravity = 5,
        CyberSweepers = 6,
        WindStorm = 7,
        NeonDisco = 8,
        FloatingIslands = 9
    }

    [CreateAssetMenu(fileName = "MapTheme", menuName = "ColorFun/Maps/Map Theme")]
    public sealed class MapThemeData : ScriptableObject
    {
        [Header("Map Identity")]
        public string mapName = "Lava";
        public MapMechanicType specialMechanic = MapMechanicType.Lava;

        [Header("Sky and Fog")]
        public Color skyColor = new Color(0.12f, 0.08f, 0.28f);
        public Color fogColor = new Color(0.045f, 0.025f, 0.12f);
        [Min(0f)] public float fogDensity = 0.012f;
        public Material skyboxMaterial;

        [Header("Lighting and Arena")]
        public Color directionalLightColor = Color.white;
        [Min(0f)] public float directionalLightIntensity = 1.4f;
        [ColorUsage(false, true)] public Color stadiumRingColor = new Color(0.35f, 0.8f, 1f, 1f);
        public Material environmentMaterial;
        public Material hazardMaterial;

        [Header("Gameplay")]
        [Tooltip("Multiplicador aplicado a gravedad del controlador Fusion del jugador.")]
        [Min(0f)] public float gravityMultiplier = 1f;
        [Tooltip("Multiplicador de desaceleración de suelo: más alto da más agarre y más bajo, más deslizamiento.")]
        [Min(0f)] public float frictionMultiplier = 1f;

        [Header("Audio (Optional)")]
        public AudioClip mapStartClip;
    }
}
