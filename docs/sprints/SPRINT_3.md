# Sprint 3

**Objetivo.** Ejecutar el recorrido de UTAIA desde el acceso a cursos Moodle autorizados hasta la interpretación de indicadores, alertas, recomendaciones, PDF y auditoría.

| Orden de implementación | Backlog | Aceptación |
|---|---|---|
| Identidad y cursos | HU-01, HU-05 y HU-06 | Sesión, autorización, asignaciones y filtros. |
| Integración y disponibilidad | HU-02, HU-03, HU-04 y HU-07 | Verificación REST, sincronización repetible, estados y cobertura. |
| Seguimiento académico | HU-08, HU-09 y HU-10 | Perfil, reglas, evidencias, comparaciones y límites de cobertura. |
| Asistencia pedagógica | HU-11 y HU-12 | Herramientas locales de lectura, hechos verificables, propuestas y revisiones. |
| Entrega | HU-13 y HU-14 | PDF, auditoría, evidencia y guía de demostración. |

HU-01 a HU-07 describen fundamentos planificados en el Sprint 1. HU-08 a HU-14 corresponden al diseño del Sprint 2. El código nuevo, su integración y las pruebas pertenecen al Sprint 3. Los históricos conservan las responsabilidades, estimaciones y fechas originales.

## Planificación propuesta y capacidad

Las estimaciones usan talla S, M y L para comunicar esfuerzo relativo. La capacidad individual y los compromisos quedan sujetos a confirmación del equipo.

| Incremento | Dependencia de ejecución | Tareas | Talla propuesta |
|---|---|---|---|
| Identidad y acceso | Esquemas y entorno | Sesión, asignación y pruebas de denegación. | M |
| Moodle e indicadores | Identidad y servicio web | Verificar REST, importar y repetir sincronización, probar estados y cobertura. | L |
| Seguimiento y alertas | Datos disponibles | Preparar perfiles, comparación, reglas y alertas trazables. | L |
| Asistencia y recomendaciones | API de consulta protegida | Herramientas, modelo, contrastación con valores de fuente y revisión docente. | L |
| Informes y entrega | Recorrido integrado | PDF, auditoría, pruebas de navegación, evidencias y guía. | M |

## Actividades realizadas y plan de pruebas

Se ejecutaron 39 criterios del Sprint 1 y 30 casos del Sprint 2. Las pruebas automatizadas cubrieron cálculo, permiso, regresiones de sincronización, consulta con fuentes y navegación. El incremento incluye el recorrido completo con un Moodle de laboratorio y un modelo generativo local. La demostración restableció el dato ficticio modificado. Los impedimentos de infraestructura y la validación institucional figuran en la entrega.

La secuencia propuesta sitúa identidad y Moodle antes del cálculo, y coloca el cálculo y las herramientas antes de recomendaciones e informes. Los riesgos observados fueron la falta de motor Docker accesible, la comprobación de permisos de PHP en Windows, el tiempo del modelo en CPU y los datos parciales de Moodle. Se usa SQLite local para la ejecución verificada y se prepara SQL Server mediante seis esquemas. El laboratorio usa PHP y MariaDB locales.

**Terminado.** Una historia se considera verificada cuando se ejecutan sus criterios, el acceso se valida en la API, los datos y sus fuentes se muestran, y una evidencia comprobable respalda el resultado. El análisis técnico, las fechas de reunión, la capacidad, las estimaciones nuevas y la aprobación académica requieren validación del equipo y del Product Owner. No se registraron compromisos nuevos a nombre de los integrantes.

Consulta [la matriz](../MATRIZ_TRAZABILIDAD.md) y [la entrega](../ENTREGA_FINAL.md) para los resultados observados.
