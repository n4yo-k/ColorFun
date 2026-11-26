---
name: photon-fusion-specialist
description: >-
  Especialista en arquitectura de red, sincronización y simulación autoritativa con Photon Fusion 2 (Host Mode) en Unity.
  Estructura componentes NetworkBehaviour, propiedades sincronizadas ([Networked]), NetworkArray, Client-Side Prediction,
  FixedUpdateNetwork(), Render(), Lag Compensation e integración con Character Controller.
---

# Photon Fusion 2 Specialist Skill

Esta skill proporciona las directrices maestras, patrones de arquitectura y reglas de implementación para Photon Fusion 2 en proyectos multijugador competitivos/casuales (Host Mode y Server Mode).

## 1. Topología y Filosofía de Red (Host Mode)

- **Autoridad Estricta del Servidor (Server/Host Authority):**
  - La lógica de juego crítica (estado de baldosas, colapso de casillas, spawn de power-ups, conteo de ectoplasma, eliminaciones y transiciones de ronda) se ejecuta **únicamente** en la máquina con autoridad de estado (`Object.HasStateAuthority`).
  - Ningún cliente decide si una baldosa existe, cuándo cae o si cayó al peligro.
- **Predicción del Cliente (Client-Side Prediction):**
  - El movimiento del jugador local se calcula tanto en el cliente local con autoridad de entrada (`Object.HasInputAuthority`) como en el Host durante `FixedUpdateNetwork()`.
  - Reconciliación automática y fluida sin tirones visuales.
- **Separación de Lógica y Presentación:**
  - `FixedUpdateNetwork()`: Solo simulación matemática, físicas de red, inputs y cambio de estados networked.
  - `Render()`: Interpolación visual, actualización de materiales, partículas, animaciones, SFX y UI.

## 2. Gestión de Propiedades de Red ([Networked])

### Sintaxis en Fusion 2
En Fusion 2, las propiedades `[Networked]` deben ser propiedades automáticas con `{ get; set; }`:

```csharp
[Networked] public NetworkBool IsAlive { get; set; } = true;
[Networked] public NetworkBool IsGhost { get; set; } = false;
[Networked] public float RoundTimer { get; set; }
[Networked] public byte CurrentSafeColorIndex { get; set; }
```

### Colecciones de Red (NetworkArray / NetworkDictionary)
Para cuadrículas de baldosas u 8 jugadores, usar `NetworkArray<T>` con `[Capacity]`:

```csharp
[Networked, Capacity(64)]
public NetworkArray<byte> TileColorIndices => default;

[Networked, Capacity(64)]
public NetworkArray<NetworkBool> TileActiveStates => default;
```

### Detección de Cambios (Change Detection / OnChanged)
En Fusion 2 se utiliza `ChangeDetector` en `Render()` para reaccionar a cambios sincronizados:

```csharp
private ChangeDetector _changes;

public override void Spawned()
{
    _changes = GetChangeDetector(ChangeDetector.Source.SimulationState);
}

public override void Render()
{
    foreach (var change in _changes.DetectChanges(this))
    {
        switch (change)
        {
            case nameof(CurrentSafeColorIndex):
                UpdateSafeColorVisuals(CurrentSafeColorIndex);
                break;
            case nameof(IsCollapsed):
                RefreshGridVisualState();
                break;
        }
    }
}
```

## 3. Estructura de Inputs (`INetworkInput`)

Definir `NetworkInputData` empaquetado para mínimo ancho de banda:

```csharp
public struct NetworkInputData : INetworkInput
{
    public const byte BUTTON_JUMP = 1 << 0;
    public const byte BUTTON_TACKLE = 1 << 1;
    public const byte BUTTON_USE_POWERUP = 1 << 2;
    public const byte BUTTON_INTERACT = 1 << 3;

    public Vector2 Movement;
    public NetworkButtons Buttons;
    public float Yaw;
}
```

Captura en `NetworkEvents.OnInput` y lectura dentro de `FixedUpdateNetwork()` mediante `GetInput(out NetworkInputData input)`.

## 4. Lag Compensation (Compensación de Lag)

Para empujones (*Tackles*), martillazos de rebote y disparos del soplador de aire:
1. Usar `Runner.LagCompensation.Raycast` o `Runner.LagCompensation.OverlapSphere`.
2. Los objetos impactables deben tener un `Hitbox` o `HitboxRoot`.
3. Pasar el jugador invocador (`Object.InputAuthority`) para que el Host rebobine las hitboxes al momento exacto en que el cliente vio el objetivo.

## 5. Checklist de Verificación de Red

- [ ] ¿Los campos `[Networked]` tienen `{ get; set; }` o son `NetworkArray` con `[Capacity]`?
- [ ] ¿Toda la física crítica se aplica en `FixedUpdateNetwork()` con `Runner.DeltaTime` (nunca `Time.deltaTime`)?
- [ ] ¿Los efectos visuales, cámaras y SFX están en `Render()` o `Update()`?
- [ ] ¿Los Spawns y Despawns de objetos sincronizados usan `Runner.Spawn()` y `Runner.Despawn()`?
- [ ] ¿Las transiciones a Fantasma limpian colisiones físicas con jugadores vivos?
