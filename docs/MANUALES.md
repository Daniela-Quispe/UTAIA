# Manuales de UTAIA

## Instalación y operación local

Para retomar el laboratorio guardado, abre PowerShell 7 en UTAIA y ejecuta **./scripts/start-lab.ps1**. El lanzador reutiliza la instalación guardada. Consulta [la guía de parciales](PARCIALES.md) para acceder como docente, sincronizar y revisar los aportes.

1. Abre PowerShell 7 en la raíz de UTAIA. Comprueba que .NET 10, Node 24 y Python 3.13 estén disponibles.
2. Ejecuta `./scripts/setup.ps1 -WithBrowser` para restaurar las dependencias, compilar la API y la interfaz e instalar Chromium para las pruebas.
3. Pon Ollama en marcha y descarga `qwen3:4b-instruct`. Consulta [README](../README.md) para usar un ejecutable portátil o una instancia en un puerto distinto.
4. Ejecuta `./scripts/start.ps1 -Distributed -Port 5192 -GatewayPort 5189`. Abre [UTAIA](http://127.0.0.1:5189).
5. Detén los procesos de UTAIA mediante `./scripts/stop.ps1`. Moodle y Ollama externos se gestionan con sus propios procesos.

Para iniciar con los datos de la demostración preparada, agrega `-DataDirectory ./.runtime/api-live -AssistantPort 8002 -OllamaPort 11435`. Los datos, las claves y las credenciales locales se conservan en **.runtime**. Para Windows con Docker Desktop, la guía SQL y HTTPS figura en [README](../README.md).

## Manual docente

| Pantalla | Operación |
|---|---|
| Inicio | Elige el curso activo. Revisa matrícula, cobertura, promedio, evolución y alertas. |
| Estudiantes | Filtra por nombre o código. Abre su perfil para ver calificaciones, escala, fechas, estados y fotografía cuando Moodle la entrega y el curso está autorizado. |
| Calificaciones y actividades | Usa los filtros y descarga el CSV de calificaciones. Revisa fechas y estado de las actividades. Una nota de cero aparece como número. Los datos ausentes se señalan aparte. |
| Analítica | Consulta resultados por actividad, tendencia, distribución, cobertura y comparación entre períodos del mismo curso. |
| Alertas | Revisa la regla, el valor observado y su fecha. Puedes administrar el estado y los umbrales en el curso asignado. |
| Asistente | Elige curso y, si procede, estudiante. Envía la pregunta y consulta los valores, gráficos y fuentes. Puedes detener la respuesta y pedir un desglose con el contexto de la conversación. Los botones E abren la evidencia. |
| Recomendaciones | En **Por curso**, revisa y ajusta las propuestas del grupo. En **Por estudiante**, consulta el expediente y genera, edita, aprueba o rechaza un plan. El buzón de prueba exige aprobación y confirmación. [Guía de planes](PLANES_ESTUDIO.md). |
| Notificaciones | Filtra por nombre, curso, fechas, estado o modalidad. Abre el mensaje y el historial de intentos. En la vista previa del plan, revisa el correo de Moodle, el mensaje y el PDF. Elige **Aprobar sin enviar**, **Aprobar y enviar por correo** o **Cancelar**. |
| Informes | Selecciona curso, modalidad y parcial. Personaliza las secciones e incluye gráficos o propuestas de IA. Revisa la vista previa y descarga desde el historial. [Guía de informes](INFORMES.md). |

## Manual administrativo

1. Obtén la contraseña inicial en una terminal privada con `./scripts/demo-password.ps1` y entra con **admin@utaia.demo** en modo de demostración.
2. Registra la URL y el token de Moodle en **Configuración Moodle** y verifica la conexión. Consulta [la guía Moodle](MOODLE.md) para habilitar las funciones y limitar sus permisos.
3. Ejecuta la sincronización global o por curso. Abre el historial y examina advertencias, cantidades de importación y el curso que originó cada error.
4. Desde **Usuarios y permisos**, asigna a cada docente los cursos que puede consultar. Confirma la asignación antes de compartir la cuenta de trabajo.
5. Usa **Auditoría** para filtrar accesos, sincronizaciones, uso del asistente e informes. Mantén los respaldos de bases y claves bajo el mismo control de acceso.
6. En **Configuración de correo**, usa **Probar conexión SMTP** para validar la autenticación. La opción de correo de prueba requiere habilitación, una dirección autorizada y confirmación. [Manual SMTP](SMTP.md).

## Solución de problemas

| Síntoma | Acción |
|---|---|
| El navegador no abre el sitio | Comprueba la URL que imprime el script, el puerto de YARP y `/api/health`. Si el script se detuvo, revisa el primer proceso que no alcanzó el estado listo. |
| La sincronización queda parcial | Revisa funciones Moodle activas, acceso del token al curso y el historial. Corrige el permiso y sincroniza de nuevo. |
| Faltan foto o registros | Comprueba la asignación del docente, la descarga de archivos del servicio Moodle, la visibilidad y la cobertura de la fuente. |
| El modelo aparece como no disponible | Confirma el puerto y el modelo cargado. En CPU, las consultas que usan varias herramientas pueden tardar más de un minuto. |
| Docker devuelve acceso denegado en Codex | Abre Docker Desktop en la sesión de Windows y ejecuta `./scripts/verificar-sql-compose.ps1 -Start` en PowerShell 7 de Windows. |
| El certificado local de Caddy no es de confianza | La comprobación automatizada valida contra la CA del proyecto sin instalarla globalmente. Para un entorno institucional configura su certificado oficial. |
