namespace ColorFun.Grid
{
    /// <summary>
    /// Tipos de superficies y mecánicas especiales que pueden tener las baldosas individuales.
    /// </summary>
    public enum TileSurfaceType : byte
    {
        Normal = 0,         // Baldosa de color estándar con mecánicas de colapso habituales
        Ice = 1,            // Inercia extrema, sin fricción, derrapes y colisiones tipo curling
        Trampoline = 2,     // Rebote elástico vertical masivo al pisarla
        ElectricGrid = 3,   // Malla electrificada por intervalos: parpadea en rojo y expulsa por los aires
        Slime = 4           // Charco viscoso que desacelera al jugador en un 80%
    }
}
