# UTAIA Assistant

El asistente consulta planes pendientes, aprobados sin enviar, envíos registrados, fallos e historial del curso. Las consultas respetan el alcance docente y presentan estados sin exponer direcciones ni cuerpos de correo. Las decisiones de aprobación y las confirmaciones de envío se realizan desde la interfaz del plan. [Notificaciones y correo](SMTP.md).

Para planes de estudio, el asistente consulta evidencias de matrícula, actividades, temas y alertas bajo el mismo usuario. Puede preparar un plan por estudiante, tomar los promedios disponibles más bajos o cambiar la dedicación de un plan guardado en la conversación. Guarda las nuevas versiones como pendientes y enlaza a la revisión docente. [Planes de estudio](PLANES_ESTUDIO.md).

## Resolución, contexto y transmisión

Las consultas de clasificación, desglose individual, explicación del cálculo, comparación de parciales, estados pendientes, progreso, seguimiento, recomendaciones e informes pasan por un resolutor académico. El contexto de un seguimiento conserva curso, identificadores de estudiantes, parcial y componente. El servicio recupera los datos de nuevo en cada consulta. Esto permite usar la calificación que acaba de sincronizarse. La selección de seguimiento dentro de un grupo usa primero el número de alertas vigentes y luego el de entregas vencidas.

Las tablas de clasificación y comparación abarcan todos los matriculados del alcance. Los gráficos de estudiantes muestran hasta doce entradas para conservar la legibilidad. La priorización local de recomendaciones envía a Qwen3 hasta doce candidatos que tienen varias evidencias elegibles. Las propuestas restantes se construyen con los datos de cada estudiante y las reglas pedagógicas. La respuesta indica cuántas priorizó el modelo.

- **GET /api/cursos/{id}/evaluacion/evidencias** prepara las calificaciones, escalas, pesos, aportes, estados, posiciones, diferencias, alertas y proyecciones del ámbito autorizado. La API valida al docente y las matrículas antes de devolver evidencias.
- La respuesta presenta primero los resultados del ámbito consultado. Los valores se obtienen del backend. Cada fila de una calificación identifica el parcial, el componente, la escala Moodle, el peso y la contribución. Un cero confirmado conserva su valor.
- El generador de recomendaciones usa alertas y actividades del mismo estudiante. Qwen3 prioriza entre evidencias válidas. El sistema verifica que cada elección pertenezca a ese estudiante y formula la acción con esas evidencias. Cuando el modelo está ocupado, se conserva la primera evidencia priorizada por el backend.
- **POST /api/agente/consultas/flujo** transmite eventos NDJSON de progreso, texto verificado y resultado final. Los fragmentos estructurados de Ollama se validan antes de mostrarse como afirmaciones. La conversación guarda el mensaje final únicamente al completar el flujo. El cliente identifica cada solicitud con `requestId`. **POST /api/agente/consultas/{id}/cancelar** detiene la tarea en curso de la cuenta autenticada y la interfaz cierra el flujo.
- Las consultas abiertas conservan el planificador de LangGraph y sus herramientas autorizadas. Las lecturas independientes se pueden ejecutar en paralelo y una misma ruta con los mismos parámetros se consulta una sola vez por turno.

Para ejecutar la verificación en la interfaz de laboratorio, inicia Moodle y UTAIA y ejecuta **node scripts/verificar-asistente-ui.cjs** desde la raíz del proyecto. La prueba usa las cuentas de laboratorio guardadas en .runtime, comprueba contenido y restaura la nota ficticia que modifica.

El servicio FastAPI coordina LangGraph y Qwen3 4B Instruct en Ollama. La primera llamada estructurada selecciona herramientas según la pregunta. Las herramientas son operaciones HTTP de lectura y conservan el JWT del docente. El grafo reúne resultados con fecha y contexto, y solicita al modelo una respuesta estructurada en español. La aplicación permite navegar a las fuentes y conserva la conversación por propietario.

| Herramienta | Datos que consulta |
|---|---|
| `obtener_indicadores_curso` | Matrícula, promedio UTAIA, finalización, cobertura y alertas. |
| `obtener_seguimiento_estudiante` | Perfil permitido, notas, estados y fechas por actividad. |
| `listar_alertas` | Reglas activadas, umbrales y evidencia del curso o del estudiante. |
| `obtener_resultados_actividades` | Promedios, tendencia y cobertura por actividad. |
| `listar_cursos_autorizados` | Cursos y períodos asignados al docente. |
| `buscar_estudiante` | Coincidencias por nombre. Una búsqueda ambigua requiere aclaración. |
| `obtener_actividades` | Ítems, fechas y estados de entrega y finalización. |
| `obtener_calificaciones` | Valor original, escala, resultado y estado. |
| `consultar_recomendaciones` | Propuestas registradas y sus estados. |
| `comparar_periodos` | Promedio y cobertura de dos períodos compatibles y autorizados. |
| `obtener_evaluacion` | Parciales, aportes, proyección, resultados, pendientes y comparaciones sobre el libro del curso autorizado. |
| `comparar_evaluaciones` | Dos estudiantes del curso o dos cursos autorizados, identificados por nombre. |

Las consultas de saludo y ayuda responden sin inferencia ni herramientas. Las preguntas académicas reconocibles consultan directamente los endpoints adecuados. Un análisis completo combina evaluación, indicadores, alertas y propuestas con lecturas independientes en paralelo. La API proporciona los datos numéricos y el modelo local redacta con las evidencias.

Las proposiciones del modelo requieren referencias válidas. El sistema filtra números que carecen de respaldo en la evidencia recibida. Las tablas y los gráficos se construyen con valores de la API. La política valida el acceso al curso y al estudiante en cada llamada. El asistente comunica la incertidumbre si no cuenta con información suficiente. Las propuestas se revisan desde el módulo de recomendaciones y el agente opera en modo de lectura.

En producción mantén FastAPI, YARP interno y Ollama en la red privada. Usa un modelo local, un valor de **UTAIA_AGENT_KEY** administrado como secreto y una instancia con egress externo restringido. El registro opcional de red contiene método, host, puerto y estado. Las [evidencias del agente](evidencias/destinos-agente.json) corresponden al laboratorio local.
