using System;
using UnityEngine;

namespace ColorFun.Core
{
    public enum MatchState : byte
    {
        WaitingForPlayers = 0,
        Telegraphing = 1,
        Scramble = 2,
        Collapse = 3,
        GameOver = 4
    }

    public enum BiomeType : byte
    {
        Lava = 0, // Fricción normal, caída mortal a lava
        Ice = 1   // Baja desaceleración / alta inercia, caída mortal a ácido
    }

    public enum TileColorType : byte
    {
        Red = 0,
        Green = 1,
        Blue = 2,
        Yellow = 3,
        Purple = 4,
        Orange = 5
    }

    public enum PowerUpType : byte
    {
        None = 0,
        IndustrialBlower = 1, // Empuje en cono frontal (2 cargas)
        BounceHammer = 2,     // Onda expansiva circular de corto alcance (1 uso)
        SlimeBomb = 3         // Zona temporal en baldosa con -80% de velocidad (1 uso)
    }

    public static class TileColorExtensions
    {
        public static Color ToColor(this TileColorType colorType)
        {
            return colorType switch
            {
                TileColorType.Red => new Color(0.95f, 0.22f, 0.25f),
                TileColorType.Green => new Color(0.20f, 0.88f, 0.32f),
                TileColorType.Blue => new Color(0.18f, 0.45f, 0.95f),
                TileColorType.Yellow => new Color(0.98f, 0.86f, 0.15f),
                TileColorType.Purple => new Color(0.62f, 0.25f, 0.90f),
                TileColorType.Orange => new Color(0.98f, 0.52f, 0.15f),
                _ => Color.white
            };
        }

        public static string ToDisplayName(this TileColorType colorType)
        {
            return colorType switch
            {
                TileColorType.Red => "ROJO",
                TileColorType.Green => "VERDE",
                TileColorType.Blue => "AZUL",
                TileColorType.Yellow => "AMARILLO",
                TileColorType.Purple => "MORADO",
                TileColorType.Orange => "NARANJA",
                _ => "COLOR"
            };
        }
    }

    [Serializable]
    public struct TileColorVisual
    {
        public TileColorType colorType;
        public string displayName;
        public Color uiColor;
        public Material tileMaterial;
    }
}
