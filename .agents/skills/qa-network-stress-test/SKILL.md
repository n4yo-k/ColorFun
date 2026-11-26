---
name: qa-network-stress-test
description: >-
  Especialista en QA multijugador, pruebas de estrés de red y simulación de concurrencia para Photon Fusion 2.
  Verifica comportamiento ante latencias altas (80-120ms), pérdida de paquetes (1%-5%), jitter y condiciones de carrera.
  Evalúa justicia en empujones con Lag Compensation, detección de colapsos de baldosas y transiciones de estado de 8 jugadores.
---

# Multiplayer QA & Network Stress Testing Skill

Esta skill define el protocolo de pruebas de estrés, verificación de sincronización y diagnóstico de red para certificar la estabilidad de *ColorFun* con hasta 8 jugadores concurrentes.

## 1. Configuración de Simulación de Red (Network Conditions)

Antes de validar cualquier mecánica de empuje o colapso, someter la sesión a los perfiles de red estandarizados en el `NetworkRunner`:

| Perfil de Red | RTT (Ping) | Jitter | Packet Loss | Uso Típico |
| :--- | :--- | :--- | :--- | :--- |
| **Ideal (LAN/Local)** | 5 – 15 ms | 0 – 2 ms | 0% | Verificación inicial de mecánicas básicas |
| **Estándar Regional** | 45 – 65 ms | 5 – 10 ms | 0.5% | Matchmaking óptimo en la misma región |
| **Estrés Competitivo (Objetivo)** | **80 – 120 ms** | **15 – 25 ms** | **2.0%** | **Criterio de aprobación mandatorio para producción** |
| **Límite Hostil** | 180 – 250 ms | 40 ms | 5.0% | Comprobar que no haya desincronizaciones críticas ni crashes |

### Inyección de Latencia en Fusion 2
En el componente `NetworkRunner` o mediante script de depuración:
```csharp
runner.Simulation.Config.NetworkConditions.Delay = 0.100f; // 100ms RTT
runner.Simulation.Config.NetworkConditions.PacketLoss = 0.02f; // 2% loss
```

## 2. Casos de Prueba Críticos (Test Cases)

### TC-01: Justicia de Empujón (Tackle Lag Compensation)
- **Escenario:** Jugador A (con 100ms de ping) empuja a Jugador B que corre cerca del borde.
- **Validación:**
  - ¿El Host rebobinó la hitbox de Jugador B a la posición en que A ejecutó el tackle?
  - ¿Jugador B siente el impacto sin teletransportaciones abruptas?
  - ¿El cliente de B predice la fuerza con interpolación suave?

### TC-02: Colapso de Baldosa y Carrera al Límite (Edge-Case Collapse)
- **Escenario:** Jugador salta a una baldosa segura faltando 0.1s para que colapsen las demás.
- **Validación:**
  - ¿El Host decide autoritativamente si el jugador tocó la superficie segura a tiempo?
  - ¿Se evita la desincronización donde en el cliente local el jugador parece vivo pero en el servidor cayó?
  - ¿Si cae al trigger de peligro (`LavaHazard` / `AcidHazard`), la transición a modo fantasma ocurre en exactamente 1 tick de red?

### TC-03: Concurrencia de 8 Jugadores en una Única Baldosa
- **Escenario:** En la fase 2 o 3, solo queda 1 baldosa segura y 6-8 jugadores intentan ocupar el mismo metro cuadrado.
- **Validación:**
  - ¿El solver de colisiones de `CharacterController` evita que los avatares salgan disparados al infinito?
  - ¿El rendimiento de CPU se mantiene por debajo de 12ms por tick en el Host?

### TC-04: Transición y Sincronización del Modo Fantasma
- **Escenario:** El jugador muere al caer en ácido.
- **Validación:**
  - Su collider físico se apaga inmediatamente en el Host para no empujar a los vivos.
  - El modelo vivo se desactiva y el avatar fantasma aparece translúcido o invisible para sobrevivientes.
  - Los orbes de ectoplasma solo pueden ser recolectados por fantasmas.

## 3. Métricas de Rendimiento de Red (SLAs)

- **Bandwidth por Cliente:** Menor a 25 KB/s durante acción caótica máxima.
- **Send Rate:** 30 o 60 ticks por segundo en simulación (`NetworkProjectConfig`).
- **Desincronizaciones de Estado (Resimulation spikes):** Menor a 3 frames de resimulación promedio por tick.
