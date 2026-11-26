# Informes académicos

La modalidad **Plan de estudio personalizado** permite abrir y descargar versiones guardadas por el docente. El PDF incluye diagnóstico, cronograma, evidencias y estado de aprobación. El buzón simulado conserva el PDF de la versión aprobada. [Guía de planes](PLANES_ESTUDIO.md).

En **Informes**, selecciona un curso autorizado, un tipo y, si procede, un estudiante o parcial. Puedes cambiar las secciones, incluir gráficos, solicitar recomendaciones con Qwen3 y adjuntar la fotografía autorizada a un informe individual. La vista previa presenta la cobertura, las secciones elegidas y la descarga. El historial conserva los PDF anteriores con su propio corte de datos.

Los tipos disponibles son curso, individual, primer parcial, segundo parcial, comparativo, calificaciones, actividades y progreso, alertas, recomendaciones e integral. En **UTAIA Assistant**, el botón **Generar informe PDF** exporta el análisis guardado con tablas, gráficos y referencias de la conversación. El informe distingue la fecha original del análisis y la fecha de la sincronización utilizada en el resto del documento.

## API y permisos

| Operación | Ruta y datos |
|---|---|
| Consultar historial | `GET /api/cursos/{id}/informes?page=1&size=12&studentId=104` |
| Generar | `POST /api/cursos/{id}/informes` con `type`, `studentId`, `part`, `sections`, `charts`, `includeAi` e `includePhoto` opcionales. |
| Exportar una respuesta | `POST /api/cursos/{id}/informes` con `type: "asistente"` y el `exchangeId` del mensaje guardado. |
| Vista previa | `GET /api/informes/{id}` |
| Descargar PDF | `GET /api/informes/{id}/descarga` |

`type` acepta `curso`, `individual`, `primer`, `segundo`, `comparativo`, `calificaciones`, `progreso`, `alertas`, `recomendaciones`, `integral` y `asistente`. `sections` acepta `calificaciones`, `estadisticas`, `progreso`, `alertas`, `seguimiento`, `recomendaciones` y `analisis`. El tipo individual exige un estudiante. La exportación de una conversación verifica su propietario y curso. Los PDF se guardan como instantáneas con el contenido y configuración seleccionada. La consulta y la descarga vuelven a comprobar el acceso al curso. Una fotografía se incorpora únicamente cuando se solicita y Moodle autoriza su lectura.

## Cifras y evidencia

- El backend usa la misma evaluación del panel y del asistente. El desglose individual registra nota, escala, peso, aporte al parcial, aporte final y estado. Los parciales incompletos quedan pendientes. El cero explícito aparece como cifra.
- El promedio indica cuántos estudiantes aportan una nota válida. La finalización muestra cuántos estados de Moodle se conocen. Las alertas incluyen estudiante, unidad, umbral y referencia, con las vigentes y las resueltas en secciones diferentes.
- La solicitud de IA usa las evidencias del curso y deja constancia de cuántas propuestas priorizó Qwen3. Si la respuesta del modelo falla, se indican las acciones disponibles basadas en reglas y evidencias. Las recomendaciones están sujetas a revisión docente.
- El PDF A4 utiliza texto seleccionable, encabezados de tabla repetidos, número de página y referencia del informe. La identidad indica que UTAIA es un proyecto académico.
