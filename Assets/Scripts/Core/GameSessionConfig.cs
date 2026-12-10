using System;
using UnityEngine;

namespace ColorFun.Core
{
    public static class GameSessionConfig
    {
        public static bool IsMultiplayer { get; set; } = false;
        public static bool IsHost { get; set; } = true;
        public static bool IsAudioMuted { get; set; }
        public const int DefaultCharacterIndex = 0;
        public static int SelectedCharacterIndex { get; set; } = DefaultCharacterIndex;
        public static int SelectedMapIndex { get; set; } = 0;
        public static string RoomName { get; set; } = "ColorFunRoom";

        public static readonly string[] CharacterNames =
        {
            "Aqua", "Denia", "Mel", "PR"
        };

        public static readonly string[] MapNames =
        {
            "Lava", "Ice", "Acid", "Electric", "Trampoline",
            "CyberSweepers", "Abyss", "WindStorm", "NeonDisco", "FloatingIslands"
        };

        public static int NormalizeCharacterIndex(int index)
        {
            return index >= 0 && index < CharacterNames.Length
                ? index
                : DefaultCharacterIndex;
        }

        public static int FindCharacterIndex(string characterName)
        {
            if (string.IsNullOrWhiteSpace(characterName)) return -1;

            for (int i = 0; i < CharacterNames.Length; i++)
            {
                if (string.Equals(CharacterNames[i], characterName, StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return -1;
        }
    }
}
