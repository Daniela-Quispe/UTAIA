# Matriz de trazabilidad

## Verificación de la entrega actual

| Alcance | Estado | Evidencia |
|---|---|---|
| Sprint 1 · autenticación, cierre de sesión y acceso al curso | Aprobado en regresión | [CA-01 y CA-05](evidencias/entrega-regresion.json) |
| HU-08 a HU-10 · evaluación, alertas y análisis grupal | Aprobado en regresión | [CP-08 a CP-10](evidencias/entrega-regresion.json) |
| HU-11 y HU-12 · asistente, trazabilidad y recomendaciones | Aprobado en la interfaz y en regresión de HU-11 | [20 intercambios](evidencias/asistente-ui-ampliada.json) · [CP-11](evidencias/asistente-regresion-ia.json) · [Cancelación](evidencias/asistente-cancelacion.json) · [Privacidad](evidencias/asistente-seguridad-final.json) |
| HU-13 · informe, descarga y datos incompletos | Aprobado en la interfaz y en regresión | [Informes y permisos](evidencias/informes-ui.json) · [CP-13](evidencias/entrega-regresion.json) · [Cero en el PDF](evidencias/sincronizacion-nota-cero.pdf) |
| HU-14 · auditoría y denegación docente | Aprobado en regresión | [CP-14](evidencias/entrega-regresion.json) |
| Sprint 3 · recálculo Moodle y sincronización repetible | Aprobado de extremo a extremo | [Nota cero, recálculos y restauración](evidencias/asistente-ui-ampliada.json) |
| Sprint 3 · escala 0 a 10 en Moodle | Aprobado por comparación REST y reconciliación del libro | [Equivalencia y pendientes](evidencias/escala10-moodle.json) · [Ítems visibles y ocultos](evidencias/escala10-db.json) · [Migración repetida](evidencias/escala10-idempotencia.json) |
| Sprint 3 · escala, ponderaciones y sincronización | Aprobado de extremo a extremo en los dos cursos ficticios | [Interfaz, alertas y asistente](evidencias/escala10-ui.json) · [PDF con nota actualizada](evidencias/escala10-nota-cero.pdf) · [Pruebas .NET](evidencias/escala10-net.trx) |
| SQL Server · seis catálogos y HTTPS con verificación de CA | Bloqueado desde Codex. Puerta de enlace alcanzable con diagnóstico TLS. | [Sondeo](evidencias/entrega-https-sondeo.json) |

Los estados de las tablas siguientes corresponden a los criterios probados en la aceptación histórica. Cada ejecución se conserva con su propio registro.

## Extensión experimental de planes

| Alcance relacionado | Evidencia de la ampliación |
|---|---|
| HU-08 y HU-12 · perfil, refuerzo, actividades y criterios | [Contraste en la interfaz con Moodle](evidencias/planes-ui.json) |
| HU-11 · planes conversacionales y contexto | [Planes individuales, ajuste y selección por nota](evidencias/planes-ui.json) |
| HU-13 · modalidad de PDF del plan | [Adjunto de la versión aprobada](evidencias/plan-estudio-aprobado.pdf) · [Cronograma de 14 días](evidencias/plan-estudio-14-dias.pdf) |
| HU-14 · revisión, autorización y entrega simulada | [Historial, concurrencia, reintentos y permisos](evidencias/planes-ui.json) |

El buzón simulado y la aprobación de planes amplían el alcance después de los tres sprints. [Diseño, API y límites](PLANES_ESTUDIO.md).

La actualización de parciales añadió verificación de las ponderaciones, sincronización desde el botón de docente, consulta de la nota actualizada por el agente, autorización, alertas e informes. [Prueba de extremo a extremo](evidencias/parciales-e2e.json).

Los criterios CA-01.1 a CA-07.7 se extraen del Sprint 1. Los casos CP-08.1 a CP-14.4 proceden de los cuadros de pruebas del Sprint 2. La ejecución pertenece al Sprint 3.

El estado refleja la ejecución registrada en [evidencias/aceptacion.json](evidencias/aceptacion.json). Los casos ausentes de la evidencia siguen sin verificación individual. Las reglas RN-01 a RN-11 se citan por referencia en el Sprint 2 y carecen de enunciado numerado en los originales suministrados.

| RF | HU | Criterio y resultado esperado | Regla publicada | Componente | Endpoint | Pantalla | Caso | Estado |
|---|---|---|---|---|---|---|---|---|
|RF-01|HU-01|CA-01.1 · El docente llega a «Cursos» y el administrador a «Administración»; el token contiene el rol.|—|Identidad JWT y sesiones|/auth|Inicio de sesión|CA-01.1|Aprobado|
|RF-01|HU-01|CA-01.2 · Respuesta 401 con el mismo mensaje, exista o no el correo.|—|Identidad JWT y sesiones|/auth|Inicio de sesión|CA-01.2|Aprobado|
|RF-01|HU-01|CA-01.3 · Respuesta 401 y redirección a la pantalla de inicio de sesión.|—|Identidad JWT y sesiones|/auth|Inicio de sesión|CA-01.3|Aprobado|
|RF-01|HU-01|CA-01.4 · Respuesta 403; el menú solo muestra opciones del rol.|—|Identidad JWT y sesiones|/auth|Inicio de sesión|CA-01.4|Aprobado|
|RF-01|HU-01|CA-01.5 · Contraseñas con hash y clave de firma del token leída de variables de entorno.|—|Identidad JWT y sesiones|/auth|Inicio de sesión|CA-01.5|Aprobado|
|RF-01|HU-01|CA-01.6 · Al volver atrás o recargar se exige iniciar sesión.|—|Identidad JWT y sesiones|/auth|Inicio de sesión|CA-01.6|Aprobado|
|RF-02|HU-02|CA-02.1 · El token no aparece en pantalla (solo enmascarado), en respuestas de la API ni en registros.|—|Cliente y configuración Moodle|/moodle/estado · /moodle/verificar|Configuración Moodle|CA-02.1|Aprobado|
|RF-02|HU-02|CA-02.2 · Se muestra el nombre del sitio Moodle obtenido de sus servicios web.|—|Cliente y configuración Moodle|/moodle/estado · /moodle/verificar|Configuración Moodle|CA-02.2|Aprobado|
|RF-02|HU-02|CA-02.3 · Mensaje distinto para URL inalcanzable y para token rechazado; estado «sin conexión».|—|Cliente y configuración Moodle|/moodle/estado · /moodle/verificar|Configuración Moodle|CA-02.3|Aprobado|
|RF-02|HU-02|CA-02.4 · Mensaje de tiempo agotado; la pantalla permite reintentar.|—|Cliente y configuración Moodle|/moodle/estado · /moodle/verificar|Configuración Moodle|CA-02.4|Aprobado|
|RF-02|HU-02|CA-02.5 · Respuesta 403.|—|Cliente y configuración Moodle|/moodle/estado · /moodle/verificar|Configuración Moodle|CA-02.5|Aprobado|
|RF-03|HU-03|CA-03.1 · El resumen muestra totales de cursos y matriculados que coinciden con los de Moodle de pruebas.|—|Importador REST|/moodle/sincronizar|Sincronización|CA-03.1|Aprobado|
|RF-03|HU-03|CA-03.2 · Los totales en la base de datos permanecen iguales si Moodle no cambió.|—|Importador REST|/moodle/sincronizar|Sincronización|CA-03.2|Aprobado|
|RF-03|HU-03|CA-03.3 · El historial muestra un registro con estado «exitosa», «con errores» o «fallida».|—|Importador REST|/moodle/sincronizar|Sincronización|CA-03.3|Aprobado|
|RF-03|HU-03|CA-03.4 · Estado «con errores» y el curso omitido aparece en la lista de errores.|—|Importador REST|/moodle/sincronizar|Sincronización|CA-03.4|Aprobado|
|RF-03|HU-03|CA-03.5 · Estado «fallida» y los datos anteriores se conservan.|—|Importador REST|/moodle/sincronizar|Sincronización|CA-03.5|Aprobado|
|RF-03|HU-04|CA-04.1 · Conteo de ítems y notas coincide con el curso de pruebas.|—|Calificaciones y finalización|/moodle/sincronizar|Calificaciones y actividades|CA-04.1|Aprobado|
|RF-03|HU-04|CA-04.2 · El valor ausente es distinguible de 0 en la base de datos.|—|Calificaciones y finalización|/moodle/sincronizar|Calificaciones y actividades|CA-04.2|Aprobado|
|RF-03|HU-04|CA-04.3 · Ningún estado se infiere ni se inventa.|—|Calificaciones y finalización|/moodle/sincronizar|Calificaciones y actividades|CA-04.3|Aprobado|
|RF-03|HU-04|CA-04.4 · Fecha visible y coherente con el historial.|—|Calificaciones y finalización|/moodle/sincronizar|Calificaciones y actividades|CA-04.4|Aprobado|
|RF-03|HU-04|CA-04.5 · Error en el historial con el curso y el ítem afectados.|—|Calificaciones y finalización|/moodle/sincronizar|Calificaciones y actividades|CA-04.5|Aprobado|
|RF-01|HU-05|CA-05.1 · El curso aparece en la lista del docente.|—|Política por curso|/usuarios/{id}/asignaciones|Usuarios y permisos|CA-05.1|Aprobado|
|RF-01|HU-05|CA-05.2 · Respuesta 403 sin datos del curso.|—|Política por curso|/usuarios/{id}/asignaciones|Usuarios y permisos|CA-05.2|Aprobado|
|RF-01|HU-05|CA-05.3 · Un estudiante matriculado solo en un curso ajeno no aparece.|—|Política por curso|/usuarios/{id}/asignaciones|Usuarios y permisos|CA-05.3|Aprobado|
|RF-01|HU-05|CA-05.4 · Respuesta 403 en la siguiente consulta.|—|Política por curso|/usuarios/{id}/asignaciones|Usuarios y permisos|CA-05.4|Aprobado|
|RF-01|HU-05|CA-05.5 · Modificar parámetros de la petición no permite ver cursos de otro docente.|—|Política por curso|/usuarios/{id}/asignaciones|Usuarios y permisos|CA-05.5|Aprobado|
|RF-04|HU-06|CA-06.1 · Lista limitada por página y sin cursos ajenos.|—|Consultas paginadas|/cursos · /cursos/{id}/estudiantes|Mis cursos y estudiantes|CA-06.1|Aprobado|
|RF-04|HU-06|CA-06.2 · Todos los cursos mostrados pertenecen al período elegido.|—|Consultas paginadas|/cursos · /cursos/{id}/estudiantes|Mis cursos y estudiantes|CA-06.2|Aprobado|
|RF-04|HU-06|CA-06.3 · Lista paginada y coherente con la importación.|—|Consultas paginadas|/cursos · /cursos/{id}/estudiantes|Mis cursos y estudiantes|CA-06.3|Aprobado|
|RF-04|HU-06|CA-06.4 · Solo aparecen estudiantes cuyo nombre contiene el texto.|—|Consultas paginadas|/cursos · /cursos/{id}/estudiantes|Mis cursos y estudiantes|CA-06.4|Aprobado|
|RF-04|HU-06|CA-06.5 · Resultado coincide con el estado elegido.|—|Consultas paginadas|/cursos · /cursos/{id}/estudiantes|Mis cursos y estudiantes|CA-06.5|Aprobado|
|RF-04|HU-06|CA-06.6 · Mensaje «Sin resultados» y no una tabla vacía sin explicación.|—|Consultas paginadas|/cursos · /cursos/{id}/estudiantes|Mis cursos y estudiantes|CA-06.6|Aprobado|
|RF-05|HU-07|CA-07.1 · Por ejemplo «7,8 / 10»; cada ítem se normaliza por su escala máxima y la escala usada se indica.|—|Indicadores y progreso|/cursos/{id}/indicadores|Vista general|CA-07.1|Aprobado|
|RF-05|HU-07|CA-07.2 · La suma de estudiantes de los rangos es igual al número de estudiantes con calificación.|—|Indicadores y progreso|/cursos/{id}/indicadores|Vista general|CA-07.2|Aprobado|
|RF-05|HU-07|CA-07.3 · Texto del tipo «N de M actividades evaluadas».|—|Indicadores y progreso|/cursos/{id}/indicadores|Vista general|CA-07.3|Aprobado|
|RF-05|HU-07|CA-07.4 · Las notas ausentes no se cuentan como cero.|—|Indicadores y progreso|/cursos/{id}/indicadores|Vista general|CA-07.4|Aprobado|
|RF-05|HU-07|CA-07.5 · Pie del panel con ambos datos.|—|Indicadores y progreso|/cursos/{id}/indicadores|Vista general|CA-07.5|Aprobado|
|RF-05|HU-07|CA-07.6 · Mensaje explícito y ninguna métrica numérica.|—|Indicadores y progreso|/cursos/{id}/indicadores|Vista general|CA-07.6|Aprobado|
|RF-05|HU-07|CA-07.7 · Respuesta 403.|—|Indicadores y progreso|/cursos/{id}/indicadores|Vista general|CA-07.7|Aprobado|
|RF-06|HU-08|CA-08.1 · Cronología y escala original|RN-12|Perfil y clasificación|/cursos/{id}/estudiantes/{id}/seguimiento|Perfil individual|CP-08.1|Aprobado|
|RF-06|HU-08|CA-08.2 · Estados separados y conteos|RN-12|Perfil y clasificación|/cursos/{id}/estudiantes/{id}/seguimiento|Perfil individual|CP-08.2|Aprobado|
|RF-06|HU-08|CA-08.3 · Nota ausente|RN-12|Perfil y clasificación|/cursos/{id}/estudiantes/{id}/seguimiento|Perfil individual|CP-08.3|Aprobado|
|RF-06|HU-08|CA-08.4 · Denegación por curso|RN-12|Perfil y clasificación|/cursos/{id}/estudiantes/{id}/seguimiento|Perfil individual|CP-08.4|Aprobado|
|RF-07|HU-09|CA-09.1 · Cambiar umbral sin recompilación|RN-13|Motor de reglas|/cursos/{id}/alertas|Alertas y reglas|CP-09.1|Aprobado|
|RF-07|HU-09|CA-09.2 · Descenso, atraso y finalización|RN-13|Motor de reglas|/cursos/{id}/alertas|Alertas y reglas|CP-09.2|Aprobado|
|RF-07|HU-09|CA-09.3 · Valores, ítems, fecha y regla|RN-13|Motor de reglas|/cursos/{id}/alertas|Alertas y reglas|CP-09.3|Aprobado|
|RF-07|HU-09|CA-09.4 · Incompletitud y evaluación omitida|RN-13|Motor de reglas|/cursos/{id}/alertas|Alertas y reglas|CP-09.4|Aprobado|
|RF-07|HU-09|CA-09.5 · Fuente y fecha|RN-13|Motor de reglas|/cursos/{id}/alertas|Alertas y reglas|CP-09.5|Aprobado|
|RF-08|HU-10|CA-10.1 · Orden y umbral de actividad|—|Agregaciones y comparación|/cursos/{id}/analisis-grupal|Analítica grupal|CP-10.1|Aprobado|
|RF-08|HU-10|CA-10.2 · Evolución y escala|—|Agregaciones y comparación|/cursos/{id}/analisis-grupal|Analítica grupal|CP-10.2|Aprobado|
|RF-08|HU-10|CA-10.3 · Cobertura insuficiente|—|Agregaciones y comparación|/cursos/{id}/analisis-grupal|Analítica grupal|CP-10.3|Aprobado|
|RF-08|HU-10|CA-10.4 · Fuente y fecha|—|Agregaciones y comparación|/cursos/{id}/analisis-grupal|Analítica grupal|CP-10.4|Aprobado|
|RF-09|HU-11|CA-11.1 · Promedio coincide con API|RN-14, RN-18, RN-19|Agente LangGraph y Ollama|/agente/consultas|UTAIA Assistant|CP-11.1|Aprobado|
|RF-09|HU-11|CA-11.2 · Hechos, inferencias y propuestas|RN-14, RN-18, RN-19|Agente LangGraph y Ollama|/agente/consultas|UTAIA Assistant|CP-11.2|Aprobado|
|RF-09|HU-11|CA-11.3 · Actividad inexistente|RN-14, RN-18, RN-19|Agente LangGraph y Ollama|/agente/consultas|UTAIA Assistant|CP-11.3|Aprobado|
|RF-09|HU-11|CA-11.4 · Denegación por curso|RN-14, RN-18, RN-19|Agente LangGraph y Ollama|/agente/consultas|UTAIA Assistant|CP-11.4|Aprobado|
|RF-09|HU-11|CA-11.5 · Privacidad con monitorización de red|RN-14, RN-18, RN-19|Agente LangGraph y Ollama|/agente/consultas|UTAIA Assistant|CP-11.5|Aprobado|
|RF-10|HU-12|CA-12.1 · Acción concreta y actividad|RN-14, RN-16|Propuestas y revisión|/cursos/{id}/recomendaciones|Recomendaciones|CP-12.1|Aprobado|
|RF-10|HU-12|CA-12.2 · Justificación con valor y fecha|RN-14, RN-16|Propuestas y revisión|/cursos/{id}/recomendaciones|Recomendaciones|CP-12.2|Aprobado|
|RF-10|HU-12|CA-12.3 · Aceptar, ajustar o descartar|RN-14, RN-16|Propuestas y revisión|/cursos/{id}/recomendaciones|Recomendaciones|CP-12.3|Aprobado|
|RF-10|HU-12|CA-12.4 · Abstención por falta de datos|RN-14, RN-16|Propuestas y revisión|/cursos/{id}/recomendaciones|Recomendaciones|CP-12.4|Aprobado|
|RF-11|HU-13|CA-13.1 · Secciones y fechas obligatorias|RN-17|Snapshot e informe PDF|/cursos/{id}/informes|Informes|CP-13.1|Aprobado|
|RF-11|HU-13|CA-13.2 · Consulta y descarga reales|RN-17|Snapshot e informe PDF|/cursos/{id}/informes|Informes|CP-13.2|Aprobado|
|RF-11|HU-13|CA-13.3 · Aviso de datos incompletos|RN-17|Snapshot e informe PDF|/cursos/{id}/informes|Informes|CP-13.3|Aprobado|
|RF-11|HU-13|CA-13.4 · Denegación por curso|RN-17|Snapshot e informe PDF|/cursos/{id}/informes|Informes|CP-13.4|Aprobado|
|RF-12|HU-14|CA-14.1 · Eventos de sincronización, consulta y herramienta|RN-15|Bitácora de eventos|/auditoria|Auditoría|CP-14.1|Aprobado|
|RF-12|HU-14|CA-14.2 · Credenciales ausentes|RN-15|Bitácora de eventos|/auditoria|Auditoría|CP-14.2|Aprobado|
|RF-12|HU-14|CA-14.3 · Filtros y paginación|RN-15|Bitácora de eventos|/auditoria|Auditoría|CP-14.3|Aprobado|
|RF-12|HU-14|CA-14.4 · Bloqueo a docentes|RN-15|Bitácora de eventos|/auditoria|Auditoría|CP-14.4|Aprobado|

## Requisitos no funcionales

| Código | Aplicación y verificación |
|---|---|
| RNF-01 | JWT, sesiones, permisos y cookies Secure probados. TLS 1.3 verificado con Kestrel/YARP y certificado de prueba. Falta ejecutar el despliegue HTTPS de Caddy con SQL Server. |
| RNF-02 | Demostración ficticia, servicio Ollama local, ausencia de secretos en la auditoría. |
| RNF-03 | Estados separados, conservación ante incidencias, datos faltantes y límites de API. |
| RNF-04 | Capturas y pruebas de navegación y diseño adaptable. |
| RNF-05 | Módulos con repositorio Git, README y scripts. |
| RNF-06 | xUnit, pytest, Vitest, Playwright y casos HTTP. |
| RNF-07 | Filtros y paginación, índices y duración de operaciones en evidencias. |
| RNF-08 | Fechas de origen, cobertura, evidencia por alerta y respuestas con fuentes. |

Consulta el informe de entrega para el estado de la infraestructura y las verificaciones pendientes.

## Verificación complementaria del módulo pedagógico

| Alcance | Criterio observado | Evidencia |
|---|---|---|
| RF-03, RF-04 y RF-06 | Los planes conservan la nota, el aporte ponderado y el estado observado. El cero de Historias de usuario se distingue de una entrega vencida. Los enunciados genéricos quedan como verificación de cobertura. | [Pruebas en la interfaz](evidencias/pedagogia-ui.json) |
| RF-09 y RF-10 | Qwen3 produce intervenciones distintas con objetivo, justificación, acciones, entregable e indicador. El docente puede revisar las recomendaciones individuales y grupales. Los resultados del grupo se basan en datos agregados. | [Pruebas en la interfaz](evidencias/pedagogia-ui.json) |
| RF-10, RF-11 y RF-12 | Un plan de UTAIA Assistant pasó por edición, rechazo y aprobación de una nueva versión. Se verificó el PDF y se impidieron los envíos sin aprobación o confirmación. El reintento conservó un solo mensaje simulado. | [Registro de pruebas](evidencias/pedagogia-ui.json) · [Plan de UTAIA Assistant aprobado](evidencias/pedagogia-asistente-aprobado.pdf) |
| RF-11 y RNF-04 | Planes A4 con prioridad, evidencias y cronogramas hasta el día 28. Se revisaron todas las páginas de los ejemplares y la vista móvil de 390 px. | [Plan individual aprobado](evidencias/pedagogia-plan-aprobado.pdf) · [Plan de cuatro semanas](evidencias/pedagogia-plan-cuatro-semanas.pdf) · [Vista móvil](evidencias/pedagogia-vista-movil.png) |
| RF-01 a RF-12 | Regresión de los tres sprints sobre servicios distribuidos, Moodle y Ollama. | [Resultados por criterio](evidencias/pedagogia-regresion.json) |
| RNF-01, RNF-02 y RNF-08 | Rutas y permisos por API Gateway, estado persistido en SQLite, TLS local y destinos de red de Ollama. SQL Server y Caddy con Compose quedan pendientes de acceso al motor Docker. | [Verificación de infraestructura](evidencias/pedagogia-infraestructura.json) |

## Verificación complementaria del correo

| Alcance | Criterio | Verificación |
|---|---|---|
| RF-03, RF-06 y RNF-08 | Destinatario autorizado recuperado de Moodle por matrícula. | [Comparación contra Moodle y prueba con foto autorizada](evidencias/correo-ui.json). |
| RF-09 y RF-10 | El asistente consulta estados. Solo el docente propietario revisa y confirma el envío del plan. | [Intención, permisos y flujo en Chromium](evidencias/correo-ui.json). |
| RF-11 y RF-12 | El adjunto coincide con el PDF aprobado. Se registran aceptación, simulación, error y resultado incierto. | [SHA-256 y persistencia del buzón](evidencias/correo-ui.json), pruebas de reserva y respuestas con doble SMTP. |
| RNF-01 y RNF-02 | Administrador comprueba conexión sin enviar. El Gmail real requiere credenciales y autorización. | [HTTPS local y permisos](evidencias/correo-https-local.json) · [Configuración SMTP](SMTP.md). Autenticación y envío real pendientes. |
| RF-01 a RF-12 | Regresión de los módulos existentes y conservación de las intervenciones individuales y grupales. | [64 casos de regresión](evidencias/correo-regresion.json) · [Comprobaciones pedagógicas](evidencias/correo-ui.json). |
