# UTAIA Assistant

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
