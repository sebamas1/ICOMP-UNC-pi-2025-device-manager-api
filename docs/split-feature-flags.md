# Feature flags con Split (Harness FME) — alcance básico del Lab 5

> Decisión del director: Argo Rollouts no reemplaza a Split — se mantiene el canary/rollback
> automático (ver el informe de infraestructura del Lab 5) y además se integra Split en un
> alcance básico, para cumplir el requisito de la propuesta original sin competir por tiempo
> con el trabajo de canary ya validado.

## Qué se implementó

Un único flag booleano, `threshold-alert`, que habilita o deshabilita una alerta visual cuando
un sensor de temperatura/humedad supera un umbral configurado. El umbral (dato real del sensor)
y el flag (si la funcionalidad de alertar está habilitada) son dos cosas independientes:

```
alerta visible  =  (valor del sensor > umbral)  Y  (flag "threshold-alert" == on)
```

- **Backend** (`src/Web/Services/SplitFeatureFlagService.cs`): evalúa el flag contra el SDK de
  Split. Si falta la API key o el SDK no inicializa, se degrada a "apagado" sin romper la API
  (fail-safe) — no hace falta cuenta de Split para correr el proyecto en local o en CI.
- **`src/Web/Controllers/DevicesController.cs`**: calcula `ThresholdAlertActive` por sensor,
  comparando `sensor.Value` contra `FeatureFlags:ThresholdAlert:{TemperatureMax,HumidityMax}`
  (en `appsettings.json`) y, sólo si está fuera de rango, pregunta al flag.
- **Frontend** (`SensorPanel.jsx`): si el campo `thresholdAlertActive` del sensor viene en `true`,
  resalta la tarjeta con borde rojo y un `Alert` de MUI.

## Decisión de diseño: key aleatoria por request

El SDK de Split evalúa el flag con una **key** (normalmente un ID de usuario/dispositivo estable,
para que la misma persona vea siempre el mismo tratamiento). Acá se usa a propósito una key
**aleatoria por request** (`Guid.NewGuid()` en cada evaluación), para que el % de rollout
configurado en el dashboard de Split se note en cada refresh del navegador, en vez de "pegarse"
siempre al mismo resultado. Es una elección deliberada para la demo — en un caso de uso real
(mostrar una feature siempre igual a un mismo usuario) correspondería usar una key estable.

## Cómo configurar la cuenta

1. Crear cuenta en [app.harness.io](https://app.harness.io) (Split se integró a Harness; el
   módulo se llama **Feature Flags**; tiene tier gratuito).
2. Crear un **Project** → entrar al módulo **Feature Flags** → crear un **Environment** (ej. `dev`).
3. Crear un flag con el nombre exacto `threshold-alert` (tiene que matchear
   `FeatureFlags:ThresholdAlert:FlagName` en `appsettings.json`), tipo boolean, tratamientos
   default `on`/`off`.
4. Copiar la **Server-side SDK key** del environment (no la client-side) y pasarla como variable
   de entorno al backend: `FeatureFlags__Split__ApiKey=<key>` (doble underscore, convención de
   .NET para configuración anidada vía env vars) — nunca hardcodeada en `appsettings.json`.
5. En las *targeting rules* del flag, configurar la regla default como rollout por porcentaje
   (ej. 50% `on` / 50% `off`) y activar el flag (toggle "On" del environment).

Cambiar el % de rollout desde el dashboard de Harness se refleja casi al instante en el backend
corriendo (el SDK mantiene streaming/polling activo) — no hace falta redeploy ni reinicio.

## Umbrales configurados (dev)

| Sensor | Umbral (`appsettings.json`) | Seeds que lo superan hoy |
|---|---|---|
| Temperature | `TemperatureMax = 25` | Ninguno (T1=22.5, T2=24) |
| Humidity | `HumidityMax = 40` | H1=45.0, H2=50.5 |

Para ver el efecto del flag en la demo, mirar los sensores de humedad — son los que hoy están
por encima del umbral configurado.
