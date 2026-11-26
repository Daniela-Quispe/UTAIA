# Entrega del Sprint 3

## Extensión experimental posterior

**Recomendaciones → Por estudiante** abre el perfil académico, la generación con Qwen3 local y las versiones revisables. La aprobación y la confirmación docente habilitan el buzón simulado. Cada envío correcto guarda el mensaje y el PDF de la versión aprobada. Las recomendaciones por curso y los criterios originales se conservan en la matriz. [Manual, API y pruebas de planes](PLANES_ESTUDIO.md).

## Escala de calificación vigente en el laboratorio

Las evaluaciones numéricas de **LAB-AGIL** y **LAB-ARQ** usan una escala de 0 a 10 en Moodle. Se convirtieron 20 actividades y se confirmó la equivalencia de las 130 notas registradas en ambos cursos. El libro mantiene dos ceros y 14 registros pendientes. Moodle y UTAIA publican la nota final cuando ambos parciales están completos. Las evidencias de entregas anteriores conservan la escala que estaba vigente en su fecha. [Guía de parciales y migración](PARCIALES.md) · [Comprobación de Moodle](evidencias/escala10-moodle.json) · [Regresión](evidencias/escala10-regresion.json).

## Validación del asistente y los informes

- Se verificaron 20 intercambios desde la interfaz con fuentes y cifras del backend, incluidos el seguimiento sin repetir el nombre, los resultados individuales frente a los grupales, la distribución por parciales y una actividad inexistente. Las consultas académicas directas tardaron de 0,26 a 1,15 s. El análisis integral tardó 2,87 s con la exportación incluida. La generación de propuestas para los seis matriculados tardó 26,25 s y mostró el primer texto 25,46 s antes del resultado completo. [Recorrido del navegador y tiempos](evidencias/asistente-ui-ampliada.json).
- El cero sintético en **Examen 1** redujo ACD del primer parcial de 3,192 a 1,70, el parcial de 6,003 a 4,511, la nota final de 6,69 a 5,95 y el promedio grupal de 6,85 a 6,60. El asistente citó la nota de cero como calificada y el PDF mostró el dato actualizado. La calificación del examen se restauró a 1,492. La sincronización final confirmó 71 registros de calificación y el desglose conservó las actividades únicas. [PDF con cero](evidencias/sincronizacion-nota-cero.pdf) · [Informe exportado desde el asistente](evidencias/asistente-informe-institucional.pdf).
- Pasaron 14 pruebas .NET, 12 de Python, 2 de Vitest, 3 de navegación en Playwright y 26 casos de regresión aplicables. En los 5 casos de IA, la traza comprobó solicitudes de inferencia y consulta de datos dirigidas a servicios locales. [Pruebas .NET](evidencias/entrega-final-net.trx) · [Regresión académica y seguridad](evidencias/entrega-regresion.json) · [Regresión del asistente](evidencias/asistente-regresion-ia.json).
- Se verificaron los diez tipos de informe del módulo y la exportación del asistente. Las pruebas incluyen un curso de 32 matriculados, un curso sin datos, una vista móvil a 390 px y dos rechazos 403 de vista previa y descarga. El informe integral incluyó una propuesta con evidencia por cada matriculado y registró cuántas priorizó Qwen3. [Guía](INFORMES.md) · [Verificación de informes](evidencias/informes-ui.json) · [PDF integral](evidencias/informe-integral-institucional.pdf) · [PDF con cobertura incompleta](evidencias/informe-cobertura-incompleta.pdf).
- El servicio desplegado en el puerto 8443 devolvió HTTP 200 en la prueba de alcance. Windows devolvió `SEC_E_UNTRUSTED_ROOT` al validar su certificado y denegó a Codex el canal de Docker Desktop. La comprobación de los seis catálogos y la verificación con la CA local requieren ejecutar `./scripts/verificar-sql-compose.ps1 -Start` desde PowerShell 7 de Windows con acceso a Docker Desktop. [Sondeo del despliegue](evidencias/entrega-https-sondeo.json).
- Un docente con el mismo curso recibió 404 al intentar leer o exportar una conversación ajena. Al pedir al asistente que revele credenciales locales, la respuesta careció de secretos, hechos académicos y acciones. [Pruebas de aislamiento y privacidad](evidencias/asistente-seguridad-final.json).
- La cancelación desde el navegador detuvo una consulta iniciada, mantuvo el número de intercambios y permitió continuar con una pregunta de seguimiento. El botón quedó separado del envío del formulario para evitar que la cancelación dispare otra solicitud. [Prueba de cancelación](evidencias/asistente-cancelacion.json).

Los tres documentos de referencia conservan las huellas SHA-256 registradas. El laboratorio usa cursos y estudiantes ficticios. El acceso con Moodle institucional y la conformidad formal de los Sprints siguen sujetos a validación institucional. [Huellas de los originales](evidencias/originales-sha256.json).

Los cambios de esta entrega se concentran en `ai-service/app/academic.py` y `ai-service/app/main.py`, los endpoints del asistente, el cálculo en `Evaluation.cs` y `Analytics.cs`, los informes en `ReportContent.cs` y `ReportGenerator.cs`, y las pantallas `Assistant.tsx` y `Workflows.tsx`. Los recorridos reproducibles están en `scripts/verificar-asistente-ui.cjs` y `scripts/verificar-informes-ui.cjs`.

## Actualización de evaluación por parciales

- Dos cursos Moodle existentes importados con categorías reales. Cada parcial tiene máximos de 4 en ACD, 3 en APE y 3 en aprendizaje autónomo. El backend promedia los dos parciales completos y conserva los estados de calificación sin dato. [Cálculos y acceso docente](PARCIALES.md).
- Elena Vega inició sesión en Moodle y UTAIA. Moodle confirmó los permisos para consultar participantes, administrar actividades y editar notas en ambos cursos. La prueba en navegador guardó un cero en el Examen 1, sincronizó con el botón y comprobó el cambio de la nota final de 6,69 a 5,95, el recálculo grupal y una nueva alerta de descenso. El agente citó el cero. La prueba restauró 1,492 en el examen y 6,69 como nota final. La repetición confirmó que los datos estaban actualizados y cuatro accesos fuera del alcance devolvieron 403. [Evidencia de extremo a extremo](evidencias/parciales-e2e.json).
- Se generaron y revisaron los PDF A4 individual y grupal. La interfaz se comprobó en escritorio y a 390 px. [Informe individual](evidencias/parciales-individual.pdf) · [Informe grupal](evidencias/parciales-grupal.pdf) · [Calificaciones](evidencias/parciales-interfaz.png).
- Se aprobaron 14 pruebas .NET, 6 de Python, 2 de frontend y 15 casos de regresión del Sprint 2. Los 39 criterios y los 30 casos de aceptación históricos se conservan en su registro original. [Pruebas .NET](evidencias/parciales-net.trx) · [Regresión](evidencias/parciales-regresion.json).
- El saludo pasó de 19,35 s a 0,80 s sin herramientas. La consulta de actividades bajas antes tardó 20,43 s y devolvió cero evidencias. Con las correcciones devolvió tabla y gráfico en 25,41 s después del arranque y en 9,47 s con el modelo cargado. El análisis integral respondió en 43,97 s con cuatro herramientas y una propuesta. Los tiempos corresponden a ejecuciones individuales del laboratorio. [Mediciones](evidencias/parciales-ia-tiempos.json).
- El arranque por **scripts/start-lab.ps1** fue probado después de detener los servicios. Se conservaron los datos de Moodle y UTAIA. La respuesta académica utiliza generación local, conexiones reutilizadas, ejecución paralela y transmisión NDJSON con cancelación desde la interfaz.
- La validación de los seis catálogos SQL Server y de la CA sigue pendiente. La ejecución del script falla con acceso denegado al canal **dockerDesktopLinuxEngine** desde Codex. El script detecta el fallo antes de ejecutar SQL, consulta los catálogos con **sqlcmd -Q** y usa la CA de Caddy para la prueba HTTPS. Desde la raíz de UTAIA, ejecútalo en PowerShell 7 fuera de Codex con **./scripts/verificar-sql-compose.ps1 -Start** para comprobar el despliegue actualizado.

## Ejecución observada

El centro de notificaciones conserva la aprobación docente y el adjunto de la versión revisada. Se verificaron la modalidad simulada, la persistencia y los permisos en Chromium. La primera prueba real de Gmail queda a cargo del administrador tras configurar la cuenta exclusiva y autorizar el destino. [Configuración y evidencias de correo](SMTP.md).

La verificación más reciente incluye 69 casos de regresión, tres planes pedagógicos individuales, tres intervenciones grupales y un flujo de revisión completo para un plan generado en UTAIA Assistant. Se probó la persistencia en SQLite después del reinicio y se conservó un solo envío simulado. Para HTTPS se probó TLS 1.3 y cookies Secure con un certificado de confianza limitada al cliente de pruebas. El despliegue de Caddy junto a SQL Server sigue pendiente. [Guía y resultados de planes](PLANES_ESTUDIO.md) · [Regresión](evidencias/pedagogia-regresion.json) · [Infraestructura](evidencias/pedagogia-infraestructura.json).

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
