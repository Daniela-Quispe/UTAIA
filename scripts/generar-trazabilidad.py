from pathlib import Path
import json
import re

root = Path(__file__).resolve().parents[1]
docs = root / "docs"
evidence = docs / "evidencias" / "aceptacion.json"
results = {case["case"]: case for case in json.loads(evidence.read_text(encoding="utf-8"))} if evidence.exists() else {}
routes = [
    ("RF-01", "Identidad JWT y sesiones", "/auth", "Inicio de sesión"),
    ("RF-02", "Cliente y configuración Moodle", "/moodle/estado · /moodle/verificar", "Configuración Moodle"),
    ("RF-03", "Importador REST", "/moodle/sincronizar", "Sincronización"),
    ("RF-03", "Calificaciones y finalización", "/moodle/sincronizar", "Calificaciones y actividades"),
    ("RF-01", "Política por curso", "/usuarios/{id}/asignaciones", "Usuarios y permisos"),
    ("RF-04", "Consultas paginadas", "/cursos · /cursos/{id}/estudiantes", "Mis cursos y estudiantes"),
    ("RF-05", "Indicadores y progreso", "/cursos/{id}/indicadores", "Vista general"),
    ("RF-06", "Perfil y clasificación", "/cursos/{id}/estudiantes/{id}/seguimiento", "Perfil individual"),
    ("RF-07", "Motor de reglas", "/cursos/{id}/alertas", "Alertas y reglas"),
    ("RF-08", "Agregaciones y comparación", "/cursos/{id}/analisis-grupal", "Analítica grupal"),
    ("RF-09", "Agente LangGraph y Ollama", "/agente/consultas", "UTAIA Assistant"),
    ("RF-10", "Propuestas y revisión", "/cursos/{id}/recomendaciones", "Recomendaciones"),
    ("RF-11", "Snapshot e informe PDF", "/cursos/{id}/informes", "Informes"),
    ("RF-12", "Bitácora de eventos", "/auditoria", "Auditoría"),
]
rules = {8: "RN-12", 9: "RN-13", 11: "RN-14, RN-18, RN-19", 12:"RN-14, RN-16", 13:"RN-17", 14:"RN-15"}
original = docs / "originales" / "Planificacion_Sprint1_EduMonitor_AI.md"
checks = [
    (int(m[1]), m[2], m[3], m[2])
    for line in original.read_text(encoding="utf-8-sig").splitlines()
    if (m := re.match(r"\| HU-(0[1-7]) \| (CA-[\d.]+) \| .+? \| (.+?) \|$", line, re.M))
]
cases = {
    8: ["Cronología y escala original", "Estados separados y conteos", "Nota ausente", "Denegación por curso"],
    9: ["Cambiar umbral sin recompilación", "Descenso, atraso y finalización", "Valores, ítems, fecha y regla", "Incompletitud y evaluación omitida", "Fuente y fecha"],
    10: ["Orden y umbral de actividad", "Evolución y escala", "Cobertura insuficiente", "Fuente y fecha"],
    11: ["Promedio coincide con API", "Hechos, inferencias y propuestas", "Actividad inexistente", "Denegación por curso", "Privacidad con monitorización de red"],
    12: ["Acción concreta y actividad", "Justificación con valor y fecha", "Aceptar, ajustar o descartar", "Abstención por falta de datos"],
    13: ["Secciones y fechas obligatorias", "Consulta y descarga reales", "Aviso de datos incompletos", "Denegación por curso"],
    14: ["Eventos de sincronización, consulta y herramienta", "Credenciales ausentes", "Filtros y paginación", "Bloqueo a docentes"],
}
for story, descriptions in cases.items():
    for ordinal, description in enumerate(descriptions, 1):
        checks.append((story, f"CA-{story:02d}.{ordinal}", description, f"CP-{story:02d}.{ordinal}"))
if len(checks) != 69:
    raise RuntimeError(f"Se esperaban 69 criterios y se extrajeron {len(checks)}")

def field(value):
    return value.replace("|", r"\|").replace("\n", " ")

lines = ["# Matriz de trazabilidad", "",
         "Los criterios CA-01.1 a CA-07.7 se extraen del Sprint 1. Los casos CP-08.1 a CP-14.4 proceden de los cuadros de pruebas del Sprint 2. La ejecución pertenece al Sprint 3.", "",
         "El estado refleja la ejecución registrada en [evidencias/aceptacion.json](evidencias/aceptacion.json). Los casos ausentes de la evidencia siguen sin verificación individual. Las reglas RN-01 a RN-11 se citan por referencia en el Sprint 2 y carecen de enunciado numerado en los originales suministrados.", "",
         "| RF | HU | Criterio y resultado esperado | Regla publicada | Componente | Endpoint | Pantalla | Caso | Estado |",
         "|---|---|---|---|---|---|---|---|---|"]
for story, criterion, condition, case in checks:
    rf, module, endpoint, screen = routes[story-1]
    state = results.get(case, {}).get("status", "Sin verificación individual")
    lines.append("|"+"|".join(field(x) for x in (rf,f"HU-{story:02d}",criterion+" · "+condition,rules.get(story,"—"),
                                                module,endpoint,screen,case,state))+"|")
lines.extend(["", "## Requisitos no funcionales", "",
   "| Código | Aplicación y verificación |", "|---|---|",
   "| RNF-01 | JWT, sesiones y permisos probados en API. Configuración HTTPS preparada. |",
   "| RNF-02 | Demostración ficticia, servicio Ollama local, ausencia de secretos en la auditoría. |",
   "| RNF-03 | Estados separados, conservación ante incidencias, datos faltantes y límites de API. |",
   "| RNF-04 | Capturas y pruebas de navegación y diseño adaptable. |",
   "| RNF-05 | Módulos con repositorio Git, README y scripts. |",
   "| RNF-06 | xUnit, pytest, Vitest, Playwright y casos HTTP. |",
   "| RNF-07 | Filtros y paginación, índices y duración de operaciones en evidencias. |",
   "| RNF-08 | Fechas de origen, cobertura, evidencia por alerta y respuestas con fuentes. |",
   "", "Consulta el informe de entrega para el estado de la infraestructura y las verificaciones pendientes.", ""])
(docs / "MATRIZ_TRAZABILIDAD.md").write_text("\n".join(lines), encoding="utf-8")
