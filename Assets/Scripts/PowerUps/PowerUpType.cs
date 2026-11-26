namespace ColorFun.PowerUps
{
    public enum PowerUpType : byte
    {
        None = 0,
        IndustrialBlower = 1,     // Soplador de aire en cono (4m)
        SlimeBomb = 2,            // Charco de slime (-80% vel)
        TileOverrideHack = 3,     // Convierte baldosa en segura (2.2s)
        RepulsorMagnet = 4,       // Repele rivales a 1.5m (4s)
        SpeedFruit = 5,           // +50% velocidad (3.5s)
        SlowdownCannon = 6,       // Proyectil que ralentiza
        GiantBounceHammer = 7,    // Martillo de juguete con onda expansiva
        DisplacementLaser = 8     // Haz continuo con retroceso knockback
    }

    public enum TrapType : byte
    {
        None = 0,
        FakeTileProjector = 1,    // Holograma de baldosa falsa
        BlindingSmokeMine = 2,    // Mina de gas cegador
        SafeTileRevealer = 3      // Visor de baldosa segura
    }
}
