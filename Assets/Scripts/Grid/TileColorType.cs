using System;
using UnityEngine;

namespace ColorFun.Grid
{
    public enum TileColorType : byte
    {
        Red = 0,
        Green = 1,
        Blue = 2,
        Yellow = 3,
        Purple = 4,
        Orange = 5,
        Cyan = 6,
        Magenta = 7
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
                TileColorType.Cyan => new Color(0.20f, 0.90f, 0.95f),
                TileColorType.Magenta => new Color(0.95f, 0.20f, 0.75f),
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
                TileColorType.Purple => "PÚRPURA",
                TileColorType.Orange => "NARANJA",
                TileColorType.Cyan => "CIAN",
                TileColorType.Magenta => "MAGENTA",
                _ => "DESCONOCIDO"
            };
        }
    }
}
