---
name: text-to-3d-pipeline
description: >-
  Pipeline artístico de IA para generación de modelos 3D y texturas optimizadas para videojuegos en Unity.
  Traductor de estilo visual Chibi-Gothic / Pop-Surrealism (cabezas grandes, ojos expresivos tipo vinilo coleccionable)
  hacia prompts técnicos para Meshy, Tripo3D y Luma. Reglas de topología low-poly, UV unwrap y paletas por bioma.
---

# Text-to-3D & Text-to-Texture Pipeline Skill

Esta skill define el pipeline de diseño generativo 3D para transformar arte conceptual y referencias 2D en modelos 3D optimizados para videojuegos en tiempo real dentro de Unity URP.

## 1. Directrices de Estilo Visual (Art Direction)

- **Estilo Base:** Chibi-Gothic / Pop-Surrealism / Designer Toy Aesthetic (influencia Tim Burton x Funko x Fall Guys / Party Animals).
- **Proporciones Anatómicas:**
  - Cabeza sobredimensionada: 40% - 45% de la altura total del personaje.
  - Ojos grandes, ovalados, altamente expresivos, acabado vidrioso o esmaltado ("glossy button eyes" o "lacquered porcelain").
  - Torso compacto, extremidades redondeadas con manos/pies simplificados (estilo guante/pezuña estilizada).
  - Silueta inmediatamente legible desde cámara isométrica/tercera persona lejana.

## 2. Parámetros Técnicos para Motores Text-to-3D (Meshy, Tripo3D, Luma)

### Reglas de Geometría (Low-Poly & Retopology)
- **Presupuesto Poligonal:**
  - Personaje principal (LOD0): 3,500 – 6,000 triángulos.
  - Orbes y Power-Ups: 600 – 1,200 triángulos.
  - Baldosa / Obstáculo ambiental: 120 – 400 triángulos.
- **Topología:**
  - Geometría cuádruple o limpia en triángulos sin vértices no-manifold ni caras invertidas.
  - T-Pose o A-Pose estándar para rigging humanoide simplificado.
  - Sin pequeños detalles huecos que inflen la geometría innecesariamente.

### Reglas de Texturizado y Materiales
- **Texturas PBR Stylized:**
  - Base Color (Albedo): Colores vibrantes, sombras difusas horneadas (ambient occlusion sutil), tonos pastel contrastados con acentos oscuros góticos.
  - Roughness / Smoothness: Materiales de acabado vinilo/juguete plástico (Smoothness 0.6 – 0.85).
  - Emissive Mask: Acentos brillantes para ojos, runas o cristales de bioma.
  - Tamaño de textura: 1024x1024 o 2048x2048 (atlas para props).

## 3. Plantillas de Prompts Técnicos de Alta Precisión

### Plantilla Personajes Chibi-Gothic (Jugadores 01 - 08)
```text
3D game asset, stylized chibi gothic character, [NAME/ROLE], vinyl collectible toy style, oversized rounded head, large glossy expressive dark almond eyes, cute mischievous look, compact smooth body, clean edge flow, low-poly game model under 5000 tris, stylized PBR textures, hand-painted vibrant pastel and dark tone color palette, clean topology, A-pose, isolated on solid background, no pedestal, Unreal Engine 5 and Unity URP ready.
```

### Plantilla Power-Ups y Trampas
```text
3D game asset prop, stylized cartoon [OBJECT NAME], pop-surrealism aesthetic, exaggerated proportions, rounded bevels, vibrant candy-coated colors, clean geometry, low-poly 800 tris, baked soft lighting, glossy surface, Unity ready.
```

## 4. Paletas de Color por Bioma

| Bioma | Paleta Principal | Acentos de Contraste | Tratamiento de Superficie |
| :--- | :--- | :--- | :--- |
| **Lava / Volcánico** | Carbón (#202025), Magma Naranja (#FF5500), Rojo Carmesí (#CC1122) | Amarillo Sulfuroso (#FFDD00), Ceniza (#808080) | Roca porosa mate con grietas emisivas HDR |
| **Ácido / Tóxico** | Verde Neón (#22FF44), Lima Tóxica (#99FF00), Púrpura Mutante (#7700AA) | Cian Radioactivo (#00FFEE), Lodo (#334422) | Superficie viscosa húmeda y burbujas esféricas translúcidas |
| **Hielo / Invernal** | Azul Glaciar (#88DDFF), Blanco Nieve (#F5FAFF), Azul Marino (#112244) | Rosa Neón Menta (#FF66CC), Cristal (#AAFFFF) | Refracción suave, alta reflectividad, escarcha en bordes |
| **Abismo / Vacío** | Negro Cósmico (#0A0A12), Violeta Abisal (#2A0845), Índigo (#1B1F3B) | Oro Estelar (#FFD700), Fucsia Eléctrico (#FF007F) | Gradientes nebulosos y motas de polvo estelar |
| **Malla Electrificada** | Gris Acero Galvanizado (#404552), Titanio (#252830) | Rayo Cian Neón (#00E5FF), Amarillo Alerta (#FFE600) | Metal pulido rayado con ranuras de emisión de alto voltaje |

## 5. Pipeline de Importación a Unity

1. Exportar en formato `.fbx` o `.obj` con escala métrica (1 unidad = 1 metro).
2. Colocar en `Assets/Art/Models/` o `Assets/Art/Characters/`.
3. Configurar en el Model Importer:
   - Normals: Calculate (Angle 60).
   - Read/Write: Disabled (para ahorrar memoria en GPU).
   - Generate Colliders: Desactivado en el modelo visual; usar colliders primitivos (`CapsuleCollider`, `BoxCollider`).
   - Rig: Generic o Humanoid simplificado para animaciones compartidas.
