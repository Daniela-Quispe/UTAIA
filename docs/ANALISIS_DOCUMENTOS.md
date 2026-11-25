# Análisis documental de UTAIA

Se revisó el Markdown completo del Sprint 1 y las 45 páginas de los dos PDF. Se extrajeron los textos y se renderizaron las páginas para identificar figuras, tablas y bocetos. Las copias históricas de los tres documentos están en [originales](originales/). El prompt maestro adopta el alcance de estas fuentes y define el trabajo nuevo. Sus instrucciones operativas provienen de la solicitud del usuario. Las fechas, estimaciones, participantes y afirmaciones de aprobación de los documentos se registran como contenido histórico.

| Fuente | Alcance y localización |
|---|---|
| Especificación general, pp. 1–3 | MVP, RF-01 a RF-12, RNF-01 a RNF-08, React/.NET/SQL Server, Moodle REST de alcance limitado, IA local con al menos tres herramientas, cálculo determinista, privacidad. |
| Especificación general, pp. 4–5 | Distribución nominal del trabajo por interfaz, backend/Moodle, datos/analítica e IA; plan de seis semanas; prueba de permisos y demostración, repositorio, guía, matriz y registro de contribuciones. |
| Sprint 1, §§1–4 | Microservicios identidad, académico y puerta de entrada, adaptador Moodle y bases lógicas por servicio; React/.NET 10/EF/SQL Server. |
| Sprint 1, §§5–9 | RF/RNF, Scrum y HU-01 a HU-07. Hay 39 criterios publicados; se preserva su identificación original en la matriz. Bocetos M-01 a M-05 descritos en texto. |
| Sprint 1, §§10–17 | 32 SP, 36 tareas, 61 h de tareas, 72 h con ceremonias. Planificación y responsables históricos. DoD incluye revisión, pruebas, documentación y aprobación del PO. |
| Sprint 2, pp. 4–8 | Incremento de especificación y diseño. RN-12 a RN-19 en p. 7. 39 SP, 33 tareas, 50 h estimadas y 72 h netas. |
| Sprint 2, pp. 9–10 | Figuras 1–3. Componentes, entidades y secuencia. El agente consulta con identidad delegada, usa herramientas de solo lectura y registra auditoría. |
| Sprint 2, pp. 11–31 | HU-08 a HU-14. DTO de seguimiento/analítica, reglas y evidencias, consultas/respuestas/llamadas, recomendaciones, informes y bitácora. Las figuras 4–11 definen M-07 a M-14. Incluyen escala y estados, gestión de umbrales, evidencias, resultados insuficientes, bloques del asistente, revisión de propuestas, vista previa y filtros de auditoría. |
| Sprint 2, pp. 32–40 | CP-08.1 a CP-14.4, 30 casos, matriz, tareas, impedimentos y compromiso histórico. El índice tiene un marcador inválido para DoD. Las casillas de firma del documento aparecen sin marcar. |
| Prompt maestro, §§3–33 | El Sprint 3 construye y verifica el alcance integral, incluyendo progreso, sincronización real, IA, 20 pantallas, documentación y despliegue. |

## Decisiones ante diferencias

- Se adopta el diseño de servicios del Sprint 2 y del prompt maestro. La guía original presenta microservicios como opcionales para el MVP.
- Se mantiene Sprint 2 como diseño. Las pruebas y el código nuevo se atribuyen al Sprint 3. Las etiquetas «existente» de Sprint 2 describen su supuesto de trabajo.
- Se añade progreso en Sprint 3, tal como exige RF-05 completo.
- Los períodos usan asignación administrativa o fechas publicadas por Moodle. Si Moodle no ofrece ninguna de esas referencias, se informa la ausencia.
- El formato elegido es PDF, exigido por el prompt maestro. Los umbrales de demostración son configurables y están sujetos a validación académica.
- Sprint 2 remite a RN-01 a RN-11. El Markdown entregado carece de una tabla numerada con esas reglas. Se verifican las restricciones explícitas de autorización, datos ausentes, redondeo/escala, fuente, paginación y demás criterios sin atribuirles textos originales inexistentes.
- El Sprint 2 enumera los casos de prueba; el Sprint 1 publica criterios verificables. En este último se asignan identificadores de ejecución con el mismo código CA.
- Los datos del laboratorio son ficticios. La guía y el informe de pruebas distinguen comprobaciones locales, pruebas de contrato y comprobaciones en Moodle.

## Reglas publicadas en el Sprint 2

| Código | Conducta |
|---|---|
| RN-12 | Separar sin entrega, pendiente de calificar y completada; declarar la falta de evidencia. |
| RN-13 | Umbrales configurables, evidencia y redacción académica sin etiquetas definitivas. |
| RN-14 | Herramientas controladas, hechos/inferencias/recomendaciones separados, incertidumbre y decisión docente. |
| RN-15 | Auditar sincronizaciones, consultas y herramientas, excluyendo secretos. |
| RN-16 | Generar propuestas solo con indicadores suficientes, enlazados a la evidencia. |
| RN-17 | Período, métricas, hallazgos, recomendaciones, fecha de actualización y aviso de incompletitud en informes. |
| RN-18 | Modelo local y protección de información identificable. |
| RN-19 | Herramientas de lectura sujetas a identidad, rol, curso y mínimo privilegio. |

## Evaluación y secuencia

Moodle y permisos 2 puntos; funciones y dashboard 2; analítica y alertas 1,5; agente y recomendaciones 2,5; pruebas y documentación 1; demostración y contribución 1. El orden operativo es identidad y datos, sincronización y analítica, herramientas del agente, recomendaciones e informes, luego verificación integrada y demostración.
