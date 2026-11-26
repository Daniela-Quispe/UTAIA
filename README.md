# UTAIA

Sistema de seguimiento y analítica académica para la Universidad Técnica de Ambato. Incluye tableros, perfiles, alertas, recomendaciones, informes PDF, auditoría, un cliente Moodle REST y UTAIA Assistant.

## Inicio en Windows

En esta instalación guardada, ejecuta **./scripts/start-lab.ps1** en PowerShell 7 desde la raíz de UTAIA. Inicia MariaDB, Moodle y UTAIA con Ollama local. Abre [UTAIA](http://127.0.0.1:5189) y [Moodle](http://127.0.0.1:8080/login/index.php). Si otra instancia publica 8080, el script identifica el conflicto al comprobar la página del laboratorio. [Parciales y accesos](docs/PARCIALES.md).

Para preparar la demostración usa [la guía docente](docs/MANUALES.md), [el módulo de informes](docs/INFORMES.md) y [los resultados de la entrega](docs/ENTREGA_FINAL.md). Las dependencias instaladas se reutilizan al reiniciar el laboratorio.

La extensión de [planes de estudio](docs/PLANES_ESTUDIO.md) incorpora asesoría individual, revisión docente, PDF por versión y envío a un buzón de prueba.

Desde la raíz del proyecto, con PowerShell 7, .NET 10, Node 24 y Python 3.13:

~~~powershell
.\scripts\setup.ps1 -WithBrowser
.\scripts\start.ps1
~~~

Abre [UTAIA local](http://127.0.0.1:5187). En la pantalla de inicio de sesión, **Explorar como docente** abre los datos ficticios. Para obtener la contraseña inicial de administración en una terminal privada, ejecuta **scripts/demo-password.ps1**. La cuenta es **admin@utaia.demo**. Detén la aplicación con **scripts/stop.ps1** o Ctrl+C en su terminal.

Si ya hay una instancia de Ollama, usa **ollama pull qwen3:4b-instruct**. En Windows también puedes pasar la ruta del ejecutable portátil mediante **-PortableOllama**. El agente respeta el contexto de cada curso y usa exclusivamente herramientas académicas de lectura. La aplicación continúa operativa si el modelo está apagado.

Usa **scripts/start.ps1 -GatewayPort 5190** para iniciar también la puerta de enlace .NET/YARP. Para la topología distribuida, ejecuta **scripts/start.ps1 -Distributed -Port 5192 -GatewayPort 5189**. El primer puerto identifica el servicio de identidad y los cinco siguientes corresponden a académico, Moodle, alertas, informes y auditoría. Accede a la aplicación por el puerto de la puerta de enlace. **-RecordNetwork** registra los destinos HTTP del asistente durante las pruebas.

## Moodle

En administración, abre **Configuración Moodle**, registra la URL y un token de servicio REST con alcance limitado y verifica la conexión. La variable **UTAIA_MOODLE_ALLOWED** admite las URL base autorizadas separadas por punto y coma. El valor local predeterminado es **http://127.0.0.1:8080**. Después de sincronizar, asigna el curso a un docente en **Usuarios y permisos**. Los datos ficticios incluidos en UTAIA se muestran con su propia etiqueta de origen.

La [guía de Moodle](docs/MOODLE.md) detalla las capacidades del servicio y el laboratorio. [Entrega y evidencias](docs/ENTREGA_FINAL.md) documenta qué se probó en este entorno.

## Pruebas

~~~powershell
.\scripts\test.ps1
.\scripts\test.ps1 -WithBrowser -Port 5187
python .\scripts\verificar.py --url http://127.0.0.1:5187 --moodle --ia
~~~

La prueba de aceptación escribe solo en el registro y los datos sintéticos de la instalación de demostración. Las opciones Moodle e IA requieren sus servicios activos. En la demostración están disponibles OpenAPI en **/api/openapi/v1.json** y Swagger UI en **/api/docs**.

## Despliegue

Los perfiles locales usan SQLite por defecto. Para SQL Server, configura **ConnectionStrings__Identity**, **ConnectionStrings__Academic**, **ConnectionStrings__Moodle**, **ConnectionStrings__Alerts**, **ConnectionStrings__Reports** y **ConnectionStrings__Audit**. En un laboratorio también se puede configurar una sola conexión base con **UTAIA_SQL_CONNECTION** y elegir un prefijo con **UTAIA_SQL_DATABASE_PREFIX**. UTAIA genera un catálogo distinto para cada módulo. Un ejemplo con LocalDB y autenticación de Windows es **Server=(localdb)\MSSQLLocalDB;Integrated Security=True;Encrypt=True;TrustServerCertificate=True**.

Para un laboratorio con Docker, configura un archivo **.env** a partir de **.env.example** y ejecuta **docker compose up --build -d**. Descarga el modelo con **docker compose exec ollama ollama pull qwen3:4b-instruct** y visita **https://localhost:8443** desde una máquina que confíe en el certificado local de Caddy. Las redes internas aíslan las bases de datos, Ollama y FastAPI de la interfaz pública.

En Windows, **scripts/verificar-sql-compose.ps1 -Start** inicia los contenedores y comprueba los seis catálogos y el certificado local. Ejecútalo en una sesión de PowerShell 7 con acceso a Docker Desktop. El registro comprobado se guarda en **docs/evidencias/sql-server.json**.

El despliegue institucional requiere cuentas SQL de alcance limitado, certificado institucional y un servicio web Moodle autorizado. Los originales de los Sprints están en [docs/originales](docs/originales). El diseño y la operación se describen en [Arquitectura y API](docs/ARQUITECTURA.md).

El [manual de Gmail SMTP](docs/SMTP.md) explica la configuración de una cuenta exclusiva y la autorización del envío real. En el laboratorio, **Notificaciones** y **Configuración de correo** usan el modo simulado de forma predeterminada.

Documentación de operación. [Manuales](docs/MANUALES.md) · [UTAIA Assistant](docs/ASISTENTE.md) · [Seguridad, pruebas y rendimiento](docs/SEGURIDAD_PRUEBAS_RENDIMIENTO.md).
