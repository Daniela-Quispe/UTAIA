# Entrega del Sprint 3

## Ejecución observada

| Componente | Dirección local |
|---|---|
| UTAIA y puerta de enlace .NET con YARP | http://127.0.0.1:5189 |
| Servicios internos de identidad, académico, Moodle, alertas, informes y auditoría | 127.0.0.1:5192–5197 |
| Servicio FastAPI y LangGraph | http://127.0.0.1:8002 |
| Ollama 0.40.14 con Qwen3 4B Instruct | http://127.0.0.1:11435 |
| Moodle 4.5.16 de laboratorio | http://127.0.0.1:8080 |
| MariaDB de Moodle | 127.0.0.1:33308 |

En [README](../README.md) están los comandos de instalación, inicio y detención. Para iniciar la aplicación con los datos probados, usa **.runtime/api-live** como parámetro **DataDirectory**. Los servicios de IA y Moodle funcionan localmente. El token Moodle y las credenciales iniciales están en almacenamiento privado ignorado por Git. Desde **Iniciar sesión** puedes entrar a los datos ficticios mediante **Explorar como docente**. El comando **scripts/demo-password.ps1** obtiene la contraseña inicial del administrador para una terminal privada.

El entorno local de demostración usa SQLite y seis contextos de EF Core. Los servicios .NET se pueden lanzar juntos o en seis procesos por detrás de YARP, con comprobación de sesiones y acceso al curso en cada módulo. Algunas operaciones consultan contextos de otros módulos para aplicar permisos, producir informes y sincronizar notas. Completar el aislamiento de persistencia exige reemplazar esos accesos internos por contratos de servicio.

La instalación Docker respondió HTTP 200 en **https://localhost:8443/api/health** con el perfil de identidad de producción. El arranque de ese perfil inicializa los seis contextos configurados con SQL Server. El canal Docker devuelve acceso denegado a la sesión de Codex. La consulta directa de catálogos y la comprobación con la CA local se registran con **scripts/verificar-sql-compose.ps1** desde una sesión con acceso al motor Docker Desktop. [Respuesta del despliegue](evidencias/docker-health.json).

## Demostración

1. Entra como administrador y verifica Moodle. Ejecuta una sincronización global y revisa sus cantidades y estado.
2. En **Usuarios y permisos**, asigna **Metodologías Ágiles · Laboratorio** al docente de demostración.
3. Entra como docente, selecciona el curso de laboratorio y abre **Estudiantes**. El perfil de Ana Luna permite revisar un avatar de Moodle, una nota cero y la escala de las actividades.
4. En **UTAIA Assistant**, pregunta por el promedio, las alertas o las actividades con menor resultado. Abre **Fuentes y herramientas** para consultar la evidencia y el ámbito de la consulta.
5. Revisa una propuesta en **Recomendaciones**. Genera un informe del curso o individual, consulta la vista previa y descarga el PDF.
6. En el laboratorio, el administrador puede actualizar la nota sintética mediante **infrastructure/moodle/grade-lab.php**. Tras una sincronización por curso, consulta el cambio en el perfil.
7. Comprueba el rechazo de un docente sin el curso asignado y abre **Auditoría** con la cuenta administrativa.

## Evidencias

- Se aprobaron los 39 criterios recorridos del Sprint 1 y los 30 casos del Sprint 2. Los primeros incluyen dos casos ejecutados con xUnit. Los resultados finales de aceptación no registran casos fallidos. [Matriz de trazabilidad](MATRIZ_TRAZABILIDAD.md) · [Resultados de aceptación](evidencias/aceptacion.json).
- [Sincronización de Moodle](evidencias/moodle.json). Dos cursos, 12 matrículas y 38 registros de calificación. La repetición creó cero cursos y actualizó dos. La foto se obtuvo con permiso y se denegó a otro docente.
- [Actualización de una nota desde Moodle](evidencias/actualizacion-moodle.json). Cambiar de 0 a 3 elevó el promedio individual de 6,08 a 6,83 y el grupal de 7,59 a 7,71. Se restauraron los valores al concluir.
- Se aprobaron 12 pruebas de xUnit, 2 de Vitest, 3 de Playwright y 6 de pytest. Playwright cubrió navegación, informe, descarga y cinco resoluciones. [Resultados .NET](evidencias/resultados-net.trx) · [Informe de pruebas](SEGURIDAD_PRUEBAS_RENDIMIENTO.md).
- Se comprobaron seis procesos .NET detrás de YARP, la correspondencia de módulos, la foto Moodle autorizada y la denegación docente de auditoría. [Verificación de topología](evidencias/topologia-local.json).
- [Consulta de promedio con IA](evidencias/agente-promedio.json), [consulta de alertas](evidencias/agente-alertas.json), [incertidumbre](evidencias/agente-incertidumbre.json) y [destinos del cliente HTTP del agente](evidencias/destinos-agente.json).
- El modelo comparó dos períodos por el gateway. Los valores del gráfico y la tabla coincidieron con la comparación determinista de la API. [Consulta real](evidencias/agente-comparacion.json).
- Las referencias evidenciales abren el dato y dirigen el foco a la fuente tanto en escritorio como en móvil. [Vista de 1440 px](evidencias/asistente-fuentes-1440.png) · [Vista de 390 px](evidencias/asistente-fuentes-390.png).
- [Panel de escritorio](evidencias/dashboard-desktop.png), [panel móvil](evidencias/vista-390.png), [perfil Moodle](evidencias/perfil-moodle.png) e [informe PDF](evidencias/informe-ejemplo.pdf).
- [Integridad SHA-256 de los originales](evidencias/originales-sha256.json).

El entorno observado fue Windows x64, AMD Ryzen 7 7735U y 31,3 GiB de RAM detectados por Ollama. Se usó CPU para inferencia. Las versiones de compilación probadas incluyen .NET SDK 10.0.404, Node 24.11.0 y Python 3.13.9. Los tiempos corresponden al laboratorio local y a los datos ficticios.

La validación institucional, los umbrales académicos iniciales, la aprobación del Product Owner y las contribuciones del equipo se confirman con sus responsables. Las fuentes y las firmas históricas se conservan en las copias originales.

Los originales citan RN-01 a RN-11 por número y dejan pendientes sus enunciados oficiales. La trazabilidad usa los criterios observables publicados en los Sprints. La solución se entregó con los datos ficticios del laboratorio y las credenciales privadas de demostración.
