# Recomendaciones individuales y planes de estudio

Esta extensión experimental se añade a UTAIA después de los tres sprints. Las recomendaciones por curso conservan su revisión anterior.

## Uso docente

1. Abre **Recomendaciones**, elige un curso y entra en **Por estudiante**. Busca una matrícula por nombre. Revisa el perfil, la fecha de sincronización, las notas por componente, las entregas pendientes, las alertas y la evolución.
2. Usa **Generar recomendaciones personalizadas** para obtener diagnóstico, fortalezas, temas identificables, ejercicios y evidencias. Usa **Generar plan de estudio personalizado** para añadir un cronograma de 3, 5, 7 o 14 días. Elige la dedicación diaria y añade indicaciones opcionales.
3. Usa **Editar contenido** o **Regenerar propuesta** para crear una versión pendiente. El historial conserva las versiones anteriores. Puedes filtrar por estado y revisar o descargar cada versión desde **Informes → Plan de estudio personalizado**.
4. Usa **Aprobar plan** y **Confirmar aprobación** después de revisar las evidencias. **Rechazar plan** exige un comentario. La versión aprobada queda habilitada para **Simular envío** y requiere una segunda confirmación. La pantalla muestra el destinatario importado, el mensaje y el PDF adjunto en el buzón local.

Desde UTAIA Assistant puedes solicitar un plan por nombre, pedir planes para los estudiantes con menor nota disponible o ajustar la dedicación del plan anterior. La conversación guarda un enlace a cada propuesta pendiente. El docente aprueba desde el módulo de recomendaciones.

## Evidencias y generación

El servicio académico obtiene calificaciones, entregas, descripciones importadas, alertas y enlaces de actividades autorizadas. Presenta recursos visibles del mismo curso como relacionados cuando coinciden términos con la evidencia de la actividad. Las actividades con títulos genéricos requieren una descripción de Moodle que identifique el tema. Si falta, el plan indica la limitación.

FastAPI usa Qwen3 local para priorizar evidencias y elegir ejercicios pedagógicos permitidos. Solo acepta referencias reales del estudiante correspondiente. El cronograma, el diagnóstico y las citas se ensamblan con valores comprobados y actividades vinculadas a esas evidencias. Si el modelo está ocupado o falla, la vista identifica la priorización basada en registros.

## Persistencia y operaciones

`StudyPlans` guarda cada versión con la matrícula, su docente responsable, fechas, evidencia, contenido y comentarios. `SeriesId` y `Version` identifican la versión. `Revision` es el token de concurrencia. `Superseded` marca una versión histórica y la excluye de revisión o envío. Las revisiones previas y sus adjuntos siguen consultables. El envío registra fecha, cantidad de intentos, estado y una copia cifrada del mensaje y su PDF.

`StudentContacts` usa la clave del curso y del estudiante. El correo se toma del campo autorizado de Moodle y se cifra con ASP.NET Data Protection. El servicio académico y Moodle usan el almacenamiento de claves del despliegue existente. `Activities.Description` incorpora la descripción visible. `0003-AcademicDb.sql` describe el esquema aditivo SQL Server y el arranque aplica el equivalente para SQLite.

| Operación | Ruta |
|---|---|
| Evidencias de una matrícula, nombre o rango autorizado | `GET /api/cursos/{id}/planes/evidencias` |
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
