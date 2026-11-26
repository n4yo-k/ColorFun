---
name: shader-vfx-specialist
description: >-
  Asistente técnico gráfico y shader developer para Unity URP y Shader Graph.
  Diseña la lógica matemática y visual para efectos dinámicos de biomas: líquido burbujeante de ácido,
  brillo intermitente de malla electrificada, inercia visual y escarcha de hielo, lava fluyente y cel-shading estilizado.
---

# Shader & Environmental VFX Specialist Skill

Esta skill define la arquitectura de Shaders (HLSL / Unity Shader Graph) y partículas (VFX Graph / Shuriken) para los biomas y mecánicas de *ColorFun*.

## 1. Pila Tecnológica Gráfica
- **Render Pipeline:** Universal Render Pipeline (URP 17.x en Unity 6).
- **Herramientas:** Shader Graph, Subgraphs reutilizables, VFX Graph, Decal Projector.
- **Enfoque Artístico:** Toon PBR Estilizado (bordes suaves, iluminación en bandas o rampa, contornos Fresnel y emisión HDR).

## 2. Fórmulas y Nodos Clave por Bioma

### A. Ácido Burbujeante (`SG_AcidSurface`)
- **Lógica Matemática:**
  - Desplazamiento de Vértices: Suma de dos ondas senoidales tridimensionales `sin(Position.x * Freq + Time * Speed) * Amplitude`.
  - Animación de Textura: Dos capas de `Voronoi` o `Gradient Noise` desplazadas con nodos `Tiling And Offset` en direcciones diagonales opuestas.
  - Efecto de Borde / Costa (Depth Fade): Usar nodo `Scene Depth` menos `Screen Position.w` multiplicado por un factor de opacidad para crear espuma ácida en la unión con baldosas o bordes.
  - Color: Interpolación (`Lerp`) entre Verde Neón (#22FF33) y Amarillo Lima (#CCFF00) según la intensidad del ruido. Emisión HDR con valor multiplicador x2.5.

### B. Malla Electrificada (`SG_ElectrifiedGrid`)
- **Lógica Matemática:**
  - Patrón de Rejilla: Nodo `Fraction` sobre UV escalado para generar líneas cruzadas metálicas.
  - Pulso Intermitente de Advertencia: Función periódica `Step(0.7, sin(Time * WarningFrequency))` para alternar entre color de espera (amarillo) y color de peligro crítico (rojo brillante).
  - Rayos de Arco Eléctrico: Nodo `Gradient Noise` con alto contraste pasado por un nodo `Power(Noise, 8.0)` que aísla finos filamentos luminosos en movimiento caótico.

### C. Hielo Resbaladizo (`SG_SlipperyIce`)
- **Lógica Matemática:**
  - Reflexión y Especular: Alto valor de `Smoothness` (0.95), `Metallic` bajo (0.05).
  - Escarcha en Bordes: Nodo `Fresnel Effect` con exponente 3.5 sumado a una textura de escarcha `Simple Noise`.
  - Refracción simulada: Distorsión sutil en UV del buffer de cámara (`Scene Color`) usando las normales del hielo.

### D. Lava Ardiente (`SG_LavaHazard`)
- **Lógica Matemática:**
  - Flujo Viscoso: Normal map animado con `Panner` a velocidad lenta (0.03).
  - Grietas y Corteza: Ruido Voronoi donde los centros son corteza de basalto oscura y los bordes son canales de magma incandescente con emisión HDR naranja/roja.

### E. Cel-Shading de Personajes (`SG_ChibiCelShading`)
- **Lógica Matemática:**
  - Subgraph de Iluminación Personalizada (Custom Function):
    - `Dot(NormalWS, LightDirectionWS)` escalado a rango `[0, 1]`.
    - Cuantización mediante `SmoothStep` escalonado para 2 o 3 bandas de sombra limpias.
  - Borde Fresnel Estilizado: Emisión sutil en el contorno del personaje para que destaque contra cualquier fondo oscuro o colorido.

## 3. Optimización para Rendimiento
- Desactivar cálculo de luces adicionales por píxel si no es estrictamente necesario; usar Per-Vertex o Cluster Light en URP.
- Para móviles o arenas de 8 jugadores, mantener los shaders de baldosas opacos (`Opaque`) siempre que sea posible para evitar sobregiro (`overdraw`) masivo.
- Usar variables `MaterialPropertyBlock` para que las baldosas compartan el mismo material e instanciamiento GPU (`GPU Instancing`).
