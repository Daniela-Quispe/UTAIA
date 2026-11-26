# Recomendaciones individuales y planes de estudio

Este módulo amplía las recomendaciones de los tres sprints y conserva el historial de revisión individual y grupal.

## Uso docente

1. Abre **Recomendaciones**, elige un curso y entra en **Por estudiante**. Busca una matrícula por nombre. Revisa el perfil, la fecha de sincronización, las notas por componente, las entregas pendientes, las alertas y la evolución.
2. Usa **Generar recomendaciones personalizadas** para obtener intervenciones con justificación, acciones del estudiante y del docente, recursos, objetivo, entregable y criterio de seguimiento. Usa **Generar plan de estudio personalizado** para añadir un cronograma de una a cuatro semanas. Los planes breves de 3 y 5 días siguen disponibles. Elige la dedicación diaria y añade indicaciones opcionales.
3. Usa **Editar contenido** o **Regenerar propuesta** para crear una versión pendiente. El historial conserva las versiones anteriores. Puedes filtrar por estado y revisar o descargar cada versión desde **Informes → Plan de estudio personalizado**.
4. Usa **Aprobar plan** y **Confirmar aprobación** después de revisar las evidencias. **Rechazar plan** exige un comentario. La versión aprobada queda habilitada para **Simular envío** y requiere una segunda confirmación. La pantalla muestra el destinatario importado, el mensaje y el PDF adjunto en el buzón local.

Desde UTAIA Assistant puedes solicitar un plan por nombre, pedir planes para los estudiantes con menor nota disponible o ajustar la dedicación del plan anterior. La conversación guarda un enlace a cada propuesta pendiente. En **Por curso → Generar recomendaciones grupales** se guardan intervenciones con resultados agregados, cobertura y evidencia de cada actividad. El docente aprueba desde el módulo de recomendaciones.

## Evidencias y generación

El servicio académico obtiene calificaciones originales y ponderadas, estados y plazos de entrega, parciales, componentes, fortalezas, alertas, descripciones, retroalimentación y enlaces autorizados. Las rúbricas activas publicadas de tareas se importan si el servicio Moodle expone `core_grading_get_definitions`. La retroalimentación se lee del libro de calificaciones para la matrícula correspondiente. El historial muestra el rendimiento recuperado por fecha de actividad. Las propuestas grupales usan promedios, cobertura y cantidad de calificaciones bajo el umbral, sin retroalimentación individual.

El backend ordena las actividades con la distancia al umbral del curso y su equivalente ponderado, los ceros registrados, la entrega vencida, las alertas vinculadas, el descenso entre componentes completos y los prerrequisitos identificados explícitamente. Una entrega pendiente de calificar se conserva como estado. Cada intervención muestra los factores efectivos de su prioridad. Se seleccionan hasta tres focos, con consolidación o verificación de cobertura cuando no hay señal de refuerzo.

Qwen3 local redacta el contenido pedagógico con el contexto autorizado. El validador revisa la correspondencia de identificadores, el contenido de cada campo, el vocabulario temático y la repetición entre estrategias, acciones e indicadores. Si falla la acción docente o el material sugerido, solicita a Qwen3 la corrección de esos campos y valida de nuevo el documento completo. Para los demás errores admite un segundo intento. Si Qwen3 está ocupado, no está configurado o no alcanza los criterios, el docente recibe el motivo y puede regenerar. En ese caso el flujo deja la generación pendiente y conserva el historial disponible. El registro de origen diferencia la generación de Qwen3, la edición docente y el formato histórico.

El cronograma distribuye los pasos del modelo por días y agrega práctica, revisión y transferencia según la duración. Cada sesión indica qué producir y cómo comprobarlo. Los recursos vinculados se limitan a materiales visibles del curso. Si Moodle solo incluye el título y la nota, aparecen los campos sin cobertura y los materiales se marcan como prácticas sugeridas. Una actividad de título genérico sin consigna, rúbrica, retroalimentación ni tema identificable pasa a **Verificación de cobertura**. La actividad conserva su nota y prioridad. El estudiante reúne el material y el docente confirma qué se evaluó antes de elegir un ejercicio. La nota, el aporte, los plazos y los enlaces se toman de evidencias verificadas.

## Persistencia y operaciones

`StudyPlans` guarda cada versión con la matrícula, su docente responsable, fechas, evidencia, contenido y comentarios. `SeriesId` y `Version` identifican la versión. `Revision` es el token de concurrencia. `Superseded` marca una versión histórica y la excluye de revisión o envío. Las revisiones previas y sus adjuntos siguen consultables. El envío registra fecha, cantidad de intentos, estado y una copia cifrada del mensaje y su PDF.

`StudentContacts` usa la clave del curso y del estudiante. El correo se toma del campo autorizado de Moodle y se cifra con ASP.NET Data Protection. El servicio académico y Moodle usan el almacenamiento de claves del despliegue existente. `Activities.Description` incorpora la descripción visible. La migración aditiva `0004-AcademicDb.sql` incorpora la rúbrica de cada actividad y la retroalimentación por matrícula. El arranque aplica el equivalente para SQLite.

| Operación | Ruta |
|---|---|
| Evidencias de una matrícula, nombre o rango autorizado | `GET /api/cursos/{id}/planes/evidencias` |
| Generar propuestas con datos agregados del curso | `POST /api/cursos/{id}/recomendaciones/generar?pedagogica=true` |
| Listar y filtrar por estudiante, tipo o estado | `GET /api/cursos/{id}/planes` |
| Generar y persistir una propuesta pendiente | `POST /api/cursos/{id}/planes` |
| Abrir o editar una versión | `GET /api/planes/{id}` y `PATCH /api/planes/{id}` |
| Generar una nueva versión de la serie | `POST /api/planes/{id}/regenerar` |
| Aprobar o rechazar con comentarios | `POST /api/planes/{id}/revision` |
| Registrar un envío confirmado en el buzón de prueba | `POST /api/planes/{id}/envio` |
| Descargar PDF de la versión o adjunto aprobado | `GET /api/planes/{id}/pdf` y `GET /api/planes/{id}/adjunto` |

Se exige la cuenta docente propietaria, permiso actual sobre el curso y matrícula para abrir la propuesta. Las mutaciones exigen matrícula activa. El envío requiere estado aprobado, versión vigente y confirmación explícita. La concurrencia se controla en la base de datos. El buzón y el estado se guardan en una sola operación. El reintento de un envío completado devuelve el mismo registro. La auditoría usa los tipos **Plan de estudio** y **Envío de plan** y omite el correo y contenido del mensaje.

## Laboratorio y correo

Con Moodle local iniciado, establece `UTAIA_LMS_ROOT` a la raíz del laboratorio y ejecuta `infrastructure/moodle/study-contact-lab.php` con PHP CLI y la configuración PHP existente. El script concede visibilidad al lector exclusivamente en los dos cursos ficticios. Luego sincroniza los cursos desde UTAIA. Para Moodle institucional, el administrador debe autorizar la lectura del correo en cada ámbito aplicable. Si el campo no llega, el envío registra **Fallido** y permite reintentar tras una sincronización.

Esta entrega usa un buzón local. Una integración futura podría añadir un proveedor explícito y configurarlo mediante variables de entorno como `UTAIA_MAIL_PROVIDER`, `UTAIA_SMTP_HOST`, `UTAIA_SMTP_PORT`, `UTAIA_SMTP_USER` y `UTAIA_SMTP_PASSWORD`. Son nombres propuestos para una futura implementación. El proveedor deberá conservar TLS, la idempotencia por versión, la aprobación docente y las credenciales en el gestor de secretos del despliegue.

## Verificación

Se contrastaron actividades, calificaciones, componentes y vínculos con Moodle. El recorrido de Chromium comprobó la generación individual, la edición, la aprobación, el rechazo con comentarios, la regeneración, el filtro de historial, el ajuste conversacional y los planes para los tres menores promedios disponibles. Dos solicitudes de envío concurrentes y un reintento recuperaron un solo envío simulado. También se comprobó la denegación fuera del curso y el reintento cuando Moodle no facilitó correo.

Tras detener y volver a iniciar el laboratorio, otra sesión docente abrió las tres versiones y el envío simulado desde la interfaz. Los PDF de tres y cuatro páginas se revisaron visualmente. La vista móvil se probó a 390 px. Para reproducir el recorrido usa `node scripts/verificar-planes-ui.cjs`. Tras reiniciar los servicios, ejecuta el mismo script con `--persistencia`.

- [Recorrido y resultados](evidencias/planes-ui.json).
- [PDF aprobado](evidencias/plan-estudio-aprobado.pdf) y [PDF de 14 días](evidencias/plan-estudio-14-dias.pdf).
- [Vista móvil de 390 px](evidencias/plan-estudio-movil.png).
- [Pruebas .NET](evidencias/planes-net.trx) y [regresión de los sprints](evidencias/planes-regresion.json). También pasaron 16 pruebas Python, 2 de Vitest y 3 recorridos de navegación en Playwright.

La comprobación del esquema aditivo se ejecutó en SQLite mediante el laboratorio de servicios distribuidos. Windows denegó el acceso al motor Docker desde Codex y la ejecución de la migración contra SQL Server queda pendiente.

## Actualización de la calidad pedagógica

El flujo anterior pedía al modelo elegir una evidencia y un método de una lista fija. El código componía el texto y el cronograma, lo que repetía instrucciones entre actividades y permitía que la selección del modelo desplazara la prioridad calculada. El flujo nuevo mantiene el orden del backend y da a Qwen3 la responsabilidad de redactar las acciones específicas, el propósito, el entregable y su comprobación.

El caso de Ana Luna se contrastó con el libro de calificaciones del laboratorio. Historias de usuario conserva el cero y el aporte se calcula con la ponderación de Moodle. Prototipo y validación e Informe autónomo registran 4,815 sobre 10, mostrados como 4,82. El servicio de laboratorio entrega descripciones genéricas para esas actividades y no expone la lectura de rúbricas. Las prácticas propuestas se identifican como sugerencias. La importación de una rúbrica publicada y de una devolución visible se verificó con el contrato de Moodle en la suite .NET.

La generación usa una conexión de Ollama por fragmentos. La primera prueba con el tiempo de espera anterior agotó el plazo. Una consulta diagnóstica a Qwen3 produjo las tres intervenciones en 202 segundos en este equipo. La duración puede variar según el hardware y la cantidad de actividades. El agente descarta una respuesta incompleta y deja habilitada la regeneración.

Pasaron 20 pruebas .NET, 23 pruebas Python, 2 pruebas Vitest, 3 recorridos de Chromium y 69 casos del recorrido de regresión de los tres sprints. Se comprobaron los cuatro intervalos semanales en la suite Python. El recorrido pedagógico reproducible se ejecuta con `node scripts/verificar-pedagogia-ui.cjs` sobre el laboratorio. Para repetir la lectura de propuestas existentes usa `--grupos-guardados`. La verificación de reapertura después del reinicio usa `--persistencia-final` y el resultado previo del recorrido.

En Chromium se generaron planes de 7, 14 y 28 días para Ana Luna, Sofía Naranjo y Ariel Soto. Para Ariel se envió una pregunta en lenguaje natural a UTAIA Assistant y se abrió desde el enlace guardado. El plan distingue la entrega vencida de Planificación del sprint, el refuerzo de Informe autónomo y la verificación del temario de Examen 3. Se revisaron tres intervenciones para el curso basadas en calificaciones agregadas. El plan de Ariel pasó por edición, rechazo con comentarios, edición de una nueva versión, aprobación y descarga. Las evidencias permanecieron iguales al editarlo. Se comprobó que las versiones pendientes o rechazadas devolvieron HTTP 409 al intentar enviarlas y que la aprobada sin confirmación devolvió HTTP 400.

La versión aprobada de Ana se entregó al buzón simulado y su PDF coincidió en contenido con el aprobado. Repetir la solicitud conservó una sola entrega y los mismos bytes del adjunto almacenado. Tras reiniciar, se confirmaron las tres versiones del plan de Ariel y el envío de Ana. Los PDF mantienen cada encabezado junto a su primera fila y declaran el aporte obtenido como pendiente cuando corresponde.

- [Evidencia de las pruebas en la interfaz](evidencias/pedagogia-ui.json) y [casos de regresión](evidencias/pedagogia-regresion.json).
- [Plan aprobado de Ana](evidencias/pedagogia-plan-aprobado.pdf), [plan de cuatro semanas de Ariel](evidencias/pedagogia-plan-cuatro-semanas.pdf), [versión aprobada del plan de UTAIA Assistant](evidencias/pedagogia-asistente-aprobado.pdf) y [vista móvil](evidencias/pedagogia-vista-movil.png).
- [Verificación de infraestructura](evidencias/pedagogia-infraestructura.json). TLS 1.3 y cookies Secure comprobados en el gateway de prueba con confianza limitada al cliente. Docker Compose validó su configuración. Falta ejecutar SQL Server y Caddy por la denegación de acceso a Docker y al registro de LocalDB.
