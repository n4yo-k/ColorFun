---
name: game-designer-chaotic-physics
description: >-
  Agente de diseño de reglas, curvas de dificultad, balance y simulación de físicas caóticas para party games.
  Especializado en calibrar micro-loops de rondas (Telegraphing, Scramble, Collapse, Respiro), curvas de aceleración,
  cooldowns e impulsos físicos de power-ups (Soplador, Slime, Martillo, Láser) y mecánicas post-mortem del Modo Fantasma.
---

# Chaotic Physics & Game Balancing Skill

Esta skill contiene las matrices numéricas, curvas de balance y reglas de diseño para asegurar que el caos de *ColorFun* sea hilarante, competitivo y justo.

## 1. El Micro-Loop de Ronda (The Collapse Cycle)

El bucle central debe mantener la adrenalina alta sin generar frustración por tiempos de reacción humanamente imposibles:

| Fase del Micro-Loop | Duración Fase 1 (8 Jugadores) | Duración Fase 2 (Semi 4 Jug.) | Duración Fase 3 (Duelo 2 Jug.) | Propósito de Diseño |
| :--- | :--- | :--- | :--- | :--- |
| **1. Telegraphing** | **1.5 seg** | **1.2 seg** | **0.9 seg** | Anuncio en HUD y audio del color seguro. Jugadores localizan visualmente las casillas válidas. |
| **2. Scramble** | **4.5 seg** | **3.2 seg** | **2.2 seg** | Carrera caótica, colisiones entre avatares, uso de sopladores/martillos para desalojar rivales. |
| **3. Warning Flicker**| **0.8 seg** | **0.6 seg** | **0.4 seg** | Las casillas incorrectas parpadean a ritmo acelerado; última oportunidad de salto desesperado. |
| **4. The Collapse** | **0.8 seg** | **0.7 seg** | **0.5 seg** | Casillas no válidas caen/se desactivan con físicas de colapso. Los rezagados caen al peligro. |
| **5. Respiro** | **2.0 seg** | **1.5 seg** | **1.2 seg** | Reaparición de baldosas con nueva paleta, spawn de nuevos orbes de power-up y recolocación. |

## 2. Parámetros de Físicas y Movimiento del Jugador

- **Velocidad Base:** `7.5 m/s` (permite cruzar la arena 8x8 en ~2.8 segundos).
- **Aceleración:** `28 m/s²` (arranque ágil).
- **Fricción / Desaceleración:**
  - Suelo normal: `20 m/s²` (permite un ligero derrape de ~0.25m al frenar).
  - Bioma Hielo: `3.5 m/s²` (inercia extrema, patinaje descontrolado con derrapes de hasta 3m).
  - Bioma Slime: `45 m/s²` (fricción pegajosa, velocidad máxima reducida al 25%).
- **Fuerza de Salto:** `8.5 m/s` (alcanza una altura de ~1.8m, gravedad normal `-22 m/s²`).
- **Coyote Time:** `0.15 seg` (permite saltar justo después de abandonar el borde de una baldosa).
- **Jump Buffer:** `0.12 seg` (registra la pulsación de salto antes de tocar el suelo).
- **Tackle / Empujón Básico:**
  - Impulso: `11.0 N·s` aplicado en dirección frontal con elevación de `+15°`.
  - Cooldown: `3.0 seg`.
  - Efecto: Genera un micro-stun de `0.35 seg` donde el rival pierde control de tracción.

## 3. Matriz de Balance de Power-Ups y Trampas

| Power-Up | Tipo | Cooldown / Cargas | Alcance / Radio | Impulso / Debuff | Notas de Balance |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Soplador Industrial** | Ofensivo | 2 cargas (1.5s entre disparos) | Cono 4.0m, apertura 45° | `14.0 N·s` inverso a la distancia | Excelente para despejar grupos en baldosas saturadas |
| **Bomba de Slime** | Trampa / Área | 1 uso | Radio charco 1.8m | -80% velocidad durante 2.5s | Persiste 8s en la baldosa afectada |
| **Hack de Baldosa** | Defensivo | 1 uso | Baldosa actual | Escudo electromagnético 2.2s | Convierte la baldosa al color seguro actual |
| **Imán Repulsor** | Pasivo / Buff | 1 uso (dura 4s) | Radio 1.5m esférico | Fuerza continua de `18.0 m/s²` | Protege al portador de ser empujado fuera |
| **Fruta de Velocidad** | Buff | 1 uso (dura 3.5s) | Propio jugador | +50% velocidad (`11.25 m/s`) | Aumenta la inercia (riesgo de caerse por exceso) |
| **Cañón de Ralentización** | Proyectil | 1 proyectil rápido | Rango 15m | -60% velocidad durante 3.0s | Requiere apuntar al rival |
| **Martillo de Rebote** | Melee Caótico | 1 uso por recogida | Radio radial 3.0m | Onda expansiva `16.0 N·s` | Animación con anticipation de 0.25s para contrarrestar |
| **Rayo Láser de Desplazamiento**| Continuo | 1.5s duración continua | Haz recto 8m | Retroceso constante `8.0 m/s²` | No hace daño, pero empuja de forma implacable |

## 4. Modo Fantasma: Retención Post-Mortem Justa

- **Objetivo de Diseño:** Mantener divertido al espectador sin arruinar la habilidad de los sobrevivientes.
- **Tasa de Carga:** 1 orbe de ectoplasma cada 4 segundos por fantasma. 3 orbes requeridos por habilidad.
- **Habilidades del Fantasma y Limitaciones:**
  - *Cáscara de Plátano Espectral:* Ragdoll de 1.0s. Solo 1 activa por fantasma al mismo tiempo.
  - *Niebla Trolling:* Obstrucción de pantalla durante 1.2s. No se puede spamear sobre el mismo jugador dos veces seguidas.
  - *Empujón Leve:* Impulso suave de `4.0 N·s` (suficiente para castigar a quien se queda al borde, pero fácil de contrarrestar caminando en contra).
