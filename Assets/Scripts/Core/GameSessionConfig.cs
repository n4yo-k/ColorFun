using UnityEngine;

namespace ColorFun.Core
{
    public static class GameSessionConfig
    {
        public static bool IsMultiplayer { get; set; } = false;
        public static int SelectedCharacterIndex { get; set; } = 0;
        public static int SelectedMapIndex { get; set; } = 0;
        public static string RoomName { get; set; } = "ColorFunRoom";

        public static readonly string[] CharacterNames =
        {
            "Aqua", "Dollie", "GiDoll", "Lana", "Mel"
        };

        public static readonly string[] MapNames =
        {
            "Lava", "Ice", "Acid", "Electric", "Trampoline",
            "CyberSweepers", "Abyss", "WindStorm", "NeonDisco", "FloatingIslands"
        };
    }
}
