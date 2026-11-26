# Gmail SMTP y notificaciones de UTAIA

UTAIA inicia en modo **Simulado**. El buzón registra los resultados y permite revisar el mensaje y descargar el PDF. Gmail utiliza `smtp.gmail.com` en el puerto `587`. MailKit exige STARTTLS y valida el certificado de Gmail. Se autentica con la dirección del remitente y una contraseña de aplicación. [Configuración SMTP publicada por Google](https://knowledge.workspace.google.com/admin/gmail/send-email-from-a-printer-scanner-or-app?hl=es-419).

## Preparar una cuenta exclusiva

1. En la página de [creación de una cuenta de Google](https://accounts.google.com/signup), crea una cuenta de Gmail para el proyecto. Identifica al responsable de recuperar el acceso y protege la cuenta.
2. En Seguridad, habilita [Verificación en dos pasos](https://myaccount.google.com/signinoptions/two-step-verification). Completa el registro de un segundo factor y verifica que la cuenta pueda volver a iniciar sesión.
3. Abre [Contraseñas de aplicación](https://myaccount.google.com/apppasswords). Usa **UTAIA SMTP** como nombre. Guarda el código de 16 caracteres en el gestor de secretos de la instalación. Google puede ocultar esta opción según la política de la cuenta. [Ayuda de Google sobre contraseñas de aplicación](https://support.google.com/accounts/answer/185833?hl=es).
4. Elige una dirección de prueba bajo tu control. El correo de prueba únicamente contiene un mensaje de diagnóstico.

## Configurar las variables

| Variable | Valor |
|---|---|
| `UTAIA_MAIL_MODE` | `simulated` en el laboratorio, `smtp` para solicitar el modo real |
| `UTAIA_SMTP_ENABLE_REAL` | `0` hasta autorizar el modo real, `1` al habilitarlo |
| `UTAIA_SMTP_USER` | Dirección completa de la cuenta Gmail exclusiva |
| `UTAIA_SMTP_APP_PASSWORD` | Contraseña de aplicación, con o sin los espacios de presentación de Google |
| `UTAIA_SMTP_TEST_TO` | Dirección exacta que el administrador autoriza para la prueba |
| `UTAIA_MAIL_UTA_BRAND` | `1` cuando la Universidad autorice incluir su identificación |

En Windows, usa una consola PowerShell 7 privada. Si UTAIA está abierta, ejecuta `./scripts/stop.ps1` y espera a que termine el lanzador anterior. La clave se captura como dato enmascarado y se entrega al proceso mediante el entorno. Configura las direcciones al ejecutar el bloque.

~~~powershell
$env:UTAIA_MAIL_MODE = 'smtp'
$env:UTAIA_SMTP_ENABLE_REAL = '0'
$env:UTAIA_SMTP_USER = Read-Host 'Cuenta remitente de Gmail'
$env:UTAIA_SMTP_TEST_TO = Read-Host 'Dirección autorizada de prueba'
$env:UTAIA_SMTP_APP_PASSWORD = Read-Host 'Contraseña de aplicación' -MaskInput
./scripts/start-lab.ps1
~~~

En Docker, añade las variables no secretas al `.env` local y conserva la contraseña en tu gestor de secretos o pásala desde la sesión privada que ejecuta Compose. El contenedor `academic` recibe esas variables. Para iniciar el sistema completo desde la raíz ejecuta `docker compose up -d --build`. Un cambio posterior de credenciales requiere recrear el contenedor académico mediante `docker compose up -d --force-recreate academic`.

## Comprobar y autorizar el envío

1. Entra como administrador y abre **Configuración de correo**. Confirma que las credenciales estén disponibles y pulsa **Probar conexión SMTP**. Esta operación abre TLS y autentica la cuenta sin enviar un mensaje.
2. Para autorizar una prueba real, cambia `UTAIA_SMTP_ENABLE_REAL` a `1` en la consola que iniciará los servicios. En laboratorio, detén el lanzador y ejecuta de nuevo `./scripts/start-lab.ps1`. Con Docker, recrea el contenedor académico. Comprueba que la modalidad indique **Gmail SMTP**.
3. Pulsa **Enviar correo de prueba**, escribe la dirección autorizada y marca la confirmación explícita. Consulta el resultado y comprueba la bandeja del destinatario. **Aceptado SMTP** indica que Gmail aceptó la solicitud. La recepción y la lectura requieren confirmación independiente.
4. Conserva las pruebas con estudiantes ficticios en modo simulado. Para enviar un plan a un estudiante real, sincroniza el curso, confirma el correo de Moodle y autoriza el envío en su pantalla de revisión.

Ante un rechazo explícito o un fallo anterior a la emisión del mensaje, el plan aprobado queda disponible para un reintento docente. Si desaparece la conexión durante la entrega al servidor o la aplicación reinicia con una operación reservada, el estado pasa a **Incierto** y bloquea otro envío de esa versión. Busca el identificador en la cuenta remitente y el historial antes de decidir cómo proceder. Si la contraseña se revoca o cambia, genera una nueva contraseña de aplicación y actualiza el secreto.

## Contrato y segregación

| Operación | Ruta | Autorización |
|---|---|---|
| Consultar planes y notificaciones | `GET /api/notificaciones` | Docente propietario con asignación vigente |
| Vista previa y confirmación de contexto | `GET /api/planes/{id}/correo` | Docente propietario |
| PDF en vista previa | `GET /api/planes/{id}/correo/pdf` | Docente propietario |
| Aprobar, aprobar con envío o rechazar | `POST /api/planes/{id}/revision` | Docente propietario |
| Enviar la versión aprobada | `POST /api/planes/{id}/envio` | Docente propietario y confirmación explícita |
| Consultar intentos y adjunto | `GET /api/planes/{id}/intentos` y `GET /api/planes/{id}/adjunto` | Docente propietario |
| Consultar estados desde el asistente | `GET /api/cursos/{id}/notificaciones/resumen` | Docente propietario. Resumen sin direcciones, adjuntos ni cuerpo |
| Consultar estado o autenticar | `GET /api/correo/estado` y `POST /api/correo/comprobar` | Administrador |
| Enviar mensaje de diagnóstico | `POST /api/correo/prueba` | Administrador, modalidad activa, confirmación y destino coincidente |

El servicio académico reserva y registra cada intento donde se guarda el plan. La aplicación cifra el destinatario, el cuerpo y el PDF almacenados con Data Protection. La auditoría registra identificadores, modalidad y resultado. Los secretos permanecen en el entorno de ejecución. El resumen del asistente consulta únicamente estados mediante lectura.

## Verificación de entrega

En Chromium se comprobó el destinatario contra el Moodle de laboratorio, la foto autorizada, la vista previa HTML y PDF, la aprobación con y sin envío, el rechazo y el envío posterior. Dos solicitudes simultáneas registraron un solo intento para la misma versión. Tras reiniciar, la huella SHA-256 del adjunto coincidió con la descarga del PDF aprobado. Se verificaron el historial, los permisos entre docentes y las vistas de escritorio y móvil. [Resultados del laboratorio](evidencias/correo-ui.json) · [PDF aprobado](evidencias/correo-plan-aprobado.pdf).

Las pruebas .NET comprobaron la reserva antes de invocar SMTP, los resultados aceptado, fallido e incierto mediante un doble de transporte, y el bloqueo del envío si faltan credenciales. Pasaron 27 pruebas .NET, 25 pruebas Python, 2 pruebas Vitest, 3 recorridos de navegación y 64 casos de regresión sin modificar Moodle. [Regresión](evidencias/correo-regresion.json).

Se comprobó HTTPS local con Kestrel y YARP mediante TLS 1.3, cookies Secure y una CA limitada al cliente de prueba. Compose validó su configuración. Quedan por comprobar la migración en el motor SQL Server, HTTPS con Caddy en el puerto 8443 y la autenticación y el primer envío con una cuenta Gmail autorizada. Durante las pruebas el envío real permaneció desactivado. [Evidencia HTTPS](evidencias/correo-https-local.json).
