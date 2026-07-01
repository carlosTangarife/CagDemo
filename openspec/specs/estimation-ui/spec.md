# estimation-ui

## Purpose

Definir el contrato de presentación del frontend del estimador: un sistema de tokens de diseño en `@theme` (Tailwind v4, tema oscuro determinista), una librería de componentes presentacionales reutilizables en `components/ui/` que componen toda clase condicional a través de la utilidad `cn()`, el renderizado de cada estado del contrato del backend como un estado visual distinto (preservando el contrato de dos canales: ramificación por `result.status` en `200` y por `code` en `4xx`/`5xx`), y una composición de dos paneles responsiva (formulario + resultado en la columna principal, contexto CAG en la barra lateral) que colapsa a una sola columna en viewports estrechos. La lógica de ramificación no regresiona; solo cambia su presentación.

## Requirements

### Requirement: Sistema de tokens de diseño en `@theme`

La UI SHALL definir su paleta, tipografía, radios y sombras como tokens de diseño dentro del bloque `@theme` de `ui/app/globals.css` (Tailwind v4, sin `tailwind.config.js`), no como clases utilitarias sueltas repartidas en los componentes. El conjunto MUST incluir una escala de superficies oscuras (`surface-0/1/2`), un token de borde, una escala de texto (`fg`/`fg-muted`/`fg-subtle`) y un acento de marca índigo/violeta (`brand`/`brand-hover`/`accent`). El tema oscuro MUST aplicarse de forma determinista (sin depender de `prefers-color-scheme`). Las fuentes Geist sans y Geist mono ya provistas por `next/font` MUST conservarse, con la mono como token para todos los numerales.

#### Scenario: Los tokens existen como utilidades

- **WHEN** un componente necesita una superficie, un color de texto o el acento
- **THEN** usa una utilidad derivada del token (`bg-surface-1`, `text-fg-muted`, `text-brand`) en lugar de un hex o un `gray-NNN` arbitrario

#### Scenario: El tema es determinista

- **WHEN** la app se renderiza con cualquier ajuste de esquema del sistema operativo
- **THEN** se muestra el tema oscuro de diseño, sin alternar por `prefers-color-scheme`

### Requirement: Librería de componentes reutilizable con `cn()`

La UI SHALL exponer una librería de componentes presentacionales reutilizables en `ui/components/ui/` (al menos `Button`, `Card`, `Badge`, controles de formulario `Textarea`/`Select`/`SegmentedControl`, `Field` y `PhasesTable`), un componente por archivo, props tipadas con `interface` y exports nombrados. Toda composición condicional de clases MUST pasar por la utilidad `cn()` definida en `ui/lib/utils.ts` (clsx + tailwind-merge). Esto MUST alinear el código con `.claude/docs/frontend-standards.md`, que ya prescribe `cn()`, `components/ui/` y los tokens en `@theme`.

#### Scenario: Las pantallas consumen la librería, no clases inline

- **WHEN** se renderiza el formulario de estimación o el resultado
- **THEN** se componen a partir de los componentes de `components/ui/` (Card, Field, SegmentedControl, Button, PhasesTable), no de bloques de clases utilitarias inline

#### Scenario: Las clases condicionales pasan por `cn()`

- **WHEN** un componente alterna clases según una variante o un estado
- **THEN** las combina con `cn(...)`, no por concatenación manual de strings

### Requirement: Cada estado del backend renderiza como un estado visual distinto

La UI SHALL presentar cada estado del contrato del backend como un estado visual legible y diferenciado, preservando el contrato de dos canales descrito en `frontend-standards.md`. Para un `200`, MUST ramificar según `result.status`: `Estimated` se muestra como la tabla de fases (`PhasesTable`) con numerales monoespaciados y moneda alineada; `OutOfScope` e `InsufficientInfo` se muestran como un `DeclinedCard` sereno (una declinación con gracia, NO una caja de error roja). Para un `4xx`/`5xx`, MUST ramificar según el `code` del payload `{ error, code }` y mostrar un `RejectionCard`, sin parsear el mensaje. El rediseño MUST conservar esta lógica de ramificación sin regresión; solo cambia su presentación.

#### Scenario: Estimación válida muestra la tabla de fases

- **WHEN** la respuesta es `200` con `result.status == Estimated`
- **THEN** se renderiza `PhasesTable` con los numerales en monoespaciada y el `€` alineado a la derecha, y un `Badge` de confianza por fila

#### Scenario: Declinación con gracia no se muestra como error

- **WHEN** la respuesta es `200` con `result.status` igual a `OutOfScope` o `InsufficientInfo`
- **THEN** se renderiza un `DeclinedCard` sereno con el `Summary` explicativo, no una caja de error roja

#### Scenario: Error de API se ramifica por `code`

- **WHEN** la respuesta es `4xx`/`5xx` con `{ error, code }`
- **THEN** se renderiza `RejectionCard` con el copy correspondiente al `code` (sin parsear el `error`)

### Requirement: Composición de dos paneles responsiva

La página SHALL presentar una composición de dos paneles: una columna principal con el formulario de entrada y el resultado, y una barra lateral con el contexto CAG (`systemPrompt` y `cacheFiles`) proveniente de `/estimation-context`. El layout MUST colapsar a una sola columna en viewports estrechos (bajo el breakpoint `lg`) sin desbordamiento.

#### Scenario: Dos paneles en pantalla ancha

- **WHEN** la app se ve en un viewport ancho (≥ `lg`)
- **THEN** el formulario y el resultado ocupan la columna principal y el contexto CAG se muestra en la barra lateral

#### Scenario: Una columna en pantalla estrecha

- **WHEN** la app se ve bajo el breakpoint `lg`
- **THEN** los paneles se apilan en una sola columna sin desbordamiento horizontal
