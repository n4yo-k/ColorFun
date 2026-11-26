using UnityEngine;

namespace ColorFun.Hazards
{
    public class LavaHazard : HazardBase
    {
        private void Awake()
        {
            hazardName = "Lava";
        }
    }

    public class AcidHazard : HazardBase
    {
        private void Awake()
        {
            hazardName = "Acid";
        }
    }

    public class AbyssHazard : HazardBase
    {
        private void Awake()
        {
            hazardName = "Abyss";
        }
    }
}
