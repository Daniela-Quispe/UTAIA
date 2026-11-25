# Seguridad, pruebas y rendimiento

## Controles verificados

- Se verificaron sesión JWT revocable, roles y alcance por curso en .NET. Las credenciales de Moodle se guardan cifradas y quedan fuera de las respuestas públicas y la auditoría.
- Las fotografías se solicitan desde el servidor bajo el token Moodle. La API comprueba matrícula y autorización del docente. La prueba devolvió una imagen al usuario autorizado y HTTP 403 al docente ajeno al curso.
- El agente se ejecutó localmente con herramientas HTTP de lectura. El registro de sus destinos permite comprobar el acceso local durante las consultas evaluadas.
- Los documentos históricos se conservan con huella SHA-256. El código, las pruebas y las evidencias se versionan. Se conservan los secretos locales y las bases de operación en una carpeta ignorada por Git.

## Pruebas

| Conjunto | Resultado observado |
|---|---|
| Sprint 1 | 39 criterios con evidencia aprobada. |
| Sprint 2 | 30 casos con evidencia aprobada. |
| Moodle REST | Sincronización repetible y cambio de 0 a 3 con recálculo y restauración. |
| xUnit | 12 pruebas aprobadas. |
| Vitest | 2 pruebas aprobadas. |
| Playwright | 3 pruebas aprobadas, incluida la vista a cinco resoluciones. |
| pytest | Se aprobaron los 4 casos originales y los 2 añadidos sobre alertas y comparación. |

Consulta la [trazabilidad](MATRIZ_TRAZABILIDAD.md), los [resultados de aceptación](evidencias/aceptacion.json) y los [resultados .NET](evidencias/resultados-net.trx).

## Rendimiento observado

El ensayo es local y usa datos ficticios. Una ejecución global de Moodle importó dos cursos, 12 matrículas y 38 calificaciones en aproximadamente 43 segundos. Las sincronizaciones por curso que cambiaron y restauraron una nota tomaron 23 y 35 segundos. Los indicadores se recalculan con los registros importados. El agente se ejecutó en CPU con el modelo de 4 mil millones de parámetros. Los tiempos de sincronización y consulta dependen del volumen, la red y los permisos del servicio.

## Riesgos

| Riesgo | Control y comprobación pendiente |
|---|---|
| Credenciales Moodle con permisos amplios | Cuenta de servicio dedicada y permiso por curso. Confirma las funciones autorizadas con el administrador institucional. |
| Datos Moodle incompletos | Se informa cobertura, fecha, advertencias y error parcial. El último estado válido se conserva ante desconexión. |
| Latencia de inferencia | Preguntas acotadas, herramientas de lectura, cancelación y tiempo máximo. Mide la latencia con cursos de producción antes del despliegue. |
| Fallos de infraestructura | Arranque local alternativo, comprobaciones de salud y esquema SQL disponible. Confirma la operación del motor SQL y TLS en la infraestructura de entrega. |
| Accesos compartidos entre módulos | Módulos desplegables por proceso. Limita cuentas SQL por responsabilidad y migra las lecturas cruzadas a contratos internos donde corresponda. |
| Interpretación de señales | La interfaz muestra origen, fecha y cobertura. El docente decide sobre las propuestas. |
